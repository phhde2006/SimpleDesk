using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Deck
{
    internal sealed class Entry
    {
        internal string Name, Path, Id;
        internal int Group, Style;
        internal bool IsFile,Linked;
        internal Entry Copy() { return (Entry)MemberwiseClone(); }
        internal bool Valid()
        {
            try {
                if(IsFile)return Linked && File.Exists(Path);
                using(var h = new Folder(Path, false)) return h.Id == Id;
            }
            catch { return false; }
        }
    }

    // Hold a directory handle, not a pathname, across the entire lease.
    // FILE_SHARE_DELETE permits renames. A replacement cannot inherit the lease.
    internal sealed class Folder : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Info
        {
            public uint Attr, CreatedLo, CreatedHi, AccessLo, AccessHi, WriteLo, WriteHi;
            public uint Vol, SizeHi, SizeLo, Links, IndexHi, IndexLo;
        }
        [StructLayout(LayoutKind.Sequential)] struct Basic
        {
            public long CreationTime, LastAccessTime, LastWriteTime, ChangeTime;
            public uint Attr;
        }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern SafeFileHandle CreateFile(string file, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle f, out Info info);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file,int type,[Out] byte[] info,int size);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle f, int type, ref Basic info, int size);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle f, int type, ref byte info, int size);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, int size, uint flags);
        [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
        static extern void SHChangeNotify(int action, uint flags, string path, IntPtr unused);

        const uint Mask = 2 | 4;
        readonly SafeFileHandle handle;
        internal readonly string Id;
        internal readonly uint Original;
        internal string CurrentPath
        {
            get
            {
                var s = new StringBuilder(1024);
                uint n = GetFinalPathNameByHandle(handle, s, s.Capacity, 0);
                if(n == 0 || n >= s.Capacity || !s.ToString().StartsWith(@"\\?\")) throw new IOException("无法确认文件夹的本地路径。");
                return s.ToString().Substring(4);
            }
        }
        Info Read()
        {
            Info v;
            if(!GetFileInformationByHandle(handle, out v)) throw new Win32Exception();
            if((v.Attr & 0x410) != 0x10) throw new IOException("跳过链接、重解析点和普通文件。");
            return v;
        }
        internal Folder(string path, bool write,bool canDelete=false,bool preventRename=false)
        {
            handle=CreateFile(path, canDelete?0x10080u:write ? 0x180u : 0x80u, preventRename?3u:7u, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            if(handle.IsInvalid) throw new Win32Exception();
            try
            {
                var v=Read();
                if(!String.Equals(CurrentPath,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase))
                    throw new IOException("路径包含重定向，未处理。");
                Id=String.Format("{0:X8}{1:X8}{2:X8}{3:X8}{4:X8}",v.Vol,v.IndexHi,v.IndexLo,v.CreatedHi,v.CreatedLo);
                Original=v.Attr & Mask;
            }
            catch { handle.Dispose(); throw; }
        }
        // Keep the selected desktop file in place through the library commit.
        // Attribute-only handles bypass Windows sharing checks. Request read access
        // to reject active writers, without reading data or following a replaced link.
        internal static SafeFileHandle HoldDesktopFile(LooseFile item)
        {
            var h=CreateFile(item.Path,0x81u,1,IntPtr.Zero,3,0x00300000,IntPtr.Zero);
            if(h.IsInvalid)throw new IOException("文件不可访问或正在写入，请刷新后重试。\n"+item.Name);
            try
            {
                Info v;
                if(!GetFileInformationByHandle(h,out v)||!LooseFile.Eligible(item.Name,(FileAttributes)v.Attr)||
                    ((long)v.CreatedHi<<32|v.CreatedLo)!=item.Created||((long)v.WriteHi<<32|v.WriteLo)!=item.Modified||
                    ((long)v.SizeHi<<32|v.SizeLo)!=item.Bytes)
                    throw new IOException("文件已经变化，请刷新后重新选择。\n"+item.Name);
                return h;
            }
            catch{h.Dispose();throw;}
        }
        // Read the identity and contents from the same regular file. Do not follow a substituted link.
        internal static FileStream OpenLink(string path,bool remove,out string stamp)
        {
            var h=CreateFile(path,remove?0x80010000u:0x80000000u,1,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
            if(h.IsInvalid)throw new Win32Exception();
            try
            {
                Info v;
                if(!GetFileInformationByHandle(h,out v))throw new Win32Exception();
                if((v.Attr&0x416)!=0||(remove&&v.Links!=1))throw new IOException("快捷方式已变更。");
                stamp=String.Format("{0:X8}{1:X8}{2:X8}{3:X8}{4:X8}{5:X8}{6:X8}{7:X8}",
                    v.Vol,v.IndexHi,v.IndexLo,v.CreatedHi,v.CreatedLo,v.WriteHi,v.WriteLo,v.Attr);
                return new FileStream(h,FileAccess.Read);
            }
            catch{h.Dispose();throw;}
        }
        internal static bool SingleStream(SafeFileHandle handle)
        {
            // Extra NTFS streams may contain user data. Keep the file if in doubt.
            var streams=new byte[64];
            return GetFileInformationByHandleEx(handle,7,streams,streams.Length)&&
                BitConverter.ToInt32(streams,0)==0&&BitConverter.ToInt32(streams,4)==14&&
                Encoding.Unicode.GetString(streams,24,14)=="::$DATA";
        }
        internal static void RemoveCopy(FileStream copy)
        {
            if(!SingleStream(copy.SafeFileHandle))return;
            byte remove=1;
            if(!SetFileInformationByHandle(copy.SafeFileHandle,4,ref remove,1))throw new Win32Exception();
        }
        internal static void RemoveIfEmpty(string path,string expected)
        {
            if(!Directory.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
            using(var check=new Folder(path,false))if(check.Id!=expected||Directory.EnumerateFileSystemEntries(path).Any())return;
            using(var folder=new Folder(path,false,true))
            {
                if(folder.Id!=expected||!Store.Same(folder.CurrentPath,path))return;
                byte remove=1;
                // FileDispositionInfo refuses non-empty directories even if another process
                // saved something between enumeration and this call.
                if(!SetFileInformationByHandle(folder.handle,4,ref remove,1))
                {
                    int error=Marshal.GetLastWin32Error();
                    if(error!=145)throw new Win32Exception(error);
                }
            }
        }
        internal bool SetBits(uint bits)
        {
            uint old=Read().Attr;
            if((old & Mask)==bits)return false;
            if(bits!=0 && bits!=Mask) throw new InvalidOperationException();
            // We only ever set the pair together. A single bit is a later user change.
            if(bits==0 && (old&Mask)!=Mask)return false;
            if(bits==Mask && (old&Mask)!=0)throw new IOException("目录的隐藏或系统属性已更改。");
            var data=new Basic();
            // Leave timestamps alone and preserve other writable flags.
            data.Attr=(old & (1u|32u|256u|4096u|8192u)) | bits;
            if(data.Attr==0) data.Attr=128;
            if(!SetFileInformationByHandle(handle,0,ref data,Marshal.SizeOf(typeof(Basic)))) throw new Win32Exception();
            if((Read().Attr & Mask)!=bits) throw new IOException("目录属性写入后校验失败。");
            try { SHChangeNotify(0x800, 5u|0x2000u, CurrentPath, IntPtr.Zero); } catch { }
            return true;
        }
        public void Dispose() {handle.Dispose();}
    }

    internal static class Store
    {
        internal static readonly string Home=Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        internal static readonly string Account=LaunchScope.AccountDirectory(Home);
        internal static readonly string Data=Path.Combine(Account,"本地数据");
        internal static string Demo {get{return LegacyData.DemoDirectory;}}
        internal static readonly string Journal=Path.Combine(Data,"恢复记录.bin");
        internal static readonly string Key=MakeKey(Account);
        internal static readonly string[] Defaults={"","收件箱","课程","项目","资料"};
        internal static readonly string[] Groups=(string[])Defaults.Clone();
        internal static readonly string[] Names={"待分类","本周下载","截图","课堂讲义","阅读笔记","练习题","小组讨论","课程设计","星图工作室","Waveform","参考文献","图例库"};
        internal static int Category(int index){return index<3?1:index<8?2:index<10?3:4;}
        // V1 used the EXE directory. The same derivation now uses a stable per-user directory.
        internal static string MakeKey(string directory)
        {
            using(var sha=SHA256.Create()) return "DieFang."+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(directory.ToUpperInvariant()))).Replace("-","").Substring(0,24);
        }
        static Store() { }  // Scope is selected by Main before the first store access.
        internal static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static string Root(bool demo)
        {
            if(demo) return Demo;
            if(LaunchScope.Isolated)return Path.Combine(Account,"模拟桌面");
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }
        internal static bool SuperHidden
        {
            get { return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced","ShowSuperHidden",0))==1; }
        }
        internal static void Local(string root)
        {
            if(String.IsNullOrEmpty(root)||root.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(root)).DriveType!=DriveType.Fixed)
                throw new IOException("仅支持本机固定磁盘。");
            using(var h=new Folder(root,false)){}
        }
        internal static string Child(string root,string name)
        {
            if(String.IsNullOrWhiteSpace(name)||name.TrimEnd(' ','.')!=name||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new IOException("文件夹名无效。");
            var path=Path.GetFullPath(Path.Combine(root,name));
            if(!Same(Path.GetDirectoryName(path),root)||path.Length>240) throw new IOException("仅处理指定目录的直接子文件夹。");
            return path;
        }
        internal static void Prepare()
        {
            Local(Home);
            Directory.CreateDirectory(Account);
            Local(Account);
            if(!Directory.Exists(Data))LegacyData.Initialize(Home,Account);
            Local(Data);
            if(LaunchScope.Preview)Directory.CreateDirectory(Root(false));
        }
        internal static void Fresh(string path,string text)
        {
            using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var w=new StreamWriter(f,new UTF8Encoding(true))) {w.Write(text); w.Flush();f.Flush(true);}
        }
        internal static void Seed()
        {
            if(Directory.Exists(Demo)) { Local(Demo); return; }
            if(File.Exists(Journal))throw new IOException("旧体验区仍有待恢复记录，未新建样例。");
            LocalRecord.Archive("示例标识.txt");
            Directory.CreateDirectory(Demo);
            Local(Demo);
            for(int i=0;i<Names.Length;i++)
            {
                string path=Child(Demo,Names[i]);
                Directory.CreateDirectory(path);
                Local(path);
                Fresh(Path.Combine(path,"示例.txt"),"简桌 · "+Names[i]+"\r\n\r\n这是一个独立的测试文件夹。\r\n在简桌里收起或展开时，这份文件的路径保持不变。\r\n");
            }
            Fresh(Path.Combine(Demo,"保留在外的示例.txt"),"这里是简桌的独立体验区。此文件没有加入简桌，始终可见。\r\n在组件菜单选择“还原目录，保留入口”或退出程序，已收纳的示例文件夹就会重新显示。\r\n");
#if DECK_PREVIEW_ONLY
            Fresh(Path.Combine(Demo,"课堂报告.txt"),"选中此文件，归入「课程」。然后从另一个分组尝试「搜全部分组」。");
            Fresh(Path.Combine(Demo,"答辩提纲.txt"),"这个文件只在简桌的独立体验区中。试试多选，再从分组移除入口。");
#endif
            Fresh(Path.Combine(Data,"示例标识.txt"),String.Join("\r\n",ScanSeed()));
        }
        static IEnumerable<string> ScanSeed()
        {
            foreach(var name in Names) using(var f=new Folder(Child(Demo,name),false)) yield return f.Id;
        }
        internal static List<Entry> Scan(bool demo)
        {
            string root=Root(demo);
            Local(root);
            var list=new List<Entry>();
            string[] ids=demo?File.ReadAllLines(Path.Combine(Data,"示例标识.txt")):new string[0];
            var dirs=Directory.GetDirectories(root).Select(x=>Path.GetFileName(x)).OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
            foreach(string name in dirs)
            {
                try
                {
                    string path=Child(root,name);
                    if(ContainsInstallation(path)||
                       Same(path,Data)||(!demo&&Same(path,Demo))) continue;
                    int i=list.Count;
                    using(var f=new Folder(path,false))
                    {
                        if(demo){i=Array.IndexOf(ids,f.Id);if(i<0)continue;}
                        if(f.Original!=0) continue;
                        list.Add(new Entry{Name=name,Path=path,Id=f.Id,Group=demo?Category(i):1,Style=i%12});
                    }
                }
                catch(Win32Exception){} catch(IOException){} catch(UnauthorizedAccessException){}
            }
            return demo?list.OrderBy(e=>e.Style).ToList():list;
        }

        internal static bool ContainsInstallation(string path)
        {
            return Same(path,Home)||Home.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)||
                Same(path,Account)||Account.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase);
        }
        // Recovery covers only immediate children with matching identities, protected for the current account.
        internal static void Save(string text,bool replace=false)
        {
            byte[] blob=ProtectedData.Protect(Encoding.UTF8.GetBytes(text),Encoding.UTF8.GetBytes(Key),DataProtectionScope.CurrentUser);
            ManualFiles.Write(Journal,blob,replace);
        }
        internal static string Load()
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Journal),Encoding.UTF8.GetBytes(Key),DataProtectionScope.CurrentUser));
        }
        internal static void Checkpoint(string source,List<string> pending)
        {
            if(pending.Count==0)File.Delete(Journal);
            else Save(source+"\n"+String.Join("\n",pending),true);
        }
        static bool RestoreFolder(string root,string id,string name)
        {
            string preferred=Child(root,name);
            foreach(string p in new[]{preferred}.Concat(Directory.EnumerateDirectories(root)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    using(var f=new Folder(p,false))
                    {
                        if(f.Id!=id)continue;
                        if(f.Original!=6)return true;
                    }
                    using(var f=new Folder(p,true))
                    {
                        if(f.Id!=id)continue;
                        f.SetBits(0);return true;
                    }
                }catch(Win32Exception){}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return false;
        }
        internal static void Recover()
        {
            if(!ManualFiles.Exists(Journal))return;
            string[] lines=Load().Split('\n');
            if(lines.Length<2 || (lines[0]!="demo" && lines[0]!="desktop"))throw new IOException("恢复记录不能识别。");
            string root=Root(lines[0]=="demo");
            Local(root);
            var pending=lines.Skip(1).ToList();
            var seen=new HashSet<string>();
            foreach(string row in pending)
            {
                string[] col=row.Split('\t');
                if(col.Length!=2 || col[0].Length!=40 || !col[0].All(Uri.IsHexDigit) || !seen.Add(col[0]))
                    throw new IOException("恢复记录不完整。");
                Child(root,col[1]);
            }
            // Validate the full batch first. Persist progress before moving on to
            // another identity so a retry never clears attributes on a completed row.
            ManualFiles.CheckWritable(Journal);
            foreach(string row in lines.Skip(1))
            {
                string[] col=row.Split('\t');
                try{if(!RestoreFolder(root,col[0],col[1]))continue;}
                catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
                pending.Remove(row);
                Checkpoint(lines[0],pending);
            }
            if(pending.Count>0)throw new IOException("以下文件夹仍待还原，请检查是否移出或不可访问。\n"+String.Join("、",pending.Select(row=>row.Substring(41))));
        }
    }

    internal sealed class Lease : IDisposable
    {
        List<Folder> handles=new List<Folder>();
        List<string> rows=new List<string>();
        string source;
        bool journal;
        internal bool Active {get{return journal;}}
        internal void Apply(bool demo,List<Entry> entries)
        {
            if(journal || ManualFiles.Exists(Store.Journal)) throw new IOException("请先还原上次的图标。");
            if(entries.Count==0 || entries.Any(e=>e.Linked||e.IsFile)) throw new IOException("只能对已确认的桌面目录应用隐藏。");
            if(Store.SuperHidden) throw new IOException("当前系统会显示受保护的文件，暂时仅提供文件夹入口。");
            string root=Store.Root(demo);
            Store.Local(root);
            source=demo?"demo":"desktop";
            try
            {
                foreach(Entry e in entries)
                {
                    string path=Store.Child(root,e.Name);
                    if(!Store.Same(path,e.Path)||Store.ContainsInstallation(path))
                        throw new IOException("目标超出可处理的范围。");
                    var f=new Folder(path,true);
                    handles.Add(f);
                    if(f.Id!=e.Id || f.Original!=0 || rows.Any(x=>x.StartsWith(f.Id+"\t"))) throw new IOException("目录身份或原始属性有变，请重新选择。\n"+e.Name);
                    rows.Add(f.Id+"\t"+e.Name);
                }
                Store.Save(source+"\n"+String.Join("\n",rows));
                journal=true;
                foreach(var f in handles) f.SetBits(6);
            }
            catch { Restore(); throw; }
        }
        void Adopt(Lease next)
        {
            foreach(var f in handles)f.Dispose();
            handles=next.handles;rows=next.rows;source=next.source;journal=next.journal;
        }
        internal void Switch(bool demo,List<Entry> entries,bool hide,Action commit)
        {
            // Keep the original handles until commit. A rollback by pathname
            // would lose a renamed directory or act on its replacement.
            var next=new Lease();
            var released=new List<Folder>();
            bool removed=false;
            try
            {
                if(journal)
                {
                    ManualFiles.CheckWritable(Store.Journal);
                    foreach(var f in handles)if(f.SetBits(0))released.Add(f);
                    File.Delete(Store.Journal);removed=true;
                }
                if(hide)next.Apply(demo,entries);
                commit();
            }
            catch
            {
                try{next.Restore();}
                catch{Adopt(next);throw;} // Still owns pending handles and their journal.
                if(removed)
                {
                    try{Store.Save(source+"\n"+String.Join("\n",rows));}
                    catch{Adopt(next);throw;} // Never re-hide without a durable receipt.
                }
                Exception failure=null;
                foreach(var f in released)
                    try{f.SetBits(6);}catch(Exception e){failure=e;}
                if(failure!=null)throw new IOException("部分目录未能重新隐藏，已保留恢复记录。",failure);
                throw;
            }
            Adopt(next);
        }
        internal void Restore()
        {
            if(journal)
            {
                ManualFiles.CheckWritable(Store.Journal);
                var errors=new List<string>();
                for(int i=handles.Count-1;i>=0;i--)
                {
                    try{handles[i].SetBits(0);}
                    catch(Exception e){errors.Add(e.Message);continue;}
                    handles[i].Dispose();handles.RemoveAt(i);rows.RemoveAt(i);
                }
                Store.Checkpoint(source,rows);
                journal=rows.Count>0;
                if(journal)throw new IOException("部分图标暂未还原，已保留恢复记录。\n"+errors[0]);
            }
            foreach(var f in handles) f.Dispose();
            handles.Clear();rows.Clear();
        }
        public void Dispose(){Restore();}
    }
}
