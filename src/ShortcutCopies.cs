using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;

namespace Deck
{
    // copies-2 keeps the copies-1 header and completed rows. "scan" means only that
    // source root is outstanding. A staged row is a claim by identity, never by name.
    internal static class ShortcutCopies
    {
        const string Key="快捷方式副本";
        static readonly string Journal=Path.Combine(Store.Data,Key+".bin");
        internal static bool Exists {get{return ManualFiles.Exists(Journal);}}
        internal static bool Complete {get{return Exists&&Receipt()[4]=="done";}}
        internal static void ValidateReceipt(){if(Exists)Receipt();}
#if DECK_TESTS
        internal static Action<string> Checkpoint=null;
#endif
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
        static bool Hex(string value,int length){return value.Length==length&&value.All(Uri.IsHexDigit);}
        static bool ValidRow(string[] row,bool legacy,bool pending)
        {
            if(!LocalRecord.LocalPath(row[0]))return false;
            if(row.Length==2&&row[1]=="scan")return !legacy&&pending;
            if(!DesktopLinks.IsLink(row[0]))return false;
            if(row.Length==2)return row[1]=="missing"||(pending&&row[1]=="pending");
            if(row.Length!=4&&(legacy||!pending||row.Length!=5||row[4]!="staged"||row[3]==""))return false;
            if(row[1].IndexOfAny(Path.GetInvalidFileNameChars())>=0||
               !Store.Same(Path.GetExtension(row[1]),Path.GetExtension(row[0]))||
               (row[3]!=""&&!Hex(row[3],64))||row[2].Length!=44)return false;
            try{return Convert.FromBase64String(row[2]).Length==32;}
            catch(FormatException){return false;}
        }
        static string[] Receipt()
        {
            var lines=LocalRecord.Read(Key);
            if(lines.Length<5||(lines[0]!="copies-1"&&lines[0]!="copies-2")||!LocalRecord.LocalPath(lines[1])||
                !Destination(Path.GetDirectoryName(lines[1]),lines[1])||!Hex(lines[2],40)||!Hex(lines[3],40)||
                (lines[4]!="pending"&&lines[4]!="done")||
                lines.Skip(5).Any(line=>!ValidRow(line.Split('\t'),lines[0]=="copies-1",lines[4]=="pending")))
                throw new InvalidDataException("快捷方式副本记录异常，已保留文件。");
            return lines;
        }
        internal static string ResumeFolder(string desktop,string defaultFolder)
        {
            if(!Exists)return defaultFolder;
            var rows=Receipt();
            if(rows[4]=="done")return defaultFolder;
            string folder=rows[1];
            if(!Destination(desktop,folder))throw new IOException("原桌面位置已变更，已保留快捷方式复制记录。");
            try
            {
                Store.Local(desktop);
                using(var desk=new Folder(desktop,false,false,true))
                using(var dir=new Folder(folder,false,false,true))
                {
                    if(dir.Id==rows[2]&&desk.Id==rows[3]){ShortcutFile.CheckWritable(folder);return folder;}
                }
            }
            catch(Exception ex){throw new IOException("无法写入原快捷方式文件夹，已保留复制记录。\n"+folder,ex);}
            throw new IOException("原快捷方式文件夹已更换，已保留复制记录。\n"+folder);
        }
        internal static string PendingMessage(int skipped)
        {
            var rows=Receipt();
            string desktop=Path.GetDirectoryName(rows[1]);
            var scans=rows.Skip(5).Where(row=>row.EndsWith("\tscan",StringComparison.Ordinal))
                .Select(row=>Store.Same(row.Split('\t')[0],desktop)?"个人桌面":"公共桌面").ToArray();
            var message=scans.Length==0?"":String.Join("、",scans)+"暂时无法读取。";
            if(skipped>scans.Length)message+=(skipped-scans.Length)+" 个快捷方式暂时无法复制。";
            return message+"下次打开时会重试，已收集的入口不会重复添加。";
        }
        static FileStream OpenIfPresent(string path,out string stamp)
        {
            try{return Folder.OpenLink(path,false,out stamp);}
            catch(Win32Exception ex)
            {
                if(ex.NativeErrorCode!=2&&ex.NativeErrorCode!=3)throw;
                stamp=null;return null;
            }
        }
        static string Prepare(string[] prior,string folder,out FileStream stage,out string target)
        {
            stage=null;target=null;
            string source=prior[0],stamp;
            if(prior.Length==5)
            {
                // Crash after the rename but before the next receipt flush. A same-name
                // replacement, even byte-for-byte identical, cannot inherit ownership.
                target=Store.Child(folder,prior[1]);
                if(!Directory.Exists(target))
                using(var published=OpenIfPresent(target,out stamp))
                    if(published!=null&&stamp==prior[3]&&ShortcutFile.Digest(published,target)==prior[2])
                        return String.Join("\t",prior,0,4);
            }
            using(var original=OpenIfPresent(source,out stamp))
            {
                if(original==null)return source+"\tmissing";
                string checksum=ShortcutFile.Digest(original,source);
                string stem=Path.GetFileNameWithoutExtension(source),ext=Path.GetExtension(source);
                for(int index=1;index<=10000;index++)
                {
                    string name=stem+(index==1?"":" ("+index+")")+ext;
                    target=Store.Child(folder,name);
                    if(Directory.Exists(target))continue;
                    // Only a confirmed difference justifies a numbered name. Any sharing
                    // or stream-read error escapes to the pending path instead.
                    using(var existing=OpenIfPresent(target,out stamp))
                    {
                        if(existing!=null)
                        {
                            if(existing.Length!=original.Length||ShortcutFile.Digest(existing,target)!=checksum)continue;
                            return String.Join("\t",source,name,checksum,"");
                        }
                    }
                    stage=ShortcutFile.Stage(original,source,folder,checksum,out stamp);
                    return String.Join("\t",source,name,checksum,stamp);
                }
            }
            throw new IOException("同名快捷方式过多。");
        }
        static int ScanSources(List<string> rows,string desktop,string shared)
        {
            int failed=0;
            for(int i=rows.Count-1;i>=5;i--)
            {
                string[] row=rows[i].Split('\t');
                if(row.Length!=2||row[1]!="scan")continue;
                if(!Store.Same(row[0],desktop)&&!Store.Same(row[0],shared)){failed++;continue;}
                string[] paths;
                try{paths=DesktopLinks.Snapshot(row[0]);}
                catch(Exception){failed++;continue;}
                rows.RemoveAt(i);
                rows.InsertRange(i,paths.Select(path=>path+"\tpending"));
            }
            return failed;
        }
        internal static int Apply(string desktop,string shared,string folder)
        {
            if(!Destination(desktop,folder))throw new IOException("请选择桌面上的快捷方式目录。");
            Store.Local(desktop);Store.Local(folder);
            using(var desk=new Folder(desktop,false,false,true))
            using(var dir=new Folder(folder,false,false,true))
            {
                var rows=new List<string>{"copies-2",folder,dir.Id,desk.Id,"pending"};
                bool snapshot=!Exists;
                if(!snapshot)
                {
                    var old=Receipt();
                    if(old[4]=="done")return 0;
                    if(old[2]!=dir.Id||old[3]!=desk.Id||!Store.Same(folder,old[1]))
                        throw new IOException("快捷方式文件夹与原记录不符，已保留复制待办。");
                    rows=old.ToList();rows[0]="copies-2";
                    snapshot=rows.Skip(5).Any(row=>row.EndsWith("\tscan",StringComparison.Ordinal));
                }
                else
                    rows.AddRange(new[]{desktop,shared}.Where(LocalRecord.LocalPath).Distinct(StringComparer.OrdinalIgnoreCase)
                        .Select(root=>root+"\tscan"));
                int skipped=0;
                if(snapshot)
                {
                    skipped=ScanSources(rows,desktop,shared);
                    LocalRecord.Write(Key,rows);
                }
                for(int i=5;i<rows.Count;i++)
                {
                    string[] prior=rows[i].Split('\t');
                    if(prior.Length!=5&&(prior.Length!=2||prior[1]!="pending"))continue;
                    if(!RootLink(prior[0],desktop,shared)){skipped++;continue;}
                    string completed,target;FileStream stage;
                    try{completed=Prepare(prior,folder,out stage,out target);}
                    catch(Exception){skipped++;continue;}
                    if(stage!=null)
                    using(stage)
                    {
#if DECK_TESTS
                        if(Checkpoint!=null)Checkpoint("staged");
#endif
                        rows[i]=completed+"\tstaged";
                        // Never swallow journal failures or publish before durable proof.
                        LocalRecord.Write(Key,rows);
#if DECK_TESTS
                        if(Checkpoint!=null)Checkpoint("recorded");
#endif
                        try{ShortcutFile.Publish(stage,target);}
                        catch(Win32Exception){skipped++;continue;}
#if DECK_TESTS
                        if(Checkpoint!=null)Checkpoint("published");
#endif
                    }
                    // The next staged write (or final flush) also commits completed rows.
                    rows[i]=completed;
                }
                if(skipped==0)rows[4]="done";
                LocalRecord.Write(Key,rows);
                return skipped;
            }
        }
        static bool Pair(string[] row,string desktop,string shared,string folder,out string target)
        {
            target=null;
            if(row.Length<4||!RootLink(row[0],desktop,shared))return false;
            target=Store.Child(folder,row[1]);
            return true;
        }
        internal static void Deduplicate(List<Pin> links,string desktop,string shared)
        {
            if(links.Count<2)return;
            try
            {
                if(!Exists)return;
                var rows=Receipt();
                string folder=rows[1];
                if(!Destination(desktop,folder)||rows.Length==5)return;
                using(var dir=new Folder(folder,false))if(dir.Id!=rows[2])return;
                var visible=new HashSet<string>(links.Select(x=>x.Link),StringComparer.OrdinalIgnoreCase);
                var hidden=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(string line in rows.Skip(5))
                {
                    string[] row=line.Split('\t');string target,unused,stamp;
                    if(!Pair(row,desktop,shared,folder,out target)||!visible.Contains(row[0])||!visible.Contains(target))continue;
                    try
                    {
                        using(var a=Folder.OpenLink(row[0],false,out unused))
                        using(var b=Folder.OpenLink(target,false,out stamp))
                            if((row.Length==4||stamp==row[3])&&a.Length==b.Length&&
                               ShortcutFile.Digest(a,row[0])==ShortcutFile.Digest(b,target))
                                hidden.Add(stamp==row[3]&&!Folder.SingleStream(a.SafeFileHandle)?target:row[0]);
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
                                if(stamp==row[3]&&original.Length==copy.Length&&Folder.SingleStream(original.SafeFileHandle)&&
                                   Folder.SingleStream(copy.SafeFileHandle)&&ShortcutFile.Digest(original,row[0])==row[2]&&
                                   ShortcutFile.Digest(copy,target)==row[2])Folder.RemoveCopy(copy);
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
