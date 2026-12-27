#if DECK_TESTS
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Deck
{
    internal static partial class Tests
    {
        static void Await(Func<bool> ready,string message)
        {
            for(int n=0;n<70 && !ready();n++)Pump(65);
            Check(ready(),message);
        }
        static void MakeLink(string file)
        {
            object shell=null,link=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                link=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{file});
                link.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.SetProperty,null,link,new object[]{typeof(Tests).Assembly.Location});
                link.GetType().InvokeMember("Arguments",System.Reflection.BindingFlags.SetProperty,null,link,new object[]{"--proof"});
                link.GetType().InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,link,null);
            }finally{if(link!=null)Marshal.ReleaseComObject(link);if(shell!=null)Marshal.ReleaseComObject(shell);}
        }
        static void WatchChecks(DockLayer dock)
        {
            string local=Path.Combine(Store.Home,"监听测试");Directory.CreateDirectory(local);
            string link=Path.Combine(local,"新固定样例.lnk");
            string guid="DeckPreview_"+Guid.NewGuid().ToString("N");
            int changes=0;
            string keyName=@"Software\"+guid;
            // Isolated volatile key for testing the Windows change API. Never write Explorer's key.
            if(Registry.CurrentUser.OpenSubKey(keyName)!=null)throw new Exception("Registry test path collision.");
            using(var key=Registry.CurrentUser.CreateSubKey(keyName,RegistryKeyPermissionCheck.ReadWriteSubTree,RegistryOptions.Volatile))
            try
            {
                using(var watch=new PinChanges(delegate(List<Pin> list){dock.Inject(list);changes++;},
                    delegate{return Pins.Compose(new List<Pin>(),Pins.Quick,Directory.EnumerateFiles(local,"*.lnk"));},keyName,local,null))
                {
                    Await(delegate{return watch.BandArmed&&watch.Watches==1;},"armed native registry and link notifications");
                    key.SetValue("Favorites",1);key.SetValue("Favorites",2);key.SetValue("Favorites",3);
                    Await(delegate{return changes>=1;},"registry sequence delivered successfully");
                    Pump(650);Check(changes==1,"coalesce successive pin notifications, no idle scans");
                    key.SetValue("Favorites",4);
                    Await(delegate{return changes==2;},"second registry notification delivered after rearming");
                    MakeLink(link);
                    Await(delegate{return dock.Items.Any(p=>p.Link==link && p.Image!=null && p.Image.IsFrozen);},"automatic arrival of new shell link and cross-thread icon");
                    int expected=dock.Items.Count;
                    Check(dock.Items.Last().StartInfo().FileName==link && dock.Items.Last().Arguments=="--proof","original link and launch flags retained");
                    UserPins.Change(link,false);UserPins.Change(link,false);
                    Check(UserPins.List().SequenceEqual(new[]{link}),"manual shortcut persisted once");
                    var item=Pins.Shortcut(link);
                    var merged=Pins.Compose(new List<Pin>{item,item},Pins.Quick,UserPins.List());
                    Check(merged.Count(p=>p.Link==link)==1,"no duplicate when a manually added link is pinned");
                    UserPins.Change(link,true);
                    Check(!UserPins.List().Any() && File.Exists(link),"unpin manual item leaves source link");
                    File.Delete(link);
                    Await(delegate{return dock.Items.Count==expected-1&&!dock.Items.Any(p=>p.Link==link);},"automatic disappearance of unpinned test link");
                }
                int prior=changes;
                key.SetValue("Favorites",6);
                Pump(610);Check(prior==changes,"unsubscribed on disposal");
            }finally{
                if(key.GetSubKeyNames().Length==0&&key.GetValueNames().All(x=>x=="Favorites"))
                    Registry.CurrentUser.DeleteSubKey(keyName,false);
            }
            using(var actual=new PinChanges(delegate(List<Pin> list){dock.Inject(list);}))
            {
                Await(delegate{return (actual.BandArmed || !Directory.Exists(Pins.Dir)) && (actual.Watches>=1 || !Directory.Exists(Pins.Dir));},"live Explorer change subscription, read only");
                actual.Request();
                Await(delegate{return dock.Items.Count==Pins.Read().Count && dock.Items.Any(x=>x.Explorer);},"worker reads real pin snapshot and refreshes on UI thread");
            }
        }
        static IEnumerable<Button> ButtonTree(DependencyObject root)
        {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            {
                var child=VisualTreeHelper.GetChild(root,i);
                var b=child as Button;
                if(b!=null)yield return b;
                else foreach(var nested in ButtonTree(child))yield return nested;
            }
        }
        static void AppearanceChecks(Widget w,bool preview)
        {
            var surface=w.BuildAppearance().TestSurface;
            surface.Measure(new Size(960,700));surface.Arrange(new Rect(surface.DesiredSize));surface.UpdateLayout();
            var choices=ButtonTree(surface).ToDictionary(b=>System.Windows.Automation.AutomationProperties.GetName(b));
            Action<string> pick=delegate(string title){choices[title].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));surface.UpdateLayout();};
            Check(choices.Count==11&&choices.ContainsKey("C  折扇")&&choices.ContainsKey("磨砂圆角"),"appearance menu displays three sets of options and two toggles");
            pick("C  折扇");pick("磨砂圆角");
            Check(w.Shape==FanShape.Folding && w.StyleOfDock==DockFinish.Frosted && w.Fan.Folding,"menu buttons set the fan and capsule");
            Check(choices.Values.Count(b=>System.Windows.Automation.AutomationProperties.GetItemStatus(b)=="已选中")==3,"selection state accessible for each group");
            if(preview)
            {
                var img=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(surface.DesiredSize.Width*2),(int)Math.Ceiling(surface.DesiredSize.Height*2),192,192,PixelFormats.Pbgra32);
                img.Render(surface);Png(img,"appearance.png");
            }
            pick("B  弦月");Check(w.Crescent&&w.StyleOfDock==DockFinish.Frosted,"current dock finish survives changing the shape from the menu");
            pick("透明无框");Check(w.Crescent&&w.StyleOfDock==DockFinish.Clear,"return to default from menu");
        }
        static void SpringChecks(Widget w,DockLayer bar,Rect area,Preferences prefs,bool preview)
        {
            AppearanceChecks(w,preview);
            var raw=Pins.ReadTaskbar();
            var planet=Pins.PlanetIcon();
            var pixels=new System.Windows.Media.Imaging.FormatConvertedBitmap(planet,PixelFormats.Bgra32,null,0);
            int pw=pixels.PixelWidth,ph=pixels.PixelHeight;
            var rgba=new byte[pw*ph*4];pixels.CopyPixels(rgba,4*pw,0);
            int outer=0,visible=0;
            for(int row=0;row<ph;row++)
                for(int col=0;col<pw;col++)
                {
                    int a=rgba[(row*pw+col)*4+3];
                    if(a>0 && (col<4||col>=pw-4||row<4||row>=ph-4))outer++;
                    if(a>30)visible++;
                }
            Check(planet.IsFrozen && pw==256 && ph==256 && outer==0 && visible>pw*ph*.12 && visible<pw*ph*.5,"transparent PMOS ring and planet, no square icon backing");
            Check(bar.Items[0].Explorer && bar.Borderless,"Explorer first and unframed transparent bar");
            Check(bar.Items[1].DesktopGroup&&bar.Items[1].Name=="快捷方式"&&!bar.Items.Any(p=>p.Priority),"a clean profile opens existing desktop shortcuts in position two");
            Check(raw.All(p=>bar.Items.Any(x=>x.Equivalent(p))),"all current desktop and store pins included");
            Check(bar.Items.Select((x,i)=>bar.Items.Take(i).All(other=>!x.Equivalent(other))).All(v=>v),"pin identity deduplication");
            Check(Pins.Compose(new List<Pin>(),Path.Combine(Store.Home,"not-there"),new string[0]).First().Explorer,"Explorer survives being unpinned");
            var expected=new List<Pin>();
            foreach(var p in raw.Where(x=>!x.Explorer))
                if(!expected.Any(other=>other.Equivalent(p)))expected.Add(p);
            Check(expected.Count==bar.Items.Count-2 && expected.Select((p,i)=>p.Equivalent(bar.Items[i+2])).All(x=>x),"unpinned Explorer first and original distinct taskbar order");
            w.Fan.ShowFan(true,true);
            if(prefs.Animate){
                Pump(190);Check(w.Fan.Progress>0&&w.Fan.Progress<1,"partial rotational open");
            }
            Pump(585);
            Check(w.Fan.IsOpen&&w.Fan.Progress==1&&w.Width>180,"full open B");
            for(int index=0;index<4;index++)
            {
                var pt=w.Fan.PointAt(index);
                Check(pt.X>0&&pt.X<w.Fan.W&&pt.Y>0&&pt.Y<w.Fan.H,"sector center "+index);
            }
            w.Fan.Rotate(1);Pump(420);Check(w.Fan.Spin==1,"wheel step");
            w.Fan.Rotate(-1);Pump(420);Check(w.Fan.Spin==0,"inverse wheel step");
            w.SelectStyle(FanShape.Half);w.SelectDock(DockFinish.Line);prefs.Shape=FanShape.Half;prefs.Finish=DockFinish.Line;bar.Refresh(area,false);
            Check(!w.Crescent && !bar.Borderless && w.Fan.IsOpen,"manual style A");
            if(preview)Render("semicircle",area,w,bar,true);
            prefs.Save();var copy=new Preferences();copy.Load();
            Check(!copy.Crescent&&!copy.Borderless,"remember alternate on restart");
            w.SelectStyle(FanShape.Folding);
            Check(w.Fan.Folding && w.StyleOfDock==DockFinish.Line && w.Fan.W==238 && w.Width>=w.Fan.W,"C folding fan preserves the previous dock choice");
            w.SelectDock(DockFinish.Frosted);prefs.Shape=FanShape.Folding;prefs.Finish=DockFinish.Frosted;bar.Refresh(area,false);
            Check(w.Shape==FanShape.Folding && w.StyleOfDock==DockFinish.Frosted && bar.Frosted,"frosted capsule coexists with the original folding fan");
            if(preview){
                Render("folding",area,w,bar,true);
                Render("folding-close",area,w,bar,true,new Rect(1264,210,272,444));
                Render("glass-close",area,w,bar,true,new Rect(434,728,668,136));
            }
            prefs.Save();copy=new Preferences();copy.Load();
            Check(copy.Shape==FanShape.Folding && copy.Finish==DockFinish.Frosted,"persist folding fan and frosted bar independently");
            for(int j=0;j<4;j++)
            {
                int k=j+1;
                var pt=w.Fan.PointAt(j);
                Check(pt.X>0&&pt.X<w.Fan.W&&pt.Y>0&&pt.Y<w.Fan.H&&w.Fan.Covers(j,pt),"folded fan labeled hit area "+k);
                w.SetGroup(k);Check(w.Filtered().Count>0 && w.Left>=area.Left && w.Left+w.Width<=area.Right,"C opens "+Store.Groups[k]);
                if(preview && k==2)Render("folding-list",area,w,bar,true);
                w.HideList();w.Fan.Rotate(1);Pump(430);
                bool aligned=true;
                for(int a=0;a<4;a++)aligned&=w.Fan.Covers(a,w.Fan.PointAt(a));
                Check(aligned,"C buttons follow rotation "+k);
            }
            w.Fan.ShowFan(false,true);Pump(480);
            Check(!w.Expanded&&!w.Fan.Painting&&w.Width<=55,"C collapses to a solitary flower");
            if(preview)Render("frosted",area,w,bar,true);
            w.Fan.ShowFan(true,true);Pump(645);
            Check(w.Expanded&&w.Fan.Progress==1&&w.Fan.Folding,"C reopens and settles");
            w.SelectStyle(FanShape.Crescent);
            Check(w.Crescent&&w.StyleOfDock==DockFinish.Frosted,"switching fan leaves frosted bar intact");
            if(preview)Render("crescent-frost",area,w,bar,true);
            foreach(FanShape shape in Enum.GetValues(typeof(FanShape)))
            foreach(DockFinish treatment in Enum.GetValues(typeof(DockFinish))){
                w.SelectDock(treatment);w.SelectStyle(shape);prefs.Shape=shape;prefs.Finish=treatment;prefs.Save();
                var roundtrip=new Preferences();roundtrip.Load();
                Check(w.Shape==shape && w.StyleOfDock==treatment && roundtrip.Shape==shape && roundtrip.Finish==treatment,
                    "restore combination "+shape+" / "+treatment);
            }
            w.SelectStyle(FanShape.Crescent);w.SelectDock(DockFinish.Clear);prefs.Shape=FanShape.Crescent;prefs.Finish=DockFinish.Clear;bar.Refresh(area,false);
            Check(w.Crescent && bar.Borderless,"manual return to B");
            FanFocusChecks(w,bar,area,preview);
            Check(bar.CaptionTransparent && !bar.Gliding,"no native tooltip or opaque nameplate, no idle animation");
            var samples=bar.Items.ToList();
            var testPins=Enumerable.Range(0,10).Select(i=>new Pin{Name=i==9?new string('长',95):"应用 "+i,Target="test"+i,Image=samples[0].Image}).ToList();
            bar.Inject(testPins);
            double leftBefore=bar.CenterOf(0),rightBefore=bar.CenterOf(9);
            if(prefs.Animate){
                bar.TestLens(4,16);
                Check(bar.Gliding&&bar.FocusScale(4)>1&&bar.FocusScale(4)<1.5,"pointer starts smooth magnification");
                bar.TestLens(4,460);
                Check(bar.NamedTile==4&&bar.FocusScale(4)==1.5&&bar.FocusScale(3)>1.29&&bar.FocusScale(2)>1&&bar.FocusScale(1)==1,"cosine falloff from target to neighbors");
                Check(bar.CenterOf(0)<leftBefore&&bar.CenterOf(9)>rightBefore&&bar.ExtraWidth>48&&!bar.Gliding,"row makes room in both directions and sleeps at rest");
                bool good=true;
                foreach(var treatment in new[]{DockFinish.Clear,DockFinish.Line,DockFinish.Frosted}){
                    prefs.Finish=treatment;bar.Refresh(area,false);
                    for(int m=0;m<=90;m++){bar.TestLens(m/10.0,17);good&=bar.TilesAligned();}
                    bar.TestLens(9,420);good&=bar.NamedTile==9&&bar.TilesAligned();
                    for(int m=90;m>=0;m--){bar.TestLens(m/10.0,18);good&=bar.TilesAligned();}
                    bar.TestLens(0,450);good&=bar.NamedTile==0&&bar.TilesAligned();
                    bar.TestLens(-1,460);good&=bar.NamedTile==-1 && !bar.Gliding && bar.ExtraWidth==0;
                }
                Check(good,"forward and reverse sweeps in all finishes keep proportional icons and correct end targets");
                Check(Math.Abs(bar.CenterOf(0)-leftBefore)<.001 && Math.Abs(bar.CenterOf(9)-rightBefore)<.001,"exact return to resting centers");
                bar.TestLens(4,410);bar.TestHop(4);Pump(350);
                Check(bar.Jumping && bar.ExtraWidth==0 && bar.NamedTile<0,"click hands off from hover to crab without leftover label");
                bar.Pose(1850);bar.TestLens(3,420);bar.YieldToBar(true);
                Check(!bar.Gliding && bar.ExtraWidth==0 && bar.NamedTile<0,"revealing taskbar clears hover");
                bar.YieldToBar(false);bar.TestLens(3,440);bar.Inject(testPins);
                Check(bar.NamedTile<0&&bar.ExtraWidth==0&&!bar.Gliding,"live redraw cancels any pending zoom");
            }
            prefs.Motion=false;bar.TestLens(2,400);
            Check(bar.NamedTile==2 && bar.FocusScale(2)==1 && !bar.Gliding,"reduced motion keeps transparent label without zoom");
            bar.TestLens(-1,400);prefs.Motion=true;prefs.Finish=DockFinish.Clear;bar.Inject(samples);
            if(preview && samples.Count>3){
                int pointer=Math.Min(bar.VisibleCount-1,Math.Max(0,samples.FindIndex(p=>p.Name=="ChatGPT")));
                bar.TestLens(pointer,500);Render("hover",area,w,bar,true,new Rect(388,734,760,128));
                bar.TestLens(0,500);Render("hover-left",area,w,bar,true,new Rect(388,734,760,128));
                bar.TestLens(samples.Count-1,500);Render("hover-right",area,w,bar,true,new Rect(388,734,760,128));
                bar.TestLens(-1,500);
            }
            if(prefs.Animate){
                bool jumps=true;
                for(int i=0;i<bar.Items.Count;i++)
                {
                    bar.TestHop(i);
                    double land=bar.Travel;
                    bar.Pose(land);double y0=bar.JumpY;
                    bar.Pose(land+177);double y1=bar.JumpY;
                    if(i==1&&preview)Render("jump",area,w,bar,true);
                    if(bar.Items[i].IsPmos&&preview)Render("planet",area,w,bar,true);
                    bar.Pose(land+354);double y2=bar.JumpY;
                    bar.Pose(land+496.5);double y3=bar.JumpY;
                    bar.Pose(land+639);double y4=bar.JumpY;
                    bar.Pose(1850);
                    jumps&=y0-y1>25&&y2-y3>16&&Math.Abs(y2-y4)<.01&&!bar.Jumping;
                }
                Check(jumps,"crab makes two distinct jumps on each tile and comes home");
                bar.TestHop(0);bar.Pose(210);bar.TestHop(Math.Min(1,bar.VisibleCount-1));bar.Pose(300);bar.TestHop(0);bar.Pose(1750);
                Check(!bar.Jumping,"rapid retarget releases animation");
            }
            prefs.Motion=false;bar.TestHop(0);
            Check(!bar.Jumping,"effects switch disables extra painting");
            prefs.Motion=true;
            var many=Enumerable.Range(0,65).Select(i=>new Pin{Name="mock"+i,Target="mock"+i,Image=bar.Items[0].Image}).ToList();
            bar.Inject(many);Check(bar.PageCount>1 && bar.VisibleCount<65 && bar.Width<=area.Width,"many pins fit with paging");
            bar.TestLens(6,460);Check(bar.TilesAligned(),"paged row leaves margin for the expanded tiles");
            bar.TestPage(1);Check(bar.VisibleCount>0&&bar.NamedTile<0&&bar.ExtraWidth==0,"paging preserves a populated bar and clears focus");
            WatchChecks(bar);
            bar.Refresh(area,true);
        }
    }
}
#endif
