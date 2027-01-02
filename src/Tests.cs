using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Deck
{
    internal static partial class Tests
    {
        static int done;
        static void Check(bool ok,string what)
        {
            if(!ok)throw new InvalidOperationException("FAILED: "+what);
            Console.WriteLine("PASS "+(++done)+" "+what);
        }
        static void Reject(Action op,string what)
        {
            bool caught=false;try{op();}catch{caught=true;} Check(caught,what);
        }
        static string Fingerprint(string root)
        {
            return FileMarks(Directory.GetFiles(root,"*",SearchOption.AllDirectories));
        }
        static string FileMarks(IEnumerable<string> files)
        {
            using(var sha=SHA256.Create())
                return String.Join("\n",files.OrderBy(p=>p).Select(p=>
                    p+" "+File.GetAttributes(p)+" "+File.GetLastWriteTimeUtc(p).Ticks+" "+Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(p)))));
        }
        static void Pump(int ms)
        {
            var frame=new DispatcherFrame(); var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
            t.Tick+=delegate{t.Stop();frame.Continue=false;};t.Start();Dispatcher.PushFrame(frame);
        }
        static void Png(BitmapSource img,string file)
        {
            using(var f=File.Create(Path.Combine(Store.Home,file)))
            {
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));png.Save(f);
            }
        }
        static void Paint(DrawingContext dc,Window window)
        {
            var element=(FrameworkElement)window.Content;
            var size=new Size(window.Width,window.Height);
            element.Measure(size);
            element.Arrange(new Rect(size));
            element.UpdateLayout();
            var fill=new VisualBrush(element){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(size),Stretch=Stretch.Fill};
            dc.DrawRectangle(fill,null,new Rect(window.Left,window.Top,window.Width,window.Height));
        }
        static void Render(string name,Rect screen,Widget w,DockLayer bar,bool wallpaper)
        { Render(name,screen,w,bar,wallpaper,screen); }
        static void Render(string name,Rect screen,Widget w,DockLayer bar,bool wallpaper,Rect viewport)
        {
            var visual=new DrawingVisual();
            using(var d=visual.RenderOpen())
            {
                d.PushTransform(new TranslateTransform(-viewport.X,-viewport.Y));
                if(wallpaper)
                {
                    string path=Environment.GetEnvironmentVariable("DECK_TEST_WALL")??Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper",""));
                    var source=new BitmapImage();
                    using(var stream=File.OpenRead(path))
                    {
                        source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;source.DecodePixelWidth=1920;source.StreamSource=stream;
                        source.EndInit();source.Freeze();
                    }
                    d.DrawRectangle(new ImageBrush(source){Stretch=Stretch.UniformToFill},null,screen);
                }
                Paint(d,w);Paint(d,bar);d.Pop();
            }
            var img=new RenderTargetBitmap((int)Math.Round(viewport.Width*1.25),(int)Math.Round(viewport.Height*1.25),120,120,PixelFormats.Pbgra32);
            img.Render(visual);Png(img,name+".png");
        }
        static void ShellFrameChecks()
        {
            const int size=96,stride=size*4;
            var pixels=new byte[size*stride];
            for(int y=18;y<78;y++)
                for(int x=18;x<78;x++)pixels[y*stride+4*x+3]=255;
            Check(!Pins.HasShellFrame(pixels,size,stride),"transparent margins alone keep the shell icon");
            for(int i=0;i<size;i++)
            {
                pixels[i*4+3]=pixels[(size-1)*stride+i*4+3]=48;
                pixels[i*stride+3]=pixels[i*stride+stride-1]=48;
            }
            Check(Pins.HasShellFrame(pixels,size,stride),"detached translucent shell frame selects embedded artwork");
            pixels[48*stride+12*4+3]=255;
            Check(!Pins.HasShellFrame(pixels,size,stride),"artwork reaching into the margin is preserved");
            Check(!Pins.HasShellFrame(Enumerable.Repeat((byte)255,pixels.Length).ToArray(),size,stride),
                "opaque square icons keep their original white background");
        }
        static void ViewTests(Session s,bool preview)
        {
            ShellFrameChecks();
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};

            Rect area=new Rect(0,0,1536,864);
            var w=new Widget(s,false);w.Position(area);
            UpdateChecks(w);
            var opt=new Preferences();
            var bar=new DockLayer(opt,delegate{},delegate(string msg){throw new Exception(msg);},delegate{});
            bar.Refresh(area,true);
            Check(w.Scene.Children.Count==1 && !w.Expanded && w.Crescent && !w.Fan.Painting && w.Width<=55,"B starts with just one flower and a stopped animation timer");
            Check(app.Windows.Count==2,"only rail and application bar, no time overlay");
            Check(bar.Items.Count>0 && bar.Items.All(p=>p.Image!=null || !String.IsNullOrEmpty(p.Name)),"local taskbar pins have icons or name fallbacks ("+bar.Items.Count+")");
            Check(bar.Items.All(p=>p.IsFolder?p.StartInfo().Arguments.Contains(p.Target):p.AppId!=null?p.StartInfo().Arguments.Contains(p.AppId):p.Link==null?p.Explorer:Store.Same(p.StartInfo().FileName,p.Link)),"preserve exact links and AppsFolder identities");
            Check(bar.Items.All(p=>p.AppId!=null||p.IsFolder||p.Explorer||File.Exists(p.Link)),"only existing shortcuts are presented");
            Check(!Win.Yield(true,1920,1080,600,1008,1079,1139,false),"keep dock above hidden taskbar");
            Check(Win.Yield(true,1920,1080,600,1079,1079,1139,false),"yield at bottom edge");
            Check(Win.Yield(true,1920,1080,600,850,1020,1080,false),"yield while taskbar visible");
            Check(!Win.Yield(false,1920,1080,600,1079,1020,1080,true),"respect non auto-hide work area");
            bar.YieldToBar(true);Pump(210);Check(bar.Yielding && !bar.IsHitTestVisible && bar.Opacity==0,"dock fades out and releases input");
            bar.YieldToBar(false);Pump(230);Check(!bar.Yielding && bar.IsHitTestVisible && bar.Opacity==1,"dock returns after taskbar");
            if(preview)Render("home",area,w,bar,true);
            SpringChecks(w,bar,area,opt,preview);
            UserPinChecks();
            DockOrderChecks();
            ShortcutCopyChecks();
            CollectionChecks(w,bar,area,s,preview);
            FindChecks(w,s);
            if(preview)Render("crescent",area,w,bar,true);
            int[] sizes={0,3,5,2,2};
            for(int i=1;i<5;i++)
            {
                w.SetGroup(i);Pump(250);
                Check(w.Expanded && w.Filtered().Count==sizes[i],"direct open "+Store.Groups[i]);
            }
            w.SetGroup(2);
            if(preview)Render("courses",area,w,bar,true);
            w.SetQuery("讲义");Check(w.Filtered().Single().Name=="课堂讲义","Chinese filter");
            w.SetGroup(3); w.SetQuery("wAVe");Check(w.Filtered().Single().Name=="Waveform","case insensitive filter");
            w.SetQuery("no-hit");Check(w.Filtered().Count==0,"empty search");
            w.Collapse();Pump(460);Check(!w.Expanded && w.Scene.Children.Count==1 && w.Width<=55 && !w.Fan.Painting,"return to single idle flower");
            for(int i=0;i<=2;i++)
            {
                w.SetLook(i,false);w.SetGroup(2);w.Collapse();Check(w.Material==i,"material "+i);
            }
            bool inside=true;
            foreach(var rect in new[]{area,new Rect(0,0,1280,680),new Rect(0,0,800,600),new Rect(0,42,1920,1038),new Rect(50,0,930,630)})
            {
                w.Position(rect);bar.Refresh(rect,false);
                foreach(var layer in new Window[]{w,bar})inside&=rect.Contains(new Rect(layer.Left,layer.Top,layer.Width,layer.Height));
                w.SetGroup(2);inside&=rect.Contains(new Rect(w.Left,w.Top,w.Width,w.Height));w.Collapse();
            }
            Check(inside,"placement in five work areas");
            for(int i=0;i<45;i++){w.SetGroup(i%4+1);w.Collapse();}
            Pump(350);
            Pump(120);Check(w.Scene.Children.Count==1 && !w.Fan.Painting,"45 open and close cycles");
            opt.Material=1;opt.NoDock=true;opt.Save();
            var read=new Preferences();read.Load();Check(read.Material==1&&read.NoDock,"persist material and layer settings");
            bar.Close();w.Close();app.Shutdown();
        }
        static void TestRestart(Session s)
        {
            s.Lease.Restore();
            var samples=s.Entries;
            var all=Store.Scan(false);
            foreach(var x in all)x.Group=3;
            Choices.Save(false,all);Profile.Save(false,all,true);
            using(var restart=new Session())Check(Profile.Load(restart)&&!restart.Demo&&restart.Entries.Count==all.Count,"new process session selects only approved group");
            Check(Profile.Load(s) && !s.Demo && s.Entries.Count==all.Count && s.Entries.All(e=>e.Group==3),"authenticated restart restores exact simulated IDs");
            var extra=Store.Child(Store.Root(false),"新建合成目录");
            Directory.CreateDirectory(extra);
            Check(Profile.Load(s)&&s.Entries.All(x=>x.Path!=extra),"exclude extra directory on restart");
            s.Lease.Apply(false,s.Entries);
            Check((File.GetAttributes(extra)&(FileAttributes)6)==0,"leave extra directory visible");
            s.Lease.Restore();Profile.Disarm();
            Check(!Profile.Load(s)&&!s.Demo,"restore disarms automatic hiding");
            Profile.Save(false,all,true);
            Choices.Save(false,all.Skip(1).ToList());
            Check(!Profile.Load(s) && s.Warning!=null && !s.Lease.Active,"identity mismatch disables entire lease");
            s.Change(true,samples,true);
        }
        static void CoreTests(Session s)
        {
            var list=s.Entries;
            Check(list.Count==12 && list.All(e=>e.Valid() && Path.GetDirectoryName(e.Path)==Store.Demo),"12 fresh test folders confined to demo root");
            var control=Path.Combine(Store.Demo,"保留在外的示例.txt");
            string before=Fingerprint(Store.Demo);
            var attrs=list.Select(e=>File.GetAttributes(e.Path)).ToArray();
            Reject(delegate{Store.Child(Store.Demo,@"..\anything");},"reject traversal");
            Reject(delegate{Store.Child(Store.Demo,".");},"reject dot");
            Reject(delegate{Store.Child(Store.Demo,@"C:\other");},"reject absolute path");
            Reject(delegate{using(var f=new Folder(control,true)){};},"reject regular file");
            var bogus=list[1].Copy(); bogus.Id="bad";
            Reject(delegate{s.Lease.Apply(true,new List<Entry>{list[0],bogus});},"reject stale file identity");
            Check(!File.Exists(Store.Journal) && File.GetAttributes(list[0].Path)==attrs[0],"batch validation before writes");
            s.Lease.Apply(true,list);
            Check(File.Exists(Store.Journal)&&Store.Load().Split('\n').Length==13,"protected recovery journal persisted");
            Check(list.All(e=>e.Valid() && (File.GetAttributes(e.Path)&(FileAttributes)6)==(FileAttributes)6),"hidden and system flags on only top-level demo directories");
            Check(list.All(e=>File.ReadAllText(Path.Combine(e.Path,"示例.txt")).Contains(e.Name)),"all original paths still readable");
            Check(Fingerprint(Store.Demo)==before,"paths, file hashes, file timestamps and file attributes unchanged");
            Check((File.GetAttributes(control)&(FileAttributes)6)==0,"unselected control still visible");
            Reject(delegate{s.Lease.Apply(true,list);},"prevent duplicate lease");
            s.Lease.Restore();
            Check(!File.Exists(Store.Journal)&&attrs.SequenceEqual(list.Select(e=>File.GetAttributes(e.Path))),"restore exact original folder attributes");
            s.Lease.Restore();Check(Fingerprint(Store.Demo)==before,"idempotent restore");
            var one=list[0];
            s.Lease.Apply(true,new List<Entry>{one});
            Check(Store.Scan(true).Count==11,"1 selected and 11 untouched");
            File.SetAttributes(one.Path,File.GetAttributes(one.Path)|FileAttributes.Archive);
            s.Lease.Restore();
            Check((File.GetAttributes(one.Path)&FileAttributes.Archive)!=0,"preserve unrelated concurrent attribute changes");
            File.SetAttributes(one.Path,attrs[0]);
            string swap=Path.Combine(Store.Demo,"单独的合成替换项");
            Directory.CreateDirectory(swap);
            string id;using(var h=new Folder(swap,false)){id=h.Id;}
            Store.Save("demo\n"+id+"\t"+one.Name);
            File.SetAttributes(swap,File.GetAttributes(swap)|(FileAttributes)6);
            Store.Recover();
            Check((File.GetAttributes(swap)&(FileAttributes)6)==0 && File.GetAttributes(one.Path)==attrs[0],"same-name mismatch ignored, same-root identity recovery");
            Store.Save("demo\n"+new string('0',40)+"\t"+one.Name);
            Reject(Store.Recover,"do not change unknown replacement");
            Check(File.Exists(Store.Journal),"retain unresolved journal");
            File.Delete(Store.Journal);
            for(int n=0;n<10;n++){s.Lease.Apply(true,list);s.Lease.Restore();}
            Check(Fingerprint(Store.Demo)==before && attrs.SequenceEqual(list.Select(e=>File.GetAttributes(e.Path))),"10 repeated transactions without data or attribute drift");
            var option=list[0].Copy();option.Group=3;
            Choices.Save(true,new List<Entry>{option});
            var profile=Choices.Selected(true,Store.Scan(true));
            Check(profile.Count==1 && profile[0].Id==option.Id && profile[0].Group==3,"persist a category and a single selection by ID");
            Choices.Save(true,list);
            Check(Choices.Selected(false,list).Count==0,"live selection defaults to none");
            s.Lease.Apply(true,list);
        }
        static void Simulation(Session s)
        {
#if DECK_TESTS
            string root=Store.Root(false);
            if(root!=Path.Combine(Store.Home,"模拟桌面")||Directory.Exists(root))throw new IOException("Expected a fresh simulated desktop.");
            Directory.CreateDirectory(root);
            foreach(string name in new[]{"项目 A","B & C","只读目录","原本隐藏","原本系统"})
            {
                string path=Store.Child(root,name);
                Directory.CreateDirectory(path);Store.Fresh(Path.Combine(path,"测试.txt"),name);
                if(name=="原本隐藏")File.SetAttributes(path,FileAttributes.Hidden);
                if(name=="原本系统")File.SetAttributes(path,FileAttributes.System);
                if(name=="只读目录")File.SetAttributes(path,FileAttributes.ReadOnly);
            }
            var list=Store.Scan(false);
            Check(list.Count==3 && list.All(e=>!e.Name.StartsWith("原本")),"simulated desktop ignores pre-hidden and system directories");
            var snapshot=Fingerprint(root);
            var original=list.Select(e=>File.GetAttributes(e.Path)).ToArray();
            var preview=s.Entries;
            s.CanHide=true;
            s.Change(false,list,false);
            Check(!s.Lease.Active && Store.Scan(true).Count==12 && Store.Scan(false).Count==3,"switching to launch-only restores previous group");
            var project=list.First(e=>e.Name=="项目 A");
            string originalPath=project.Path;
            var reference=Path.Combine(originalPath,"测试.txt");
            Check(Fingerprint(root)==snapshot && original.SequenceEqual(list.Select(e=>File.GetAttributes(e.Path))) && !File.Exists(Store.Journal),
                "links only leaves directory attributes, contents and existing paths untouched");
            var previousDir=Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(originalPath);
                Check(Path.GetFullPath("测试.txt")==reference && File.ReadAllText("测试.txt")==project.Name,
                    "workspace still resolves a relative reference at its original address");
                Check(Directory.EnumerateDirectories(root).Contains(originalPath) && project.Valid(),
                    "links only remains discoverable and preserves the original file ID");
            }finally{Directory.SetCurrentDirectory(previousDir);}
            s.Change(false,list,true);
            Check(s.Lease.Active && list.All(e=>e.Valid()) && Store.Scan(false).Count==0,"opt-in lease on isolated simulated desktop");
            Check(File.ReadAllText(reference)==project.Name && project.Path==originalPath && project.Valid(),"an existing absolute reference still resolves during optional hiding");
            Check((File.GetAttributes(Store.Child(root,"只读目录")) & FileAttributes.ReadOnly)!=0,"preserve read-only flag");
            s.Change(true,preview,true);
            Check(snapshot==Fingerprint(root) && original.SequenceEqual(list.Select(e=>File.GetAttributes(e.Path))),"return to demo restores simulated desktop");
            Check(Choices.Selected(false,Store.Scan(false)).Count==3 && s.Demo,"remember selection without auto-applying it");
            Reject(delegate{new Lease().Apply(false,preview);},"do not overlap two recovery journals");
#else
            throw new InvalidOperationException("Compile with the test switch.");
#endif
        }
        [STAThread] internal static int Main(string[] args)
        {
            Console.OutputEncoding=new UTF8Encoding(false);
            if(args.Length==1 && args[0]=="--proof")return 31;
            if(args.Length==1 && args[0]==Path.Combine(Store.Home,"收藏测试","研究 & 开发 01")){Console.WriteLine(args[0]);return 0;}
            try
            {
                if(Directory.Exists(Store.Demo)||Directory.Exists(Store.Data))throw new IOException("Use a fresh test output directory.");
                if(args.Length==1&&args[0]=="--find-window"){
                    FindWindowChecks();
                    Console.WriteLine("TOTAL "+done+" passed");return 0;
                }
                Art.SaveIcon(Path.Combine(Store.Home,"Stack.ico"));
                using(var fresh=new Session())Check(!fresh.Demo && !fresh.Entries.Any() && !Profile.Load(fresh) && !Directory.Exists(Store.Demo),"fresh profile has empty groups and never seeds or hides desktop items");
                ManualRecoveryChecks();
                DeploymentChecks();
                StartupChecks();
                ReliabilityChecks();
                FolderBadgeChecks();
                using(var s=new Session(true)){CoreTests(s); Simulation(s); TestRestart(s); ViewTests(s,args.Contains("--preview"));}
                Check(!File.Exists(Store.Journal)&&Store.Scan(true).Count==12,"clean application shutdown");
                Console.WriteLine("TOTAL "+done+" passed");return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
        }
    }
}
