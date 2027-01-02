using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Deck
{
    // A short-lived projection, never a fifth group or a second persisted file index.
    internal sealed class LooseFile
    {
        static readonly HashSet<string> Extensions=new HashSet<string>(
            new[]{".pdf",".docx",".xlsx",".pptx",".txt",".png",".jpg",".jpeg"},StringComparer.OrdinalIgnoreCase);
        const FileAttributes Excluded=FileAttributes.Hidden|FileAttributes.System|FileAttributes.Directory|
            FileAttributes.Offline|FileAttributes.ReparsePoint|(FileAttributes)0x00440000; // Recall on open / data access.
        internal readonly string Path,Name;
        internal readonly long Created,Modified,Bytes;
        internal LooseFile(FileInfo file)
        {
            Name=file.Name;Path=file.FullName;Bytes=file.Length;
            Created=file.CreationTimeUtc.ToFileTimeUtc();Modified=file.LastWriteTimeUtc.ToFileTimeUtc();
        }
        internal static bool Eligible(string name,FileAttributes attributes)
        {
            return (attributes&Excluded)==0&&!name.StartsWith("~$",StringComparison.Ordinal)&&
                   Extensions.Contains(System.IO.Path.GetExtension(name));
        }
    }

    internal sealed class LooseFiles
    {
        internal readonly List<LooseFile> Items=new List<LooseFile>();
        internal readonly string Root,RootId;
        internal int Skipped;
        internal bool Partial;
        LooseFiles(string root,string id){Root=root;RootId=id;}
        static readonly StringComparer Paths=StringComparer.OrdinalIgnoreCase;

        // Compare with the saved data again. In particular, empty items after a failed
        // read do not mean that every desktop file is new.
        internal static void Ready(Session session,Library book)
        {
            session.EnsureWritable();
            var stored=new Library();
            if(book.Locked||stored.Locked||stored.Items.Count!=book.Items.Count||
               !stored.Items.Zip(book.Items,(a,b)=>Paths.Equals(a.Path,b.Path)&&a.Group==b.Group&&
                   a.IsFile==b.IsFile&&a.Id==b.Id).All(equal=>equal))
                throw new IOException("收藏记录不可读或已经变化，已暂停归组。请重新读取布局或重启简桌。");
        }
        internal static LooseFiles Scan(string root,HashSet<string> known,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            Store.Local(root);
            using(var folder=new Folder(root,false,false,true))
            {
                var result=new LooseFiles(root,folder.Id);
                try
                {
                    foreach(var file in new DirectoryInfo(root).EnumerateFiles("*",SearchOption.TopDirectoryOnly))
                    {
                        cancel.ThrowIfCancellationRequested();
                        try
                        {
                            if(!LooseFile.Eligible(file.Name,file.Attributes)||known.Contains(file.FullName))continue;
                            if(file.FullName.Length>=260||!LocalRecord.LocalPath(file.FullName)){result.Skipped++;continue;}
                            result.Items.Add(new LooseFile(file));
                        }
                        catch(IOException){result.Skipped++;}
                        catch(UnauthorizedAccessException){result.Skipped++;}
                        catch(System.Security.SecurityException){result.Skipped++;}
                    }
                }
                catch(PathTooLongException){result.Partial=true;}
                cancel.ThrowIfCancellationRequested();
                result.Items.Sort(delegate(LooseFile a,LooseFile b){
                    int order=b.Modified.CompareTo(a.Modified);
                    return order==0?Paths.Compare(a.Name,b.Name):order;
                });
                return result;
            }
        }
        internal void CheckRoot(Session session)
        {
            if(!Paths.Equals(Root,Store.Root(session.Demo)))throw new IOException("桌面位置已经变化，请重新打开列表。");
        }
        internal void VerifyItem(LooseFile item)
        {
            if(!Items.Contains(item)||!Paths.Equals(Path.GetDirectoryName(item.Path),Root))
                throw new IOException("列表已失效，请刷新。");
        }
        internal int Assign(Session session,Library book,IEnumerable<LooseFile> selection,int target)
        {
            if(target<1||target>4)throw new ArgumentOutOfRangeException("target");
            var chosen=selection.Distinct().ToList();
            if(chosen.Count==0)throw new IOException("请选择要归组的文件。");
            CheckRoot(session);
            using(var directory=new Folder(Root,false,false,true))
            {
                if(directory.Id!=RootId)throw new IOException("桌面目录已经变化，请刷新。");
                var held=new List<IDisposable>();
                try
                {
                    var used=new HashSet<string>(book.Combined(session.Entries).Select(e=>e.Path),Paths);
                    var available=new HashSet<LooseFile>(Items);
                    foreach(var item in chosen)
                    {
                        if(!available.Contains(item)||!Paths.Equals(Path.GetDirectoryName(item.Path),Root))
                            throw new IOException("列表已失效，请刷新。");
                        if(!used.Add(item.Path))throw new IOException("文件已归组，未更改原分组。请刷新。\n"+item.Name);
                        held.Add(Folder.HoldDesktopFile(item));
                    }
                    Ready(session,book);
                    // Only new files reach AddToGroup. A concurrent regroup is never intended here.
                    return session.AddToGroup(target,chosen.Select(f=>f.Path).ToArray(),book);
                }
                finally{foreach(var file in held)file.Dispose();}
            }
        }
    }
}
