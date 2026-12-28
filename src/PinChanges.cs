using System;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Windows.Threading;

namespace Deck
{
    // Only explicitly picked links go here. This collection is independent of the folder lease.
    internal static class UserPins
    {
        static readonly string FileName=Path.Combine(Store.Data,"自选入口.bin");
        static readonly byte[] Salt=Encoding.UTF8.GetBytes(Store.Key+".apps");
        static readonly object gate=new object();
        static List<string> lastGood=new List<string>();
        // The protected file stores the user's ordered choices, including offline links.
        // Only a missing record is empty. A failed read must never authorize an overwrite.
        static List<string> Read()
        {
            byte[] bytes;
            try{bytes=File.ReadAllBytes(FileName);}
            catch(FileNotFoundException){return new List<string>();}
            var plain=ProtectedData.Unprotect(bytes,Salt,DataProtectionScope.CurrentUser);
            var paths=new List<string>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string path in new UTF8Encoding(false,true).GetString(plain).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries))
            {
                if(!LocalRecord.LocalPath(path)||!Store.Same(Path.GetExtension(path),".lnk"))throw new InvalidDataException();
                if(seen.Add(path))paths.Add(path);
                if(paths.Count>64)throw new InvalidDataException();
            }
            return paths;
        }
        internal static List<string> Saved(){lock(gate)return Read();}
        internal static List<string> List()
        {
            lock(gate)
            {
                try{lastGood=Read();}catch{ /* A transient read error must not clear an existing dock. */ }
                return new List<string>(lastGood);
            }
        }
        internal static void Change(string path,bool remove)
        {
            if(!remove&&(!LocalRecord.LocalPath(path)||Pins.Shortcut(path)==null))throw new IOException("请选择本机已有的 .lnk 快捷方式。");
            lock(gate)
            {
                Store.Local(Store.Data);
                List<string> list;
                try{list=Read();}
                catch(Exception ex){throw new IOException("无法读取自选入口，已保留原记录。请确认文件可用，并使用原 Windows 账户。",ex);}
                if(remove)
                {
                    if(list.RemoveAll(p=>Store.Same(p,path))==0)return;
                }
                else
                {
                    if(list.Any(p=>Store.Same(p,path)))return;
                    if(list.Count>=64)throw new IOException("已到 64 个自选入口，请先移除不再使用的入口。");
                    list.Add(path);
                }
                string tmp=Path.Combine(Store.Data,Guid.NewGuid().ToString("N")+".tmp");
                var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(String.Join("\n",list)),Salt,DataProtectionScope.CurrentUser);
                var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                try
                {
                    using(output){output.Write(bytes,0,bytes.Length);output.Flush(true);}
                    if(File.Exists(FileName))File.Replace(tmp,FileName,null);else File.Move(tmp,FileName);
                }
                catch
                {
                    // Only discard this attempt's temporary file when the original is still there.
                    try{if(File.Exists(FileName))File.Delete(tmp);}catch{}
                    throw;
                }
                lastGood=list;
            }
        }
    }

    // Wait on native change notifications. No icon extraction or polling on the idle path.
    internal sealed class PinChanges : IDisposable
    {
        [DllImport("advapi32.dll")]
        static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key,bool recursive,uint flags,SafeWaitHandle ev,bool async);
        readonly ManualResetEvent quit=new ManualResetEvent(false);
        readonly AutoResetEvent changed=new AutoResetEvent(false), files=new AutoResetEvent(false);
        readonly List<FileSystemWatcher> observers=new List<FileSystemWatcher>();
        readonly Thread worker;
        readonly Dispatcher dispatcher;
        readonly Action<List<Pin>> deliver;
        readonly Func<List<Pin>> reader;
        readonly string keyPath;
        volatile bool disposed;
        internal volatile bool BandArmed;
        internal int Watches {get{return observers.Count;}}
        int serial;
        internal PinChanges(Action<List<Pin>> callback):this(callback,Pins.Read,Pins.Band,Pins.Dir,Personal.Load().Priority){}
        internal PinChanges(Action<List<Pin>> callback,Func<List<Pin>> source,string regPath,string links,string priority)
        {
            dispatcher=Dispatcher.CurrentDispatcher;deliver=callback;reader=source;keyPath=regPath;
            Observe(links,"*.lnk");
            if(!String.IsNullOrEmpty(priority)&&!Store.Same(Path.GetDirectoryName(priority),links))Observe(Path.GetDirectoryName(priority),Path.GetFileName(priority));
            worker=new Thread(Run){IsBackground=true,Name="简桌 · 固定项通知"};
            worker.SetApartmentState(ApartmentState.STA);worker.Start();
        }
        void Observe(string path,string filter)
        {
            if(String.IsNullOrEmpty(path)||!Directory.Exists(path))return;
            FileSystemWatcher watcher=null;
            try
            {
                watcher=new FileSystemWatcher(path,filter){IncludeSubdirectories=false,
                    NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size};
                watcher.Created+=FileEvent;watcher.Deleted+=FileEvent;watcher.Changed+=FileEvent;
                watcher.Renamed+=delegate{Request();};watcher.Error+=delegate{Request();};
                watcher.EnableRaisingEvents=true;observers.Add(watcher);
            }
            catch{if(watcher!=null)watcher.Dispose();}
        }
        void FileEvent(object sender,FileSystemEventArgs e){Request();}
        // A synchronous refresh supersedes any snapshot still being read or posted.
        internal void Invalidate(){Interlocked.Increment(ref serial);}
        internal void Request()
        {
            if(disposed)return;
            Invalidate();
            try{files.Set();}catch(ObjectDisposedException){}
        }
        void Listen(ref RegistryKey key)
        {
            BandArmed=false;
            try
            {
                if(key==null)key=Registry.CurrentUser.OpenSubKey(keyPath,false);
                if(key!=null && RegNotifyChangeKeyValue(key.Handle,false,4,changed.SafeWaitHandle,true)==0){BandArmed=true;return;}
            }
            catch{}
            if(key!=null){key.Dispose();key=null;}
        }
        void Post(List<Pin> fresh,int stamp)
        {
            if(disposed||dispatcher.HasShutdownStarted)return;
            dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                if(!disposed && stamp==Volatile.Read(ref serial))deliver(fresh);
            }));
        }
        void Run()
        {
            RegistryKey key=null;
            try
            {
                Listen(ref key);
                WaitHandle[] signals={quit,changed,files};
                bool pending=false;
                while(!disposed)
                {
                    int i=WaitHandle.WaitAny(signals,pending?420:BandArmed?Timeout.Infinite:30000);
                    if(i==0||disposed)break;
                    if(i==1){Listen(ref key);Invalidate();pending=true;}
                    else if(i==2)pending=true;
                    else if(pending)
                    {
                        pending=false;int generation=Volatile.Read(ref serial);
                        try{Post(reader(),generation);}catch{ /* Never replace a working dock on a transient shell error. */ }
                    }
                    else if(!BandArmed){Listen(ref key);if(BandArmed)pending=true;}
                }
            }
            finally
            {
                if(key!=null)key.Dispose();BandArmed=false;
                quit.Dispose();changed.Dispose();files.Dispose();
            }
        }
        public void Dispose()
        {
            if(disposed)return;
            foreach(var watcher in observers)watcher.Dispose();
            disposed=true;
            try{quit.Set();}catch(ObjectDisposedException){}
            worker.Join(320);
        }
    }
}
