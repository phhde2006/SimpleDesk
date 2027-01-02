#if DECK_TESTS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Deck
{
    internal static partial class Tests
    {
        static void ShortcutPickerChecks(string root)
        {
            string desk=Path.Combine(root,"个人桌面"),common=Path.Combine(root,"公共桌面");
            string cn=Path.Combine(desk,"快捷方式"),en=Path.Combine(desk,"Shortcuts");
            Directory.CreateDirectory(desk);Directory.CreateDirectory(Path.Combine(common,"快捷方式"));
            var first=DesktopLinks.Picker("添加",desk,common);
            Check(first.InitialDirectory==desk&&!Directory.Exists(cn)&&!Directory.Exists(en),
                "prefer the user's own desktop without creating a folder or taking a public shortcut folder");
            Directory.CreateDirectory(en);
            Check(DesktopLinks.Picker("添加",desk,common).InitialDirectory==en,"use an existing English Shortcuts folder");
            Directory.CreateDirectory(cn);
            first.InitialDirectory=Path.Combine(root,@"User Pinned\TaskBar");
            var next=DesktopLinks.Picker("优先应用",desk,common);
            Check(next.InitialDirectory==cn&&next.Title=="优先应用"&&next.RestoreDirectory&&next.CheckFileExists&&
                !next.DereferenceLinks&&!next.Multiselect&&next.Filter.EndsWith("|*.lnk"),
                "priority application remains single-select in the Chinese shortcuts folder");
            var batch=DesktopLinks.Picker("添加",desk,common,multiselect:true);
            Check(batch.InitialDirectory==cn&&batch.RestoreDirectory&&batch.CheckFileExists&&
                !batch.DereferenceLinks&&batch.Multiselect&&batch.Filter.EndsWith("|*.lnk"),
                "dock picker supports selecting multiple original .lnk files in one dialog");
            string blocked=Path.Combine(root,"同名文件测试");
            Directory.CreateDirectory(blocked);File.WriteAllText(Path.Combine(blocked,"快捷方式"),"sample");
            Check(DesktopLinks.Picker("添加",blocked,common).InitialDirectory==blocked,"skip an ordinary file with the shortcut folder name");
            Check(DesktopLinks.Picker("添加",null,common).InitialDirectory==common,"use public desktop only if the user desktop is unavailable");
            Reject(delegate{DesktopLinks.Picker("添加","",null);},"never leave the starting folder up to Windows dialog history");
        }
        static void DesktopLinkChecks()
        {
            string root=Path.Combine(Store.Home,"快捷入口测试");
            ShortcutPickerChecks(Path.Combine(root,"选择器"));
            BrowserWindowChecks(Path.Combine(root,"浏览器"));
            string desk=Path.Combine(root,"用户桌面"),common=Path.Combine(root,"公共桌面"),folder=Path.Combine(desk,"快捷方式");
            Directory.CreateDirectory(folder);Directory.CreateDirectory(common);
            var main=Path.Combine(desk,"画册 & 春天.lnk");
            MakeLink(main);MakeLink(Path.Combine(common,Path.GetFileName(main)));
            var url=Path.Combine(folder,"离线网址.URL");
            File.WriteAllText(url,"[InternetShortcut]\r\nURL=https://example.invalid/");
            File.WriteAllText(Path.Combine(desk,"文档.txt"),"not a link");
            string sub=Path.Combine(folder,"子目录");Directory.CreateDirectory(sub);MakeLink(Path.Combine(sub,"忽略.lnk"));
            string hidden=Path.Combine(desk,"隐藏.lnk");MakeLink(hidden);File.SetAttributes(hidden,FileAttributes.Hidden);
            for(int i=1;i<=7;i++)MakeLink(Path.Combine(folder,"Sample "+i+".lnk"));
            string initial=Fingerprint(root);
            var slot=DesktopLinks.Slot("",desk,common);
            Check(slot.DesktopGroup&&slot.Name=="快捷方式"&&slot.Target==folder&&slot.Image==Pins.PagesIcon(),"automatic shortcut view has an original-folder fallback");
            Check(DesktopLinks.Slot(folder,desk,common).DesktopGroup&&!DesktopLinks.Slot(sub,desk,common).DesktopGroup,
                "previous desktop shortcut folder adopted, arbitrary custom favorite retained");
            var links=DesktopLinks.Read(desk,common);
            Check(links.Count==10&&links.Count(p=>p.Name=="画册 & 春天")==2&&links.Any(p=>p.Link==url),
                "read desktop, public desktop and shortcuts folder, preserve same names, skip hidden, non-link and nested files");
            Check(DesktopLinks.Read(desk,desk).Count==9&&DesktopLinks.Read("",null).Count==0,"overlapping, missing or redirected roots do not duplicate entries or scan the current directory");
            var pick=links.First(p=>p.Link==main);
            var info=DesktopLinks.Launch(pick);
            Check(info.UseShellExecute&&info.FileName==main&&String.IsNullOrEmpty(info.Arguments),"invoke the exact Windows shortcut, preserving launch flags and working directory");
            info.WindowStyle=ProcessWindowStyle.Hidden;
            using(var child=Process.Start(info))Check(child!=null&&child.WaitForExit(9000)&&child.ExitCode==31,"real shortcut starts the isolated proof executable with its original arguments");
            Reject(delegate{DesktopLinks.Launch(new Pin{Link=Path.Combine(desk,"文档.txt")});},"arbitrary document refused by shortcut launcher");
            foreach(var p in links)p.Image=Pins.PagesIcon();
            Pin pressed=null;
            var panel=new ShortcutWindow(links,false,delegate(Pin p){pressed=p;},delegate{});
            panel.Place(new Rect(0,0,370,405),10,292);
            Check(panel.Left>=0&&panel.Top>=0&&panel.Left+panel.Width<=370&&panel.Top+panel.Height<=292,"panel fits narrow desktop without covering the dock");
            Check(panel.Choices.Count()==8,"first page limits visible application icons");
            panel.TestTurn(1);Check(panel.CurrentPage==1&&panel.Choices.Count()==2,"last page and scrolling");
            panel.TestQuery("  sAMple 2 ");Check(panel.Choices.Count()==1&&panel.CurrentPage==0&&AutomationProperties.GetName(panel.Choices.First())=="Sample 2","filter and return to first page");
            panel.Choices.First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(pressed!=null&&pressed.Name=="Sample 2"&&initial==Fingerprint(root),"open the selected entry without copying or altering the shortcuts");
            File.Delete(main);
            Reject(delegate{DesktopLinks.Launch(pick);},"vanished shortcut cannot launch another entry");
            Check(DesktopLinks.Read(desk,common).Count==9,"next opening reflects removed links");
            MakeLink(main);Check(DesktopLinks.Read(desk,common).Any(p=>p.Link==main),"next opening picks up a new desktop shortcut");
        }
    }
}
#endif
