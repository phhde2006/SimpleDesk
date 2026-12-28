using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Deck
{
    // For a mixed drop the membership file and the library must either both
    // change or both remain unchanged. Only the three known layouts are valid.
    internal static class GroupCommit
    {
        const string Key="分组写入";
        static readonly string Marker=Path.Combine(Store.Data,Key+".bin");
        internal static bool Pending
        {
            get{try{return ManualFiles.Exists(Marker);}catch(IOException){return true;}catch(UnauthorizedAccessException){return true;}}
        }
        internal static void RequireReady()
        {
            if(Pending)throw new IOException("上次分组保存尚未恢复，请先重新读取布局。");
        }
        static string PathFor(string kind)
        {
            if(kind=="plan")return Deployment.PlanFile;
            if(kind=="demo"||kind=="desktop")return Choices.FileName(kind=="demo");
            throw new InvalidDataException("无法识别分组记录。");
        }
        internal static void Recover()
        {
            if(!ManualFiles.Exists(Marker))return;
            var v=LocalRecord.Read(Key);
            if(v.Length!=6||v[0]!="groups-1")throw new InvalidDataException("上次分组写入记录不完整，原件已保留。");
            string path=PathFor(v[1]);
            var old=ManualChange.Unpack(v[2]);var next=ManualChange.Unpack(v[3]);
            var oldBook=ManualChange.Unpack(v[4]);var nextBook=ManualChange.Unpack(v[5]);
            if(next==null||nextBook==null)throw new InvalidDataException("分组写入内容不完整。");
            try{ManualChange.Replace(path,next,old);}
            finally{ManualChange.Replace(Library.Pathname,nextBook,oldBook);}
            File.Delete(Marker);
        }
#if DECK_TESTS
        internal static Action TestAfterLayout;
#endif
        internal static void Write(Session s,List<Entry> layout,Library book,List<Entry> items)
        {
            s.EnsureWritable();
            string kind=s.Setup!=null?"plan":s.Demo?"demo":"desktop";
            string path=PathFor(kind);
            var old=ManualFiles.Read(path);var oldBook=ManualFiles.Read(Library.Pathname);
            var next=s.Setup!=null?s.Setup.Encode(layout,s.Setup.DockOff):Choices.Encode(layout);
            var nextBook=book.Encode(items);
            LocalRecord.Write(Key,new[]{"groups-1",kind,ManualChange.Pack(old),ManualChange.Pack(next),
                ManualChange.Pack(oldBook),ManualChange.Pack(nextBook)});
            try
            {
                ManualChange.Replace(path,old,next);
#if DECK_TESTS
                if(TestAfterLayout!=null)TestAfterLayout();
#endif
                ManualChange.Replace(Library.Pathname,oldBook,nextBook);
                File.Delete(Marker);
            }
            catch{Recover();throw;}
            if(s.Setup!=null)s.Setup.Accept(layout,s.Setup.DockOff);
            book.Accept(items);
        }
    }

    internal sealed partial class Session
    {
        internal void EnsureWritable()
        {
            if(Blocked)throw new IOException("存档尚未读完，已暂停保存。请在右键菜单重新读取布局。");
            ManualChange.RequireReady();GroupCommit.RequireReady();
        }
        void SaveLayout(List<Entry> layout)
        {
            EnsureWritable();
            if(Setup==null)Choices.Save(Demo,layout);
            else Setup.Save(layout);
        }
        internal void SaveGroups(){SaveLayout(Entries);}
        internal void Regroup(Entry[] chosen,int group,Library book=null,List<Entry> items=null)
        {
            EnsureWritable();
            if(group<1||group>4||chosen.Any(e=>!Entries.Contains(e)))throw new ArgumentException("请重新选择分组。");
            if(chosen.Length==0){if(items!=null)book.Commit(items);return;}
            var layout=Entries.Select(e=>{var copy=e.Copy();if(chosen.Contains(e))copy.Group=group;return copy;}).ToList();
            if(items==null)SaveLayout(layout);
            else GroupCommit.Write(this,layout,book,items);
            foreach(var e in chosen)e.Group=group;
        }
        internal int AddToGroup(int group,string[] paths,Library book)
        {
            EnsureWritable();
            var indexed=paths.Select(LocalRecord.Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var chosen=Entries.Where(e=>indexed.Contains(e.Path,StringComparer.OrdinalIgnoreCase)).ToArray();
            if(chosen.Any(e=>!e.Valid()))throw new IOException("原目录已更改，请先到“管理文件夹”重新确认。");
            int n;
            var items=book.Prepare(indexed.Except(chosen.Select(e=>e.Path),StringComparer.OrdinalIgnoreCase),group,Entries,out n);
            Regroup(chosen,group,book,items);
            return n+chosen.Length;
        }
    }
}
