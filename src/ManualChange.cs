using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Deck
{
    internal static class ManualFiles
    {
        // File.Exists also returns false on access errors. A failed read must
        // never be recorded as "no previous file" in an undo record.
        internal static bool Exists(string path)
        {
            FileAttributes attributes;
            try{attributes=File.GetAttributes(path);}
            catch(FileNotFoundException){return false;}
            catch(DirectoryNotFoundException){return false;}
            if((attributes&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
                throw new IOException("存档路径已变更，已停止写入。\n"+Path.GetFileName(path));
            return true;
        }
        internal static byte[] Read(string path)
        {
            if(!Exists(path))return null;
            if(new FileInfo(path).Length>16*1024*1024)throw new IOException("手动配置文件大小异常，已保留原件。");
            return File.ReadAllBytes(path);
        }
        internal static void CheckWritable(string path)
        {
            using(var file=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}
        }
        internal static void Write(string path,byte[] bytes,bool replace)
        {
            Store.Local(Store.Data);
            string tmp=Path.Combine(Store.Data,Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {f.Write(bytes,0,bytes.Length);f.Flush(true);}
                if(replace)File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }
            finally{try{File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }

    // The v1 profile and .ini remain readable by older builds. The protected
    // undo record is the commit boundary for both files, including their absence.
    internal static class ManualChange
    {
        const string Key="手动切换";
        internal static readonly string Marker=Path.Combine(Store.Data,Key+".bin");
        internal static bool Pending
        {
            get{try{return ManualFiles.Exists(Marker);}catch(IOException){return true;}catch(UnauthorizedAccessException){return true;}}
        }
        internal static void RequireReady()
        {
            if(Pending)throw new IOException("上次切换文件夹尚未恢复，请先重试恢复。");
        }
        internal static string Pack(byte[] data){return data==null?"-":Convert.ToBase64String(data);}
        internal static byte[] Unpack(string value){return value=="-"?null:Convert.FromBase64String(value);}
        static bool Same(byte[] a,byte[] b){return a==b||(a!=null&&b!=null&&a.SequenceEqual(b));}
        internal static void Replace(string path,byte[] expected,byte[] target)
        {
            var current=ManualFiles.Read(path);
            if(Same(current,target))return;
            if(!Same(current,expected))throw new IOException("切换期间存档已被修改，已保留原件。\n"+Path.GetFileName(path));
            if(target==null)File.Delete(path);
            else ManualFiles.Write(path,target,current!=null);
        }
        internal static void Recover()
        {
            if(!ManualFiles.Exists(Marker))return;
            Store.Local(Store.Data);
            string[] data=LocalRecord.Read(Key);
            if(data.Length!=6||data[0]!="manual-1"||(data[1]!="demo"&&data[1]!="desktop"))
                throw new IOException("手动切换记录异常，请保留本地数据。");
            var oldChoices=Unpack(data[2]);var newChoices=Unpack(data[3]);
            var oldProfile=Unpack(data[4]);var newProfile=Unpack(data[5]);
            if(newChoices==null||newProfile==null)throw new IOException("手动切换记录不完整，已保留原件。");
            // Try both sides even if one is still locked. Already restored
            // bytes are a no-op, so an interrupted rollback is itself retryable.
            try{Replace(Choices.FileName(data[1]=="demo"),newChoices,oldChoices);}
            finally{Replace(Profile.Pathname,newProfile,oldProfile);}
            File.Delete(Marker);
        }
#if DECK_TESTS
        internal static Action<int> TestStep;
#endif
        internal static void Commit(Session s,bool demo,List<Entry> next,bool hide)
        {
            RequireReady();
            if(!s.Lease.Active&&ManualFiles.Exists(Store.Journal))throw new IOException("请先还原上次的目录。");
            var choices=Choices.FileName(demo);
            var oldChoices=ManualFiles.Read(choices);var newChoices=Choices.Encode(next);
            var oldProfile=ManualFiles.Read(Profile.Pathname);var newProfile=Profile.Encode(demo,next,hide);
            LocalRecord.Write(Key,new[]{"manual-1",demo?"demo":"desktop",Pack(oldChoices),Pack(newChoices),Pack(oldProfile),Pack(newProfile)});
            try
            {
                // All file operations precede the lease transition. Failure to
                // replace either file leaves the old directory handles intact.
                Replace(choices,oldChoices,newChoices);
#if DECK_TESTS
                if(TestStep!=null)TestStep(1);
#endif
                Replace(Profile.Pathname,oldProfile,newProfile);
#if DECK_TESTS
                if(TestStep!=null)TestStep(2);
#endif
                s.Lease.Switch(demo,next,hide,delegate
                {
#if DECK_TESTS
                    if(TestStep!=null)TestStep(3);
#endif
                    File.Delete(Marker);
                });
            }
            catch{Recover();throw;}
            s.Demo=demo;s.Entries=next;
        }
    }
}
