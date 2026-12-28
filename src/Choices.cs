using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
namespace Deck
{
    // The profile is only an identity + category list. It never grants permission
    // to hide live folders and cannot supply new paths to a lease.
    internal static class Choices
    {
        internal static string FileName(bool demo){return Path.Combine(Store.Data,demo?"体验分组.ini":"桌面分组.ini");}
        internal static List<Entry> Selected(bool demo,List<Entry> all)
        {
            ManualChange.RequireReady();
            string file=FileName(demo);
            if(ManualFiles.Exists(file))
            {
                var picked=new List<Entry>();
                foreach(var line in File.ReadLines(file).Take(2048))
                {
                    string[] v=line.Split(' ');
                    int group,style;
                    if(v.Length!=3||v[0].Length!=40||!Int32.TryParse(v[1],out group)||!Int32.TryParse(v[2],out style)
                       ||group<1||group>4||style<0||style>11)continue;
                    var match=all.FirstOrDefault(e=>e.Id==v[0]);
                    if(match==null||picked.Contains(match))continue;
                    match.Group=group;match.Style=style;picked.Add(match);
                }
                return picked;
            }
            return demo?all.ToList():new List<Entry>();
        }
        internal static byte[] Encode(List<Entry> list)
        {
            string text=String.Join("\r\n",list.Select(e=>e.Id+" "+e.Group+" "+e.Style));
            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();
        }
        internal static void Save(bool demo,List<Entry> list)
        {
            ManualChange.RequireReady();
            string target=FileName(demo);
            ManualFiles.Write(target,Encode(list),ManualFiles.Exists(target));
        }
    }
}
