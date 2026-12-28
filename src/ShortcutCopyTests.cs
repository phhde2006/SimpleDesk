#if DECK_TESTS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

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
        }
    }
}
#endif
