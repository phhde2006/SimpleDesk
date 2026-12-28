using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Deck
{
    // Keep the CREATE_NEW handle until ownership has been persisted and the final name
    // acquired. A process exit before publication removes only this handle's file.
    internal static class ShortcutFile
    {
        [StructLayout(LayoutKind.Sequential)] struct Info
        {
            public uint Attr,CreatedLo,CreatedHi,AccessLo,AccessHi,WriteLo,WriteHi,Vol,SizeHi,SizeLo,Links,IndexHi,IndexLo;
            internal string Stamp {get{return String.Format("{0:X8}{1:X8}{2:X8}{3:X8}{4:X8}{5:X8}{6:X8}{7:X8}",
                Vol,IndexHi,IndexLo,CreatedHi,CreatedLo,WriteHi,WriteLo,Attr);}}
        }
        [StructLayout(LayoutKind.Sequential)] struct Basic
        {
            public long Creation,Access,Write,Change;
            public uint Attr;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr sa,uint mode,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle file,out Info info);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file,int type,[Out] byte[] data,int size);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file,int type,ref Basic info,int size);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file,int type,byte[] data,int size);

        internal static void CheckWritable(string path)
        {
            // FILE_ADD_FILE on the directory without touching the user's contents.
            using(var h=CreateFile(path,0x82,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero))
                if(h.IsInvalid)throw new Win32Exception();
        }
        static Info Read(FileStream file)
        {
            Info value;
            if(!GetFileInformationByHandle(file.SafeFileHandle,out value))throw new Win32Exception();
            return value;
        }
        static List<string> Streams(FileStream file)
        {
            var names=new List<string>();
            if(Folder.SingleStream(file.SafeFileHandle))return names;
            // FILE_STREAM_INFO. A failed or truncated enumeration is never equality.
            for(int size=1024;size<=1024*1024;size*=2)
            {
                var data=new byte[size];
                if(!GetFileInformationByHandleEx(file.SafeFileHandle,7,data,size))
                {
                    int error=Marshal.GetLastWin32Error();
                    if(error==122||error==234)continue;
                    throw new Win32Exception(error);
                }
                bool primary=false;
                for(int offset=0;offset<=size-24;)
                {
                    int next=BitConverter.ToInt32(data,offset),length=BitConverter.ToInt32(data,offset+4);
                    if(length<14||length%2!=0||length>size-offset-24)break;
                    string name=Encoding.Unicode.GetString(data,offset+24,length);
                    if(name=="::$DATA")primary=true;
                    else
                    {
                        if(name[0]!=':'||!name.EndsWith(":$DATA",StringComparison.Ordinal)||
                           name.Substring(1,name.Length-7).IndexOfAny(new[]{'\\','/',':','\0'})>=0)break;
                        names.Add(name);
                    }
                    if(next==0&&primary){names.Sort(StringComparer.Ordinal);return names;}
                    if(next<24+length||next>size-offset)break;
                    offset+=next;
                }
                break;
            }
            throw new IOException("无法核对快捷方式的附加数据流。");
        }
        static FileStream NamedStream(string path,string name,bool create)
        {
            var h=CreateFile(@"\\?\"+path+name,create?0x40000000u:0x80000000u,7,IntPtr.Zero,
                create?1u:3u,0x00200000,IntPtr.Zero);
            if(h.IsInvalid)throw new Win32Exception();
            try{return new FileStream(h,create?FileAccess.Write:FileAccess.Read);}
            catch{h.Dispose();throw;}
        }
        internal static string Digest(FileStream file,string path)
        {
            file.Position=0;
            using(var sha=SHA256.Create())
            {
                var body=sha.ComputeHash(file);
                var extra=Streams(file);
                if(extra.Count==0)return Convert.ToBase64String(body); // copies-1 compatibility
                using(var buffer=new MemoryStream())
                using(var output=new BinaryWriter(buffer,Encoding.Unicode))
                {
                    output.Write(body);
                    foreach(string name in extra)
                    using(var input=NamedStream(path,name,false))
                    {
                        output.Write(name);output.Write(sha.ComputeHash(input));
                    }
                    output.Flush();buffer.Position=0;
                    return Convert.ToBase64String(sha.ComputeHash(buffer));
                }
            }
        }
        internal static FileStream Stage(FileStream original,string source,string folder,string digest,out string stamp)
        {
            string path=Path.Combine(folder,".sd-"+Guid.NewGuid().ToString("N")+".tmp");
            var handle=CreateFile(@"\\?\"+path,0xC0010000,0,IntPtr.Zero,1,0x04000000,IntPtr.Zero);
            if(handle.IsInvalid)throw new Win32Exception();
            FileStream file=null;
            try
            {
                file=new FileStream(handle,FileAccess.ReadWrite);
                Info prior=Read(original);
                if((prior.Attr&0x4000)!=0&&(Read(file).Attr&0x4000)==0)
                    throw new IOException("无法在目标目录保留原件的加密属性。");
                original.Position=0;original.CopyTo(file);file.Flush(true);
                foreach(string name in Streams(original))
                using(var input=NamedStream(source,name,false))
                using(var output=NamedStream(path,name,true))
                {
                    input.CopyTo(output);output.Flush(true);
                }
                if(file.Length!=original.Length||Digest(file,path)!=digest)throw new IOException("副本写入后已变更。");
                // Freeze the last-write time before recording the same stamp used by Folder.OpenLink.
                var basic=new Basic{Write=((long)prior.WriteHi<<32)|prior.WriteLo,Attr=prior.Attr&0x2021};
                if(basic.Attr==0)basic.Attr=128;
                if(!SetFileInformationByHandle(handle,0,ref basic,Marshal.SizeOf(typeof(Basic))))throw new Win32Exception();
                stamp=Read(file).Stamp;
                return file;
            }
            catch{if(file!=null)file.Dispose();else handle.Dispose();throw;}
        }
        internal static void Publish(FileStream stage,string target)
        {
            var staged=Read(stage);
            // FILE_RENAME_INFO with ReplaceIfExists=false. Both names are in the held directory.
            byte[] name=Encoding.Unicode.GetBytes(target);
            int start=2*IntPtr.Size;
            var data=new byte[start+4+name.Length+2];
            Buffer.BlockCopy(BitConverter.GetBytes(name.Length),0,data,start,4);
            Buffer.BlockCopy(name,0,data,start+4,name.Length);
            if(!SetFileInformationByHandle(stage.SafeFileHandle,3,data,data.Length))throw new Win32Exception();
#if DECK_TESTS
            if(ShortcutCopies.Checkpoint!=null)ShortcutCopies.Checkpoint("renamed");
#endif
            // NTFS can reuse the creation time of a recently deleted name. Set
            // it back through our still-exclusive handle before releasing the
            // delete-on-close protection. Never relax a later identity check.
            if(Read(stage).Stamp!=staged.Stamp)
            {
                var basic=new Basic{Creation=((long)staged.CreatedHi<<32)|staged.CreatedLo};
                if(!SetFileInformationByHandle(stage.SafeFileHandle,0,ref basic,Marshal.SizeOf(typeof(Basic))))
                    throw new Win32Exception();
                if(Read(stage).Stamp!=staged.Stamp)throw new Win32Exception(13);
            }
            // Only the successfully renamed, receipted file may survive handle closure.
            // FileDispositionInfoEx, FILE_DISPOSITION_ON_CLOSE without FILE_DISPOSITION_DELETE.
            if(!SetFileInformationByHandle(stage.SafeFileHandle,21,BitConverter.GetBytes(8),4))throw new Win32Exception();
        }
    }
}
