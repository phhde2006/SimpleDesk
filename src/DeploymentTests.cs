#if DECK_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Deck
{
    internal static partial class Tests
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr sa,uint open,uint flags,IntPtr template);
        static Session DeploymentSession(Entry existing)
        {
            // No Session.Begin(), Explorer calls or watchdog. Only the simulated icon switch is used.
            return new Session(false){Demo=false,CanHide=true,Entries=new List<Entry>{existing.Copy()}};
        }

        static void DeploymentChecks()
        {
            string root=Store.Root(false),archive=Path.Combine(Store.Home,"部署测试桌面");
            string collection=Path.Combine(Store.Data,"分组收藏.bin");
            if(!Store.Same(root,Path.Combine(Store.Home,"模拟桌面"))||Directory.Exists(root)||Directory.Exists(archive)
                ||File.Exists(collection)||File.Exists(Store.Journal)||Profile.Exists||Deployment.Exists||Deployment.NeedsRecovery)
                throw new IOException("Deployment tests require their own fresh simulated desktop.");
            Directory.CreateDirectory(root);Store.Local(root);
            for(int i=0;i<8;i++){
                var folder=Store.Child(root,"模拟项目 "+i);
                Directory.CreateDirectory(folder);Store.Fresh(Path.Combine(folder,"原件.txt"),"original "+i);
            }
            var all=Store.Scan(false);
            var original=all[0];original.Group=4;original.Style=11;
            string savedFile=Path.Combine(original.Path,"原件.txt");
            var book=new Library();
            book.Add(new[]{all[1].Path,savedFile},4,new List<Entry>{original});
            var saved=File.ReadAllBytes(collection);
            string shortcuts=Store.Child(root,"快捷方式"),english=Store.Child(root,"Shortcuts");
            string before=Fingerprint(root);
            var contents=all.Select(e=>Fingerprint(e.Path)).ToArray();
            var attrs=all.Select(e=>File.GetAttributes(e.Path)).ToArray();
            Deployment.SimulatedHidden=false;
            using(var s=DeploymentSession(original)){
                var previous=s.Entries;
                s.CanHide=false;
                Reject(delegate{Deployment.Begin(s,book,false,false);},"deployment requires a ready recovery helper");
                s.CanHide=true;
                Deployment.Begin(s,book,false,false);
                Check(Deployment.Exists&&Deployment.NeedsRecovery&&Deployment.Hidden&&Deployment.UsingDock&&!s.Lease.Active
                    &&!File.Exists(Store.Journal)&&Directory.Exists(shortcuts)&&s.Setup.Created.Length==40,
                    "deployment creates the shortcut directory and records the simulated icon change without an attribute lease");
                var combined=book.Combined(s.Entries).Where(e=>!e.IsFile).ToList();
                Check(s.Setup.Added(s.Entries)==6&&combined.Count==8&&combined.Select(e=>e.Id).Distinct().Count()==8
                    &&Enumerable.Range(1,4).All(k=>combined.Count(e=>e.Group==k)==2),
                    "new directories balance across all four groups including an existing folder favourite, without duplicates");
                var kept=s.Entries.Single(e=>e.Id==original.Id);
                Check(kept.Group==4&&kept.Style==11&&kept!=previous[0]&&book.Items.All(e=>e.Valid()&&e.Group==4)
                    &&attrs.SequenceEqual(all.Select(e=>File.GetAttributes(e.Path)))&&contents.SequenceEqual(all.Select(e=>Fingerprint(e.Path))),
                    "existing groups, favourites, original paths, data and directory attributes survive deployment");
                Reject(delegate{Deployment.Begin(s,book,false,false);},"repeated deployment cannot overwrite the original state");
                kept.Group=2;s.SaveGroups();
                Deployment.Undo(s,true);
                Check(s.Entries==previous&&previous.Single().Group==4&&!s.Demo&&s.Setup==null&&!Deployment.Exists
                    &&!Deployment.NeedsRecovery&&!Deployment.Hidden&&!Deployment.UsingDock&&!Directory.Exists(shortcuts),
                    "undo restores the previous list and removes only the empty directory created by deployment");
                Deployment.Undo(s,true);
                Check(s.Entries==previous&&Fingerprint(root)==before,"repeated undo leaves all original files alone");

                Deployment.SimulateFailure=true;
                try{Reject(delegate{Deployment.Begin(s,book,false,false);},"simulated icon failure rejects deployment");}
                finally{Deployment.SimulateFailure=false;}
                Check(s.Entries==previous&&s.Setup==null&&!Deployment.Hidden&&!Deployment.Exists&&!Deployment.NeedsRecovery
                    &&!Deployment.UsingDock&&!Directory.Exists(shortcuts)&&Fingerprint(root)==before,
                    "failed icon change rolls back the plan, recovery marker and empty shortcut directory");

                Deployment.SimulatedHidden=true;
                Deployment.Begin(s,book,false,false);
                Check(s.Setup.OriginallyHidden&&!Deployment.NeedsRecovery,"already-hidden icons require no recovery write");
                Deployment.Undo(s,true);
                Check(Deployment.Hidden&&!Deployment.Exists&&!Directory.Exists(shortcuts),"undo preserves a previously hidden desktop");
                Deployment.SimulatedHidden=false;

                foreach(bool initial in new[]{false,true})
                {
                    Deployment.SimulatedHidden=initial;
                    Deployment.Begin(s,book,false,false);
                    Deployment.ReleaseIcons();
                    Deployment.SimulatedHidden=!initial;
                    using(var restarted=DeploymentSession(original)){
                        Deployment.Begin(restarted,null,true,false);
                        Deployment.Undo(restarted,true);
                        Check(Deployment.Hidden==initial&&!Deployment.NeedsRecovery&&!Deployment.Exists,
                            "explicit undo uses the original icon state despite a changed Windows preference between sessions: "+initial);
                    }
                    Deployment.Undo(s,true);
                }
                Deployment.SimulatedHidden=false;
                Deployment.Begin(s,book,false,false);
                var changed=s.Entries.Single(e=>e.Id==all[2].Id);
                changed.Group=3;changed.Style=10;s.Setup.DockOff=true;s.SaveGroups();
                Deployment.ReleaseIcons();
                Check(!Deployment.Hidden&&!Deployment.NeedsRecovery&&Deployment.Exists&&Directory.Exists(shortcuts),
                    "exit releases the icon switch while keeping the deployment for restart");
            }
            // Keep both identities as evidence. A replacement at the old path is not an approved entry.
            var moved=Path.Combine(all[7].Path,"原来的项目");
            Directory.Move(all[3].Path,moved);Directory.CreateDirectory(all[3].Path);
            using(var s=DeploymentSession(original)){
                Reject(delegate{Deployment.Begin(s,book,false,false);},"a persisted plan cannot be replaced by another deployment");
                Deployment.Begin(s,null,true,false);
                var changed=s.Entries.Single(e=>e.Id==all[2].Id);
                Check(Deployment.Hidden&&Deployment.UsingDock&&s.Setup.DockOff&&changed.Group==3&&changed.Style==10
                    &&s.Setup.Added(s.Entries)==5&&s.Warning!=null&&!s.Entries.Any(e=>e.Path==all[3].Path||e.Id==all[3].Id),
                    "resume restores saved groups and dock preference, skipping a same-name replacement");
                Deployment.Undo(s,true);
                Check(!Deployment.Hidden&&!Deployment.Exists&&!Directory.Exists(shortcuts)&&s.Entries.Single().Id==original.Id
                    &&Directory.Exists(all[3].Path)&&File.ReadAllText(Path.Combine(moved,"原件.txt"))=="original 3",
                    "undo after restart leaves both the moved original and its replacement intact");

                Deployment.Begin(s,book,false,false);
                var renamed=Store.Child(root,"原快捷方式目录");
                Directory.Move(shortcuts,renamed);Directory.CreateDirectory(shortcuts);
                Deployment.Undo(s,true);
                Check(Directory.Exists(shortcuts)&&Directory.Exists(renamed),"undo cannot delete a replacement shortcut directory");
                Deployment.Begin(s,book,false,false);
                Check(s.Setup.Created==""&&!s.Entries.Any(e=>e.Path==shortcuts),"existing shortcut directory is excluded from groups");
                Deployment.Undo(s,true);
                Check(Directory.Exists(shortcuts),"an existing empty shortcut directory survives undo");
                Directory.Move(shortcuts,english);
                Deployment.Begin(s,book,false,false);
                Check(s.Setup.Created==""&&!Directory.Exists(shortcuts)&&!s.Entries.Any(e=>e.Path==english),
                    "existing English Shortcuts folder avoids a duplicate directory");
                Deployment.Undo(s,true);
                Directory.Move(english,Store.Child(root,"已有的快捷方式目录"));
                Store.Fresh(shortcuts,"existing file");
                Reject(delegate{Deployment.Begin(s,book,false,false);},"a same-name regular file blocks directory creation");
                Check(File.ReadAllText(shortcuts)=="existing file"&&!Deployment.Hidden&&!Deployment.Exists&&!Deployment.NeedsRecovery,
                    "a shortcut-name collision leaves the conflicting file untouched");
                File.Move(shortcuts,Store.Child(root,"已有的同名文件.txt"));
                Deployment.Begin(s,book,false,false);
                using(var lockDir=CreateFile(shortcuts,0x81,3,IntPtr.Zero,3,0x02000000,IntPtr.Zero))
                {
                    if(lockDir.IsInvalid)throw new IOException("Unable to lock the test directory.");
                    Deployment.Undo(s,true);
                    Check(!Deployment.Exists&&!Deployment.Hidden&&Directory.Exists(shortcuts)&&s.Setup==null,
                        "an empty directory held open by another process does not prevent undo");
                }
                Check(Directory.Exists(shortcuts),"directory opened without delete sharing survives closing the other handle");
                Directory.Move(shortcuts,Store.Child(root,"被占用的快捷方式目录"));
                Deployment.Begin(s,book,false,false);
                var added=Path.Combine(shortcuts,"保留.url");
                Store.Fresh(added,"[InternetShortcut]\r\nURL=https://example.invalid/");
                File.SetAttributes(added,FileAttributes.Hidden);
                Deployment.Undo(s,true);
                Check(File.Exists(added)&&File.ReadAllText(added).Contains("example.invalid")
                    &&(File.GetAttributes(added)&FileAttributes.Hidden)!=0,"even a hidden file protects a newly populated shortcut directory");
            }
            Check(saved.SequenceEqual(File.ReadAllBytes(collection))&&new Library().Items.Count==2
                &&!Profile.Exists&&!File.Exists(Store.Journal)&&!Deployment.Exists&&!Deployment.NeedsRecovery&&!Deployment.UsingDock
                &&!Deployment.Hidden&&!Choices.Selected(false,Store.Scan(false)).Any(),
                "deployment leaves the saved collection unchanged and writes no startup profile or permanent group choices");
            FindDesktopChecks(original,book);
            // Retain the fixture for inspection and leave the normal Simulation and CollectionChecks roots fresh.
            File.Move(collection,Path.Combine(root,"测试收藏.bin"));
            Directory.Move(root,archive);
        }
    }
}
#endif
