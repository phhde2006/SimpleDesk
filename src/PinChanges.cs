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
        internal const int Limit=64;
        internal sealed class Choice
        {
            internal readonly string Path,Issue;
            internal readonly Pin Pin;
            internal Choice(string path,string issue,Pin pin=null){Path=path;Issue=issue;Pin=pin;}
        }
        internal static Choice Inspect(string path)
        {
            if(!LocalRecord.LocalPath(path)||!Store.Same(Path.GetExtension(path),".lnk"))
                return new Choice(path,"需要本机 .lnk 快捷方式");
            if(!File.Exists(path))return new Choice(path,"快捷方式离线或无法访问");
            var pin=Pins.Shortcut(path,false);
            return pin==null?new Choice(path,"快捷方式损坏或无法读取"):new Choice(path,pin.TargetIssue,pin);
        }
        internal sealed class BatchResult
        {
            internal int Added,Duplicates,Unavailable,Offline,KeptOffline,OverLimit;
            internal readonly List<Choice> Skipped=new List<Choice>();
            internal string Summary()
            {
                var parts=new List<string>();
                if(Added>0)parts.Add("已添加 "+Added+" 个快捷方式");
                if(KeptOffline>0)parts.Add("其中 "+KeptOffline+" 个目标待确认");
                if(Duplicates>0)parts.Add("已跳过 "+Duplicates+" 个重复项");
                if(Unavailable>0)parts.Add(Unavailable+" 个不可用");
                if(Offline>0)parts.Add(Offline+" 个目标离线或未确认，已跳过");
                if(OverLimit>0)parts.Add("已达 "+Limit+" 个自选入口上限，另有 "+OverLimit+" 个未添加");
                return String.Join("，",parts)+"。";
            }
        }
        static readonly string FileName=Path.Combine(Store.Data,"自选入口.bin");
        static readonly byte[] Salt=Encoding.UTF8.GetBytes(Store.Key+".apps");
        static readonly object gate=new object();
        static List<string> lastGood=new List<string>();
        static volatile bool readFailed;
        internal static bool ReadFailed {get{return readFailed;}}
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
                if(paths.Count>Limit)throw new InvalidDataException();
            }
            return paths;
        }
        internal static List<string> Saved(){lock(gate)return Read();}
        internal static List<string> List()
        {
            lock(gate)
            {
                try{lastGood=Read();readFailed=false;}
                catch{readFailed=true;} // A cold cache can be empty even when choices exist.
                return new List<string>(lastGood);
            }
        }
        internal static void Change(string path,bool remove)
        {
            if(remove)
            {
                Update(list=>list.RemoveAll(p=>Store.Same(p,path))!=0);
                return;
            }
            var result=AddMany(new[]{path},null);
            if(result.Unavailable!=0||result.Offline!=0)throw new IOException(result.Skipped[0].Issue+"。");
            if(result.OverLimit!=0)throw new IOException(result.Summary());
        }
        // Keep the shell's order. A duplicate or missing item must not cancel later choices.
        internal static BatchResult AddMany(IEnumerable<string> selected,IEnumerable<Pin> displayed,
            Func<List<Choice>,bool> confirmOffline=null)
        {
            var result=new BatchResult();
            var candidates=selected.Select(Inspect).ToList();
            var offline=candidates.Where(c=>c.Pin!=null && c.Issue!=null).ToList();
            // Never hold the record lock across a dialog. Read the current saved
            // list and recheck any choices after the user has made a decision.
            bool prompted=offline.Count>0 && confirmOffline!=null;
            bool keep=prompted && confirmOffline(offline);
            if(prompted)candidates=candidates.Select(c=>Inspect(c.Path)).ToList();
            Update(delegate(List<string> paths){
                var saved=new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);
                var known=new List<Pin>();
                // The dock may predate an external edit of a manual, priority or
                // taskbar link. Use only live identities, even for visible items.
                if(displayed!=null)foreach(var item in displayed)
                {
                    if(item==null || item.Manual || saved.Contains(item.Link))continue;
                    var current=item.Link==null?item:Pins.Shortcut(item.Link,false);
                    if(current!=null)known.Add(current);
                }
                foreach(string path in paths)
                {
                    var previous=Pins.Shortcut(path,false);
                    if(previous!=null)known.Add(previous);
                }
                foreach(var choice in candidates)
                {
                    string path=choice.Path;
                    var pin=choice.Pin;
                    if(saved.Contains(path) || (pin!=null && known.Any(x=>x.Equivalent(pin))))
                    {
                        result.Duplicates++;result.Skipped.Add(new Choice(path,"重复入口"));continue;
                    }
                    if(pin==null){result.Unavailable++;result.Skipped.Add(choice);continue;}
                    if(choice.Issue!=null && (!keep || !offline.Any(c=>Store.Same(c.Path,path) && Store.Same(c.Pin.Target,pin.Target))))
                    {
                        result.Offline++;result.Skipped.Add(choice);continue;
                    }
                    known.Add(pin);
                    if(paths.Count>=Limit)
                    {
                        result.OverLimit++;result.Skipped.Add(new Choice(path,"自选入口已满"));continue;
                    }
                    if(choice.Issue!=null)result.KeptOffline++;
                    paths.Add(path);saved.Add(path);result.Added++;
                }
                return result.Added>0;
            });
            return result;
        }
        static void Update(Func<List<string>,bool> edit)
        {
            lock(gate)
            {
                Store.Local(Store.Data);
                List<string> list;
                try{list=Read();}
                catch(Exception ex){throw new IOException("无法读取自选入口，已保留原记录。请确认文件可用，并使用原 Windows 账户。",ex);}
                if(!edit(list))return;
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
                lastGood=list;readFailed=false;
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
