#if DECK_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Deck
{
    internal static partial class Tests
    {
        static int ManualBits(string path){return ((int)File.GetAttributes(path))&6;}
        static void ManualRecoveryChecks()
        {
            string root=Store.Root(false),moved=Path.Combine(Store.Home,"暂时移出的目录");
            string profile=Profile.Pathname,choices=Choices.FileName(false);
            if(!LaunchScope.Isolated||Store.Home!=Store.Account||root!=Path.Combine(Store.Home,"模拟桌面")||
                Directory.Exists(root)||Directory.Exists(moved)||Profile.Exists||File.Exists(choices)||
                File.Exists(Store.Journal)||ManualChange.Pending||Deployment.Exists||Deployment.NeedsRecovery)
                throw new IOException("Manual changes require a fresh, isolated desktop.");
            string a=Store.Child(root,"A"),b=Store.Child(root,"B");
            Directory.CreateDirectory(a);Directory.CreateDirectory(b);
            var all=Store.Scan(false);
            var first=new List<Entry>{all.Single(e=>e.Name=="A")};
            var second=new List<Entry>{all.Single(e=>e.Name=="B")};
            first[0].Group=4;second[0].Group=2;
            string rowA=first[0].Id+"\tA",rowB=second[0].Id+"\tB";
            Store.Save("desktop\n"+rowA+"\n"+rowB);
            File.SetAttributes(a,(FileAttributes)6);File.SetAttributes(b,(FileAttributes)6);
            Directory.Move(b,moved);Directory.CreateDirectory(b);File.SetAttributes(b,(FileAttributes)6);
            using(File.Open(Store.Journal,FileMode.Open,FileAccess.Read,FileShare.Read))
                Reject(Store.Recover,"a locked recovery journal is retried before any attributes change");
            Check(ManualBits(a)==6&&ManualBits(b)==6&&ManualBits(moved)==6,"locked recovery leaves all directories untouched");
            Reject(Store.Recover,"moved B stays pending while same-name replacement remains untouched");
            Check(Store.Load()=="desktop\n"+rowB&&ManualBits(a)==0&&ManualBits(b)==6&&ManualBits(moved)==6,
                "recovery checkpoints only unresolved identities");
            File.SetAttributes(a,FileAttributes.Hidden);
            Reject(Store.Recover,"first retry while B is still missing");
            Reject(Store.Recover,"second retry while B is still missing");
            string renamed=Store.Child(root,"返回的 B");
            Directory.Move(moved,renamed);
            Store.Recover();Store.Recover();
            Check(ManualBits(a)==2&&ManualBits(renamed)==0&&ManualBits(b)==6&&!File.Exists(Store.Journal),
                "returning B is restored by identity without clearing A's new hidden flag or touching its replacement");
            File.SetAttributes(b,FileAttributes.Normal);Directory.Delete(b);Directory.Move(renamed,b);
            Store.Save("desktop\n"+rowA);
            Store.Recover();
            Check(ManualBits(a)==2&&!File.Exists(Store.Journal),"a stale checkpoint never clears a single user-set bit");
            File.SetAttributes(a,FileAttributes.Normal);
            using(var s=new Session(false){CanHide=true})
            {
                ManualChange.TestStep=delegate(int step){if(step==3)throw new IOException("simulated finalization failure");};
                try{Reject(delegate{ManualChange.Commit(s,false,first,true);},"interrupted first selection can roll back absent files");}
                finally{ManualChange.TestStep=null;}
                Check(!Profile.Exists&&!File.Exists(choices)&&!ManualChange.Pending&&!File.Exists(Store.Journal)&&
                    !s.Lease.Active&&s.Entries.Count==0&&ManualBits(a)==0,"no phantom selection or lease after failed first save");
                ManualChange.Commit(s,false,first,false);
                var oldChoices=File.ReadAllBytes(choices);var oldProfile=File.ReadAllBytes(profile);
                using(File.Open(choices,FileMode.Open,FileAccess.Read,FileShare.None))
                    Reject(delegate{Choices.Selected(false,all);},"a transient sharing violation is not an empty selection");
                foreach(string file in new[]{choices,profile})
                {
                    using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                        Reject(delegate{ManualChange.Commit(s,false,second,true);},"blocked replacement of "+Path.GetFileName(file));
                    Check(s.Entries==first&&!s.Demo&&!s.Lease.Active&&ManualBits(a)==0&&ManualBits(b)==0&&
                        File.ReadAllBytes(choices).SequenceEqual(oldChoices)&&File.ReadAllBytes(profile).SequenceEqual(oldProfile)&&
                        !ManualChange.Pending&&!File.Exists(Store.Journal),"a failed save keeps both exact records, model and directory flags");
                    using(var restart=new Session(false))
                        Check(!Profile.Load(restart)&&restart.Warning==null&&restart.Entries.Single().Id==first[0].Id&&
                            restart.Entries.Single().Group==4,"a clean restart retains A's identity and group");
                }
                ManualChange.Commit(s,false,first,true);
                oldProfile=File.ReadAllBytes(profile);
                using(File.Open(Store.Journal,FileMode.Open,FileAccess.Read,FileShare.Read))
                    Reject(delegate{ManualChange.Commit(s,false,second,false);},"the active lease cannot be suspended while its receipt is locked");
                Check(s.Lease.Active&&s.Entries==first&&ManualBits(a)==6&&ManualBits(b)==0&&Store.Load()=="desktop\n"+rowA&&
                    File.ReadAllBytes(profile).SequenceEqual(oldProfile)&&File.ReadAllBytes(choices).SequenceEqual(oldChoices),
                    "an unavailable receipt keeps both the previous lease and saved selection");
                var bad=second[0].Copy();bad.Id=new string('0',40);
                Reject(delegate{ManualChange.Commit(s,false,new List<Entry>{bad},true);},"stale B identity after saving the files");
                Check(s.Lease.Active&&s.Entries==first&&ManualBits(a)==6&&ManualBits(b)==0&&Store.Load()=="desktop\n"+rowA&&
                    File.ReadAllBytes(profile).SequenceEqual(oldProfile)&&File.ReadAllBytes(choices).SequenceEqual(oldChoices),
                    "failed lease activation restores the previous lease and both files");
                string prior=Store.Child(root,"改名的 A");
                ManualChange.TestStep=delegate(int step)
                {
                    if(step!=3)return;
                    Directory.Move(a,prior);Directory.CreateDirectory(a);
                    throw new IOException("interrupted after the new lease");
                };
                try{Reject(delegate{ManualChange.Commit(s,false,second,true);},"interruption after B was hidden");}
                finally{ManualChange.TestStep=null;}
                Check(!ManualChange.Pending&&s.Lease.Active&&s.Entries==first&&ManualBits(prior)==6&&ManualBits(a)==0&&ManualBits(b)==0&&
                    Store.Load()=="desktop\n"+rowA&&File.ReadAllBytes(profile).SequenceEqual(oldProfile)&&File.ReadAllBytes(choices).SequenceEqual(oldChoices),
                    "rollback restores the original A by handle after a rename, keeps its replacement visible and releases B");
                Directory.Delete(a);Directory.Move(prior,a);
                // Keep the first changed file locked across the catch block, as
                // if a second interruption prevented rollback from completing.
                FileStream blocked=null;
                ManualChange.TestStep=delegate(int step)
                {
                    if(step!=2)return;
                    blocked=File.Open(choices,FileMode.Open,FileAccess.Read,FileShare.Read);
                    throw new IOException("interrupted before switching the lease");
                };
                try
                {
                    Reject(delegate{ManualChange.Commit(s,false,second,true);},"rollback itself can be interrupted");
                    Check(blocked!=null&&ManualChange.Pending&&File.ReadAllBytes(profile).SequenceEqual(oldProfile)&&
                        File.ReadAllBytes(choices).SequenceEqual(Choices.Encode(second))&&ManualBits(a)==6&&ManualBits(b)==0,
                        "the unlocked side rolls back immediately and the undo record survives");
                    Reject(ManualChange.Recover,"rollback waits for the locked side");
                    Reject(delegate{Choices.Save(false,first);},"pending recovery blocks unrelated group saves");
                }
                finally{ManualChange.TestStep=null;if(blocked!=null)blocked.Dispose();}
                s.Lease.Restore();Store.Recover();ManualChange.Recover();ManualChange.Recover();
                Check(!ManualChange.Pending&&File.ReadAllBytes(profile).SequenceEqual(oldProfile)&&
                    File.ReadAllBytes(choices).SequenceEqual(oldChoices),"repeated rollback restores the exact original protected and plain files");
            }
            using(var restart=new Session(false))
                Check(Profile.Load(restart)&&restart.Entries.Single().Id==first[0].Id&&restart.Entries.Single().Group==4&&
                    restart.Warning==null&&!File.Exists(Store.Journal),"reopening after interruption retains A and its opt-in preference");
            File.Delete(profile);File.Delete(choices);
            Directory.Delete(a);Directory.Delete(b);Directory.Delete(root);
        }
    }
}
#endif
