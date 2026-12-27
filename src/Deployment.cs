using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Deck
{
    // Only the extra view and its settings are written. The user's original profile,
    // desktop groups, personal favourites and file collection remain independently usable.
    internal sealed class Deployment
    {
        const string PlanKey="一键部署", IconKey="桌面图标恢复";
        static readonly string PlanFile=Path.Combine(Store.Data,PlanKey+".bin");
        static readonly string IconFile=Path.Combine(Store.Data,IconKey+".bin");
        internal static bool Exists {get{return File.Exists(PlanFile);}}
        internal static bool NeedsRecovery {get{return File.Exists(IconFile);}}
        internal static volatile bool UsingDock;
        internal bool DockOff,OriginallyHidden;
        internal string Created="",RootId;
        readonly List<Entry> original;
        readonly bool originalDemo,originalLease;
        readonly HashSet<string> initial;
        internal Deployment(Session session,bool hide)
        {
            original=session.Entries;originalDemo=session.Demo;originalLease=hide;
            initial=new HashSet<string>(original.Select(e=>e.Id));
        }
        internal int Added(List<Entry> items){return items.Count(e=>!initial.Contains(e.Id));}
#if DECK_TESTS
        internal static bool SimulatedHidden,SimulateFailure=false;
        internal static bool Hidden {get{return SimulatedHidden;}}
        static void ChangeIcons(bool value)
        {
            if(SimulateFailure&&value)throw new IOException("模拟桌面不可用。");
            SimulatedHidden=value;
        }
#else
        internal static bool Hidden {get{return DesktopIcons.Hidden;}}
        static void ChangeIcons(bool value){DesktopIcons.SetHidden(value);}
#endif
        internal static void ReleaseIcons()
        {
            if(!NeedsRecovery)return;
            var fields=LocalRecord.Read(IconKey);
            if(fields.Length!=2||fields[0]!="icons-1"||(fields[1]!="hidden"&&fields[1]!="shown"))
                throw new IOException("桌面图标还原记录异常，已保留原件。");
            ChangeIcons(fields[1]=="hidden");
            File.Delete(IconFile);
        }
        static void HideIcons()
        {
            if(NeedsRecovery)throw new IOException("请先还原上次的桌面图标。");
            if(Hidden)return;
            LocalRecord.Write(IconKey,new[]{"icons-1","shown"});
            ChangeIcons(true);
        }
        static string Identity(string path){using(var f=new Folder(path,false))return f.Id;}
        static bool Reserved(Entry e){return Store.Same(e.Name,"快捷方式")||Store.Same(e.Name,"Shortcuts");}
        static string Desktop {get{return Store.Root(false);}}
        static string ShortcutFolder {get{return Store.Child(Desktop,"快捷方式");}}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateDirectory(string path,IntPtr security);
        void PrepareShortcuts()
        {
            foreach(string path in new[]{ShortcutFolder,Store.Child(Desktop,"Shortcuts")})
                if(Directory.Exists(path)){Store.Local(path);return;}
            if(!CreateDirectory(ShortcutFolder,IntPtr.Zero))
            {
                int error=Marshal.GetLastWin32Error();
                if(error==183&&Directory.Exists(ShortcutFolder)){Store.Local(ShortcutFolder);return;}
                throw new IOException("无法创建桌面“快捷方式”文件夹。请检查同名文件或写入权限。",new Win32Exception(error));
            }
            Created=Identity(ShortcutFolder);
        }
        static void RemoveOwnFolder(string root,string created)
        {
            if(String.IsNullOrEmpty(created))return;
            // The handle binds deletion to our own object. A replacement, a renamed folder
            // or any user content (including hidden files) must survive undo.
            try
            {
                if(!Directory.Exists(ShortcutFolder)||Identity(Desktop)!=root)return;
                Folder.RemoveIfEmpty(ShortcutFolder,created);
            }
            // An open handle or a change of permissions must not block undo.
            catch(Win32Exception){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static List<Entry> Collect(Session s,Library library)
        {
            if(library.Locked)throw new IOException("请使用原账户和安装位置读取收藏后再部署。");
            var result=new List<Entry>();
            var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var counts=new int[4];
            if(!s.Demo)foreach(var e in s.Entries)
            {
                if(!e.Valid()||!known.Add(e.Path))continue;
                result.Add(e.Copy());counts[e.Group-1]++;
            }
            foreach(var e in library.Items)if(known.Add(e.Path)&&!e.IsFile)counts[e.Group-1]++;
            foreach(var e in Store.Scan(false))
            {
                if(Reserved(e)||!known.Add(e.Path))continue;
                int i=Array.IndexOf(counts,counts.Min());
                e.Group=i+1;counts[i]++;result.Add(e);
            }
            return result;
        }
        internal void Save(List<Entry> entries)
        {
            var head=new[]{"setup-1",RootId,OriginallyHidden?"hidden":"shown",Created,DockOff?"off":"on"};
            LocalRecord.Write(PlanKey,head.Concat(entries.Select(e=>e.Id+" "+e.Group+" "+e.Style)));
        }
        static string[] Read()
        {
            var v=LocalRecord.Read(PlanKey);
            if(v.Length<5||v[0]!="setup-1"||v[1].Length!=40||(v[2]!="hidden"&&v[2]!="shown")||
               (v[3]!=""&&v[3].Length!=40)||(v[4]!="on"&&v[4]!="off"))
                throw new IOException("无法读取部署记录，请保留原位置和本地数据。");
            return v;
        }
        static List<Entry> LoadItems(string[] values)
        {
            var available=Store.Scan(false).ToDictionary(e=>e.Id);
            var items=new List<Entry>();
            foreach(var item in values.Skip(5))
            {
                var fields=item.Split(' ');int g,k;
                if(fields.Length!=3||fields[0].Length!=40||!Int32.TryParse(fields[1],out g)||g<1||g>4||
                   !Int32.TryParse(fields[2],out k)||k<0||k>=12)throw new IOException("部署的分组记录无效。");
                Entry entry;
                if(!available.TryGetValue(fields[0],out entry))continue;
                entry.Group=g;entry.Style=k;items.Add(entry);available.Remove(entry.Id);
            }
            return items;
        }
        internal static void Begin(Session s,Library library,bool resume,bool hide)
        {
            if(s.Setup!=null||(!resume&&Exists))throw new IOException("已经部署。请先一键复原，再重新部署。");
            if(s.LostGuard()||!s.CanHide)throw new IOException("恢复助手还没就绪，请重新启动简桌。");
            var d=new Deployment(s,hide);
            Store.Local(Desktop);d.RootId=Identity(Desktop);
            var prior=s.Lease.Active;
            if(prior)s.Lease.Restore();
            bool wrote=false;
            try
            {
                List<Entry> items;
                if(resume)
                {
                    var v=Read();
                    if(v[1]!=d.RootId)throw new IOException("桌面位置已更换。请先一键复原，核对新桌面后再部署。");
                    d.OriginallyHidden=v[2]=="hidden";d.Created=v[3];d.DockOff=v[4]=="off";
                    items=LoadItems(v);
                    if(items.Count!=v.Length-5)s.Warning="部分部署入口已移动或不可访问，已跳过。";
                }
                else
                {
                    d.OriginallyHidden=Hidden;
                    items=Collect(s,library);
                    d.PrepareShortcuts();
                    d.Save(items);wrote=true;
                }
                HideIcons();
                s.Entries=items;s.Demo=false;s.Setup=d;UsingDock=true;
            }
            catch
            {
                try{ReleaseIcons();}
                finally
                {
                    if(!resume)
                    {
                        RemoveOwnFolder(d.RootId,d.Created);
                        if(wrote)File.Delete(PlanFile);
                    }
                    if(prior)s.Lease.Apply(d.originalDemo,d.original);
                }
                throw;
            }
        }
        internal static void UndoOffline()
        {
            if(!Exists){ReleaseIcons();return;}
            string[] v;
            try{v=Read();}catch{ReleaseIcons();throw;}
            // Explicit undo uses the original deployment snapshot even when the user
            // changed the switch between launches. A regular exit uses the session marker.
            ChangeIcons(v[2]=="hidden");
            if(NeedsRecovery)File.Delete(IconFile);
            File.Delete(PlanFile);
            RemoveOwnFolder(v[1],v[3]);
        }
        internal static void Undo(Session s,bool resumePreviousLease)
        {
            UndoOffline();
            var d=s.Setup;
            if(d==null)return;
            UsingDock=false;s.Setup=null;s.Demo=d.originalDemo;s.Entries=d.original;
            if(resumePreviousLease && d.originalLease && s.CanHide && !s.LostGuard())
                s.Lease.Apply(s.Demo,s.Entries);
        }
    }
}
