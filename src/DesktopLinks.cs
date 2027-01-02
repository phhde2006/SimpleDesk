using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Deck
{
    // Enumerate on demand. Deployment handles the one-time copy separately.
    internal static class DesktopLinks
    {
        internal static string Desktop { get { return Store.Root(false); } }
        internal static string Shared { get { return LaunchScope.Isolated?"":Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory); } }
        static IEnumerable<string> ShortcutFolders(string desktop)
        {
            yield return Path.Combine(desktop,"快捷方式");
            yield return Path.Combine(desktop,"Shortcuts");
        }
        static IEnumerable<string> Sources(string desktop,string shared)
        {
            foreach(var root in new[]{desktop,shared}.Where(LocalRecord.LocalPath).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                yield return root;
                foreach(string folder in ShortcutFolders(root))yield return folder;
            }
        }
        static bool CanBrowse(string path)
        {
            if(!LocalRecord.LocalPath(path)||Store.Same(path.TrimEnd('\\'),Pins.Dir)||!Directory.Exists(path))return false;
            try
            {
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
                // Probe list access even for an empty folder. Directory.Exists alone cannot verify it.
                Directory.EnumerateFileSystemEntries(path).Any();
                return true;
            }
            catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            return false;
        }
        internal static Microsoft.Win32.OpenFileDialog Picker(string title,bool multiselect=false)
        {
            return Picker(title,Desktop,Shared,multiselect);
        }
        internal static Microsoft.Win32.OpenFileDialog Picker(string title,string desktop,string shared,bool multiselect=false)
        {
            string start=LocalRecord.LocalPath(desktop)?ShortcutFolders(desktop).FirstOrDefault(CanBrowse):null;
            if(start==null)start=new[]{desktop,shared}.FirstOrDefault(CanBrowse);
            if(start==null)throw new DirectoryNotFoundException("无法访问桌面，请检查桌面目录和读取权限。");
            // WPF passes InitialDirectory to IFileDialog.SetFolder, overriding the last visited location.
            return new Microsoft.Win32.OpenFileDialog{Title=title,Filter="Windows 快捷方式 (*.lnk)|*.lnk",
                InitialDirectory=start,RestoreDirectory=true,DereferenceLinks=false,CheckFileExists=true,Multiselect=multiselect};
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
        internal static bool IsLink(string path)
        {
            string ext=Path.GetExtension(path);
            return Store.Same(ext,".lnk")||Store.Same(ext,".url");
        }
        static bool VisibleLink(string path)
        {
            return IsLink(path)&&LocalRecord.LocalPath(path)&&
                (File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0;
        }
        internal static string[] Snapshot(string root)
        {
            // Deployment commits a whole source at once. Unlike a best-effort panel read,
            // failed enumeration or missing metadata must leave this root pending.
            Store.Local(root);
            using(var held=new Folder(root,false,false,true))
                return Directory.EnumerateFiles(root,"*",SearchOption.TopDirectoryOnly).Where(VisibleLink)
                    .OrderBy(path=>Path.GetFileNameWithoutExtension(path),StringComparer.CurrentCultureIgnoreCase).ToArray();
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
                            if(!VisibleLink(path)||!seen.Add(path))continue;
                            links.Add(new Pin{Name=Path.GetFileNameWithoutExtension(path),Link=path});
                        }
                        catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                }
                catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
            }
            ShortcutCopies.Deduplicate(links,desktop,shared);
            // Keep equally named links with different arguments accessible. Tooltips show the actual path.
            return links.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        internal static IntPtr BrowserWindow(Pin item,bool fresh)
        {
            if(fresh||!item.Link.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return IntPtr.Zero;
            // Re-read only the selected link. The popup list intentionally contains paths only.
            var pin=Pins.Shortcut(item.Link,false);
            return pin!=null && BrowserWindows.Supports(pin.Target)?pin.FindWindow():IntPtr.Zero;
        }
        internal static void Activate(Pin item,bool fresh)
        {
            var start=Launch(item);
            if(Pin.SwitchTo(BrowserWindow(item,fresh)))return;
            using(var launched=Process.Start(start)){}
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
