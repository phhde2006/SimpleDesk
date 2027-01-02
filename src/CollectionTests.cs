#if DECK_TESTS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Deck
{
    internal sealed partial class Widget
    {
        internal Entry SearchTarget {get{return pageFirst;}}
        internal void TestGroupPage(int step){TurnGroupPage(step);}
    }
    internal static partial class Tests
    {
        // Raise native WPF events on the actual flower, sector button and list. The normal
        // non-public event-args constructor is populated by OLE in a running shell session.
        static DragDropEffects DragPaths(UIElement target,RoutedEvent kind,string[] paths)
        {
            var data=new DataObject();data.SetData(DataFormats.FileDrop,paths,false);
            var ctor=typeof(DragEventArgs).GetConstructors(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance)
                .Single(c=>c.GetParameters().Length==5);
            var args=(DragEventArgs)ctor.Invoke(new object[]{data,DragDropKeyStates.LeftMouseButton,DragDropEffects.All|DragDropEffects.Link,target,new Point()});
            args.RoutedEvent=kind;target.RaiseEvent(args);
            return args.Handled?args.Effects:DragDropEffects.None;
        }
        static void CollectionChecks(Widget w,DockLayer bar,Rect area,Session session,bool preview)
        {
            DesktopLinkChecks();
            BrowserWiringChecks(bar,area);
            var initial=Personal.Load();
            Check(initial.Labels.SequenceEqual(Store.Defaults)&&initial.Favorite==""&&initial.Priority==""&&initial.Editor==""&&!initial.Locked,
                "no program, favorite or personal labels required on a new account");
            string root=Path.Combine(Store.Home,"收藏测试"),folder=Path.Combine(root,"研究 & 开发 01");
            Directory.CreateDirectory(folder);
            var items=new[]{"要点.txt","图例.png","报价.xlsx","会议.mp4","原稿.PDF","图纸.3mf","资料.zip","草稿","音频.wav",
                "脚本.cs","工作区.code-workspace","自定义.abcxyz"}.Select(n=>Path.Combine(root,n)).ToList();
            items.Add(Path.Combine(folder,"要点.txt"));
            foreach(string path in items)File.WriteAllText(path,"test fixture");
            string priority=Path.Combine(root,"小工具.lnk");MakeLink(priority);
            string planet=Path.Combine(root,"Project Memory OS.lnk");MakeLink(planet);
            items.Add(priority);items.Add(folder);
            string fingerprint=Fingerprint(root);var managedIds=session.Entries.Select(e=>e.Id).ToArray();
            Check(w.Book.Items.Count==0&&!w.Book.Locked,"empty file index is writable");
            Check(DropItems.Mode(DragDropEffects.All|DragDropEffects.Link,true)==DragDropEffects.Link
                &&DropItems.Mode(DragDropEffects.Move|DragDropEffects.Copy,true)==DragDropEffects.Copy
                &&DropItems.Mode(DragDropEffects.Move,true)==DragDropEffects.None
                &&DropItems.Mode(DragDropEffects.All,false)==DragDropEffects.None,"Explorer drops cannot request a source move or accept arbitrary text");
            w.Fan.ShowFan(false,false);
            var faces=w.Fan.Children.OfType<Button>().ToArray();
            Check(DragPaths(faces[4],DragDrop.DragEnterEvent,items.ToArray())==DragDropEffects.Link&&w.Fan.ReceivingDrop&&w.Fan.IsOpen,
                "file drag over the idle flower opens the menu while Explorer has focus");
            Check(DragPaths(faces[0],DragDrop.DragOverEvent,items.ToArray())==DragDropEffects.Link&&w.Fan.ReceivingDrop,
                "crossing a sector holds the menu open");
            Check(DragPaths(faces[0],DragDrop.DropEvent,items.Take(2).ToArray())==DragDropEffects.Link&&w.Group==1&&!w.Fan.ReceivingDrop&&w.Book.Items.Count==2,
                "drop on the first leaf creates references and opens that group");
            var panel=w.Scene.Children.OfType<Border>().Single();
            Check(DragPaths(panel,DragDrop.PreviewDropEvent,items.Skip(2).ToArray())==DragDropEffects.Link&&w.Book.Items.Count==items.Count,
                "drop inside the file list adds remaining file and folder references");
            w.AddReferences(1,items.Concat(items).ToArray());
            Check(w.Book.Items.Count==items.Count&&w.Filtered().Count==items.Count+3&&w.Book.Items.Count(e=>e.IsFile)==items.Count-1,
                "multi-file picker and drop accept mixed extensions, extensionless files and an external folder once");
            Check(w.Book.Items.All(e=>e.Valid()&&e.Linked)&&File.Exists(priority)&&w.Book.Items.Any(e=>e.Path==priority&&e.IsFile),
                "shortcuts are referenced without dereferencing their targets");
            var batch=Enumerable.Range(0,121).Select(i=>new Entry{Group=1,Linked=true,IsFile=true,
                Path=Path.Combine(root,"分页"+i+".txt"),Name="分页"+i+".txt"}).ToList();
            w.Book.Items.AddRange(batch);
            w.SetQuery("分页");
            Check(w.SearchTarget==batch[0],"search starts on first match");
            w.TestGroupPage(1);
            Check(w.SearchTarget==batch[60],"Enter targets item 61 on second group page");
            w.TestGroupPage(1);
            Check(w.SearchTarget==batch[120],"last partial page has its own Enter target");
            w.TestGroupPage(1);
            Check(w.SearchTarget==batch[120],"PageDown stops at the last page");
            w.TestGroupPage(-1);
            Check(w.SearchTarget==batch[60],"PageUp restores the preceding target");
            w.SetQuery("分页99");
            Check(w.SearchTarget==batch[99],"new query resets page and target");
            w.SetQuery("分页空");
            Check(w.SearchTarget==null,"no match clears the previous Enter target");
            w.Book.Items.RemoveAll(batch.Contains);
            w.SetQuery("要点");Check(w.Filtered().Count==2,"same filename in two parent folders remains selectable");
            w.SetQuery(".pdf");Check(w.Filtered().Count==1&&w.Filtered()[0].IsFile,"extension search is case insensitive");
            var doc=w.Filtered()[0];var open=Widget.FileLaunch(doc);
            Check(open.FileName==doc.Path&&open.UseShellExecute&&open.Arguments=="","document opens by exact path through its Windows association");
            w.Regroup(doc,2);w.SetGroup(2);w.SetQuery(".pdf");
            Check(w.Filtered().Single().Path==doc.Path&&new Library().Items.Single(e=>e.Path==doc.Path).Group==2,"regrouping a file survives restart");
            w.AddReferences(4,new[]{doc.Path,doc.Path});
            var again=new Library();
            Check(again.Items.Count==items.Count&&again.Items.Single(e=>e.Path==doc.Path).Group==4&&again.Items.Select(e=>e.Path).SequenceEqual(items),
                "re-adding an item updates only the selected group and preserves order");
            var prior=session.Entries[0];int was=prior.Group;
            w.AddReferences(4,new[]{prior.Path});
            Check(prior.Group==4&&w.Book.Items.Count==items.Count&&w.Filtered().Any(x=>x==prior),"dragging an already managed folder reassigns the existing entry without duplicating it");
            w.Regroup(prior,was);
            Check(!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Store.Data,"分组收藏.bin"))).Contains(root),"no plaintext personal paths in saved collection");
            Reject(delegate{w.Book.Add(new[]{items[0],Path.Combine(root,"missing")},3,session.Entries);},"invalid multi-add is atomic");
            Check(new Library().Items[0].Group==1,"failed batch preserves previous choices");
            Reject(delegate{w.Book.Add(new[]{session.Entries[0].Path},2,session.Entries);},"managed desktop folder cannot be linked twice");
            Reject(delegate{w.Book.Add(new[]{Store.Data},2,session.Entries);},"internal state is not an attachment");
            Reject(delegate{w.Book.Add(new[]{@"..\rel.txt"},1,session.Entries);},"relative names do not pass the reference picker");
            Check(!LocalRecord.LocalPath(@"\\host\share\sample")&&!LocalRecord.LocalPath(@"X:\report.pdf:stream")&&
                  !LocalRecord.LocalPath(@"X:\a\..\b")&&!LocalRecord.LocalPath("not-a-path"),"unsupported or ambiguous path forms are refused");
            var chosen=initial.Copy();
            chosen.Favorite=folder;chosen.Priority=priority;chosen.Editor=typeof(Tests).Assembly.Location;
            chosen.Labels=new[]{"","灵感","阅读","开发试验室","Archive 2026"};chosen.Save();
            var load=Personal.Load();load.ApplyNames();w.Fan.Updated();w.SetGroup(1);
            Check(load.Lines().SequenceEqual(chosen.Lines())&&Store.Groups.SequenceEqual(chosen.Labels),"four independent labels and three optional destinations persist");
            var controls=w.Fan.Children.OfType<Button>().Take(4).ToArray();
            Check(controls.Select(b=>AutomationProperties.GetName(b)).SequenceEqual(chosen.Labels.Skip(1)),"automation and keyboard labels follow renamed groups");
            Check(w.Book.Items.Count==items.Count&&session.Entries.Select(e=>e.Id).SequenceEqual(managedIds),"renaming leaves file membership and original folder identities intact");
            var dup=chosen.Copy();dup.Labels[4]=" 灵感 ";Reject(dup.Save,"ambiguous duplicate name rejected before replacing saved choices");
            var bad=chosen.Copy();bad.Labels[2]="\t";Reject(bad.Save,"empty group name rejected");
            var unsafeProgram=chosen.Copy();unsafeProgram.Editor=items[0];Reject(unsafeProgram.Save,"an arbitrary document cannot become the executable");
            Check(Personal.Load().Lines().SequenceEqual(chosen.Lines()),"invalid preferences leave prior names and links intact");
            var lead=Pins.Compose(new List<Pin>{Pins.Shortcut(priority)},folder,new[]{priority},priority);
            Check(lead.Count==3&&lead[0].Explorer&&lead[1].IsFolder&&lead[1].Name==Path.GetFileName(folder)&&lead[1].Target==folder&&lead[1].Image.PixelWidth==192
                &&lead[2].Priority&&lead[2].Link==priority&&!lead[2].IsPmos,"user folder second and any priority app third with duplicate suppression");
            Check(Pins.Compose(new List<Pin>(),"",new string[0],priority)[2].Priority,"default desktop shortcuts precede the optional priority application");
            Check(Pins.Compose(new List<Pin>(),root,new string[0]).Count==2,"no accidental auto-pin by filename inside the selected folder");
            var pmos=Pins.Compose(new List<Pin>(),root,new string[0],planet).Last();
            Check(pmos.Priority&&pmos.IsPmos&&pmos.Image==Pins.PlanetIcon()&&pmos.StartInfo().FileName==planet,"opt-in planet retains transparent artwork and original shortcut");
            Check(Pins.Read().Take(3).Select(e=>e.Name).SequenceEqual(lead.Select(e=>e.Name)),"real pin reader honors a fresh profile's optional entries");
            var external=w.Book.Items.Single(e=>!e.IsFile);
            var start=load.Launch(external);
            Check(!start.UseShellExecute&&start.Arguments=="\""+folder+"\""&&start.FileName==chosen.Editor,"preferred app receives only the selected absolute path");
            start.RedirectStandardOutput=true;start.StandardOutputEncoding=Encoding.UTF8;start.CreateNoWindow=true;
            using(var child=Process.Start(start)){
                Check(child.WaitForExit(8000)&&child.ExitCode==0&&child.StandardOutput.ReadToEnd().Trim()==folder,
                    "independent program received one intact argument with Chinese characters, spaces and ampersand");}
            load.CopyFirst=true;
            Check(load.Launch(external).Arguments=="","copy-and-start mode does not guess command line flags");
            var lost=load.Copy();lost.Editor=Path.Combine(root,"missing.exe");Reject(delegate{lost.Launch(external);},"removed editor cannot silently switch the launch target");
            var settings=new PersonalWindow(chosen,new UI(),1);
            var view=(FrameworkElement)settings.Content;var size=new Size(settings.Width,settings.Height);
            view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
            Check(ButtonTree(view).Count(b=>AutomationProperties.GetName(b).StartsWith("选择"))==3&&
                ButtonTree(view).Any(b=>AutomationProperties.GetName(b)=="保存"),"personal settings expose three selectors and an explicit save");
            if(preview){
                var img=new RenderTargetBitmap((int)(settings.Width*1.25),(int)(settings.Height*1.25),120,120,PixelFormats.Pbgra32);
                img.Render(view);Png(img,"settings.png");
                w.SetGroup(1);w.SetQuery("");Render("collection",area,w,bar,true,new Rect(926,155,610,554));
                w.HideList();w.Fan.TestFocus(2,230);Render("renamed",area,w,bar,true,new Rect(1264,210,272,444));
            }
            settings.Close();
            foreach(var item in w.Book.Items.ToList())w.Book.Forget(item);
            Check(!new Library().Items.Any()&&Fingerprint(root)==fingerprint&&session.Entries.Select(e=>e.Id).SequenceEqual(managedIds),
                "removing references preserves every original item, file hash, timestamp and desktop identity");
            var offline=Path.Combine(root,"临时引用.txt");File.WriteAllText(offline,"sample");
            w.Book.Add(new[]{offline},1,session.Entries);File.Delete(offline);
            var missing=w.Book.Items.Single();
            Check(!missing.Valid()&&!new Library().Items.Single().Valid(),"a missing source leaves a removable reference");
            Reject(delegate{Widget.FileLaunch(missing);},"missing reference does not relaunch anything");
            w.Book.Forget(missing);
            var restoreSamples=session.Entries;
            var rejected=new List<Entry>{external};
            session.Lease.Restore();
            Reject(delegate{session.Lease.Apply(false,rejected);},"linked folders never enter an attribute lease");
            session.Change(false,new List<Entry>(),false);
            using(var filesOnly=new Session()){
                Check(!Profile.Load(filesOnly)&&!filesOnly.Demo&&!filesOnly.Entries.Any()&&!filesOnly.Lease.Active,"a user can retain only file references after clearing managed folders");
            }
            session.Change(true,restoreSamples,true);
            initial.Save();initial.ApplyNames();w.Fan.Updated();w.HideList();
            Check(Pins.Read()[1].DesktopGroup&&!Pins.Read().Any(p=>p.Priority)&&Store.Groups.SequenceEqual(Store.Defaults),"clear personal choices without losing taskbar apps");
        }
    }
}
#endif
