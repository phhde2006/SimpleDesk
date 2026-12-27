using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace Deck
{
    // The profile is only an identity + category list. It never grants permission
    // to hide live folders and cannot supply new paths to a lease.
    internal static class Choices
    {
        static string FileName(bool demo){return Path.Combine(Store.Data,demo?"体验分组.ini":"桌面分组.ini");}
        internal static List<Entry> Selected(bool demo,List<Entry> all)
        {
            try
            {
                string file=FileName(demo);
                if(File.Exists(file))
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
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return demo?all.ToList():new List<Entry>();
        }
        internal static void Save(bool demo,List<Entry> list)
        {
            string text=String.Join("\r\n",list.Select(e=>e.Id+" "+e.Group+" "+e.Style));
            try
            {
                Store.Local(Store.Data);
                string temp=Path.Combine(Store.Data,Guid.NewGuid().ToString("N")+".tmp"),target=FileName(demo);
                Store.Fresh(temp,text);
                if(File.Exists(target))File.Replace(temp,target,null);
                else File.Move(temp,target);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
