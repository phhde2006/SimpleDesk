#if DECK_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Deck
{
    internal static partial class Tests
    {
        static void ReliabilityChecks()
        {
            string root=Store.Root(false),settings=Path.Combine(Store.Data,"登录设置.bin");
            if(!LaunchScope.Isolated||Store.Home!=Store.Account||Directory.Exists(root)||Deployment.Exists||
               File.Exists(settings)||File.Exists(LoginLink.Pathname)||File.Exists(Library.Pathname))
                throw new IOException("Requires an isolated, empty reliability test root.");
            Login.Set(false);
            using(File.OpenRead(settings))
                Reject(delegate{Login.Set(true);},"a blocked preference prevents creating the startup link");
            Check(Login.Read()=="off"&&!File.Exists(LoginLink.Pathname)&&!LoginLink.Enabled,"blocked enable preserves off");
            LoginLink.Enable();
            Check(!LoginLink.Enabled,"a stale link cannot override the saved opt-out");
            Login.Reconcile();
            Check(!File.Exists(LoginLink.Pathname),"manual launch removes the stale owned link");
            Login.Set(true);
            byte[] on=File.ReadAllBytes(settings);
            LoginLink.SimulatedDisabled=true;
            try
            {
                Login.Reconcile();
                Check(LoginLink.Configured&&!LoginLink.Enabled&&File.Exists(LoginLink.Pathname)&&
                    on.SequenceEqual(File.ReadAllBytes(settings)),"a Windows-disabled login is reported without changing either preference");
            }
            finally{LoginLink.SimulatedDisabled=false;}
            using(File.OpenRead(settings))
                Reject(delegate{Login.Set(false);},"a blocked preference prevents removing a startup link");
            using(File.OpenRead(LoginLink.Pathname))
                Reject(delegate{Login.Set(false);},"a blocked link removal rolls back the preference");
            Check(on.SequenceEqual(File.ReadAllBytes(settings))&&LoginLink.Enabled,"actual link and exact protected bytes survive a failed disable");
            Login.Set(false);
            File.WriteAllText(LoginLink.Pathname,"other owner's file");
            byte[] off=File.ReadAllBytes(settings);
            Reject(delegate{Login.Set(true);},"do not enable over an unrelated startup item");
            Check(off.SequenceEqual(File.ReadAllBytes(settings))&&File.ReadAllText(LoginLink.Pathname)=="other owner's file",
                "foreign link and exact old setting survive an enable conflict");
            File.Move(LoginLink.Pathname,Path.Combine(Store.Home,"foreign-login-test.txt"));
            Login.Set(true);
            Directory.CreateDirectory(root);
            foreach(string name in new[]{"A","B","C"})Directory.CreateDirectory(Path.Combine(root,name));
            string path=Deployment.PlanFile,folder=Path.Combine(root,"快捷方式"),keep=Path.Combine(Store.Home,"故障现场");
            Directory.CreateDirectory(keep);
            string sample=Path.Combine(keep,"测试收藏.txt");
            File.WriteAllText(sample,"personal file");
            var library=new Library();
            using(var s=new Session{CanHide=true})
            {
                Deployment.Begin(s,library,false,false);
                var a=s.Entries.Single(e=>e.Name=="A");
                int prior=a.Group,change=prior==4?1:4;
                byte[] layout=File.ReadAllBytes(path);
                using(File.OpenRead(path))
                {
                    Reject(delegate{s.Regroup(new[]{a},change);},"a failed managed regroup stops before committing the model");
                    Reject(delegate{s.Setup.Save(s.Entries,true);},"a blocked plan cannot hide the dock");
                    Reject(delegate{s.AddToGroup(change,new[]{a.Path,sample},library);},"first half of a mixed drop can fail");
                }
                Check(a.Group==prior&&!s.Setup.DockOff&&layout.SequenceEqual(File.ReadAllBytes(path))&&
                    !GroupCommit.Pending&&!File.Exists(Library.Pathname)&&library.Items.Count==0,
                    "failed changes do not leak into memory, the dock or the library");
                s.Setup.Save(s.Entries,true);
                Check(LocalRecord.Read("一键部署").Skip(5).Any(l=>l.StartsWith(a.Id+" "+prior+" "))&&s.Setup.DockOff,
                    "toggling the dock after failed regroup preserves the original group");
                library.Commit(new List<Entry>());
                layout=File.ReadAllBytes(path);
                var savedBook=File.ReadAllBytes(Library.Pathname);
                using(File.OpenRead(Library.Pathname))
                    Reject(delegate{s.AddToGroup(change,new[]{a.Path,sample},library);},"a locked second file rolls back the layout");
                Check(layout.SequenceEqual(File.ReadAllBytes(path))&&savedBook.SequenceEqual(File.ReadAllBytes(Library.Pathname))&&
                    library.Items.Count==0&&a.Group==prior&&!GroupCommit.Pending,"both halves and model unchanged on a locked library");
                FileStream hold=null;
                GroupCommit.TestAfterLayout=delegate{
                    hold=File.OpenRead(path);throw new IOException("interrupted after group write");
                };
                try
                {
                    Reject(delegate{s.AddToGroup(change,new[]{a.Path,sample},library);},"interrupt a mixed drop and block rollback");
                    Check(hold!=null&&GroupCommit.Pending&&a.Group==prior&&library.Items.Count==0,"durable mixed drop rollback intent");
                    Reject(s.SaveGroups,"another edit cannot overwrite an interrupted transaction");
                }
                finally{GroupCommit.TestAfterLayout=null;if(hold!=null)hold.Dispose();}
                GroupCommit.Recover();GroupCommit.Recover();
                Check(layout.SequenceEqual(File.ReadAllBytes(path))&&!GroupCommit.Pending&&savedBook.SequenceEqual(File.ReadAllBytes(Library.Pathname)),
                    "mixed drop recovers the previous snapshot exactly once");
                Check(s.AddToGroup(change,new[]{a.Path,sample},library)==2&&a.Group==change&&library.Items.Single().Group==change,
                    "successful mixed drop writes both parts and preserves the managed entry object");
                var b=s.Entries.Single(e=>e.Name=="B");
                var c=s.Entries.Single(e=>e.Name=="C");
                b.Group=2;c.Group=3;s.SaveGroups();
            }
            foreach(string name in new[]{"B","C"})Directory.Move(Path.Combine(root,name),Path.Combine(keep,name));
            using(var s=new Session{CanHide=true})
            {
                Deployment.Begin(s,null,true,false);
                Check(s.Entries.Single().Name=="A","two absent folders stay pending");
                Directory.Move(Path.Combine(keep,"B"),Path.Combine(root,"B"));
                var b=Store.Scan(false).Single(e=>e.Name=="B");b.Group=4;
                s.Change(false,s.Entries.Concat(new[]{b}).ToList(),false);
                s.Change(false,s.Entries.Where(e=>e.Name!="B").ToList(),false);
            }
            Directory.Move(Path.Combine(keep,"C"),Path.Combine(root,"C"));
            using(var s=new Session{CanHide=true})
            {
                Deployment.Begin(s,null,true,false);
                Check(s.Entries.Count==2&&s.Entries.Any(e=>e.Name=="C"&&e.Group==3)&&!s.Entries.Any(e=>e.Name=="B"),
                    "B's explicit deselection persists while C returns to its own group");
                library.Add(new[]{folder},1,s.Entries);
                using(File.OpenRead(path))
                    Reject(delegate{Login.Undo(delegate{Deployment.Undo(s,true);});},"simulate interruption during plan deletion");
                Check(Login.UndoPending&&!Deployment.Hidden&&!File.Exists(LoginLink.Pathname)&&Deployment.Exists,
                    "failed cleanup disarms login, retains the plan and restores the icon state");
                Reject(delegate{Login.Set(true);},"pending undo cannot be overwritten by enabling login");
                Login.Set(false);
                Check(Login.Read()=="undo-off","pending undo survives disabling startup");
                Login.Undo(Deployment.UndoOffline);Deployment.End(s,false);
                Check(Login.Read()=="off"&&!Deployment.Exists&&Directory.Exists(folder)&&new Library().Items.Any(e=>e.Path==folder&&e.Valid()),
                    "retry completes undo without losing a referenced empty shortcut folder");
            }
            File.Move(Library.Pathname,Path.Combine(keep,"测试收藏.bin"));
            Directory.Move(folder,Path.Combine(keep,"分组收藏"));
            foreach(bool lockFavorite in new[]{false,true})
            {
                using(var s=new Session{CanHide=true})
                {
                    Deployment.Begin(s,new Library(),false,false);
                    var personal=new Personal{Favorite=lockFavorite?"":folder};personal.Save();
                    string favorite=Path.Combine(Store.Data,"分组与入口.bin");
                    using(lockFavorite?File.Open(favorite,FileMode.Open,FileAccess.Read,FileShare.None):null)
                        Deployment.Undo(s,true);
                    Check(Directory.Exists(folder),lockFavorite?"unreadable preferences conservatively protect empty folders":
                        "a personal favorite keeps the empty shortcut folder");
                    string label=lockFavorite?"不可读收藏":"个人收藏";
                    File.Move(favorite,Path.Combine(keep,label+".bin"));Directory.Move(folder,Path.Combine(keep,label));
                }
            }
            string source=Path.Combine(root,"原件.url");
            Store.Fresh(source,"[InternetShortcut]\r\nURL=https://example.invalid/");
            foreach(string key in new[]{"一键部署","快捷方式副本","快捷方式图标"})
            {
                string record=Path.Combine(Store.Data,key+".bin");
                using(var s=new Session{CanHide=true})
                {
                    Deployment.Begin(s,new Library(),false,false);Login.Set(true);
                    string before=Fingerprint(folder);
                    using(File.Open(record,FileMode.Open,FileAccess.Read,FileShare.None))
                        Reject(delegate{Login.Undo(Deployment.UndoOffline);},"locked receipt remains recoverable "+key);
                    Check(Login.UndoPending&&Deployment.Exists&&!File.Exists(LoginLink.Pathname)&&!Deployment.Hidden&&
                        before==Fingerprint(folder),"no file cleanup on receipt access failure "+key);
                    Login.Undo(Deployment.UndoOffline);Deployment.End(s,false);
                    Check(!Login.UndoPending&&!Deployment.Exists&&!Directory.Exists(folder)&&File.Exists(source),"retry after unlock "+key);
                    Deployment.Begin(s,new Library(),false,false);Login.Set(true);
                    before=Fingerprint(folder);
                    var bytes=File.ReadAllBytes(record).Take(10).ToArray();
                    File.WriteAllBytes(record,bytes);
                    Reject(delegate{Login.Undo(Deployment.UndoOffline);},"truncated receipt cannot authorize cleanup "+key);
                    Check(Login.UndoPending&&!File.Exists(LoginLink.Pathname)&&!Deployment.Hidden&&before==Fingerprint(folder),
                        "damaged receipt leaves files and disables login "+key);
                    Login.Undo(Deployment.UndoOffline,true,true);Deployment.End(s,false);
                    Check(!Login.UndoPending&&!Deployment.Exists&&!LoginLink.Enabled&&File.Exists(source)&&
                        before==Fingerprint(folder)&&Directory.GetFiles(Store.Data,key+".bin.*.bak").Any(f=>File.ReadAllBytes(f).SequenceEqual(bytes)),
                        "explicit keep-files preserves exact damaged receipt and every file "+key);
                    Directory.Move(folder,Path.Combine(keep,key));
                }
            }
            using(var s=new Session{CanHide=true})
            {
                Deployment.Begin(s,new Library(),false,false);Login.Set(true);
                var before=Fingerprint(folder);
                var rows=LocalRecord.Read("一键部署").ToList();rows.Add("invalid row");
                LocalRecord.Write("一键部署",rows);
                Reject(delegate{Login.Undo(Deployment.UndoOffline);},"a malformed plan body cannot authorize normal cleanup");
                using(File.OpenRead(path))
                    Reject(delegate{Login.Undo(Deployment.UndoOffline,true,true);},"interrupt the keep-files path on the final archive");
                Check(Login.Read()=="keep"&&Deployment.Exists&&before==Fingerprint(folder),"partially archived receipts retain keep intent");
                Login.Set(false);
                Check(Login.Read()=="keep-off","opt-out cannot discard an interrupted keep request");
                Login.Undo(delegate{throw new IOException("normal cleanup forbidden after keep");});
                Deployment.End(s,false);
                Check(!Deployment.Exists&&Login.Read()=="off"&&!Deployment.Hidden&&before==Fingerprint(folder)&&File.Exists(source),
                    "replay uses the verified icon snapshot without touching any shortcut files");
            }
            Check(!Login.FirstLaunch(true)&&!Directory.GetFiles(Store.Data,"*.tmp").Any(),"no automatic redeployment or stray temporary files");
            foreach(string file in Directory.GetFiles(Store.Data,"*.bak"))File.Move(file,Path.Combine(keep,Path.GetFileName(file)));
            File.Move(settings,Path.Combine(keep,"登录设置.bin"));
            Directory.Move(root,Path.Combine(keep,"测试桌面"));
        }
    }
}
#endif
