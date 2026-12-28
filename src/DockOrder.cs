using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Deck
{
    // Applied on the UI thread, after the shell and manual links have been merged.
    // A saved key can only rank an existing pin. It is never used to launch anything.
    internal sealed class DockOrder
    {
        internal const string Record="底栏顺序";
        const string Version="dock-order-2",Legacy="dock-order-1";
        const string Explorer="slot:explorer",Folder="slot:folder",Priority="slot:priority";
        static readonly string[] Defaults={Explorer,Folder,Priority};
        static readonly StringComparer Comparer=StringComparer.OrdinalIgnoreCase;
        List<string> saved=new List<string>();
        internal bool ReadFailed {get;private set;}
        internal bool Custom {get{return saved.Any(s=>!IsHiddenRow(s));}}
        internal readonly List<Pin> Removed=new List<Pin>();

        internal static bool IsDefault(Pin p){return p.Explorer || p.IsFolder || p.Priority;}
        static string Id(Pin p)
        {
            if(p.Explorer)return Explorer;
            if(p.IsFolder)return Folder;
            if(p.Priority)return Priority;
            if(!String.IsNullOrEmpty(p.AppId))return "app:"+p.AppId;
            if(!String.IsNullOrEmpty(p.Link))return "link:"+p.Link;
            throw new InvalidDataException("无法识别底栏入口，请刷新固定应用。");
        }
        // Rank by the role, but hide only the selected item. A different favorite
        // must be visible when the user picks it in preferences.
        static string HiddenRow(Pin p)
        {
            if(p.Explorer)return "hide:explorer";
            if(p.IsFolder)return p.DesktopGroup?"hide:shortcuts":"hide:folder:"+p.Target;
            if(p.Priority)return "hide:priority:"+p.Link;
            throw new InvalidOperationException("此入口不属于默认区。");
        }
        static bool IsHiddenRow(string s)
        {
            return s=="hide:explorer"||s=="hide:shortcuts"||
                (s.StartsWith("hide:folder:",StringComparison.Ordinal)&&s.Length>12)||
                (s.StartsWith("hide:priority:",StringComparison.Ordinal)&&s.Length>14);
        }
        // The first trial stored only the applications after the divider. Supply
        // its implicit defaults without rewriting that record during upgrade.
        List<string> Ranked()
        {
            return Defaults.Except(saved,Comparer).Concat(saved.Where(s=>!IsHiddenRow(s))).ToList();
        }
        static List<string> Read()
        {
            var rows=LocalRecord.Read(Record);
            if(rows.Length==0)return new List<string>();
            if(rows[0]!=Version&&rows[0]!=Legacy)throw new InvalidDataException();
            var ids=rows.Skip(1).ToList();
            if(ids.Any(s=>!(s.StartsWith("link:",StringComparison.Ordinal)&&s.Length>5 ||
                            s.StartsWith("app:",StringComparison.Ordinal)&&s.Length>4 ||
                            rows[0]==Version&&(Defaults.Contains(s)||IsHiddenRow(s))) || s.Any(Char.IsControl)) ||
               ids.Distinct(Comparer).Count()!=ids.Count)throw new InvalidDataException();
            return ids;
        }
        internal List<Pin> Arrange(List<Pin> pins)
        {
            try{saved=Read();ReadFailed=false;}
            catch{ReadFailed=true;} // Use the last complete snapshot until the retry succeeds.
            Removed.Clear();
            if(saved.Count==0)return pins;
            var hidden=new HashSet<string>(saved.Where(IsHiddenRow),Comparer);
            Removed.AddRange(pins.Where(p=>IsDefault(p)&&hidden.Contains(HiddenRow(p))));
            if(Removed.Count>0)pins=pins.Where(p=>!Removed.Contains(p)).ToList();
            if(!Custom)return pins;
            var ordered=Ranked();
            var ranks=new Dictionary<string,int>(Comparer);
            for(int i=0;i<ordered.Count;i++)ranks.Add(ordered[i],i);
            // OrderBy is stable, so new apps keep their shell / selection order at the end.
            return pins.OrderBy(delegate(Pin pin){
                int rank;
                return ranks.TryGetValue(Id(pin),out rank)?rank:Int32.MaxValue;
            }).ToList();
        }
        void Save(List<string> next)
        {
            try
            {
                if(!Read().SequenceEqual(saved,Comparer))throw new IOException();
            }
            catch(Exception ex)
            {
                ReadFailed=true;
                throw new IOException("无法确认原底栏顺序，已保留原记录。请重新读取布局后再试。",ex);
            }
            LocalRecord.Write(Record,new[]{Version}.Concat(next));
            saved=next;ReadFailed=false;
        }
        internal void SetHidden(Pin pin,bool hide)
        {
            var row=HiddenRow(pin);
            var next=saved.Where(s=>!Comparer.Equals(s,row)).ToList();
            if(hide)next.Add(row);
            Save(next);
        }
        internal void Reset(){Save(saved.Where(IsHiddenRow).ToList());}
        internal List<Pin> Move(List<Pin> pins,int from,int to)
        {
            if(from<0||from>=pins.Count||to<0||to>=pins.Count||from==to)return pins;
            var visible=pins.Select(Id).ToList();
            var live=new HashSet<string>(visible,Comparer);
            if(live.Count!=visible.Count)throw new IOException("底栏中有重复入口，请刷新固定应用。");
            // Keep temporarily offline links in their relative order. Bound stale history
            // without ever limiting the number of visible taskbar shortcuts.
            int spare=1024;
            var next=Ranked().Where(s=>Defaults.Contains(s)||live.Contains(s)||spare-- > 0).ToList();
            next.AddRange(visible.Except(next,Comparer).ToArray());
            string source=visible[from],dest=visible[to];
            next.RemoveAt(next.FindIndex(s=>Comparer.Equals(s,source)));
            int anchor=next.FindIndex(s=>Comparer.Equals(s,dest));
            next.Insert(anchor+(to>from?1:0),source);
            next.AddRange(saved.Where(IsHiddenRow));
            Save(next);
            var result=new List<Pin>(pins);
            result.RemoveAt(from);result.Insert(to,pins[from]);
            return result;
        }
    }
}
