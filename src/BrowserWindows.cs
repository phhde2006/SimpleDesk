using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Deck
{
    // Chromium windows from different profiles can share a PID. Read the shell's
    // per-window relaunch metadata, never the page title or process command line.
    internal static class BrowserWindows
    {
        static readonly HashSet<string> Browsers=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
            "msedge.exe","chrome.exe","brave.exe","vivaldi.exe","quark.exe","opera.exe","firefox.exe"
        };
        internal static bool Supports(string path)
        {
            return !String.IsNullOrEmpty(path)&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
                &&LocalRecord.LocalPath(path)&&Browsers.Contains(Path.GetFileName(path));
        }

        [StructLayout(LayoutKind.Sequential)] struct Key {internal Guid Format;internal int Id;}
        [StructLayout(LayoutKind.Explicit,Size=24)] struct Variant
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal IntPtr Text;
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount();void GetAt();
            [PreserveSig]int GetValue(ref Key key,out Variant value);
        }
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h,ref Guid iid,out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CommandLineToArgvW(string line,out int count);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        static readonly Guid AppUserModel=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        static string Property(IPropertyStore store,int id)
        {
            var key=new Key{Format=AppUserModel,Id=id};
            Variant value;
            if(store.GetValue(ref key,out value)!=0)return null;
            try{return value.Type==31?Marshal.PtrToStringUni(value.Text):null;}
            finally{PropVariantClear(ref value);}
        }
        internal static string LinkId(object shellLink)
        {
            try{
                var props=shellLink as IPropertyStore;
                return props==null?null:Property(props,5);
            }catch(COMException){return null;}
        }
        static string[] Words(string line)
        {
            int count;
            var p=CommandLineToArgvW(line,out count);
            if(p==IntPtr.Zero)return null;
            try{
                var words=new string[count];
                for(int i=0;i<count;i++)words[i]=Marshal.PtrToStringUni(Marshal.ReadIntPtr(p,i*IntPtr.Size));
                return words;
            }finally{LocalFree(p);}
        }
        // The installed Edge and Chrome launcher links can include a start page.
        // Never swallow a named website shortcut, a .url file or an arbitrary URL command.
        static bool StandardLauncher(Pin pin)
        {
            return Store.Same(pin.IconPath,pin.Target)&&
                ((Store.Same(pin.Name,"Microsoft Edge")&&Store.Same(pin.BrowserAppId,"MSEdge")&&Store.Same(Path.GetFileName(pin.Target),"msedge.exe"))||
                 (Store.Same(pin.Name,"Google Chrome")&&Store.Same(pin.BrowserAppId,"Chrome")&&Store.Same(Path.GetFileName(pin.Target),"chrome.exe")));
        }
        // null means explicit launch intent or unknown flags. Empty means no profile requested.
        static string Profile(string[] words,bool allowHome)
        {
            if(words==null||words.Length==0)return null;
            string profile="";
            const string prefix="--profile-directory=";
            for(int i=1;i<words.Length;i++)
            {
                string arg=words[i];
                if(arg.StartsWith(prefix,StringComparison.Ordinal)){
                    if(profile.Length!=0)return null;
                    profile=arg.Substring(prefix.Length);
                    if(String.IsNullOrWhiteSpace(profile))return null;
                }
                else if(arg.StartsWith("--source-shortcut-location=",StringComparison.Ordinal)||
                    arg=="--launch-from=desktopicon"||arg=="--brand-quark")continue;
                else if(allowHome&&i==words.Length-1&&profile.Length==0&&
                    (arg.StartsWith("http://",StringComparison.OrdinalIgnoreCase)||arg.StartsWith("https://",StringComparison.OrdinalIgnoreCase)))continue;
                else return null;
            }
            return profile;
        }
        internal static string RequestedProfile(Pin pin)
        {
            if(pin.IdentityIncomplete||pin.IsFolder||pin.AppId!=null||!Supports(pin.Target))return null;
            if(!String.IsNullOrEmpty(pin.WorkingDirectory)&&
                !Store.Same(pin.WorkingDirectory.TrimEnd('\\'),Path.GetDirectoryName(pin.Target)))return null;
            return Profile(Words("browser.exe "+pin.Arguments),StandardLauncher(pin));
        }
        internal static bool Matches(Pin pin,string requested,string windowId,string command)
        {
            if(requested==null)return false;
            if(!String.IsNullOrEmpty(windowId)&&windowId.IndexOf("_crx_",StringComparison.OrdinalIgnoreCase)>=0)return false;
            bool knownIds=!String.IsNullOrEmpty(pin.BrowserAppId)&&!String.IsNullOrEmpty(windowId);
            if(knownIds&&!Store.Same(pin.BrowserAppId,windowId))return false;
            string actual="";
            if(!String.IsNullOrWhiteSpace(command)){
                var args=Words(command.Trim());
                if(args==null||args.Length==0||!Store.Same(args[0],pin.Target))return false;
                actual=Profile(args,false);
                if(actual==null)return false;
            }
            if(requested.Length==0)return true;
            if(actual.Length!=0)return Store.Same(requested,actual);
            // Do not infer a non-default profile from executable identity alone.
            return Store.Same(requested,"Default")&&knownIds&&
                (Store.Same(windowId,"MSEdge")||Store.Same(windowId,"Chrome"));
        }
#if DECK_TESTS
        internal static Func<Pin,bool,IntPtr> TestFind;
#endif
        internal static IntPtr Find(Pin pin,bool fresh)
        {
#if DECK_TESTS
            if(TestFind!=null)return TestFind(pin,fresh);
#endif
            if(fresh)return IntPtr.Zero;
            string requested=RequestedProfile(pin);
            if(requested==null)return IntPtr.Zero;
            var cls=Store.Same(Path.GetFileName(pin.Target),"firefox.exe")?"MozillaWindowClass":"Chrome_WidgetWin_1";
            IntPtr result=IntPtr.Zero;
            Win.EnumWindows(delegate(IntPtr h,IntPtr unused){
                IPropertyStore props=null;
                try{
                    if(Win.Class(h)!=cls||!Win.UserWindow(h))return true;
                    uint pid;Win.GetWindowThreadProcessId(h,out pid);
                    if(!Store.Same(Win.FileName(pid),pin.Target))return true;
                    Guid iid=typeof(IPropertyStore).GUID;
                    if(SHGetPropertyStoreForWindow(h,ref iid,out props)!=0||props==null)return true;
                    if(!Matches(pin,requested,Property(props,5),Property(props,2)))return true;
                    result=h;return false;
                }catch(COMException){return true;}
                finally{if(props!=null)Marshal.ReleaseComObject(props);}
            },IntPtr.Zero);
            return result;
        }
    }
}
