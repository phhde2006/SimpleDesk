using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;

namespace Deck
{
    internal static class Profile
    {
        static readonly string Pathname=Path.Combine(Store.Data,"启动选择.bin");
        static readonly byte[] Salt=Encoding.UTF8.GetBytes(Store.Key+".profile2");
        static string[] Read()
        {
            if(!File.Exists(Pathname))return new string[0];
            var raw=ProtectedData.Unprotect(File.ReadAllBytes(Pathname),Salt,DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw).Split('\n');
        }
        static void Write(string text)
        {
            Store.Local(Store.Data);
            var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(text),Salt,DataProtectionScope.CurrentUser);
            var tmp=Path.Combine(Store.Data,Guid.NewGuid().ToString("N")+".tmp");
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
            if(File.Exists(Pathname))File.Replace(tmp,Pathname,null);else File.Move(tmp,Pathname);
        }
        internal static void Save(bool demo,List<Entry> entries,bool hidden)
        {
            if(demo){Write(hidden?"demo":"demo-links");return;}
            if(entries.Count==0){Write("links");return;}
            Write((hidden?"hidden":"links")+"\n"+String.Join("\n",entries.Select(e=>e.Id)));
        }
        internal static void Disarm()
        {
            var lines=Read();
            if(lines.Length>1 && lines[0]=="hidden"){lines[0]="links";Write(String.Join("\n",lines));}
            else if(lines.Length==1 && lines[0]=="demo") Write("demo-links");
        }
        internal static bool Exists {get{return File.Exists(Pathname);}}
        internal static bool HasDemo()
        {
            try{var lines=Read();return lines.Length==1 && (lines[0]=="demo"||lines[0]=="demo-links");}
            catch{return false;}
        }
        internal static bool Load(Session session)
        {
            var data=Read();
            if(data.Length==0)return session.Demo;
            if(data[0]=="demo"||data[0]=="demo-links")return data[0]=="demo";
            if(data.Length==1 && data[0]=="links"){session.Demo=false;session.Entries.Clear();return false;}
            if(data.Length<2||!(data[0]=="hidden"||data[0]=="links"))throw new IOException("启动选择无效，未收纳桌面目录。");
            var ids=data.Skip(1).ToArray();
            var available=Store.Scan(false);
            var selected=Choices.Selected(false,available);
            var exact=ids.Distinct().Count()==ids.Length && selected.Count==ids.Length && selected.Select(x=>x.Id).SequenceEqual(ids);
            session.Entries=selected.Where(e=>ids.Contains(e.Id)).ToList();
            session.Demo=false;
            if(!exact)session.Warning="上次选中的部分目录已更改，本次只显示匹配的入口。请在“管理文件夹”核对后再应用。";
            return exact && data[0]=="hidden";
        }
    }
    internal enum FanShape { Half, Crescent, Folding }
    internal enum DockFinish { Line, Clear, Frosted }
    internal sealed class Preferences
    {
        internal int Material;
        internal bool NoDock;
        internal FanShape Shape=FanShape.Crescent;
        internal DockFinish Finish=DockFinish.Clear;
        internal bool Motion=true;
        internal bool Crescent {get{return Shape==FanShape.Crescent;}}
        internal bool Borderless {get{return Finish==DockFinish.Clear;}}
        internal bool Animate { get{return Motion && System.Windows.SystemParameters.ClientAreaAnimation;} }
        readonly string path=Path.Combine(Store.Data,"界面.ini");
        internal void Load()
        {
            try
            {
                var a=File.ReadAllLines(path);
                int m=int.Parse(a[0],CultureInfo.InvariantCulture);
                if(m>=0&&m<=2)Material=m;
                NoDock=a[1]=="off";
                if(a.Length>2)Shape=a[2]=="A"?FanShape.Half:a[2]=="C"?FanShape.Folding:FanShape.Crescent;
                if(a.Length>3)Finish=a[3]=="line"?DockFinish.Line:a[3]=="frost"?DockFinish.Frosted:DockFinish.Clear;
                if(a.Length>4)Motion=a[4]!="still";
            }catch{}
        }
        internal void Save()
        {
            Store.Local(Store.Data);
            var tmp=Path.Combine(Store.Data,Guid.NewGuid().ToString("N")+".tmp");
            Store.Fresh(tmp,Material.ToString(CultureInfo.InvariantCulture)+"\r\n"+(NoDock?"off":"on")+"\r\n"+(Shape==FanShape.Folding?"C":Crescent?"B":"A")+"\r\n"+(Finish==DockFinish.Frosted?"frost":Borderless?"clear":"line")+"\r\n"+(Motion?"motion":"still"));
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }
    }
}
