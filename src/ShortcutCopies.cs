using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.Security.Cryptography;

namespace Deck
{
    // A receipt belongs to one deployment, one account and one physical destination.
    // A row with no stamp references a file that existed before setup. It is never owned.
    internal static class ShortcutCopies
    {
        const string Key="快捷方式副本";
        static readonly string Journal=Path.Combine(Store.Data,Key+".bin");
        internal static bool Exists {get{return File.Exists(Journal);}}
        internal static bool Complete {get{return Exists&&Receipt()[4]=="done";}}
        static bool RootLink(string path,string desktop,string shared)
        {
            if(!LocalRecord.LocalPath(path)||!DesktopLinks.IsLink(path))return false;
            string dir=Path.GetDirectoryName(path);
            return Store.Same(dir,desktop)||Store.Same(dir,shared);
        }
        static bool Destination(string desktop,string path)
        {
            return LocalRecord.LocalPath(desktop)&&(Store.Same(path,Store.Child(desktop,"快捷方式"))||
                Store.Same(path,Store.Child(desktop,"Shortcuts")));
        }
        static string Hash(FileStream file)
        {
            using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(file));
        }
        static string[] Receipt()
        {
            var lines=LocalRecord.Read(Key);
            if(lines.Length<5||lines[0]!="copies-1"||!LocalRecord.LocalPath(lines[1])||
                lines[2].Length!=40||lines[3].Length!=40||(lines[4]!="pending"&&lines[4]!="done"))
                throw new InvalidDataException("快捷方式副本记录异常，已保留文件。");
            return lines;
        }
        static string CopyLink(string source,string folder)
        {
            string unused;
            using(var original=Folder.OpenLink(source,false,out unused))
            {
                string checksum=Hash(original);
                string stem=Path.GetFileNameWithoutExtension(source),ext=Path.GetExtension(source);
                for(int index=1;index<=10000;index++)
                {
                    string name=stem+(index==1?"":" ("+index+")")+ext;
                    var target=Store.Child(folder,name);
                    if(Directory.Exists(target))continue;
                    bool created=false;
                    if(!File.Exists(target))
                    {
                        // Windows copies the original shortcut (including arguments and zone information).
                        // Never resolve a target, create a new shortcut to it or replace an existing file.
                        try{File.Copy(source,target,false);created=true;}
                        catch(IOException){if(!File.Exists(target))throw;}
                    }
                    string stamp;
                    try
                    {
                        using(var file=Folder.OpenLink(target,false,out stamp))
                        {
                            if(file.Length==original.Length&&Hash(file)==checksum)
                                return String.Join("\t",source,name,checksum,created?stamp:"");
                        }
                    }
                    catch(Exception){if(created)throw;}
                    if(created)throw new IOException("副本写入后已变更。");
                }
            }
            throw new IOException("同名快捷方式过多。");
        }
        internal static int Apply(string desktop,string shared,string folder)
        {
            if(!Destination(desktop,folder))throw new IOException("请选择桌面上的快捷方式目录。");
            Store.Local(desktop);Store.Local(folder);
            using(var desk=new Folder(desktop,false,false,true))
            using(var dir=new Folder(folder,false,false,true))
            {
                var rows=new List<string>{"copies-1",folder,dir.Id,desk.Id,"pending"};
                if(Exists)
                {
                    var old=Receipt();
                    if(old[4]=="done"||old[2]!=dir.Id||old[3]!=desk.Id||!Store.Same(folder,old[1]))return 0;
                    rows=old.ToList();
                }
                else
                {
                    // Freeze the source set once. A retry must not import later desktop changes.
                    rows.AddRange(DesktopLinks.Read(desktop,shared).Where(link=>RootLink(link.Link,desktop,shared))
                        .Select(link=>link.Link+"\tpending"));
                    LocalRecord.Write(Key,rows);
                }
                int skipped=0;
                for(int i=5;i<rows.Count;i++)
                {
                    string[] prior=rows[i].Split('\t');
                    if(prior.Length!=2||prior[1]!="pending"||!RootLink(prior[0],desktop,shared))continue;
                    try{rows[i]=CopyLink(prior[0],folder);}
                    catch(Win32Exception ex)
                    {
                        if(ex.NativeErrorCode==2||ex.NativeErrorCode==3)rows[i]=prior[0]+"\tmissing";
                        else{skipped++;continue;}
                    }
                    catch(Exception){skipped++;continue;}
                    LocalRecord.Write(Key,rows);
                }
                if(skipped==0)rows[4]="done";
                LocalRecord.Write(Key,rows);
                return skipped;
            }
        }
        static bool Pair(string[] row,string desktop,string shared,string folder,out string target)
        {
            target=null;
            if(row.Length!=4||!RootLink(row[0],desktop,shared)||!DesktopLinks.IsLink(row[1])||
                !Store.Same(Path.GetExtension(row[1]),Path.GetExtension(row[0]))||row[2].Length!=44||
                (row[3].Length!=64&&row[3]!=""))return false;
            target=Store.Child(folder,row[1]);
            return true;
        }
        internal static void Deduplicate(List<Pin> links,string desktop,string shared)
        {
            if(!Exists||links.Count<2)return;
            try
            {
                var rows=Receipt();
                string folder=rows[1];
                if(!Destination(desktop,folder)||rows.Length==5)return;
                using(var dir=new Folder(folder,false))if(dir.Id!=rows[2])return;
                var visible=new HashSet<string>(links.Select(x=>x.Link),StringComparer.OrdinalIgnoreCase);
                var hidden=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(string line in rows.Skip(5))
                {
                    string[] row=line.Split('\t');string target,unused;
                    if(!Pair(row,desktop,shared,folder,out target)||!visible.Contains(row[0])||!visible.Contains(target))continue;
                    try
                    {
                        using(var a=Folder.OpenLink(row[0],false,out unused))
                        using(var b=Folder.OpenLink(target,false,out unused))
                            if(a.Length==b.Length&&Hash(a)==Hash(b))hidden.Add(row[0]);
                    }
                    catch(Exception){ /* In doubt keep both entries accessible. */ }
                }
                links.RemoveAll(x=>hidden.Contains(x.Link));
            }
            catch(Exception){ /* A missing folder or unreadable receipt cannot hide shortcuts. */ }
        }
        static HashSet<string> ProtectedLinks()
        {
            var personal=Personal.Load();var library=new Library();
            if(personal.Locked||library.Locked)return null;
            var paths=new HashSet<string>(UserPins.Saved(),StringComparer.OrdinalIgnoreCase);
            paths.Add(personal.Priority);
            foreach(var item in library.Items)paths.Add(item.Path);
            return paths;
        }
        internal static void Undo(string desktop,string shared,string folder)
        {
            if(!Exists||!Destination(desktop,folder))return;
            var rows=Receipt();
            if(!Store.Same(rows[1],folder))return;
            if(rows.Length>5&&Directory.Exists(folder)&&(File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0)
            {
                var keep=ProtectedLinks();
                if(keep==null)throw new IOException("请先恢复收藏记录，快捷方式已保留。");
                int locked=0;
                using(var desk=new Folder(desktop,false,false,true))
                using(var dir=new Folder(folder,false,false,true))
                {
                    if(dir.Id==rows[2]&&desk.Id==rows[3])
                    foreach(string line in rows.Skip(5))
                    {
                        var row=line.Split('\t');string target,stamp,unused;
                        if(!Pair(row,desktop,shared,folder,out target)||row[3]==""||keep.Contains(target))continue;
                        try
                        {
                            // Hold the unchanged original while checking and removing only our exact copy.
                            using(var original=Folder.OpenLink(row[0],false,out unused))
                            using(var copy=Folder.OpenLink(target,true,out stamp))
                                if(stamp==row[3]&&original.Length==copy.Length&&Hash(original)==row[2]&&Hash(copy)==row[2])
                                    Folder.RemoveCopy(copy);
                        }
                        catch(Win32Exception ex)
                        {
                            if(ex.NativeErrorCode==32||ex.NativeErrorCode==33)locked++;
                            // A missing or inaccessible original never authorizes deletion.
                        }
                        catch(IOException){ /* Changed or orphaned copy. */ }
                        catch(UnauthorizedAccessException){ /* Retain it. */ }
                    }
                }
                if(locked>0)throw new IOException("有 "+locked+" 个快捷方式正在使用，已保留复原记录。请关闭占用程序后重试。");
            }
            File.Delete(Journal);
        }
    }
}
