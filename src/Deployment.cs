using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Deck
{
    // The profile, personal favourites and collection remain independent of deployment.
    internal sealed class Deployment
    {
        const string PlanKey="一键部署", IconKey="桌面图标恢复";
        internal static readonly string PlanFile=Path.Combine(Store.Data,PlanKey+".bin");
        static readonly string IconFile=Path.Combine(Store.Data,IconKey+".bin");
        internal static bool Exists {get{return File.Exists(PlanFile);}}
        internal static bool NeedsRecovery {get{return File.Exists(IconFile);}}
        internal static volatile bool UsingDock;
        internal bool DockOff,OriginallyHidden;
        internal string Created="",RootId;
        readonly List<Entry> original;
        readonly bool originalDemo,originalLease;
        readonly HashSet<string> initial;
        readonly List<string> unavailable=new List<string>();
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
        static string TestIcons {get{return Path.Combine(Store.Account,"图标隐藏.txt");}}
        internal static bool Hidden {get{return LaunchScope.Isolated?File.Exists(TestIcons):DesktopIcons.Hidden;}}
        static void ChangeIcons(bool value)
        {
            if(!LaunchScope.Isolated){DesktopIcons.SetHidden(value);return;}
            if(value&&!File.Exists(TestIcons))Store.Fresh(TestIcons,"1");
            else if(!value&&File.Exists(TestIcons))File.Delete(TestIcons);
        }
#endif
        internal static void ReleaseIcons()
        {
            if(!NeedsRecovery)return;
            var fields=LocalRecord.Read(IconKey);
            if(fields.Length!=2||fields[0]!="icons-1"||(fields[1]!="hidden"&&fields[1]!="shown"))
                throw new InvalidDataException("桌面图标还原记录异常，已保留原件。");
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
        void PopulateShortcuts(Session session)
        {
            // Resume the v1.0.2 layout in place. Do this once, even for an empty desktop.
            if(ShortcutCopies.Complete)return;
            string folder=new[]{ShortcutFolder,Store.Child(Desktop,"Shortcuts")}.FirstOrDefault(Directory.Exists);
            folder=ShortcutCopies.ResumeFolder(Desktop,folder);
            if(folder==null||(Created!=""&&Identity(folder)!=Created))
                throw new IOException("找不到原来的快捷方式文件夹，未向同名新目录写入。");
            Store.Local(folder);
            try{FolderBadge.Apply(folder);}
            catch(Exception){session.Warning="无法设置快捷方式文件夹图标，原有文件已保留。";}
            int skipped=ShortcutCopies.Apply(Desktop,DesktopLinks.Shared,folder);
            if(skipped>0)session.Warning=ShortcutCopies.PendingMessage(skipped);
        }
        static void RemoveUnreferenced(string path,string created)
        {
            // The shortcut folder can also be a user's own pinned location.
            // An unreadable reference list is not evidence that the folder is unused.
            var library=new Library();var personal=Personal.Load();
            if(library.Locked||personal.Locked||Store.Same(path,personal.Favorite)||
               library.Items.Any(e=>Store.Same(path,e.Path)||(!e.IsFile&&e.Id==created)))return;
            if(Directory.Exists(personal.Favorite)&&Identity(personal.Favorite)==created)return;
            Folder.RemoveIfEmpty(path,created);
        }
        static void RemoveOwnFolder(string root,string created)
        {
            if(String.IsNullOrEmpty(created))return;
            // The handle binds deletion to our own object. A replacement, a renamed folder
            // or any user content (including hidden files) must survive undo.
            try
            {
                if(!Directory.Exists(ShortcutFolder)||Identity(Desktop)!=root)return;
                RemoveUnreferenced(ShortcutFolder,created);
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
        internal byte[] Encode(List<Entry> entries,bool off)
        {
            var head=new[]{"setup-1",RootId,OriginallyHidden?"hidden":"shown",Created,off?"off":"on"};
            var current=new HashSet<string>(entries.Select(e=>e.Id));
            return LocalRecord.Protect(PlanKey,head.Concat(entries.Select(e=>e.Id+" "+e.Group+" "+e.Style))
                .Concat(unavailable.Where(line=>!current.Contains(line.Substring(0,40)))));
        }
        internal void Accept(List<Entry> entries,bool off)
        {
            DockOff=off;
            if(unavailable.Count==0)return;
            var current=new HashSet<string>(entries.Select(e=>e.Id));
            unavailable.RemoveAll(line=>current.Contains(line.Substring(0,40)));
        }
        internal void Save(List<Entry> entries,bool? off=null)
        {
            GroupCommit.RequireReady();
            bool hidden=off??DockOff;
            ManualFiles.Write(PlanFile,Encode(entries,hidden),ManualFiles.Exists(PlanFile));
            Accept(entries,hidden);
        }
        static bool ValidIdentity(string id){return id.Length==40&&id.All(Uri.IsHexDigit);}
        static string[] Read(bool headerOnly=false)
        {
            var v=LocalRecord.Read(PlanKey);
            if(v.Length<5||v[0]!="setup-1"||!ValidIdentity(v[1])||(v[2]!="hidden"&&v[2]!="shown")||
               (v[3]!=""&&!ValidIdentity(v[3]))||(v[4]!="on"&&v[4]!="off"))
                throw new InvalidDataException("无法读取部署记录，请保留原位置和本地数据。");
            // Validate the entire plan before normal undo may remove any files.
            if(!headerOnly)
            {
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var item in v.Skip(5))
                {
                    var fields=item.Split(' ');int g,k;
                    if(fields.Length!=3||!ValidIdentity(fields[0])||!Int32.TryParse(fields[1],out g)||g<1||g>4||
                       !Int32.TryParse(fields[2],out k)||k<0||k>=12)throw new InvalidDataException("部署的分组记录无效。");
                    if(!seen.Add(fields[0]))throw new InvalidDataException("部署记录包含重复入口，已保留原存档。");
                }
            }
            return v;
        }
        List<Entry> LoadItems(string[] values)
        {
            var available=Store.Scan(false).ToDictionary(e=>e.Id);
            var items=new List<Entry>();
            foreach(var item in values.Skip(5))
            {
                var fields=item.Split(' ');Entry entry;
                if(!available.TryGetValue(fields[0],out entry)){unavailable.Add(item);continue;}
                entry.Group=Int32.Parse(fields[1]);entry.Style=Int32.Parse(fields[2]);items.Add(entry);
            }
            return items;
        }
        internal static void Begin(Session s,Library library,bool resume,bool hide)
        {
            if(s.Setup!=null||(!resume&&Exists))throw new IOException("已经部署。请先一键复原，再重新部署。");
            if(s.LostGuard()||!s.CanHide)throw new IOException("恢复助手还没就绪，请重新启动简桌。");
            s.EnsureWritable();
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
                    items=d.LoadItems(v);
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
                try{d.PopulateShortcuts(s);}
                catch(Exception ex)
                {
                    s.OfferKeep=LocalRecord.Damaged(ex);
                    s.Warning=s.OfferKeep?"快捷方式记录异常，原件已保留。可在右键菜单保留文件并停用部署。":
                        "快捷方式文件夹暂时不可用，原件已保留。"+ex.Message;
                }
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
        internal static void UndoShortcuts(string desktop,string rootId,string created)
        {
            // A redirected desktop may have changed since setup. Only revisit a path
            // if both its protected receipt and the original desktop identity agree.
            FolderBadge.ValidateReceipt();
            ShortcutCopies.ValidateReceipt();
            var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase){desktop};
            var keys=new[]{"快捷方式副本","快捷方式图标"};
            foreach(var key in keys)
            {
                var rows=LocalRecord.Read(key);
                if(rows.Length<2||!LocalRecord.LocalPath(rows[1]))continue;
                string previous=Path.GetDirectoryName(rows[1]);
                if(!LocalRecord.LocalPath(previous)||roots.Contains(previous))continue;
                try{Store.Local(previous);if(Identity(previous)==rootId)roots.Add(previous);}
                catch(Win32Exception){}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            foreach(string root in roots)
            {
                foreach(string folder in new[]{Store.Child(root,"快捷方式"),Store.Child(root,"Shortcuts")})
                {
                    ShortcutCopies.Undo(root,DesktopLinks.Shared,folder);
                    FolderBadge.Undo(folder);
                }
                if(created!=""&&!Store.Same(root,desktop))
                {
                    try{RemoveUnreferenced(Store.Child(root,"快捷方式"),created);}
                    catch(Win32Exception){}catch(IOException){}catch(UnauthorizedAccessException){}
                }
            }
            // Inaccessible old paths must neither be modified nor block a new setup.
            foreach(var key in keys)LocalRecord.Archive(key+".bin");
        }
        // Explicit fallback only. Preserve all files and receipt bytes. Never
        // infer a desktop setting from the current view if both records are bad.
        internal static bool IconUnknown;
        internal static void KeepFiles()
        {
            string[] plan=null;
            try{if(ManualFiles.Exists(PlanFile))plan=Read(true);}
            catch(Exception ex){if(!LocalRecord.Damaged(ex))throw;}
            IconUnknown=plan==null&&!NeedsRecovery;
            if(plan!=null)ChangeIcons(plan[2]=="hidden");
            else if(NeedsRecovery)
            {
                try{ReleaseIcons();}
                catch(Exception ex){if(!LocalRecord.Damaged(ex))throw;IconUnknown=true;}
            }
            // The plan stays active until all other records have been detached.
            foreach(var key in new[]{"快捷方式副本","快捷方式图标",IconKey,PlanKey})
                LocalRecord.Archive(key+".bin");
        }
        internal static void UndoOffline()
        {
            if(!ManualFiles.Exists(PlanFile)){ReleaseIcons();return;}
            string[] v;
            try{v=Read();}catch{ReleaseIcons();throw;}
            // Explicit undo uses the original deployment snapshot even when the user
            // changed the switch between launches. A regular exit uses the session marker.
            ChangeIcons(v[2]=="hidden");
            if(NeedsRecovery)File.Delete(IconFile);
            UndoShortcuts(Desktop,v[1],v[3]);
            File.Delete(PlanFile);
            RemoveOwnFolder(v[1],v[3]);
        }
        internal static void Undo(Session s,bool resumePreviousLease)
        {
            UndoOffline();
            End(s,resumePreviousLease);
        }
        internal static void End(Session s,bool resumePreviousLease)
        {
            var d=s.Setup;
            if(d==null)return;
            UsingDock=false;s.Setup=null;s.Demo=d.originalDemo;s.Entries=d.original;
            if(resumePreviousLease && d.originalLease && s.CanHide && !s.LostGuard())
                s.Lease.Apply(s.Demo,s.Entries);
        }
    }
}
