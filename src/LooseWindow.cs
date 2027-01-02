using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Deck
{
    internal sealed partial class Widget
    {
        void OpenDesktop(){Safe(delegate{OpenFolder(Store.Root(session.Demo));Collapse();});}
        void ShowLooseFiles()
        {
            if(dialog||closing)return;
            dialog=true;
            try
            {
                if(personal.Locked)throw new IOException("分组名称无法读取，请先重新读取布局。");
                var window=new LooseWindow(ui,session,library){Owner=this};
                window.ShowDialog();
                if(closing)return;
                if(window.OpenGroup!=0)SetGroup(window.OpenGroup);
                else if(window.Changed)Redraw(false);
            }
            catch(Exception ex){Warn(ex.Message);}
            finally{dialog=false;}
        }
    }

    internal sealed partial class LooseWindow:Window
    {
        const int Portion=20;
        readonly UI ui;
        readonly Session session;
        readonly Library book;
        readonly StackPanel rows=new StackPanel();
        readonly HashSet<LooseFile> selected=new HashSet<LooseFile>();
        readonly TextBlock status,counter,paging;
        readonly ScrollViewer scroll;
        readonly Button previous,next,view;
        readonly UniformGrid targets=new UniformGrid{Columns=4,Rows=1};
        readonly TextBox filter;
        CancellationTokenSource scan;
        LooseFiles snapshot;
        List<LooseFile> matches=new List<LooseFile>();
        int page,lastGroup;
        internal int OpenGroup{get;private set;}
        internal bool Changed{get{return lastGroup!=0;}}

        internal LooseWindow(UI theme,Session current,Library library)
        {
            ui=theme;session=current;book=library;
            Title="桌面待归组";FontFamily=UI.Font;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Width=Math.Min(640,SystemParameters.WorkArea.Width-12);
            Height=Math.Min(600,SystemParameters.WorkArea.Height-12);
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;
            AllowsTransparency=true;Background=Brushes.Transparent;
            var card=ui.Surface(Width-44,Height-44,22);card.Margin=new Thickness(22);Content=card;
            var panel=new DockPanel{Margin=new Thickness(22,17,22,18)};card.Child=panel;
            var head=new DockPanel{Height=34};
            Place(panel,head,Dock.Top);
            Place(head,ui.Glyph(Art.Close,"关闭",Close,29),Dock.Right);
            Place(head,Link("刷新",Reload,54),Dock.Right);
            Place(head,Link(session.Demo?"打开体验区":"打开桌面目录",delegate{
                try{Widget.OpenFolder(Store.Root(session.Demo));}
                catch(Exception ex){Note(ex.Message);}
            },108),Dock.Right);
            Place(head,new Image{Source=Sakura.MakeFlower(),Width=25,Height=25,Margin=new Thickness(0,0,8,0)},Dock.Left);
            var title=ui.Label(Title,20,ui.Ink,true);
            title.MouseLeftButtonDown+=delegate{DragMove();};head.Children.Add(title);
            var intro=ui.Label((session.Demo?"体验区":"个人桌面")+"顶层的常用文档和图片，按修改时间排序。归组只添加入口。",13,ui.Muted);
            intro.TextWrapping=TextWrapping.Wrap;intro.Margin=new Thickness(0,6,0,11);
            intro.ToolTip="PDF、DOCX、XLSX、PPTX、TXT、PNG、JPG、JPEG。跳过隐藏、系统、离线、链接和临时项。";
            Place(panel,intro,Dock.Top);
            var bar=new DockPanel{Margin=new Thickness(9,2,5,2)};
            Place(bar,Art.Symbol(Art.Search,ui.Muted,17),Dock.Left);
            filter=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),FontFamily=UI.Font,
                FontSize=14,Foreground=ui.Ink,CaretBrush=ui.Ink,VerticalContentAlignment=VerticalAlignment.Center};
            AutomationProperties.SetName(filter,"筛选待归组文件");
            Place(bar,ui.Glyph(Art.Close,"清空筛选",delegate{filter.Clear();filter.Focus();},27),Dock.Right);
            var layer=new Grid{Margin=new Thickness(6,0,0,0)};
            var hint=ui.Label("按文件名筛选",14,ui.Muted);hint.Margin=new Thickness(3,0,0,0);hint.IsHitTestVisible=false;
            layer.Children.Add(hint);layer.Children.Add(filter);bar.Children.Add(layer);
            var query=ui.Card(10,ui.Subtle,bar);query.Margin=new Thickness(0,0,0,7);
            Place(panel,query,Dock.Top);
            var foot=new StackPanel{Margin=new Thickness(0,5,0,0)};Place(panel,foot,Dock.Bottom);
            var nav=new DockPanel{Height=32};foot.Children.Add(nav);
            next=ui.Glyph("M9,5 L16,12 9,19","下一页",delegate{Turn(1);},27);Place(nav,next,Dock.Right);
            paging=ui.Label("",13,ui.Muted);paging.MinWidth=48;paging.TextAlignment=TextAlignment.Center;Place(nav,paging,Dock.Right);
            previous=ui.Glyph(Art.Back,"上一页",delegate{Turn(-1);},27);Place(nav,previous,Dock.Right);
            Place(nav,Link("取消选择",delegate{selected.Clear();Draw();Prompt();},74),Dock.Right);
            counter=ui.Label("",13,ui.Ink,true);nav.Children.Add(counter);
            var feedback=new DockPanel{MinHeight=34,Margin=new Thickness(0,2,0,6)};
            view=Link("查看分组",delegate{OpenGroup=lastGroup;Close();},78);
            view.Visibility=Visibility.Collapsed;Place(feedback,view,Dock.Right);
            status=ui.Label("",13,ui.Accent,true);status.TextWrapping=TextWrapping.Wrap;status.MaxHeight=64;
            feedback.Children.Add(status);foot.Children.Add(feedback);
            foot.Children.Add(targets);
            for(int k=1;k<=4;k++)
            {
                int g=k;
                var label=ui.Label(Store.Groups[g],14,ui.Ink,true);
                label.TextAlignment=TextAlignment.Center;label.Margin=new Thickness(6,0,6,0);
                var button=ui.ActionButton(label,"归到“"+Store.Groups[g]+"”",delegate{Assign(g);},10,ui.Subtle);
                button.Height=37;button.Margin=new Thickness(3,0,3,0);targets.Children.Add(button);
            }
            scroll=new ScrollViewer{Content=rows,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            panel.Children.Add(scroll);
            filter.TextChanged+=delegate{
                hint.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Hidden;
                Filter();Prompt();
            };
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Escape){e.Handled=true;Close();}
                else if(e.Key==Key.F5){e.Handled=true;Reload();}
                else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;filter.Focus();filter.SelectAll();}
                else if(e.Key==Key.PageUp||e.Key==Key.PageDown){e.Handled=true;Turn(e.Key==Key.PageUp?-1:1);}
            };
            Loaded+=delegate{Reload();filter.Focus();};
            Closed+=delegate{CancelScan();};
            UpdateCount();
        }
        static void Place(DockPanel parent,UIElement child,Dock side)
        { DockPanel.SetDock(child,side);parent.Children.Add(child); }
        Button Link(string text,Action handler,double width)
        {
            var label=ui.Label(text,13,ui.Accent,true);label.TextAlignment=TextAlignment.Center;
            var button=ui.ActionButton(label,text,handler,8);button.Width=width;button.Height=29;return button;
        }
        void Note(string text){status.Text=text;status.ToolTip=text;}
        void CancelScan()
        {
            if(scan==null)return;
            scan.Cancel();scan.Dispose();scan=null;
        }
        void Reload()
        {
            CancelScan();selected.Clear();snapshot=null;Filter();Note("正在读取文件列表…");
            try
            {
                LooseFiles.Ready(session,book);
                string root=Store.Root(session.Demo);
                var known=new HashSet<string>(book.Combined(session.Entries).Select(e=>e.Path),StringComparer.OrdinalIgnoreCase);
                scan=new CancellationTokenSource();
                var cancel=scan.Token;
                ThreadPool.QueueUserWorkItem(delegate{
                    LooseFiles files=null;string error=null;
                    try{files=LooseFiles.Scan(root,known,cancel);}
                    catch(OperationCanceledException){return;}
                    catch(Exception ex){error=ex.Message;}
                    if(cancel.IsCancellationRequested||Dispatcher.HasShutdownStarted)return;
                    try{
                        Dispatcher.BeginInvoke(new Action(delegate{
                            if(cancel.IsCancellationRequested)return;
                            CancelScan();
                            if(files==null){Note("无法读取，原文件未变。可打开所在目录查看。\n"+error);return;}
                            ShowList(files);
                        }));
                    }catch(InvalidOperationException){}
                });
            }
            catch(Exception ex){Note(ex.Message);}
        }
        void ShowList(LooseFiles files)
        {
            snapshot=files;Filter();Prompt();
        }
        void Prompt()
        {
            if(snapshot==null)return;
            if(selected.Count>0&&!targets.IsEnabled)
                Note("筛选外仍有已选文件。请清空筛选或取消选择，再归组。");
            else if(snapshot.Partial||snapshot.Skipped>0)
                Note("部分路径过长或不可读，列表可能不完整。请打开所在目录核对。");
            else if(snapshot.Items.Count==0)
                Note("暂时没有待归组的文档或图片。其他格式可从分组的“＋”手动添加。");
            else Note(selected.Count==0?"勾选文件后，点击下方分组名称。":"点击下方分组，加入选中的 "+selected.Count+" 项。");
        }
        void Filter()
        {
            string q=filter.Text.Trim();
            matches=snapshot==null?new List<LooseFile>():snapshot.Items.Where(f=>f.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            page=0;Draw();
        }
        void Turn(int delta)
        {
            int to=page+delta;
            if(to<0||to*Portion>=matches.Count)return;
            page=to;Draw();
        }
        void Draw()
        {
            rows.Children.Clear();
            foreach(var file in matches.Skip(page*Portion).Take(Portion))
            {
                var row=new DockPanel{Margin=new Thickness(3,0,4,0),Height=44};
                var show=Link("定位",delegate{Reveal(file);},51);Place(row,show,Dock.Right);
                var date=ui.Label(DateTime.FromFileTime(file.Modified).ToString("yyyy-MM-dd HH:mm"),12,ui.Muted);
                date.Margin=new Thickness(12,0,8,0);Place(row,date,Dock.Right);
                var check=ui.Check(ui.Label(file.Name,14,ui.Ink),file.Name);check.ToolTip=file.Path;
                check.VerticalContentAlignment=VerticalAlignment.Center;
                check.GotKeyboardFocus+=delegate{row.Background=ui.Hover;};
                check.LostKeyboardFocus+=delegate{row.Background=Brushes.Transparent;};
                check.IsChecked=selected.Contains(file);
                check.Checked+=delegate{selected.Add(file);UpdateCount();Prompt();};
                check.Unchecked+=delegate{selected.Remove(file);UpdateCount();Prompt();};
                row.Children.Add(check);
                rows.Children.Add(new Border{Child=row,BorderBrush=ui.Divider,BorderThickness=new Thickness(0,0,0,1)});
            }
            if(snapshot!=null&&matches.Count==0)
            {
                var empty=ui.Label(snapshot.Items.Count==0?(snapshot.Partial||snapshot.Skipped>0?"部分文件无法列出":"暂无待归组文件"):"没有匹配的文件",15,ui.Muted);
                empty.Margin=new Thickness(5,24,5,0);empty.TextAlignment=TextAlignment.Center;rows.Children.Add(empty);
            }
            scroll.ScrollToTop();UpdateCount();
        }
        void UpdateCount()
        {
            int pages=Math.Max(1,(matches.Count+Portion-1)/Portion);
            paging.Text=(page+1)+" / "+pages;
            previous.IsEnabled=page>0;next.IsEnabled=page+1<pages;
            previous.Opacity=previous.IsEnabled?1:.35;next.Opacity=next.IsEnabled?1:.35;
            int hidden=selected.Count-matches.Count(selected.Contains);
            counter.Text=matches.Count+" 项，已选 "+selected.Count+(hidden>0?"（筛选外 "+hidden+"）":"");
            targets.IsEnabled=selected.Count>0&&hidden==0;
            targets.Opacity=targets.IsEnabled?1:.55;
        }
        void Reveal(LooseFile file)
        {
            try{
                snapshot.CheckRoot(session);snapshot.VerifyItem(file);
                using(var folder=new Folder(snapshot.Root,false,false,true))
                {
                    if(folder.Id!=snapshot.RootId)throw new IOException("桌面目录已变化，请刷新。");
                    using(Folder.HoldDesktopFile(file))
                    using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Pin.Shell,"/select,"+Personal.Quote(file.Path)){UseShellExecute=false})){}
                }
            }catch(Exception ex){Note(ex.Message);}
        }
        void Assign(int group)
        {
            if(snapshot==null||!targets.IsEnabled||selected.Count==0)return;
            try
            {
                var batch=snapshot.Items.Where(selected.Contains).ToList();
                int count=snapshot.Assign(session,book,batch,group);
                lastGroup=group;view.Visibility=Visibility.Visible;
                snapshot.Items.RemoveAll(selected.Contains);selected.Clear();Filter();
                Note("已将 "+count+" 项加入「"+Store.Groups[group]+"」，原件仍在"+(session.Demo?"体验区":"桌面")+"。");
            }
            catch(Exception ex){Note("未归组。"+ex.Message);}
        }
    }
}
