using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

namespace Deck
{
    // One protected record per Windows account. Flush before replacing the previous record.
    internal static class LocalRecord
    {
        static byte[] Salt(string name){return Encoding.UTF8.GetBytes(Store.Key+"."+name);}
        internal static void Archive(string file)
        {
            Store.Local(Store.Data);
            var path=Path.Combine(Store.Data,file);
            if(ManualFiles.Exists(path))File.Move(path,path+"."+Guid.NewGuid().ToString("N")+".bak");
        }
        internal static string[] Read(string name)
        {
            string path=Path.Combine(Store.Data,name+".bin");
            if(!ManualFiles.Exists(path))return new string[0];
            var data=ProtectedData.Unprotect(File.ReadAllBytes(path),Salt(name),DataProtectionScope.CurrentUser);
            return new UTF8Encoding(false,true).GetString(data).Split('\n');
        }
        internal static byte[] Protect(string name,IEnumerable<string> lines)
        {
            return ProtectedData.Protect(Encoding.UTF8.GetBytes(String.Join("\n",lines)),Salt(name),DataProtectionScope.CurrentUser);
        }
        internal static void Write(string name,IEnumerable<string> lines)
        {
            string path=Path.Combine(Store.Data,name+".bin");
            ManualFiles.Write(path,Protect(name,lines),ManualFiles.Exists(path));
        }
        internal static bool Damaged(Exception error)
        {
            return error is CryptographicException || error is InvalidDataException || error is DecoderFallbackException;
        }
        internal static bool LocalPath(string path)
        {
            if(String.IsNullOrWhiteSpace(path) || path.Length<3 || !Char.IsLetter(path[0]) ||
               path[1]!=':' || path[2]!='\\' || path.IndexOf(':',2)>=0 || path.IndexOfAny(Path.GetInvalidPathChars())>=0)return false;
            try{return Store.Same(Path.GetFullPath(path),path);}catch{return false;}
        }
        internal static string Normalize(string input)
        {
            if(!LocalPath(input))throw new IOException("请选择本机的文件或文件夹。");
            string path=Path.GetFullPath(input);
            return path.Length>3?path.TrimEnd('\\'):path;
        }
        internal static string Title(string path)
        {
            string name=Path.GetFileName(path);
            return String.IsNullOrEmpty(name)?path:name;
        }
    }

    // Explicit file/folder references never enter the optional desktop attribute transaction.
    internal sealed class Library
    {
        const string Key="分组收藏";
        const string Version="items-1";
        internal List<Entry> Items {get;private set;}
        internal bool Locked {get;private set;}
        internal Library()
        {
            Items=new List<Entry>();
            try
            {
                var lines=LocalRecord.Read(Key);
                if(lines.Length==0)return;
                if(lines[0]!=Version)throw new InvalidDataException();
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var line in lines.Skip(1))
                {
                    string[] v=line.Split('\t');int n;
                    if(v.Length!=4 || !int.TryParse(v[0],out n) || n<1 || n>4 ||
                       (v[1]!="F" && v[1]!="D") || (v[1]=="D" && v[2].Length!=40) ||
                       !LocalRecord.LocalPath(v[3]) || !seen.Add(v[3]))throw new InvalidDataException();
                    Items.Add(new Entry{Group=n,IsFile=v[1]=="F",Id=v[2],Path=v[3],Name=LocalRecord.Title(v[3]),Linked=true});
                }
            }
            catch{Items.Clear();Locked=true;}
        }
        internal static readonly string Pathname=Path.Combine(Store.Data,Key+".bin");
        internal byte[] Encode(List<Entry> next)
        {
            if(Locked)throw new IOException("收藏记录无法读取，已保留原记录。请使用原账户和安装位置。");
            return LocalRecord.Protect(Key,new[]{Version}.Concat(next.Select(e=>e.Group+"\t"+(e.IsFile?"F":"D")+"\t"+e.Id+"\t"+e.Path)));
        }
        internal void Accept(List<Entry> next){Items=next;}
        internal void Commit(List<Entry> next)
        {
            GroupCommit.RequireReady();
            ManualFiles.Write(Pathname,Encode(next),ManualFiles.Exists(Pathname));
            Accept(next);
        }
        internal static Entry Reference(string input,int group)
        {
            if(group<1||group>4)throw new ArgumentOutOfRangeException("group");
            string path=LocalRecord.Normalize(input);
            if(Store.Same(path,Store.Data)||path.StartsWith(Store.Data+"\\",StringComparison.OrdinalIgnoreCase))
                throw new IOException("请勿添加简桌的内部数据。");
            var e=new Entry{Group=group,Path=path,Name=LocalRecord.Title(path),Linked=true,Id=""};
            if(File.Exists(path))e.IsFile=true;
            else if(Directory.Exists(path)){using(var f=new Folder(path,false))e.Id=f.Id;}
            else throw new FileNotFoundException("找不到原件或没有访问权限，未添加这批入口。",path);
            return e;
        }
        internal IEnumerable<Entry> Combined(List<Entry> managed)
        {
            var paths=new HashSet<string>(managed.Select(e=>e.Path),StringComparer.OrdinalIgnoreCase);
            return managed.Concat(Items.Where(e=>!paths.Contains(e.Path)));
        }
        internal int Add(IEnumerable<string> paths,int group,List<Entry> managed)
        {
            int count;
            var next=Prepare(paths,group,managed,out count);
            if(count>0)Commit(next);
            return count;
        }
        internal List<Entry> Prepare(IEnumerable<string> paths,int group,List<Entry> managed,out int count)
        {
            var batch=paths.Select(LocalRecord.Normalize).Distinct(StringComparer.OrdinalIgnoreCase).Select(p=>Reference(p,group)).ToArray();
            count=batch.Length;
            if(count==0)return null;
            var taken=new HashSet<string>(managed.Select(e=>e.Path),StringComparer.OrdinalIgnoreCase);
            if(batch.Any(e=>taken.Contains(e.Path)))
                throw new IOException("这批项目中已有受管理的桌面目录。请在原入口上右击调整分组，其他文件可单独添加。");
            var next=Items.ToList();
            var indices=next.Select((e,i)=>new{e.Path,Index=i}).ToDictionary(x=>x.Path,x=>x.Index,StringComparer.OrdinalIgnoreCase);
            foreach(var e in batch)
            {
                int index;
                if(indices.TryGetValue(e.Path,out index))next[index]=e;
                else next.Add(e);
            }
            return next;
        }
        internal void Regroup(Entry item,int group)
        {
            if(group<1||group>4||!Items.Contains(item))throw new ArgumentException();
            var next=Items.ToList();var copy=item.Copy();copy.Group=group;
            next[next.IndexOf(item)]=copy;Commit(next);
        }
        internal void Forget(Entry item)
        {
            if(Items.Contains(item))Commit(Items.Where(candidate=>candidate!=item).ToList());
        }
    }
}
