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
        internal Folder(string path, bool write,bool canDelete=false)
        {
            handle=CreateFile(path, canDelete?0x10080u:write ? 0x180u : 0x80u, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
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
        internal void SetBits(uint bits)
        {
            uint old=Read().Attr;
            if((old & Mask)==bits) return;
            if(bits!=0 && bits!=Mask) throw new InvalidOperationException();
            var data=new Basic();
            // Leave timestamps alone and preserve other writable flags.
            data.Attr=(old & (1u|32u|256u|4096u|8192u)) | bits;
            if(data.Attr==0) data.Attr=128;
            if(!SetFileInformationByHandle(handle,0,ref data,Marshal.SizeOf(typeof(Basic)))) throw new Win32Exception();
            if((Read().Attr & Mask)!=bits) throw new IOException("目录属性写入后校验失败。");
            try { SHChangeNotify(0x800, 5u|0x2000u, CurrentPath, IntPtr.Zero); } catch { }
        }
        public void Dispose() {handle.Dispose();}
    }

    internal static class Store
    {
        internal static readonly string Home=AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        internal static readonly string Demo=Path.Combine(Home,"体验区");
        internal static readonly string Data=Path.Combine(Home,"本地数据");
        internal static readonly string Journal=Path.Combine(Data,"恢复记录.bin");
        internal static readonly string Key=MakeKey();
        internal static readonly string[] Defaults={"","收件箱","课程","项目","资料"};
        internal static readonly string[] Groups=(string[])Defaults.Clone();
        internal static readonly string[] Names={"待分类","本周下载","截图","课堂讲义","阅读笔记","练习题","小组讨论","课程设计","星图工作室","Waveform","参考文献","图例库"};
        internal static int Category(int index){return index<3?1:index<8?2:index<10?3:4;}
        // Persisted v1 storage and single-instance protocol. Keep this identifier across product renames.
        static string MakeKey()
        {
            using(var sha=SHA256.Create()) return "DieFang."+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Home.ToUpperInvariant()))).Replace("-","").Substring(0,24);
        }
        internal static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static string Root(bool demo)
        {
            if(demo) return Demo;
#if DECK_TESTS
            return Path.Combine(Home,"模拟桌面");
#else
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
#endif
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
            Directory.CreateDirectory(Data);
            Local(Data);
        }
        internal static void Fresh(string path,string text)
        {
            using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var w=new StreamWriter(f,new UTF8Encoding(true))) {w.Write(text); w.Flush();f.Flush(true);}
        }
        internal static void Seed()
        {
            if(Directory.Exists(Demo)) { Local(Demo); return; }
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
                    if(Same(path,Home)||Home.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)||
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

        // A journal contains only immediate child names and stable file identities.
        // Protect it for this Windows account and bind it to this installation.
        internal static void Save(string text)
        {
            byte[] blob=ProtectedData.Protect(Encoding.UTF8.GetBytes(text),Encoding.UTF8.GetBytes(Key),DataProtectionScope.CurrentUser);
            string tmp=Path.Combine(Data,Guid.NewGuid().ToString("N")+".tmp");
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {f.Write(blob,0,blob.Length); f.Flush(true);}
            File.Move(tmp,Journal);
        }
        internal static string Load()
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Journal),Encoding.UTF8.GetBytes(Key),DataProtectionScope.CurrentUser));
        }
        internal static void Recover()
        {
            if(!File.Exists(Journal)) return;
            string[] lines=Load().Split('\n');
            if(lines.Length<2 || (lines[0]!="demo" && lines[0]!="desktop")) throw new IOException("恢复记录不能识别。");
            string root=Root(lines[0]=="demo");
            Local(root);
            var failed=new List<string>();
            foreach(var row in lines.Skip(1))
            {
                string[] col=row.Split('\t');
                if(col.Length!=2 || col[0].Length!=40) throw new IOException("恢复记录不完整。");
                try
                {
                    string preferred=Child(root,col[1]);
                    bool done=false;
                    foreach(string p in new[]{preferred}.Concat(Directory.EnumerateDirectories(root)).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        try
                        {
                            using(var f=new Folder(p,false)) if(f.Id!=col[0]) continue;
                            using(var f=new Folder(p,true))
                            {
                                if(f.Id!=col[0]) continue;
                                f.SetBits(0); done=true;break;
                            }
                        } catch(Win32Exception){} catch(IOException){} catch(UnauthorizedAccessException){}
                    }
                    if(!done) failed.Add(col[1]);
                } catch(Exception){failed.Add(col[1]);}
            }
            if(failed.Count>0)throw new IOException("未能安全恢复以下文件夹，已保留记录。请检查是否更名、移出或不可访问。\n"+String.Join("、",failed));
            File.Delete(Journal);
        }
    }

    internal sealed class Lease : IDisposable
    {
        readonly List<Folder> handles=new List<Folder>();
        bool journal;
        internal bool Active {get{return journal;}}
        internal void Apply(bool demo,List<Entry> entries)
        {
            if(journal || File.Exists(Store.Journal)) throw new IOException("请先还原上次的图标。");
            if(entries.Count==0 || entries.Any(e=>e.Linked||e.IsFile)) throw new IOException("只能对已确认的桌面目录应用隐藏。");
            if(Store.SuperHidden) throw new IOException("当前系统会显示受保护的文件，暂时仅提供文件夹入口。");
            string root=Store.Root(demo);
            Store.Local(root);
            var rows=new List<string>{demo?"demo":"desktop"};
            try
            {
                foreach(Entry e in entries)
                {
                    string path=Store.Child(root,e.Name);
                    if(!Store.Same(path,e.Path)||Store.Home.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase)||Store.Same(Store.Home,path))
                        throw new IOException("目标超出可处理的范围。");
                    var f=new Folder(path,true);
                    handles.Add(f);
                    if(f.Id!=e.Id || f.Original!=0 || rows.Any(x=>x.StartsWith(f.Id+"\t"))) throw new IOException("目录身份或原始属性有变，请重新选择。\n"+e.Name);
                    rows.Add(f.Id+"\t"+e.Name);
                }
                Store.Save(String.Join("\n",rows));
                journal=true;
                foreach(var f in handles) f.SetBits(6);
            }
            catch { Restore(); throw; }
        }
        internal void Restore()
        {
            if(journal)
            {
                var errors=new List<string>();
                foreach(var f in handles)
                    try{f.SetBits(0);}catch(Exception e){errors.Add(e.Message);}
                if(errors.Count>0) throw new IOException("部分图标暂未还原，已保留恢复记录。\n"+errors[0]);
                File.Delete(Store.Journal); journal=false;
            }
            foreach(var f in handles) f.Dispose();
            handles.Clear();
        }
        public void Dispose(){Restore();}
    }
}
