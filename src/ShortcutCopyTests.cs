#if DECK_TESTS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Deck
{
    internal static partial class Tests
    {
        static string SampleInternetLink(string directory,string name,string page)
        {
            var path=Path.Combine(directory,name+".url");
            File.WriteAllText(path,"[InternetShortcut]\r\nURL=https://example.invalid/"+page+"\r\n");
            return path;
        }

        static string FindShortcutCopy(string folder,string source)
        {
            var bytes=File.ReadAllBytes(source);
            var matches=Directory.EnumerateFiles(folder).Where(path=>
                Store.Same(Path.GetExtension(path),Path.GetExtension(source))&&File.ReadAllBytes(path).SequenceEqual(bytes)).ToList();
            Check(matches.Count==1,"exactly one byte-identical copy of "+Path.GetFileName(Path.GetDirectoryName(source))+"\\"+Path.GetFileName(source));
            return matches[0];
        }

        static void ShortcutCopyChecks()
        {
            var root=Path.Combine(Store.Home,"快捷方式复制测试");
            if(!LaunchScope.Isolated||Directory.Exists(root))throw new IOException("Use a fresh isolated shortcut fixture.");
            string desk=Path.Combine(root,"个人"),shared=Path.Combine(root,"公共"),folder=Path.Combine(desk,"快捷方式");
            Directory.CreateDirectory(folder);Directory.CreateDirectory(shared);
            string mine=PinSample(desk,"林晓","--proof"),common=PinSample(shared,"林晓","--public");
            string mySite=SampleInternetLink(desk,"许禾","personal"),publicSite=SampleInternetLink(shared,"许禾","public");
            string local=PinSample(folder,"林晓","--original"),localSite=SampleInternetLink(folder,"许禾","original");
            var collisions=new[]{mine,common,mySite,publicSite};
            string same=PinSample(shared,"苏月","--existing"),sameSite=SampleInternetLink(desk,"周宁","existing");
            string existing=Path.Combine(folder,Path.GetFileName(same)),existingSite=Path.Combine(folder,Path.GetFileName(sameSite));
            File.Copy(same,existing);File.Copy(sameSite,existingSite);
            var preexisting=new[]{local,localSite,existing,existingSite};
            string edited=SampleInternetLink(shared,"陈云","before"),missing=PinSample(desk,"张扬","--missing");
            string changedSource=SampleInternetLink(desk,"叶然","old-source"),replaced=PinSample(shared,"梁川","--replaced");
            string pinned=PinSample(desk,"唐雨","--pinned"),plain=PinSample(shared,"秦安","--plain");
            var sources=collisions.Concat(new[]{plain,edited,missing,changedSource,replaced,pinned}).ToArray();
            string text=Path.Combine(desk,"说明.txt"),hidden=PinSample(desk,"顾晨","--hidden"),nested=Path.Combine(shared,"子目录");
            File.WriteAllText(text,"示例");File.SetAttributes(hidden,File.GetAttributes(hidden)|FileAttributes.Hidden);
            Directory.CreateDirectory(nested);
            string deep=SampleInternetLink(nested,"陆明","nested");
            var originals=sources.Concat(preexisting).Concat(new[]{same,sameSite,text,hidden,deep}).ToDictionary(path=>path,File.ReadAllBytes);
            Func<string,bool> intact=path=>File.Exists(path)&&File.ReadAllBytes(path).SequenceEqual(originals[path]);

            ShortcutCopies.Apply(desk,shared,folder);
            Check(originals.Keys.All(intact),"deployment preserves all sources and existing destination files");
            var copies=sources.ToDictionary(source=>source,source=>FindShortcutCopy(folder,source));
            Check(sources.Except(collisions).All(source=>Store.Same(Path.GetFileName(source),Path.GetFileName(copies[source]))),
                "shortcuts without a naming conflict keep their original filenames");
            Check(collisions.All(source=>{
                string stem=Path.GetFileNameWithoutExtension(source),copy=Path.GetFileNameWithoutExtension(copies[source]);
                return copy.StartsWith(stem,StringComparison.OrdinalIgnoreCase)&&copy.Substring(stem.Length).Any(Char.IsDigit);
            }),"different personal, public and existing shortcuts keep their names with numeric suffixes");
            Check(Store.Same(FindShortcutCopy(folder,same),existing)&&Store.Same(FindShortcutCopy(folder,sameSite),existingSite),
                "identical pre-existing .lnk and .url files need no new copy");
            Check(new[]{text,hidden,deep}.All(p=>!File.Exists(Path.Combine(folder,Path.GetFileName(p))))&&
                !Directory.Exists(Path.Combine(folder,Path.GetFileName(nested))),"skip ordinary files, hidden links and subdirectories");
            var expected=preexisting.Concat(copies.Values).OrderBy(path=>path,StringComparer.OrdinalIgnoreCase).ToArray();
            ShortcutCopies.Apply(desk,shared,folder);
            Check(Directory.EnumerateFiles(folder).Where(p=>Store.Same(Path.GetExtension(p),".lnk")||Store.Same(Path.GetExtension(p),".url"))
                .OrderBy(path=>path,StringComparer.OrdinalIgnoreCase).SequenceEqual(expected,StringComparer.OrdinalIgnoreCase)&&
                copies.All(pair=>File.ReadAllBytes(pair.Value).SequenceEqual(originals[pair.Key]))&&originals.Keys.All(intact),
                "reapplying creates no duplicates and retains the same original-to-copy mapping");
            var visible=DesktopLinks.Read(desk,shared);
            Check(copies.All(pair=>visible.Count(p=>Store.Same(p.Link,pair.Key)||Store.Same(p.Link,pair.Value))==1)&&
                visible.Any(p=>Store.Same(p.Link,local))&&visible.Any(p=>Store.Same(p.Link,localSite)),
                "each deployed pair appears once without concealing other links with the same name");

            // Only the test assembly's --proof mode may be executed. Never open an Internet shortcut.
            var proof=Pins.Shortcut(copies[mine]);
            var info=DesktopLinks.Launch(proof);
            Check(Store.Same(proof.Target,typeof(Tests).Assembly.Location)&&proof.Arguments=="--proof"&&
                Pins.Shortcut(copies[common]).Arguments=="--public"&&Store.Same(info.FileName,copies[mine])&&info.UseShellExecute&&String.IsNullOrEmpty(info.Arguments),
                "a numbered .lnk retains its own target and arguments");
            info.WindowStyle=ProcessWindowStyle.Hidden;
            using(var child=Process.Start(info))
                Check(child!=null&&child.WaitForExit(9000)&&child.ExitCode==31,"the copied shortcut starts the isolated proof executable with its original flag");

            string added=PinSample(folder,"白帆","--added"),moved=Path.Combine(root,"移出的原件.lnk");
            File.WriteAllText(copies[edited],"[InternetShortcut]\r\nURL=https://example.invalid/edited\r\n");
            File.Move(missing,moved);
            File.WriteAllText(changedSource,"[InternetShortcut]\r\nURL=https://example.invalid/changed\r\n");
            // Keep the old file alive so the replacement cannot reuse its file identity.
            File.Move(copies[replaced],Path.Combine(root,"另存的副本.lnk"));
            File.Copy(replaced,copies[replaced]);
            var retained=new[]{added,copies[edited],copies[missing],copies[changedSource],copies[replaced],copies[pinned],changedSource,moved}
                .ToDictionary(path=>path,File.ReadAllBytes);
            var before=UserPins.List();
            Check(!before.Any(path=>Store.Same(path,copies[pinned])),"test shortcut starts outside manual pins");
            UserPins.Change(copies[pinned],false);
            try
            {
                ShortcutCopies.Undo(desk,shared,folder);
                Check(collisions.Concat(new[]{plain}).All(source=>!File.Exists(copies[source])&&intact(source)),
                    "undo removes unchanged generated copies and preserves the original links");
                Check(preexisting.All(intact)&&intact(same)&&intact(sameSite),
                    "undo preserves existing same-name entries, including identical copies");
                foreach(var pair in retained)
                    Check(File.Exists(pair.Key)&&File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value),
                        "undo retains user-owned or changed file "+Path.GetFileName(pair.Key));
                Check(!File.Exists(missing)&&originals.Keys.Where(path=>path!=missing&&path!=changedSource).All(intact)&&
                    UserPins.List().Any(path=>Store.Same(path,copies[pinned])),
                    "undo leaves moved sources alone and keeps the pinned copy available at its exact path");
            }
            finally{UserPins.Change(copies[pinned],true);}
            Check(UserPins.List().SequenceEqual(before),"shortcut tests restore the previous manual pin list");
            string first=Directory.CreateDirectory(Path.Combine(root,"原桌面")).FullName;
            string next=Directory.CreateDirectory(Path.Combine(root,"重定向桌面")).FullName;
            string target=Directory.CreateDirectory(Path.Combine(first,"快捷方式")).FullName;
            string id;using(var f=new Folder(first,false))id=f.Id;
            string locked=SampleInternetLink(first,"楼兰","busy"),destination=Path.Combine(target,"楼兰.url");
            using(var busy=File.Open(locked,FileMode.Open,FileAccess.Read,FileShare.None))
                Check(ShortcutCopies.Apply(first,"",target)==1&&!ShortcutCopies.Complete,
                    "a sharing failure leaves a pending copy");
            SampleInternetLink(first,"新入口","later");
            Check(ShortcutCopies.Apply(first,"",target)==0&&ShortcutCopies.Complete&&File.Exists(destination)&&
                !File.Exists(Path.Combine(target,"新入口.url")),"retry copies only the original snapshot");
            using(var busy=File.Open(destination,FileMode.Open,FileAccess.Read,FileShare.None))
                Reject(delegate{ShortcutCopies.Undo(first,"",target);},"a sharing failure retains the undo receipt");
            Check(ShortcutCopies.Exists&&File.Exists(destination),"locked copy remains recoverable");
            FolderBadge.Apply(target);
            Deployment.UndoShortcuts(next,id,"");
            Check(!ShortcutCopies.Exists&&!Directory.EnumerateFileSystemEntries(target).Any()&&File.Exists(locked),
                "undo can locate the approved earlier desktop after redirection");
            ShortcutCopies.Apply(first,"",target);FolderBadge.Apply(target);
            Directory.Move(first,Path.Combine(root,"移走的桌面"));
            Deployment.UndoShortcuts(next,id,"");
            Check(!ShortcutCopies.Exists&&!File.Exists(Path.Combine(Store.Data,"快捷方式图标.bin"))&&
                File.Exists(Path.Combine(root,"移走的桌面","快捷方式","楼兰.url")),
                "an unavailable old desktop keeps its files and releases both active receipts");
            var nextFolder=Directory.CreateDirectory(Path.Combine(next,"快捷方式")).FullName;
            SampleInternetLink(next,"陈清","other");
            ShortcutCopies.Apply(next,"",nextFolder);FolderBadge.Apply(nextFolder);
            Check(File.Exists(Path.Combine(nextFolder,"陈清.url"))&&File.Exists(Path.Combine(nextFolder,"desktop.ini")),
                "previous deployment cannot block importing the new desktop");
            ShortcutCopies.Undo(next,"",nextFolder);FolderBadge.Undo(nextFolder);
            CopyRecoveryChecks();
        }

        [DllImport("kernel32.dll",EntryPoint="CreateFileW",ExactSpelling=true,CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle OpenCopyFixture(string path,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
        static string CopyStream(string path,string value=null)
        {
            using(var handle=OpenCopyFixture(path+":Zone.Identifier",value==null?0x80000000u:0x40000000u,0,IntPtr.Zero,
                value==null?3u:2u,0,IntPtr.Zero))
            {
                if(handle.IsInvalid)throw new System.ComponentModel.Win32Exception();
                using(var stream=new FileStream(handle,value==null?FileAccess.Read:FileAccess.Write))
                {
                    if(value==null)using(var reader=new StreamReader(stream))return reader.ReadToEnd();
                    using(var writer=new StreamWriter(stream))writer.Write(value);
                    return value;
                }
            }
        }
        static void CopyRecoveryChecks()
        {
            string root=Path.Combine(Store.Home,"复制中断测试");
            if(!LaunchScope.Isolated||Directory.Exists(root)||ShortcutCopies.Exists)throw new IOException("Use a fresh isolated copy fixture.");
            string key="快捷方式副本",journal=Path.Combine(Store.Data,key+".bin");
            var desk=Path.Combine(root,"回执占用");
            var folder=Directory.CreateDirectory(Path.Combine(desk,"快捷方式")).FullName;
            string source=SampleInternetLink(desk,"书签","receipt"),target=Path.Combine(folder,"书签.url");
            using(var busy=File.Open(source,FileMode.Open,FileAccess.Read,FileShare.None))
                Check(ShortcutCopies.Apply(desk,"",folder)==1,"busy source creates a retryable receipt");
            using(var held=File.Open(journal,FileMode.Open,FileAccess.Read,FileShare.Read))
                Reject(delegate{ShortcutCopies.Apply(desk,"",folder);},"blocked receipt replacement refuses publication");
            Check(!Directory.EnumerateFileSystemEntries(folder).Any()&&!ShortcutCopies.Complete,
                "failed receipt leaves neither a temporary nor an unowned final copy");
            Check(ShortcutCopies.Apply(desk,"",folder)==0&&File.Exists(target)&&LocalRecord.Read(key)[5].Split('\t')[3].Length==64,
                "retry after receipt failure owns exactly its own published file");
            ShortcutCopies.Undo(desk,"",folder);
            Check(File.Exists(source)&&!File.Exists(target),"retry remains fully reversible");

            foreach(string point in new[]{"staged","recorded","renamed","published"})
            {
                desk=Path.Combine(root,point);
                folder=Directory.CreateDirectory(Path.Combine(desk,"快捷方式")).FullName;
                source=SampleInternetLink(desk,"中断",point);target=Path.Combine(folder,"中断.url");
                ShortcutCopies.Checkpoint=step=>{if(step==point)throw new IOException("Simulated interruption");};
                try{Reject(delegate{ShortcutCopies.Apply(desk,"",folder);},"interrupt at "+point);}
                finally{ShortcutCopies.Checkpoint=null;}
                Check(!ShortcutCopies.Complete&&Directory.GetFiles(folder).Length==(point=="published"?1:0)&&
                    File.Exists(target)==(point=="published"),"no untracked file at "+point);
                Check(ShortcutCopies.Apply(desk,"",folder)==0&&ShortcutCopies.Complete&&
                    Directory.GetFiles(folder).Single()==target&&LocalRecord.Read(key)[5].Split('\t')[3].Length==64,
                    "resume preserves one owned copy after "+point);
                ShortcutCopies.Undo(desk,"",folder);
                Check(File.Exists(source)&&!File.Exists(target),"undo after "+point+" keeps only the original");
            }
            foreach(bool same in new[]{true,false})
            {
                desk=Path.Combine(root,same?"相同内容抢占":"不同内容抢占");
                folder=Directory.CreateDirectory(Path.Combine(desk,"快捷方式")).FullName;
                source=SampleInternetLink(desk,"抢占","mine");target=Path.Combine(folder,"抢占.url");
                ShortcutCopies.Checkpoint=step=>{if(step=="recorded")SampleInternetLink(folder,"抢占",same?"mine":"foreign");};
                try{Check(ShortcutCopies.Apply(desk,"",folder)==1&&!ShortcutCopies.Complete,
                    "a same-name arrival prevents replacement after receipt commit");}
                finally{ShortcutCopies.Checkpoint=null;}
                var bytes=File.ReadAllBytes(target);
                Check(ShortcutCopies.Apply(desk,"",folder)==0&&Directory.GetFiles(folder).Length==(same?1:2)&&
                    (LocalRecord.Read(key)[5].Split('\t')[3]=="")==same,"only a genuine naming conflict gets a numbered copy");
                ShortcutCopies.Undo(desk,"",folder);
                Check(Directory.GetFiles(folder).Single()==target&&File.ReadAllBytes(target).SequenceEqual(bytes)&&File.Exists(source),
                    "a racing user file never inherits staged ownership");
            }
            CopySourceChecks(root);
            CopyStreamChecks(root);
        }

        static void CopySourceChecks(string root)
        {
            string desk=Path.Combine(root,"扫描"),shared=Directory.CreateDirectory(Path.Combine(root,"公共")).FullName;
            string folder=Directory.CreateDirectory(Path.Combine(desk,"快捷方式")).FullName;
            SampleInternetLink(desk,"个人","personal");SampleInternetLink(shared,"公共","public");
            using(var held=OpenCopyFixture(shared,0x81,0,IntPtr.Zero,3,0x02000000,IntPtr.Zero))
            {
                if(held.IsInvalid)throw new System.ComponentModel.Win32Exception();
                int skipped=ShortcutCopies.Apply(desk,shared,folder);
                Check(skipped==1&&!ShortcutCopies.Complete&&File.Exists(Path.Combine(folder,"个人.url"))&&
                    ShortcutCopies.PendingMessage(skipped).Contains("公共桌面"),"a failed public scan leaves only that root pending");
            }
            SampleInternetLink(desk,"后来","later");
            Check(ShortcutCopies.Apply(desk,shared,folder)==0&&ShortcutCopies.Complete&&Directory.GetFiles(folder).Length==2&&
                File.Exists(Path.Combine(folder,"公共.url"))&&!File.Exists(Path.Combine(folder,"后来.url")),
                "rescan only the failed root and retain the first successful snapshot");
            ShortcutCopies.Undo(desk,shared,folder);

            desk=Path.Combine(root,"旧记录");
            string english=Directory.CreateDirectory(Path.Combine(desk,"Shortcuts")).FullName;
            string source=SampleInternetLink(desk,"旧版","legacy"),key="快捷方式副本";
            using(var d=new Folder(desk,false))
            using(var f=new Folder(english,false))
                LocalRecord.Write(key,new[]{"copies-1",english,f.Id,d.Id,"pending",source+"\tpending"});
            string chinese=Directory.CreateDirectory(Path.Combine(desk,"快捷方式")).FullName;
            string moved=Path.Combine(desk,"原目录");
            Directory.Move(english,moved);
            Reject(delegate{ShortcutCopies.ResumeFolder(desk,chinese);},"a missing old folder forbids falling back to a new folder");
            Directory.CreateDirectory(english);
            Reject(delegate{ShortcutCopies.ResumeFolder(desk,chinese);},"a same-name replacement cannot receive a pending copy");
            Reject(delegate{ShortcutCopies.Apply(desk,"",english);},"apply rechecks folder identity after selection");
            Check(!ShortcutCopies.Complete&&!Directory.GetFiles(english).Any()&&!Directory.GetFiles(chinese).Any(),
                "missing or replaced destination retains the original pending receipt");
            Directory.Move(english,Path.Combine(desk,"替代目录"));Directory.Move(moved,english);
            using(var held=OpenCopyFixture(english,0x81,0,IntPtr.Zero,3,0x02000000,IntPtr.Zero))
            {
                if(held.IsInvalid)throw new System.ComponentModel.Win32Exception();
                Reject(delegate{ShortcutCopies.ResumeFolder(desk,chinese);},"a locked original folder is reported, not silently skipped");
            }
            Check(ShortcutCopies.ResumeFolder(desk,chinese)==english&&ShortcutCopies.Apply(desk,"",english)==0&&
                File.Exists(Path.Combine(english,"旧版.url"))&&!Directory.GetFiles(chinese).Any(),
                "resume the original English folder from a legacy pending receipt");
            var rows=LocalRecord.Read(key);rows[0]="copies-1";LocalRecord.Write(key,rows);
            ShortcutCopies.ValidateReceipt();
            Check(ShortcutCopies.Complete,"legacy completed receipts remain readable");
            var damaged=(string[])rows.Clone();damaged[5]=source+"\tbad";LocalRecord.Write(key,damaged);
            bool identified=false;
            try{ShortcutCopies.ValidateReceipt();}catch(InvalidDataException){identified=true;}
            Check(identified&&File.Exists(Path.Combine(english,"旧版.url")),"invalid receipt row fails before any file cleanup");
            LocalRecord.Write(key,rows);ShortcutCopies.Undo(desk,"",english);
            Check(!Directory.GetFiles(english).Any()&&File.Exists(source),"legacy owned copy is still reversible");
        }

        static void CopyStreamChecks(string root)
        {
            string desk=Path.Combine(root,"占用同名文件"),folder=Directory.CreateDirectory(Path.Combine(desk,"快捷方式")).FullName;
            string source=SampleInternetLink(desk,"相同","identical"),target=SampleInternetLink(folder,"相同","identical");
            using(var held=File.Open(target,FileMode.Open,FileAccess.Read,FileShare.None))
                Check(ShortcutCopies.Apply(desk,"",folder)==1&&!ShortcutCopies.Complete&&Directory.GetFiles(folder).Length==1,
                    "a locked same-name file is uncertain and never creates a numbered duplicate");
            Check(ShortcutCopies.Apply(desk,"",folder)==0&&Directory.GetFiles(folder).Single()==target&&
                DesktopLinks.Read(desk,"").Count==1,"reuse an identical file once the lock is released");
            ShortcutCopies.Undo(desk,"",folder);
            Check(File.Exists(source)&&File.Exists(target),"reuse does not authorize removal");
            string zone="[ZoneTransfer]\r\nZoneId=3\r\n",other="[ZoneTransfer]\r\nZoneId=4\r\n";
            foreach(bool hasStream in new[]{false,true})
            {
                desk=Path.Combine(root,hasStream?"流内容不同":"流缺失");
                folder=Directory.CreateDirectory(Path.Combine(desk,"快捷方式")).FullName;
                source=SampleInternetLink(desk,"链接","stream");target=SampleInternetLink(folder,"链接","stream");
                CopyStream(source,zone);if(hasStream)CopyStream(target,other);
                string generated=Path.Combine(folder,"链接 (2).url");
                Check(ShortcutCopies.Apply(desk,"",folder)==0&&CopyStream(generated)==zone&&
                    (!hasStream||CopyStream(target)==other),"preserve differing Zone.Identifier streams without modifying an existing link");
                var visible=DesktopLinks.Read(desk,"");
                Check(visible.Count==2&&visible.Any(link=>link.Link==source)&&visible.Any(link=>link.Link==target),
                    "both distinct security-zone variants remain accessible");
                CopyStream(generated,other);
                Check(DesktopLinks.Read(desk,"").Count==3,"a stream-only edit to a deployed pair is visible immediately");
                ShortcutCopies.Undo(desk,"",folder);
                Check(File.Exists(source)&&File.Exists(target)&&CopyStream(generated)==other,"undo preserves extra-stream files");
            }
        }
    }
}
#endif
