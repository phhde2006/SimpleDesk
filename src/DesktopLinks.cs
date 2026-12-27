using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Deck
{
    // A view of existing links. No staging folder, link copies, registry writes or background scans.
    internal static class DesktopLinks
    {
        internal static string Desktop { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        internal static string Shared { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory); } }
        static IEnumerable<string> Sources(string desktop,string shared)
        {
            foreach(var root in new[]{desktop,shared}.Where(LocalRecord.LocalPath).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                yield return root;
                yield return Path.Combine(root,"快捷方式");
                yield return Path.Combine(root,"Shortcuts");
            }
        }
        internal static Pin Slot(string favorite,string desktop,string shared)
        {
            // A previously selected shortcuts folder also participates in the new view.
            // Preserve other explicitly selected folders as ordinary Explorer shortcuts.
            var roots=Sources(desktop,shared).ToArray();
            var folders=roots.Where(p=>!Store.Same(p,desktop)&&!Store.Same(p,shared)).ToArray();
            if(!String.IsNullOrWhiteSpace(favorite)&&!folders.Any(p=>Store.Same(p,favorite)))
            {
                if(Directory.Exists(favorite))
                    return new Pin{Name=LocalRecord.Title(favorite),IsFolder=true,Target=favorite,Image=Pins.PagesIcon()};
                return null;
            }
            string open=folders.FirstOrDefault(Directory.Exists);
            if(Directory.Exists(favorite))open=favorite;
            if(open==null)open=roots.FirstOrDefault(Directory.Exists);
            return new Pin{Name="快捷方式",IsFolder=true,DesktopGroup=true,Target=open??"",Image=Pins.PagesIcon()};
        }
        static bool IsLink(string path)
        {
            string ext=Path.GetExtension(path);
            return Store.Same(ext,".lnk")||Store.Same(ext,".url");
        }
        internal static List<Pin> Read(string desktop,string shared)
        {
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var links=new List<Pin>();
            foreach(string root in Sources(desktop,shared))
            {
                try
                {
                    if(!Directory.Exists(root))continue;
                    if(!Store.Same(root,desktop)&&!Store.Same(root,shared)&&
                        (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)continue;
                    foreach(string path in Directory.EnumerateFiles(root,"*",SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            if(!IsLink(path)||!LocalRecord.LocalPath(path)||!seen.Add(path))continue;
                            var flags=File.GetAttributes(path);
                            if((flags&(FileAttributes.Directory|FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))!=0)continue;
                            links.Add(new Pin{Name=Path.GetFileNameWithoutExtension(path),Link=path});
                        }
                        catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                }
                catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            }
            // Keep equally named links with different arguments accessible. Tooltips show the original path.
            return links.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        internal static ProcessStartInfo Launch(Pin item)
        {
            if(item==null||!LocalRecord.LocalPath(item.Link)||!IsLink(item.Link)||!File.Exists(item.Link)||
               (File.GetAttributes(item.Link)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("快捷方式已失效，请重新打开列表。");
            // Invoke the original shortcut only on an explicit click. Windows handles any confirmation.
            return new ProcessStartInfo(item.Link){UseShellExecute=true};
        }
    }
}
