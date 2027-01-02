#if DECK_TESTS
using System;
using System.IO;

namespace Deck
{
    internal static partial class Tests
    {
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
