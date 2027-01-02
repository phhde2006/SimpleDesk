#if DECK_TESTS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Deck
{
    internal sealed partial class Widget
    {
        internal Button ScopeSwitch{get{return scopeButton;}}
        internal bool AllScope{get{return allGroups;}}
        internal Button FirstChoice{get{return firstChoice;}}
        internal ScrollViewer SearchScroll{get{return scroll;}}
        internal string SearchStatus{get{return count.Text;}}
        internal bool TestFilterKey(Key key)
        {
            search.Focus();
            if(!search.IsKeyboardFocused)throw new InvalidOperationException("Expected an isolated desktop with keyboard focus.");
            var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(search),Environment.TickCount,key)
                {RoutedEvent=Keyboard.PreviewKeyDownEvent};
            search.RaiseEvent(e);return e.Handled;
        }
    }
    internal sealed partial class LooseWindow
    {
        internal void TestLoad(){Reload();}
        internal bool Reading{get{return scan!=null;}}
        internal LooseFiles CurrentFiles{get{return snapshot;}}
        internal string NoteText{get{return status.Text;}}
        internal void TestFilter(string value){filter.Text=value;}
        internal void TestSelect(int index)
        {
            var check=((DockPanel)((Border)rows.Children[index]).Child).Children.OfType<CheckBox>().Single();
            check.IsChecked=!check.IsChecked;
        }
        internal void TestForward(){Turn(1);}
        internal Button GroupButton(int group){return (Button)targets.Children[group-1];}
    }
    internal static partial class Tests
    {
        static void ClickFind(Button button)
        {
            if(!button.IsEnabled)throw new InvalidOperationException("button is disabled");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,button));
        }
        static void LayoutResults(Widget widget)
        {
            var size=new Size(widget.Width,widget.Height);
            widget.Scene.Measure(size);widget.Scene.Arrange(new Rect(size));
            widget.Scene.UpdateLayout();Pump(35);widget.Scene.UpdateLayout();
        }
        // Optional hosted check. WPF events are routed inside this test window only.
        static void NextResultFrame()
        {
            var frame=new DispatcherFrame();
            var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
            bool drawn=false;
            EventHandler listener=delegate{
                drawn=true;
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(delegate{frame.Continue=false;}));
            };
            timeout.Tick+=delegate{frame.Continue=false;};
            CompositionTarget.Rendering+=listener;
            try{timeout.Start();Dispatcher.PushFrame(frame);}
            finally{CompositionTarget.Rendering-=listener;timeout.Stop();}
            if(!drawn)throw new TimeoutException("No WPF rendering event.");
        }
        static void MeasureSearch(Widget w,string name,params string[] queries)
        {
            var times=new List<double>();
            for(int i=0;i<46;i++)
            {
                var clock=Stopwatch.StartNew();
                w.SetQuery(queries[i%queries.Length]);NextResultFrame();clock.Stop();
                if(i>=6)times.Add(clock.Elapsed.TotalMilliseconds);
            }
            times.Sort();
            Console.WriteLine("WPF {0} n=40 median={1:0.0} ms p95={2:0.0} ms",name,(times[19]+times[20])/2,times[37]);
        }
        static void FindWindowChecks()
        {
            if(!LaunchScope.Isolated||Store.Home!=Store.Account)throw new IOException("Use a test build in a fresh folder.");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            using(var session=new Session(true))
            {
                var w=new Widget(session,false);w.Position(new Rect(0,0,1536,864));
                var items=w.Book.Items;
                for(int i=0;i<121;i++){
                    string name=i==0||i==120?"查找同名.pdf":"查找不同"+i+".pdf";
                    items.Add(new Entry{Name=name,Linked=true,IsFile=true,Path=Path.Combine(Store.Home,"样例"+i,name),Group=i==0?1:i==120?4:2});
                }
                w.SetGroup(1);w.SetQuery("查找");w.Show();w.Activate();NextResultFrame();NextResultFrame();
                ClickFind(w.ScopeSwitch);NextResultFrame();
                Check(w.SearchTarget==null&&w.TestFilterKey(Key.Enter)&&w.SearchStatus.Contains("同名"),"duplicate Enter prompts for an explicit path");
                Check(w.TestFilterKey(Key.Down)&&w.FirstChoice.IsKeyboardFocused,"Down focuses the first explicit choice");
                for(int i=1;i<60;i++){
                    var row=Keyboard.FocusedElement as Button;
                    if(row==null||!row.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)))throw new InvalidOperationException("Missing row "+i);
                    NextResultFrame();
                    var result=Keyboard.FocusedElement as Button;
                    if(result==null||!AutomationProperties.GetName(result).EndsWith(items[i].Path,StringComparison.Ordinal))
                        throw new InvalidOperationException("Unexpected keyboard target "+i);
                }
                Check(w.SearchScroll.VerticalOffset>0,"keyboard traversal visits all 60 paths and scrolls forward");
                Check(w.TestFilterKey(Key.PageDown)&&w.SearchTarget==items[60]&&w.TestFilterKey(Key.PageDown)&&w.SearchTarget==null
                    &&w.TestFilterKey(Key.PageUp)&&w.SearchTarget==items[60],"PageDown and PageUp set the right target on pages 2, 3 and 2");
                w.SetQuery("无匹配");
                Check(w.SearchTarget==null&&w.FirstChoice==null&&w.TestFilterKey(Key.Enter),"empty result consumes Enter without a target");
                // Single-group duplicate name protection & explicit full path display
                items.Clear();
                string singleA=Path.Combine(Store.Home,"单组甲","同名报告.pdf"),singleB=Path.Combine(Store.Home,"单组乙","同名报告.pdf");
                items.Add(new Entry{Name="同名报告.pdf",Linked=true,IsFile=true,Path=singleA,Group=1});
                items.Add(new Entry{Name="同名报告.pdf",Linked=true,IsFile=true,Path=singleB,Group=1});
                items.Add(new Entry{Name="唯一报告.pdf",Linked=true,IsFile=true,Path=Path.Combine(Store.Home,"单组丙","唯一报告.pdf"),Group=1});
                ClickFind(w.ScopeSwitch); // return to single-group scope
                w.SetGroup(1);w.SetQuery("报告");NextResultFrame();
                Check(!w.AllScope&&w.SearchTarget==null&&w.FirstChoice!=null&&
                    AutomationProperties.GetName(w.FirstChoice).EndsWith(singleA,StringComparison.Ordinal)&&
                    w.TestFilterKey(Key.Enter)&&w.SearchStatus.Contains("同名"),
                    "single-group duplicate suppresses implicit Enter and displays full path");
                Check(w.TestFilterKey(Key.Down)&&w.FirstChoice.IsKeyboardFocused,
                    "single-group duplicate allows Down to focus the explicit path choice");
                w.SetQuery("唯一报告");NextResultFrame();
                Check(!w.AllScope&&w.SearchTarget!=null&&w.SearchTarget.Name=="唯一报告.pdf",
                    "single-group unique query keeps normal Enter target");
                items.Clear();
                for(int i=0;i<1000;i++){
                    string name="资料样本"+i.ToString("D4")+".pdf";
                    items.Add(new Entry{Name=name,Linked=true,IsFile=true,Path=Path.Combine(Store.Home,"Archive",name),Group=1+i%4});
                }
                w.SetGroup(3);ClickFind(w.ScopeSwitch);NextResultFrame();NextResultFrame();
                MeasureSearch(w,"same first page","资料样本","资料");
                MeasureSearch(w,"different results","样本00","样本02","样本04","样本09");
                MeasureSearch(w,"narrowing","样本","样本0","样本00","样本003","样本0035","样本0035Q");
                w.Close();
            }
            app.Shutdown();
        }
        static void FindDesktopChecks(Entry original,Library book)
        {
            string root=Store.Root(false);
            if(!LaunchScope.Isolated||Store.Account!=Store.Home||root!=Path.Combine(Store.Home,"模拟桌面"))
                throw new IOException("Desktop checks must use the test desktop.");
            using(var session=DeploymentSession(original))
            {
                string earlier=Path.Combine(root,"部署前的报告.pdf"),later=Path.Combine(root,"部署后的配图.jpg");
                Store.Fresh(earlier,"before");
                // Deployment owns temporary folder icons. Undo must remove those
                // while preserving the exact original set plus the new arrival.
                var originalPaths=Directory.GetFiles(root,"*",SearchOption.AllDirectories).Concat(new[]{later}).ToArray();
                Deployment.Begin(session,book,false,false);
                Store.Fresh(later,"after");
                string before=FileMarks(originalPaths),deployed=Fingerprint(root);
                Func<LooseFiles> read=delegate{
                    LooseFiles.Ready(session,book);
                    return LooseFiles.Scan(Store.Root(session.Demo),new HashSet<string>(book.Combined(session.Entries).Select(e=>e.Path),
                        StringComparer.OrdinalIgnoreCase),CancellationToken.None);
                };
                var available=read();
                Check(!session.Demo&&available.Items.Any(f=>f.Path==earlier)&&available.Items.Any(f=>f.Path==later)
                    &&available.Items.All(f=>Path.GetDirectoryName(f.Path)==root),"simulated personal desktop includes pre- and post-deployment files only at top level");
                var batch=available.Items.Where(f=>f.Path==earlier||f.Path==later).ToList();
                Check(available.Assign(session,book,batch,2)==2&&read().Items.All(f=>f.Path!=earlier&&f.Path!=later),
                    "desktop files leave the pending list after assignment with deployment active");
                Check(Fingerprint(root)==deployed,"assignment keeps all desktop originals and active deployment files intact");
                Deployment.Undo(session,true);
                var restored=new Library();
                Check(!Deployment.Exists&&!Deployment.Hidden&&Fingerprint(root)==before&&
                    restored.Items.Count(e=>e.Group==2&&(e.Path==earlier||e.Path==later))==2,
                    "undo restores the desktop and preserves new explicit references as well as the originals");
                foreach(var entry in book.Items.Where(e=>e.Path==earlier||e.Path==later).ToList())book.Forget(entry);
                Check(read().Items.Count(f=>f.Path==earlier||f.Path==later)==2&&Fingerprint(root)==before,
                    "removing both references after undo makes the files eligible again without touching the originals");
            }
        }
        static void FindChecks(Widget w,Session session)
        {
            var book=w.Book;
            if(!LaunchScope.Isolated||Store.Account!=Store.Home||!session.Demo||Store.Root(true)!=Path.Combine(Store.Home,"体验区")||book.Items.Any())
                throw new IOException("Expected an isolated demo with no file references.");
            var sample=new List<Entry>();
            for(int i=0;i<121;i++){
                string name=(i==0||i==120)?"查找同名.pdf":"查找材料"+i+".PDF";
                sample.Add(new Entry{Group=i==0?3:i==120?4:1,IsFile=true,Linked=true,Name=name,
                    Path=Path.Combine(Store.Home,"模拟来源"+i,"同一父名",name)});
            }
            book.Items.AddRange(sample);
            w.SetGroup(3);w.SetQuery("查找");
            Check(w.Filtered().SequenceEqual(sample.Take(1))&&!w.AllScope,"search starts in original group");
            ClickFind(w.ScopeSwitch);
            Check(w.AllScope&&w.Group==3&&w.Filtered().SequenceEqual(sample),"toggle keeps query, current group first, then stable group order");
            Check(w.SearchTarget==null&&w.FirstChoice!=null&&AutomationProperties.GetName(w.FirstChoice).Contains(sample[0].Path),
                "same name on another page suppresses implicit Enter, keeps explicit path choice");
            var panel=w.Scene.Children.OfType<Border>().Single();
            Check(!panel.AllowDrop&&DragPaths(panel,DragDrop.PreviewDropEvent,new[]{sample[0].Path})==DragDropEffects.None,
                "cross-group list cannot accidentally regroup a drop");
            LayoutResults(w);
            var initial=w.FirstChoice;
            var results=(StackPanel)w.SearchScroll.Content;
            Check(results.Children.OfType<Button>().Count()<60&&w.SearchScroll.ScrollableHeight>0,"first paint defers off-screen rows");
            w.SearchScroll.ScrollToBottom();LayoutResults(w);
            var paths=results.Children.OfType<Button>().Select(AutomationProperties.GetName).ToList();
            Check(paths.Count==61&&paths.Last()=="下一页"&&sample.Take(60).Select((e,i)=>paths[i].EndsWith(e.Path,StringComparison.Ordinal)).All(v=>v)
                &&w.SearchTarget==null,"scrolling exposes all 60 items in order, before the pager and without changing Enter");
            w.SetQuery("查找 ");LayoutResults(w);
            Check(w.SearchScroll.VerticalOffset==0&&w.FirstChoice==initial&&w.SearchTarget==null,"same matches reuse rows and return to the top");
            w.TestGroupPage(1);Check(w.SearchTarget==sample[60],"unique page in all groups targets item 61");
            w.SearchScroll.ScrollToBottom();LayoutResults(w);
            Check(((StackPanel)w.SearchScroll.Content).Children.OfType<Button>().Any(b=>AutomationProperties.GetName(b).EndsWith(sample[119].Path,StringComparison.Ordinal))
                &&w.SearchTarget==sample[60],"second page can reach the last row and keeps item 61 as its Enter target");
            w.TestGroupPage(1);Check(w.SearchTarget==null&&AutomationProperties.GetName(w.FirstChoice).Contains(sample[120].Path),
                "duplicate on page three also requires explicit selection");
            w.SetQuery("查找材料50.pdf");Check(w.SearchTarget==sample[50],"new case-insensitive query resets to first result");
            w.SetQuery("不匹配任何查找项");
            Check(w.SearchTarget==null&&w.FirstChoice==null&&!w.Filtered().Any(),"no stale target or focus row on empty cross-group result");
            w.SetQuery("查找材料50");ClickFind(w.ScopeSwitch);
            Check(!w.AllScope&&w.SearchTarget==null&&panel.AllowDrop,"return to original group keeps text and restores drops");
            ClickFind(w.ScopeSwitch);w.HideList();w.SetGroup(2);
            Check(!w.AllScope&&w.Filtered().All(e=>e.Group==2),"new panel defaults to its own group");
            // Single-group cross-page duplicate protection (items 0 and 60 share the same name inside Group 2)
            var singleDup=new List<Entry>();
            for(int i=0;i<62;i++){
                string name=(i==0||i==60)?"单组跨页同名.pdf":"单组文件"+i+".pdf";
                singleDup.Add(new Entry{Group=2,IsFile=true,Linked=true,Name=name,
                    Path=Path.Combine(Store.Home,"单组目录"+i,"同父名",name)});
            }
            book.Items.AddRange(singleDup);
            w.SetGroup(2);w.SetQuery("单组");
            Check(!w.AllScope&&w.SearchTarget==null&&w.FirstChoice!=null&&
                AutomationProperties.GetName(w.FirstChoice).EndsWith(singleDup[0].Path,StringComparison.Ordinal),
                "single-group cross-page duplicate suppresses implicit Enter and exposes full path");
            w.TestGroupPage(1);
            Check(!w.AllScope&&w.SearchTarget==null&&w.FirstChoice!=null&&
                AutomationProperties.GetName(w.FirstChoice).EndsWith(singleDup[60].Path,StringComparison.Ordinal),
                "single-group duplicate on page two also requires explicit path selection");
            w.SetQuery("单组文件15.pdf");
            Check(!w.AllScope&&w.SearchTarget==singleDup[15],"single-group unique match keeps Enter target");
            book.Items.RemoveAll(singleDup.Contains);
            book.Items.RemoveAll(sample.Contains);w.HideList();

            string root=Store.Root(true);
            string target=Path.Combine(root,"归组试验.PDF"),second=Path.Combine(root,"归组插图.png");
            File.WriteAllText(target,"report");File.WriteAllText(second,"image");
            foreach(string name in new[]{"~$草稿.docx","文件.lnk","链接.url","资料.pdf.exe","未完.pdf.part","隐藏.txt","系统.txt"})
                File.WriteAllText(Path.Combine(root,name),"excluded");
            File.SetAttributes(Path.Combine(root,"隐藏.txt"),FileAttributes.Hidden);
            File.SetAttributes(Path.Combine(root,"系统.txt"),FileAttributes.System);
            File.SetLastWriteTimeUtc(target,DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(second,DateTime.UtcNow.AddDays(-1));
            Check(new[]{".pdf",".DOCX",".Xlsx",".pptx",".txt",".png",".JPG",".jpeg"}.All(ext=>LooseFile.Eligible("示例"+ext,FileAttributes.Normal))&&
                new[]{FileAttributes.Offline,FileAttributes.ReparsePoint,FileAttributes.Directory,(FileAttributes)0x00400000,(FileAttributes)0x40000}
                .All(attr=>!LooseFile.Eligible("占位文件.docx",attr)),"eligible extensions, offline files and recall flags");
            Func<LooseFiles> read=delegate{return LooseFiles.Scan(root,new HashSet<string>(book.Combined(session.Entries).Select(e=>e.Path),StringComparer.OrdinalIgnoreCase),CancellationToken.None);};
            var first=read();
            Check(first.Items.Count==3&&first.Items.Last().Path==target&&first.Items[1].Path==second&&!first.Partial&&first.Skipped==0,
                "only ordinary top-level files, no temporary or child files, newest first");
            var batch=first.Items.Skip(1).ToArray();
            Reject(delegate{LooseFiles.Scan(root,new HashSet<string>(),new CancellationToken(true));},"cancelled read cannot publish a stale snapshot");
            Reject(delegate{first.Assign(session,book,new[]{read().Items.First()},2);},"reject file objects from a different snapshot");
            Reject(delegate{first.Assign(session,book,new LooseFile[0],2);},"empty assignment cannot write");
            var unchanged=File.ReadAllBytes(Library.Pathname);
            File.AppendAllText(target," revised");
            Reject(delegate{first.Assign(session,book,batch,2);},"one changed file rejects entire selection");
            Check(File.ReadAllBytes(Library.Pathname).SequenceEqual(unchanged)&&book.Items.Count==0,"metadata mismatch leaves original collection intact");
            var fresh=read();
            var pair=fresh.Items.Where(f=>f.Path==target||f.Path==second).ToArray();
            string moved=second+".tmp";
            File.Move(second,moved);
            try{Reject(delegate{fresh.Assign(session,book,pair,2);},"one missing file rejects the entire batch");}
            finally{File.Move(moved,second);}
            using(var held=new FileStream(second,FileMode.Open,FileAccess.Write,FileShare.None))
                Reject(delegate{fresh.Assign(session,book,pair,1);},"file held for writing rejects the batch");
            bool was=session.Blocked;session.Blocked=true;
            try{Reject(delegate{fresh.Assign(session,book,pair,2);},"blocked session refuses writes");}finally{session.Blocked=was;}
            using(var held=new FileStream(Library.Pathname,FileMode.Open,FileAccess.Read,FileShare.None))
                Reject(delegate{fresh.Assign(session,book,pair,2);},"locked saved collection cannot be overwritten");
            Check(File.ReadAllBytes(Library.Pathname).SequenceEqual(unchanged)&&book.Items.Count==0,"blocked reads do not commit a subset");
            var old=new Library();
            session.AddToGroup(2,new[]{target},book);
            Reject(delegate{fresh.Assign(session,book,pair,1);},"stale selection cannot reassign an existing path");
            Reject(delegate{fresh.Assign(session,old,pair,1);},"changed collection on disk rejects stale in-memory library");
            Check(book.Items.Single().Group==2&&new Library().Items.Single().Group==2&&read().Items.All(f=>f.Path!=target),"existing assignment excluded and untouched");
            book.Forget(book.Items.Single());
            Check(read().Items.Any(f=>f.Path==target),"removing a reference makes the original eligible again");
            var before=Fingerprint(root);
            Check(fresh.Assign(session,book,pair,3)==2&&new Library().Items.Count(e=>e.Group==3)==2&&read().Items.Count==1,
                "successful multi-select persists once in the existing format");
            foreach(var entry in book.Items.ToList())book.Forget(entry);
            Check(before==Fingerprint(root),"grouping and removal preserve original contents, timestamps and attributes");

            for(int i=0;i<25;i++)File.WriteAllText(Path.Combine(root,"翻页选项"+i.ToString("D2")+".txt"),"fixture");
            var view=new LooseWindow(new UI(),session,book);
            view.TestLoad();view.TestLoad();
            for(int step=0;view.Reading&&step<200;step++)Pump(15);
            Check(view.CurrentFiles!=null&&view.CurrentFiles.Items.Count==28&&!view.GroupButton(2).IsEnabled,
                "latest background read wins and no action enabled before choice");
            view.TestFilter("翻页选项");view.TestSelect(0);view.TestForward();view.TestSelect(0);
            Check(view.GroupButton(2).IsEnabled,"selection persists across pages");
            view.TestFilter("归组试验");
            Check(!view.GroupButton(2).IsEnabled&&view.NoteText.Contains("筛选外"),"filtered-out selections block submission");
            view.TestFilter("");ClickFind(view.GroupButton(2));
            Check(view.Changed&&view.NoteText.Contains("2 项")&&book.Items.Count==2&&view.CurrentFiles.Items.Count==26
                &&book.Items.All(e=>e.Group==2&&e.Name.StartsWith("翻页选项")),"actual group button commits visible multi-page choices and updates list");
            view.TestLoad();view.Close();Pump(60);
            Check(!view.Reading&&view.CurrentFiles==null,"closed window ignores pending background results");
            foreach(var entry in book.Items.ToList())book.Forget(entry);
        }
    }
}
#endif
