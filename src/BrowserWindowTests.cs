#if DECK_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Deck
{
    internal static partial class Tests
    {
        [StructLayout(LayoutKind.Sequential)] struct TestPropKey { internal Guid Format; internal int Id; }
        [StructLayout(LayoutKind.Explicit,Size=24)] struct TestPropVariant
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal IntPtr Text;
        }
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITestPropertyStore
        {
            void GetCount(); void GetAt();
            [PreserveSig] int GetValue(ref TestPropKey key,out TestPropVariant value);
            [PreserveSig] int SetValue(ref TestPropKey key,ref TestPropVariant value);
            [PreserveSig] int Commit();
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref TestPropVariant value);
        static void SetShortcutAppId(string linkPath,string appId)
        {
            object obj=null;
            IntPtr text=IntPtr.Zero;
            try
            {
                obj=Pins.NewShellLink();
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)obj).Load(linkPath,2); // STGM_READWRITE
                var props=(ITestPropertyStore)obj;
                var key=new TestPropKey{Format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=5};
                text=Marshal.StringToCoTaskMemUni(appId);
                var val=new TestPropVariant{Type=31,Text=text};
                Marshal.ThrowExceptionForHR(props.SetValue(ref key,ref val));
                Marshal.ThrowExceptionForHR(props.Commit());
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)obj).Save(linkPath,true);
            }
            finally
            {
                if(text!=IntPtr.Zero)Marshal.FreeCoTaskMem(text);
                if(obj!=null)Marshal.ReleaseComObject(obj);
            }
        }
        static void BrowserWiringChecks(DockLayer bar,Rect area)
        {
            string root=Path.Combine(Store.Home,"浏览器接线测试");
            Directory.CreateDirectory(root);
            string edgeExe=Path.Combine(root,"msedge.exe");
            File.WriteAllText(edgeExe,"stub");
            string plainExe=Path.Combine(root,"notepad.exe");
            File.WriteAllText(plainExe,"stub");
            string desk=DesktopLinks.Desktop;
            Directory.CreateDirectory(desk);
            string deskBrowserLnk=PinSample(desk,"Edge接线验证","--profile-directory=\"Default\"",edgeExe,root);
            SetShortcutAppId(deskBrowserLnk,"MSEdge");
            string otherLnk=PinSample(root,"普通程序","",plainExe,root);
            string urlPath=Path.Combine(root,"wiring.url");
            File.WriteAllText(urlPath,"[InternetShortcut]\r\nURL=https://example.invalid/\r\n");

            var originalPins=bar.Items.ToList();
            var foundCalls=new List<Tuple<Pin,bool>>();
            var switched=new List<IntPtr>();
            IntPtr fakeWindow=new IntPtr(0x51A7);
            try
            {
                // 1. PinShell.cs:L85 real .lnk COM load populates BrowserAppId automatically
                var parsed=Pins.Shortcut(deskBrowserLnk,false);
                Check(parsed!=null&&Store.Same(parsed.Target,edgeExe)&&parsed.BrowserAppId=="MSEdge"&&
                    BrowserWindows.RequestedProfile(parsed)=="Default",
                    "PinShell loads real browser .lnk AppUserModelID into BrowserAppId");

                // 2. Pins.cs:L79 FindWindow routes browser pins through BrowserWindows.Find and non-browser pins away from it
                BrowserWindows.TestFind=(p,fresh)=>{
                    foundCalls.Add(Tuple.Create(p,fresh));
                    return fresh?IntPtr.Zero:fakeWindow;
                };
                Pin.TestSwitch=h=>{switched.Add(h);return h!=IntPtr.Zero;};

                Check(parsed.FindWindow(null,false)==fakeWindow&&foundCalls.Count==1&&!foundCalls[0].Item2&&
                    parsed.FindWindow(null,true)==IntPtr.Zero&&foundCalls.Count==2&&foundCalls[1].Item2,
                    "Pin.FindWindow routes browser targets through BrowserWindows.Find for normal and Shift clicks");
                var nonBrowser=Pins.Shortcut(otherLnk,false);
                Check(nonBrowser!=null&&nonBrowser.FindWindow(null,false)==IntPtr.Zero&&foundCalls.Count==2,
                    "Pin.FindWindow does not route non-browser executables through BrowserWindows.Find");
                parsed.Activate(false);
                Check(foundCalls.Count==3&&switched.Count==1&&switched[0]==fakeWindow,
                    "Pin.Activate switches to matched browser window without launching a new process");

                // 3. DesktopLinks.cs:L116-L128 reloads .lnk, checks BrowserWindow and short-circuits Activate via SwitchTo
                var deskItem=new Pin{Name="Edge接线验证",Link=deskBrowserLnk};
                Check(DesktopLinks.BrowserWindow(deskItem,false)==fakeWindow&&foundCalls.Count==4&&
                    foundCalls[3].Item1.BrowserAppId=="MSEdge",
                    "DesktopLinks.BrowserWindow reloads .lnk and passes BrowserAppId to Pin.FindWindow");
                Check(DesktopLinks.BrowserWindow(deskItem,true)==IntPtr.Zero&&
                    DesktopLinks.BrowserWindow(new Pin{Link=urlPath},false)==IntPtr.Zero&&foundCalls.Count==4,
                    "DesktopLinks.BrowserWindow bypasses browser reuse on Shift and .url files");
                DesktopLinks.Activate(deskItem,false);
                Check(foundCalls.Count==5&&switched.Count==2&&switched[1]==fakeWindow,
                    "DesktopLinks.Activate reuses matched browser window via Pin.SwitchTo without spawning");

                // 4. Dock.cs:L295 & L305 real Dock.Run and ShowDesktopLinks callback wiring
                var groupSlot=DesktopLinks.Slot("",desk,"");
                bar.Inject(new List<Pin>{parsed,groupSlot});
                bar.TestRun(0);
                Check(foundCalls.Count==6&&switched.Count==3&&switched[2]==fakeWindow,
                    "Dock.Run (L295) activates browser pin through BrowserWindows.Find and Pin.SwitchTo");
                bar.TestRun(1);
                var popup=bar.TestShortcuts;
                Check(popup!=null,"Dock.Run opens real ShortcutWindow for DesktopGroup slot");
                try
                {
                    var btn=popup.Choices.FirstOrDefault(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Edge接线验证");
                    Check(btn!=null,"ShortcutWindow lists the real browser desktop shortcut");
                    btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,btn));
                    Check(foundCalls.Count==7&&switched.Count==4&&switched[3]==fakeWindow,
                        "Dock.ShowDesktopLinks callback (L305) routes through DesktopLinks.Activate to BrowserWindows.Find and Pin.SwitchTo");
                }
                finally{if(popup!=null&&popup.IsVisible)popup.Close();}
            }
            finally
            {
                BrowserWindows.TestFind=null;
                Pin.TestSwitch=null;
                if(bar.TestShortcuts!=null&&bar.TestShortcuts.IsVisible)bar.TestShortcuts.Close();
                bar.Inject(originalPins);
                if(File.Exists(deskBrowserLnk))File.Delete(deskBrowserLnk);
            }
        }
        static void BrowserWindowChecks(string root)
        {
            Directory.CreateDirectory(root);
            var exe=Path.Combine(root,"msedge.exe");
            string cmd="\""+exe+"\" ";
            var profile=PinSample(root,"个人 - Edge","--profile-directory=\"Default\" --source-shortcut-location=taskbar",exe,root);
            var pin=Pins.Shortcut(profile,false);
            var wanted=BrowserWindows.RequestedProfile(pin);
            Check(wanted=="Default"&&BrowserWindows.Matches(pin,wanted,"MSEdge",cmd+"--profile-directory=Default"),
                "taskbar origin and quoted default profile match the existing browser");
            Check(!BrowserWindows.Matches(pin,wanted,"MSEdge",cmd+"--profile-directory=\"Profile 1\"")&&
                !BrowserWindows.Matches(pin,wanted,null,null),"unknown or different browser profiles never match by PID alone");
            pin.BrowserAppId="MSEdge";
            Check(BrowserWindows.Matches(pin,wanted,"MSEdge",null)&&
                !BrowserWindows.Matches(pin,wanted,"MSEdge.Other",null),"default profile fallback requires matching shell identity");
            pin.Arguments="--profile-directory=\"Profile 1\"";
            wanted=BrowserWindows.RequestedProfile(pin);
            Check(wanted=="Profile 1"&&BrowserWindows.Matches(pin,wanted,"MSEdge",cmd+"\"--profile-directory=Profile 1\"")&&
                !BrowserWindows.Matches(pin,wanted,"MSEdge",null),"profile names with spaces require a matching window");
            pin.Arguments="";
            Check(BrowserWindows.RequestedProfile(pin)==""&&
                !BrowserWindows.Matches(pin,"","MSEdge",cmd+"--inprivate")&&
                !BrowserWindows.Matches(pin,"","MSEdge",cmd+"--app-id=example")&&
                !BrowserWindows.Matches(pin,"","MSEdge",cmd+"--user-data-dir=other")&&
                !BrowserWindows.Matches(pin,"","MSEdge","other.exe"),"skip private, app, other data directory and foreign windows");
            foreach(string arg in new[]{"--new-window","--inprivate","--incognito","--app=https://example.invalid/",
                "--user-data-dir=test","--profile-directory=A --profile-directory=B","--profile-directory=",
                "https://example.invalid/","file.html","--other"})
            {
                pin.Arguments=arg;
                Check(BrowserWindows.RequestedProfile(pin)==null,"preserve explicit browser link intent: "+arg);
            }
            pin.Name="Microsoft Edge";pin.IconPath=exe;pin.Arguments="http://example.invalid/start";
            Check(BrowserWindows.RequestedProfile(pin)==""&&pin.StartInfo().FileName==profile,
                "branded browser launcher can reuse while keeping the exact launch link");
            pin.Name="Website";
            Check(BrowserWindows.RequestedProfile(pin)==null,"a website shortcut with a browser icon still opens its URL");
            pin.Arguments="";pin.WorkingDirectory=Path.GetDirectoryName(root);
            Check(BrowserWindows.RequestedProfile(pin)==null,"custom browser working directory remains an explicit launch");
            pin.WorkingDirectory=null;pin.IdentityIncomplete=true;
            Check(BrowserWindows.RequestedProfile(pin)==null,"incomplete browser identities cannot reuse a window");
            var chrome=new Pin{Target=Path.Combine(root,"chrome.exe"),Arguments="--source-shortcut-location=desktop"};
            Check(BrowserWindows.RequestedProfile(chrome)==""&&BrowserWindows.RequestedProfile(
                new Pin{Target=Path.Combine(root,"quark.exe"),Arguments="--launch-from=desktopicon --brand-quark"})=="",
                "ordinary Chrome and Quark launcher flags are not new-window requests");
            Check(DesktopLinks.BrowserWindow(new Pin{Link=profile},true)==IntPtr.Zero&&
                DesktopLinks.BrowserWindow(new Pin{Link=Path.Combine(root,"site.url")},false)==IntPtr.Zero&&
                chrome.FindWindow(null,true)==IntPtr.Zero,"Shift bypasses both browser entry points and .url remains a shell operation");
        }
    }
}
#endif
