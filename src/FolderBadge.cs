using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

namespace Deck
{
    internal static class FolderBadge
    {
        const string Key="快捷方式图标",Ini="desktop.ini",Icon="SimpleDesk.StackPages.ico";
        static readonly string Journal=Path.Combine(Store.Data,Key+".bin");
        static readonly Lazy<byte[]> Image=new Lazy<byte[]>(BuildIcon);
        static readonly object Gate=new object();

        static byte[] BuildIcon()
        {
            var source=new BitmapImage();
            using(var input=typeof(FolderBadge).Assembly.GetManifestResourceStream("Deck.StackPages.png"))
            {
                if(input==null)throw new InvalidDataException("缺少快捷方式原图。");
                source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;
                source.DecodePixelWidth=256;source.StreamSource=input;source.EndInit();source.Freeze();
            }
            int[] sizes={16,20,24,32,40,48,64,96,128,256};
            using(var buffer=new MemoryStream())
            using(var writer=new BinaryWriter(buffer))
            {
                writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
                int offset=6+16*sizes.Length;
                foreach(int size in sizes)
                {
                    BitmapSource image=source;
                    if(size!=256)image=new TransformedBitmap(source,new ScaleTransform(size/256.0,size/256.0));
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
                    long entry=buffer.Position;buffer.Position=offset;png.Save(buffer);
                    int next=(int)buffer.Position;buffer.Position=entry;
                    byte side=(byte)(size%256);
                    writer.Write(side);writer.Write(side);writer.Write((ushort)0);
                    writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(next-offset);writer.Write(offset);
                    offset=next;
                }
                return buffer.ToArray();
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct Info
        {
            internal uint Attr,CreatedLo,CreatedHi,AccessLo,AccessHi,WriteLo,WriteHi,Vol,SizeHi,SizeLo,Links,IndexHi,IndexLo;
            internal string Id {get{return String.Format("{0:X8}{1:X8}{2:X8}{3:X8}{4:X8}",Vol,IndexHi,IndexLo,CreatedHi,CreatedLo);}}
        }
        [StructLayout(LayoutKind.Sequential)] struct Basic
        {
            internal long Creation,Access,Write,Change;
            internal uint Attr;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr sa,uint mode,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle file,out Info info);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file,int type,ref Basic info,int size);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file,int type,ref byte info,int size);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern void SHChangeNotify(int action,uint flags,string path,IntPtr other);

        static Info Read(SafeFileHandle handle)
        {
            Info result;
            if(!GetFileInformationByHandle(handle,out result))throw new Win32Exception();
            return result;
        }
        static bool OrdinaryDirectory(string path)
        {
            // Access errors must keep recovery pending. A missing or replaced directory is safe to skip.
            try{return (File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==FileAttributes.Directory;}
            catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            return false;
        }
        static SafeFileHandle Hold(string folder)
        {
            // Hold the original directory without delete sharing through the entire transition.
            var handle=CreateFile(folder,0x180,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
            if(handle.IsInvalid)throw new Win32Exception();
            try{Store.Local(folder);return handle;}catch{handle.Dispose();throw;}
        }
        static void ReadOnly(SafeFileHandle folder,bool value)
        {
            uint old=Read(folder).Attr;
            if(((old&1)!=0)==value)return;
            var basic=new Basic{Attr=(old&~(1u|16u|128u))|(value?1u:0u)};
            if(basic.Attr==0)basic.Attr=128;
            if(!SetFileInformationByHandle(folder,0,ref basic,Marshal.SizeOf(typeof(Basic))))throw new Win32Exception();
            if(((Read(folder).Attr&1)!=0)!=value)throw new IOException("无法设置快捷方式文件夹图标。");
        }
        static void Disposition(SafeFileHandle handle,bool delete)
        {
            byte value=(byte)(delete?1:0);
            if(!SetFileInformationByHandle(handle,4,ref value,1))throw new Win32Exception();
        }
        static FileStream Stage(string path,byte[] data)
        {
            // CREATE_NEW only. Uncommitted helpers are delete-pending until the recovery record is durable.
            var handle=CreateFile(path,0xC0010000,0,IntPtr.Zero,1,6,IntPtr.Zero);
            if(handle.IsInvalid)throw new Win32Exception();
            FileStream stream=null;
            try
            {
                Disposition(handle,true);
                stream=new FileStream(handle,FileAccess.ReadWrite);
                stream.Write(data,0,data.Length);stream.Flush(true);
                return stream;
            }
            catch{if(stream!=null)stream.Dispose();else handle.Dispose();throw;}
        }
        static string Stamp(FileStream stream)
        {
            var info=Read(stream.SafeFileHandle);
            // NTFS omits a delete-pending name from its link count while staging.
            if((info.Attr&0x411)!=0||(!stream.CanWrite&&info.Links!=1)||stream.Length>2*1024*1024)return null;
            if(!Folder.SingleStream(stream.SafeFileHandle))return null;
            stream.Position=0;
            using(var sha=SHA256.Create())return info.Id+":"+Convert.ToBase64String(sha.ComputeHash(stream));
        }
        static bool Remove(string path,string stamp)
        {
            // No delete by pathname after a separate check. Read and remove through one locked handle.
            using(var handle=CreateFile(path,0x80010000,1,IntPtr.Zero,3,0x00200000,IntPtr.Zero))
            {
                if(handle.IsInvalid)
                {
                    int error=Marshal.GetLastWin32Error();
                    if(error==2||error==3)return true;
                    if(Directory.Exists(path))return false;
                    throw new Win32Exception(error);
                }
                using(var stream=new FileStream(handle,FileAccess.Read))
                {
                    if(Stamp(stream)!=stamp)return false;
                    Disposition(handle,true);return true;
                }
            }
        }
        static void Notify(string folder)
        {
            if(!LaunchScope.Isolated)SHChangeNotify(0x2000,5u|0x2000u,folder,IntPtr.Zero);
        }
        internal static void Apply(string folder)
        {
            lock(Gate)
            {
                folder=LocalRecord.Normalize(folder);
                if(File.Exists(Journal)||!OrdinaryDirectory(folder))return;
                string ini=Store.Child(folder,Ini),icon=Store.Child(folder,Icon);
                if(File.Exists(ini)||Directory.Exists(ini)||File.Exists(icon)||Directory.Exists(icon))return;
                bool recorded=false;
                try
                {
                    using(var dir=Hold(folder))
                    using(var image=Stage(icon,Image.Value))
                    using(var settings=Stage(ini,Encoding.Unicode.GetBytes("\uFEFF[.ShellClassInfo]\r\nIconResource="+Icon+",0\r\n")))
                    {
                        var info=Read(dir);
                        string a=Stamp(settings),b=Stamp(image);
                        if(a==null||b==null)throw new IOException("无法验证快捷方式图标文件。");
                        LocalRecord.Write(Key,new[]{"badge-1",folder,info.Id,(info.Attr&1)==0?"added":"kept",a,b});
                        recorded=true;
                        Disposition(image.SafeFileHandle,false);Disposition(settings.SafeFileHandle,false);
                        ReadOnly(dir,true);
                    }
                }
                catch{if(recorded)Undo(folder);throw;}
                Notify(folder);
            }
        }
        static string[] Receipt()
        {
            var v=LocalRecord.Read(Key);
            if(v.Length!=6||v[0]!="badge-1"||!LocalRecord.LocalPath(v[1])||v[2].Length!=40||
               (v[3]!="added"&&v[3]!="kept")||v[4].Length!=85||v[5].Length!=85)
                throw new InvalidDataException("快捷方式图标恢复记录异常，已保留原件。");
            return v;
        }
        internal static void ValidateReceipt(){lock(Gate){if(ManualFiles.Exists(Journal))Receipt();}}
        internal static void Undo(string folder)
        {
            lock(Gate)
            {
                if(!File.Exists(Journal))return;
                var v=Receipt();
                folder=LocalRecord.Normalize(folder);
                if(!Store.Same(v[1],folder))return;
                if(OrdinaryDirectory(folder))
                using(var dir=Hold(folder))
                {
                    // Keep dependencies of an edited or replaced desktop.ini.
                    if(Read(dir).Id==v[2]&&Remove(Store.Child(folder,Ini),v[4]))
                    {
                        Remove(Store.Child(folder,Icon),v[5]);
                        if(v[3]=="added")ReadOnly(dir,false);
                        Notify(folder);
                    }
                }
                File.Delete(Journal);
            }
        }
    }
}
