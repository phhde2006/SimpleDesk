using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Deck
{
    internal sealed class Pin
    {
        internal string Name, Link, Target, AppId, Arguments, IconPath, WorkingDirectory, NamespaceTarget;
        internal string BrowserAppId;
        internal bool IsFolder, IsPmos, Manual, Priority, DesktopGroup, IdentityIncomplete;
        internal BitmapSource Image;
        internal static readonly string Shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
        // The taskbar can pin the Explorer namespace object with no executable path.
        // It is the same built-in slot regardless of the localized display name.
        internal const string ExplorerNamespace="::{52205FD8-5DFB-447D-801A-D0B52F2E83E1}";
        internal bool Explorer
        {
            get{return !IsFolder&&!IdentityIncomplete&&String.IsNullOrWhiteSpace(Arguments)&&
                (Store.Same(Target,Shell)||Store.Same(NamespaceTarget,ExplorerNamespace));}
        }
        internal string TargetIssue
        {
            get
            {
                if(!String.IsNullOrEmpty(NamespaceTarget))return null;
                if(String.IsNullOrWhiteSpace(Target))return "目标无法确认";
                if(Target.StartsWith(@"\\"))return "网络目标未检查";
                if(!Path.IsPathRooted(Target))return "目标无法确认";
                return File.Exists(Target)||Directory.Exists(Target)?null:"目标离线或无法访问";
            }
        }
        internal bool Equivalent(Pin p)
        {
            if(IsFolder && p.IsFolder || Explorer && p.Explorer)return true;
            if(Link!=null && Store.Same(Link,p.Link))return true;
            if(AppId!=null||p.AppId!=null)return Store.Same(AppId,p.AppId);
            if(IdentityIncomplete||p.IdentityIncomplete)return false;
            return ((!String.IsNullOrEmpty(Target) && Store.Same(Target,p.Target)) ||
                    (!String.IsNullOrEmpty(NamespaceTarget) && Store.Same(NamespaceTarget,p.NamespaceTarget))) &&
                   Store.Same(WorkingDirectory??"",p.WorkingDirectory??"") &&
                   String.Equals(Arguments??"",p.Arguments??"",StringComparison.Ordinal);
        }
        internal ProcessStartInfo StartInfo()
        {
            if(IsFolder)
            {
                if(!Directory.Exists(Target))throw new DirectoryNotFoundException("常用文件夹已不可用，请在“分组与入口”中重新选择。");
                return new ProcessStartInfo(Shell,Personal.Quote(Target)){UseShellExecute=false};
            }
            if(Explorer && (Link==null || !File.Exists(Link)))return new ProcessStartInfo(Shell){UseShellExecute=false};
            if(AppId!=null) return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\"shell:AppsFolder\\"+AppId+"\""){UseShellExecute=false};
            if(!File.Exists(Link))throw new FileNotFoundException("固定项已失效。请右击并刷新应用栏。");
            // ShellExecute the original link to preserve profile, flags and working directory.
            return new ProcessStartInfo(Link){UseShellExecute=true};
        }
        // A process image alone cannot identify a profile. Leave ambiguous
        // activations to the original link, including a plain shortcut sharing
        // its executable with a configured one on a different page.
        internal IntPtr WindowForClick(bool fresh,IEnumerable<Pin> items,Func<IntPtr> lookup)
        {
            if(fresh || IsFolder || IdentityIncomplete)return IntPtr.Zero;
            if(Explorer||AppId!=null)return lookup();
            if(String.IsNullOrWhiteSpace(Target)||!String.IsNullOrEmpty(Arguments))return IntPtr.Zero;
            if(!String.IsNullOrEmpty(WorkingDirectory) && !Store.Same(WorkingDirectory,Path.GetDirectoryName(Target)))return IntPtr.Zero;
            if(items!=null && items.Any(p=>p!=this && Store.Same(Target,p.Target) && !Equivalent(p)))return IntPtr.Zero;
            return lookup();
        }
        internal IntPtr FindWindow(IEnumerable<Pin> items=null,bool fresh=false)
        {
            if(BrowserWindows.Supports(Target))return BrowserWindows.Find(this,fresh);
            return WindowForClick(fresh,items,LookupWindow);
        }
        IntPtr LookupWindow()
        {
            if(!IsPmos && AppId==null && !Explorer && (Store.Same(Target,Shell)||!Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)))return IntPtr.Zero;
            IntPtr result=IntPtr.Zero;
            Win.EnumWindows(delegate(IntPtr h,IntPtr l){
                try
                {
                    if(!Win.UserWindow(h))return true;
                    if(IsPmos){if(!Win.PmosWindow(h))return true;}
                    else if(Explorer){if(Win.Class(h)!="CabinetWClass")return true;}
                    else
                    {
                        uint pid; Win.GetWindowThreadProcessId(h,out pid);
                        if(AppId!=null)
                        {
                            if(!Store.Same(Win.ApplicationId(pid),AppId))return true;
                        }
                        else if(String.IsNullOrEmpty(Target)||!Store.Same(Win.FileName(pid),Target) ||
                            new[]{"wscript.exe","cscript.exe","cmd.exe","python.exe","pythonw.exe","powershell.exe","pwsh.exe","rundll32.exe"}.Contains(Path.GetFileName(Target),StringComparer.OrdinalIgnoreCase))return true;
                    }
                    result=h;return false;
                } catch {return true;}
            },IntPtr.Zero);
            return result;
        }
#if DECK_TESTS
        internal static Func<IntPtr,bool> TestSwitch;
#endif
        internal static bool SwitchTo(IntPtr found)
        {
            if(found==IntPtr.Zero)return false;
#if DECK_TESTS
            if(TestSwitch!=null)return TestSwitch(found);
#endif
            if(Win.IsIconic(found))Win.ShowWindowAsync(found,9);
            // A denied foreground request must not fall through to another launch.
            Win.SetForegroundWindow(found);
            return true;
        }
        internal void Activate(bool newWindow,IEnumerable<Pin> items=null)
        {
            if(SwitchTo(FindWindow(items,newWindow)))return;
            using(var p=Process.Start(StartInfo())){}
        }
    }

    internal static partial class Pins
    {
        [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
        interface ImageApi{[PreserveSig]int GetImage(System.Drawing.Size size,int flags,out IntPtr value);}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string file,IntPtr bind,ref Guid type,[MarshalAs(UnmanagedType.Interface)]out ImageApi item);
        [DllImport("shell32.dll")] static extern int SHGetNameFromIDList(IntPtr item,uint type,out IntPtr result);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file,int index,int width,int height,out IntPtr icon,out uint id,uint count,uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        // Some shell thumbnails include a translucent square around a much
        // smaller icon. Require a detached frame on all four sides.
        internal static bool HasShellFrame(byte[] pixels,int size,int stride)
        {
            if(size<32)return false;
            int last=size-1,mid=size/2;
            for(int i=size/4;i<size-size/4;i++)
            {
                for(int side=0;side<4;side++)
                {
                    int edge=side%2==0?0:last;
                    int offset=(side<2?i*stride+edge*4:edge*stride+i*4)+3;
                    int alpha=pixels[offset];
                    if(alpha<8||alpha>96)return false;
                    int step=(side<2?4:stride)*(edge==0?1:-1);
                    if(pixels[offset+step*(size/12)]!=0||pixels[offset+step*(size/8)]!=0)return false;
                }
            }
            return pixels[mid*stride+mid*4+3]>=192;
        }
        static BitmapSource EmbeddedIcon(string path)
        {
            IntPtr icon=IntPtr.Zero;
            try
            {
                uint id;
                if(PrivateExtractIcons(path,0,96,96,out icon,out id,1,0)!=1||icon==IntPtr.Zero)return null;
                var source=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();return source;
            }
            catch{return null;}
            finally{if(icon!=IntPtr.Zero)DestroyIcon(icon);}
        }
        internal static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        internal static BitmapSource GetIcon(string path)
        {
            if(String.IsNullOrEmpty(path)||path.StartsWith(@"\\"))return null;
            Guid id=typeof(ImageApi).GUID; ImageApi api=null;IntPtr bmp=IntPtr.Zero;
            try
            {
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out api)<0 || api==null)return null;
                if(api.GetImage(new System.Drawing.Size(96,96),5,out bmp)<0 || bmp==IntPtr.Zero)return null;
                using(var raw=System.Drawing.Image.FromHbitmap(bmp))
                {
                    var data=raw.LockBits(new System.Drawing.Rectangle(0,0,raw.Width,raw.Height),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                    try
                    {
                        int stride=Math.Abs(data.Stride);
                        var bytes=new byte[stride*raw.Height]; for(int y=0;y<raw.Height;y++) Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),bytes,y*stride,stride);
                        if(raw.Width==raw.Height && path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) &&
                            LocalRecord.LocalPath(path) && HasShellFrame(bytes,raw.Width,stride))
                        {
                            var original=EmbeddedIcon(path);
                            if(original!=null)return original;
                        }
                        var image=BitmapSource.Create(raw.Width,raw.Height,96,96,PixelFormats.Pbgra32,null,bytes,stride);
                        image.Freeze();return image;
                    }
                    finally{raw.UnlockBits(data);}
                }
            }catch{return null;}
            finally{if(bmp!=IntPtr.Zero)DeleteObject(bmp);if(api!=null)Marshal.ReleaseComObject(api);}
        }
        static string ShellName(IntPtr ptr,uint type)
        {
            IntPtr value;
            if(SHGetNameFromIDList(ptr,type,out value)<0||value==IntPtr.Zero)return "";
            try{return Marshal.PtrToStringUni(value);}finally{Marshal.FreeCoTaskMem(value);}
        }
        internal static Pin Shortcut(string link,bool loadImage=true)
        {
            if(String.IsNullOrEmpty(link)||!Path.IsPathRooted(link)||link.StartsWith(@"\\")||!Store.Same(Path.GetExtension(link),".lnk")||!File.Exists(link))return null;
            var pin=new Pin{Name=Path.GetFileNameWithoutExtension(link),Link=link};
            if(!ReadLink(pin))return null;
            if(Store.Same(pin.Name,"Project Memory OS") || Store.Same(pin.Name,"PMOS") && Store.Same(Path.GetFileName(pin.IconPath),"pmos.ico"))
            {
                pin.Name="PMOS";pin.IsPmos=true;if(loadImage)pin.Image=PlanetIcon();return pin;
            }
            if(pin.Explorer){pin.Name="文件资源管理器";pin.Target=Pin.Shell;}
            // A batch needs identities only. Fetch artwork once when the dock refreshes.
            if(!loadImage)return pin;
            if(pin.IconPath!=null && pin.IconPath.EndsWith(".ico",StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(pin.IconPath) && !pin.IconPath.StartsWith(@"\\"))
                pin.Image=LoadIco(pin.IconPath);
            if(Store.Same(Path.GetFileName(pin.Target),"msedge.exe"))pin.Image=GetIcon(pin.Target)??pin.Image;
            if(pin.Image==null)pin.Image=GetIcon(pin.Target)??GetIcon(link);
            return pin;
        }
        static BitmapSource LoadIco(string path)
        {
            try
            {
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                {
                    if(stream.Length>8388608)return null;
                    var ico=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                    var bmp=ico.Frames.OrderByDescending(f=>f.PixelWidth).First();bmp.Freeze();return bmp;
                }
            }catch{return null;}
        }
        static void AddShortcut(List<Pin> pins,string link)
        {
            if(!Store.Same(Path.GetDirectoryName(link),Dir)||!Store.Same(Path.GetExtension(link),".lnk")||!File.Exists(link)||pins.Any(x=>Store.Same(x.Link,link)))return;
            var p=Shortcut(link);if(p!=null)pins.Add(p);
        }
        internal const string Band=@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";
        internal static List<Pin> ReadTaskbar()
        {
            var pins=new List<Pin>();
            try
            {
                var data=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband","Favorites",null) as byte[];
                if(data!=null && data.Length<1024*1024)
                {
                    for(int i=0;i+5<=data.Length && pins.Count<100;)
                    {
                        int n=BitConverter.ToInt32(data,i+1);
                        if(data[i]!=0 || n<4 || n>data.Length-i-5)break;
                        i+=5;
                        int end=i+n,j=i;
                        while(j+2<=end)
                        {
                            int length=BitConverter.ToUInt16(data,j);
                            if(length==0)break;
                            if(length<3||length>end-j){j=end;break;}
                            j+=length;
                        }
                        if(j+2==end && BitConverter.ToUInt16(data,j)==0)
                        {
                            IntPtr ptr=Marshal.AllocCoTaskMem(n);
                            try
                            {
                                Marshal.Copy(data,i,ptr,n);
                                string link=ShellName(ptr,0x80058000);
                                if(link.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))AddShortcut(pins,link);
                                else
                                {
                                    string item=ShellName(ptr,0x80028000);
                                    var appid=item.Substring(item.LastIndexOf('\\')+1);
                                    if(appid.Contains("!") && appid.Length<260 && appid.All(ch=>Char.IsLetterOrDigit(ch)||"._!-".Contains(ch)))
                                    {
                                        string title=ShellName(ptr,0);
                                        if(String.IsNullOrWhiteSpace(title))title=appid.Split('_')[0];
                                        var image=GetIcon(@"shell:AppsFolder\"+appid);
                                        pins.Add(new Pin{Name=title,AppId=appid,Image=image});
                                    }
                                }
                            }catch{}finally{Marshal.FreeCoTaskMem(ptr);}
                        }
                        i=end;
                    }
                }
            }catch{}
            try{if(Directory.Exists(Dir))
                foreach(string link in Directory.EnumerateFiles(Dir,"*.lnk"))try{AddShortcut(pins,link);}catch{}
            }catch{}
            return pins;
        }
        internal static string Quick {get{return Personal.Load().Favorite;}}
        // Keep both pieces of artwork in the signed-off form even if Windows refreshes its icon cache.
        static readonly Lazy<BitmapSource> pages=new Lazy<BitmapSource>(()=>ReadArtwork("StackPages.png",192));
        static readonly Lazy<BitmapSource> planet=new Lazy<BitmapSource>(()=>ReadArtwork("PmosPlanet.png",256));
        static BitmapSource ReadArtwork(string file,int width)
        {
            using(var stream=typeof(Pins).Assembly.GetManifestResourceStream("Deck."+file))
            {
                if(stream==null)throw new InvalidDataException("缺少内嵌图标 "+file);
                var p=new BitmapImage();
                p.BeginInit();p.CacheOption=BitmapCacheOption.OnLoad;p.DecodePixelWidth=width;p.StreamSource=stream;p.EndInit();p.Freeze();
                return p;
            }
        }
        internal static BitmapSource PagesIcon(){return pages.Value;}
        internal static BitmapSource PlanetIcon(){return planet.Value;}
        internal static List<Pin> Compose(List<Pin> raw,string quick,IEnumerable<string> extras,string priority=null)
        {
            var list=new List<Pin>();
            var explorer=raw.FirstOrDefault(x=>x.Explorer)??new Pin{Name="文件资源管理器",Target=Pin.Shell,Image=GetIcon(Pin.Shell)};
            list.Add(explorer);
            var slot=DesktopLinks.Slot(quick,DesktopLinks.Desktop,DesktopLinks.Shared);
            if(slot!=null)list.Add(slot);
            var favorite=Shortcut(priority);
            if(favorite!=null&&!list.Any(p=>p.Equivalent(favorite))){
                favorite.Priority=true;list.Add(favorite);
            }
            // Reserve the original user links before merging taskbar copies. A pin or
            // unpin in Windows must not change the chosen paths or their relative order.
            var manual=new List<Pin>();
            foreach(var path in extras)
            {
                var pin=Shortcut(path);
                if(pin==null||list.Any(t=>t.Equivalent(pin))||manual.Any(t=>t.Equivalent(pin)))continue;
                pin.Manual=true;manual.Add(pin);
            }
            foreach(var x in raw)
                if(!list.Any(t=>t.Equivalent(x))&&!manual.Any(t=>t.Equivalent(x)))list.Add(x);
            list.AddRange(manual);
            return list;
        }
        internal static List<Pin> Read(){
            var profile=Personal.Load();
            return Compose(ReadTaskbar(),Deployment.UsingDock?"":profile.Favorite,UserPins.List(),profile.Priority);
        }
    }
}
