using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Deck
{
    internal sealed partial class Widget:FloatWindow
    {
        readonly Session session;
        readonly UI ui=new UI();
        readonly Preferences prefs=new Preferences();
        readonly Canvas scene=new Canvas();
        readonly bool live;
        Forms.NotifyIcon tray;
        System.Drawing.Icon icon;
        Menu menu;
        Border panel;
        TextBlock count;
        ScrollViewer scroll;
        TextBox search;
        int group;
        int previous=3;
        bool dialog,closing,started,desktop;
        IntPtr foreground;
        int desktopSettling;
        Rect screen;
        internal DockLayer Dock;
        internal readonly FanView Fan;
        double zoom;
        internal bool Crescent{get{return prefs.Crescent;}}
        internal FanShape Shape{get{return prefs.Shape;}}
        internal DockFinish StyleOfDock{get{return prefs.Finish;}}
        internal bool Expanded{get{return group>0||Fan.IsOpen;}}
        internal int Group{get{return group;}}
        internal Canvas Scene{get{return scene;}}
        internal int Material{get{return prefs.Material;}}
        internal Widget(Session model,bool realWindow):base("简桌",false)
        {
            live=realWindow;session=model;
            if(live)prefs.Load();
            personal.ApplyNames();
            if(!session.Blocked&&(library.Locked || personal.Locked))session.Warning="部分本地记录无法读取。已保留原件，请检查 Windows 账户和安装位置。";
            Content=scene;screen=SystemParameters.WorkArea;
            Fan=new FanView(prefs,ToggleWheel,delegate(int k){if(k==group)HideList();else SetGroup(k);},HideList,Fit);
            Fan.Connect(GroupMenu,AddReferences);
            scene.Children.Add(Fan);
            if(!model.Entries.Any(e=>e.Group==3))previous=model.Entries.Count==0?1:model.Entries[0].Group;
            Redraw(false);
            SourceInitialized+=delegate{HwndSource.FromHwnd(Win.Handle(this)).AddHook(WindowMessages);};
            Loaded+=delegate
            {
                if(!live||started)return;
                started=true;Tray();
                Dock=new DockLayer(prefs,DockMenu,Warn,Close);
#if DECK_PREVIEW_ONLY
                Title="简桌体验版";prefs.NoDock=true;
#else
                StartChecks();
                Dock.StartWatching();RefreshLayers(true);
#endif
                ReadStatus();
                if(ReadIssue)tray.ShowBalloonTip(5000,"简桌 · 读取未完成",IssueText,Forms.ToolTipIcon.Warning);
                else if(!session.Quiet&&session.Warning!=null)tray.ShowBalloonTip(5000,"简桌",session.Warning,Forms.ToolTipIcon.Info);
                else if(session.JustDeployed)tray.ShowBalloonTip(5000,"简桌 · 已自动部署",
                    "已收纳 "+session.Entries.Count+" 个文件夹，原件仍在原处。右击樱花可一键复原或关闭开机自启动。",Forms.ToolTipIcon.Info);
                CheckDesktop();
                OfferSetup();
#if DECK_PREVIEW_ONLY
                if(!RequestSetup&&!session.Quiet)Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                    new Action(delegate{if(!closing&&IsLoaded)ShowLooseFiles();}));
#endif
            };
            Deactivated+=delegate{if(!dialog&&!MenuOpen&&Expanded&&!Fan.ReceivingDrop)Collapse();};
            PreviewKeyDown+=Keys;
            MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){if(!e.Handled){e.Handled=true;MainMenu();}};
            Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e)
            {
                if(closing)return;
                try
                {
                    try{Deployment.ReleaseIcons();}
                    catch{if(!session.Blocked||session.GuardRestorePending&&session.Retryable)throw;}
                    session.Lease.Restore();
                }
                catch(Exception ex){e.Cancel=true;Warn(ex.Message);return;}
                closing=true;updateTimer.Stop();
                if(setupWindow!=null)setupWindow.Close();
                Fan.Stop();
                if(menu!=null)menu.Close();
                if(tray!=null){tray.Visible=false;tray.Dispose();}
                if(icon!=null)icon.Dispose();
                if(Dock!=null)Dock.Close();
            };
        }
        IntPtr WindowMessages(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if(msg==0x7e||(msg==0x1a && (w.ToInt32()==20 || w.ToInt32()==47 || w.ToInt32()==0)))
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(!closing && started){screen=SystemParameters.WorkArea;Redraw(false);RefreshLayers(false);}
                }),DispatcherPriority.Background);
            return IntPtr.Zero;
        }
        void Tray()
        {
            icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            tray=new Forms.NotifyIcon{Icon=icon,Text="简桌 · 单击展开，右击设置",Visible=true};
            tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs e)
            {
                Dispatcher.BeginInvoke(new Action(delegate{
                    if(dialog||closing)return;
                    if(e.Button==Forms.MouseButtons.Right){Activate();MainMenu();}else Summon();
                }));
            };
        }
        internal void RefreshLayers(bool read)
        {
            if(Dock==null)return;
            Dock.Refresh(screen,read);
            if(!DockHidden)Dock.Show();else Dock.Hide();
            SetLayer(Win.IsDesk(Win.GetForegroundWindow()));
        }
        void SetLayer(bool raised)
        {
            if(Dock==null)return;
            Dock.Layer(raised);
            if(!Expanded && !IsActive)Win.Layer(this,raised);
        }
        internal void CheckDesktop()
        {
            if(closing||!started)return;
            if(session.LostGuard())
            {
                Redraw(false);
                ReadStatus();
                if(session.Blocked)
                    tray.ShowBalloonTip(5500,"简桌","恢复助手已停止，还原未完成。请右击托盘图标重新读取布局。",Forms.ToolTipIcon.Warning);
                else tray.ShowBalloonTip(3500,"简桌","恢复助手已停止，图标已还原。重新打开程序可继续收纳。",Forms.ToolTipIcon.Info);
            }
            if(dialog||MenuOpen||Fan.ReceivingDrop||setupWindow!=null)return;
            PollReads();
            if(closing)return;
            IntPtr current=Win.GetForegroundWindow();
            if(current==IntPtr.Zero)return;
            if(current==Win.Handle(this)||current==Win.Handle(Dock)||Dock.IsShortcutWindow(current)){foreground=IntPtr.Zero;desktopSettling=0;return;}
            bool isDesk=Win.IsDesk(current);
            if(!IsActive&&Expanded)Collapse();
            if(foreground!=current||desktop!=isDesk||WindowState==WindowState.Minimized)
            {
                foreground=current;desktop=isDesk;
                desktopSettling=isDesk?3:0;
                SetLayer(isDesk);
            }
            else if(isDesk && desktopSettling>0 && --desktopSettling==0)
            {
                // Show Desktop can restack windows once more at the end of its transition.
                // Only reassert the desktop layer once and never activate either window.
                SetLayer(true);
            }
        }
        internal void Summon()
        {
            if(setupWindow!=null){setupWindow.Activate();return;}
            if(dialog||closing)return;
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            Show();Activate();Win.SetForegroundWindow(Win.Handle(this));SetGroup(previous);
        }
        internal void Position(Rect work){screen=work;Redraw(false);}
        void Fit()
        {
            if(Fan==null || closing)return;
            zoom=Math.Max(.78,Math.Min(Math.Min(screen.Width/1536.0,screen.Height/743.0),1.32));
            if(!(Fan.RenderTransform is ScaleTransform) || ((ScaleTransform)Fan.RenderTransform).ScaleX!=zoom)
                Fan.RenderTransform=new ScaleTransform(zoom,zoom);
            double fw=Fan.Large?Fan.W+4:53,fh=Fan.Large?Fan.H+4:58;
            double w=fw*zoom,h=fh*zoom;
            if(panel!=null){w+=panel.Width+23;h=Math.Max(h,panel.Height+44);}
            Width=Math.Ceiling(w);Height=Math.Ceiling(h);Left=screen.Right-Width;
            Top=screen.Top+(screen.Height-Height)/2;
#if DECK_PREVIEW_ONLY
            // Leave the normal copy's flower available when both are running.
            Top=Math.Max(screen.Top,Top-86*zoom);
#endif
            UI.Move(scene,Fan,Width-Fan.W*zoom,(Height-Fan.H*zoom)/2);
            if(panel!=null)UI.Move(scene,panel,19,(Height-panel.Height)/2);
        }
        void ToggleWheel()
        {
            if(closing||dialog)return;
            if(Fan.IsOpen){Collapse();return;}
            if(live){Activate();Win.SetForegroundWindow(Win.Handle(this));}
            Fan.ShowFan(true,true);
        }
        internal void Redraw(bool animate)
        {
            if(panel!=null)scene.Children.Remove(panel);
            panel=null;search=null;count=null;scroll=null;pageFirst=null;firstChoice=null;
            allGroups=false;scopeButton=null;searchRows=null;groupTitle=null;addItem=null;searchHint=null;
            ui.Night=prefs.Material==2;Fan.Active=group;Fan.InvalidateVisual();
            if(group>0)BuildPanel(animate);
            Fit();
        }
        internal void SetGroup(int k)
        {
            if(k<1||k>4)throw new ArgumentOutOfRangeException("k");
            bool fresh=group==0;
            if(!Fan.IsOpen)Fan.ShowFan(true,false);
            group=previous=k;Redraw(fresh);
            if(live){Activate();Focus();}
        }
        internal void HideList()
        {
            if(group==0)return;
            group=0;Redraw(false);
        }
        internal void Collapse()
        {
            if(!Expanded)return;
            HideList();Fan.ShowFan(false,true);
        }
        void BuildPanel(bool animate)
        {
            double w=Math.Min(356,Math.Max(215,screen.Width-292)),h=ListHeight(AllItems().Count(x=>x.Group==group));
            panel=Finish.Edge(w,h,21,Finish.Back(Rect.Empty,prefs.Material,true),ui.Night,16);
            BindDropPanel(panel,group);
            var box=new Grid{Margin=new Thickness(14,12,14,9)};panel.Child=box;
            foreach(int row in new[]{35,51,-1,40})
                box.RowDefinitions.Add(new RowDefinition{Height=row<0?new GridLength(1,GridUnitType.Star):new GridLength(row)});
            var heading=new DockPanel{Margin=new Thickness(6,0,3,0)};
            var dismiss=ui.Glyph(Art.Close,"收起列表",HideList,27);
            DockPanel.SetDock(dismiss,System.Windows.Controls.Dock.Right);heading.Children.Add(dismiss);
            addItem=ui.Glyph("M12,4 V20 M4,12 H20","添加文件或文件夹",delegate{GroupMenu(group);},28);
            DockPanel.SetDock(addItem,System.Windows.Controls.Dock.Right);heading.Children.Add(addItem);
            var mark=new Border{CornerRadius=new CornerRadius(5),Width=10,Height=10,Background=Sakura.Plates[group-1],Margin=new Thickness(0,1,9,0)};
            heading.Children.Add(mark);groupTitle=ui.Label(Store.Groups[group],19,ui.Ink,true);groupTitle.ToolTip="单击修改分组名称";groupTitle.Cursor=Cursors.Hand;groupTitle.MouseLeftButtonUp+=delegate{if(!allGroups)Configure(group);};heading.Children.Add(groupTitle);box.Children.Add(heading);
            var query=new DockPanel{Margin=new Thickness(12,0,7,0)};
            var lens=Art.Symbol(Art.Search,ui.Muted,18);lens.Margin=new Thickness(0,0,8,0);query.Children.Add(lens);
            var clear=ui.Glyph(Art.Close,"清空搜索",delegate{search.Clear();search.Focus();},27);
            DockPanel.SetDock(clear,System.Windows.Controls.Dock.Right);query.Children.Add(clear);
            scopeButton=ui.ActionButton(ui.Label("搜全部分组",12.5,ui.Accent,true),"搜全部分组",ToggleSearchScope,7);
            scopeButton.Height=28;scopeButton.Width=76;scopeButton.Margin=new Thickness(2,0,0,0);
            ((TextBlock)scopeButton.Content).HorizontalAlignment=HorizontalAlignment.Center;
            scopeButton.ToolTip="在本组与全部分组之间切换  Ctrl+Shift+F";
            DockPanel.SetDock(scopeButton,System.Windows.Controls.Dock.Right);query.Children.Add(scopeButton);
            var overlay=new Grid();
            searchHint=ui.Label("搜索本组",14,ui.Muted);searchHint.IsHitTestVisible=false;searchHint.Margin=new Thickness(2,0,0,0);overlay.Children.Add(searchHint);
            search=new TextBox{FontFamily=UI.Font,FontSize=15,Background=Brushes.Transparent,BorderThickness=new Thickness(0),CaretBrush=ui.Ink,
                Foreground=ui.Ink,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(0)};
            System.Windows.Automation.AutomationProperties.SetName(search,"搜索文件和文件夹");
            search.ToolTip="Page Up / Page Down 翻页，回车打开本页第一项";
            System.Windows.Automation.AutomationProperties.SetHelpText(search,(string)search.ToolTip);
            overlay.Children.Add(search);query.Children.Add(overlay);clear.Visibility=Visibility.Hidden;
            var strip=ui.Card(12,Art.B(ui.Night?"20FFFFFF":"110F2643"),query);strip.Margin=new Thickness(3,10,3,6);
            Grid.SetRow(strip,1);box.Children.Add(strip);
            scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,CanContentScroll=false};
            scroll.ScrollChanged+=delegate{if(searchRows!=null)searchRows.FillViewport();};
            Grid.SetRow(scroll,2);box.Children.Add(scroll);
            var foot=new DockPanel{LastChildFill=true};
            var more=ui.Glyph(Art.More,"更多选项",MainMenu);DockPanel.SetDock(more,System.Windows.Controls.Dock.Right);foot.Children.Add(more);
            var manage=ui.ActionButton(ui.Label("管理文件夹",14,ui.Accent,true),"管理文件夹",Manage);
            manage.Height=31;manage.Width=94;((TextBlock)manage.Content).HorizontalAlignment=HorizontalAlignment.Center;
            DockPanel.SetDock(manage,System.Windows.Controls.Dock.Right);foot.Children.Add(manage);
            count=ui.Label("",13,ui.Muted);count.Margin=new Thickness(7,0,0,0);foot.Children.Add(count);
            var line=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=ui.Divider,Child=foot,Margin=new Thickness(3,4,3,0),Padding=new Thickness(0,4,0,0)};
            Grid.SetRow(line,3);box.Children.Add(line);
            search.TextChanged+=delegate{searchHint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;clear.Visibility=search.Text.Length==0?Visibility.Hidden:Visibility.Visible;Populate();};
            Populate();

            if(animate&&prefs.Animate)
            {
                var shift=new TranslateTransform();panel.RenderTransform=shift;
                UI.Ease(shift,TranslateTransform.XProperty,18,0,200);
                panel.BeginAnimation(OpacityProperty,new DoubleAnimation(.22,1,TimeSpan.FromMilliseconds(168)){FillBehavior=FillBehavior.Stop});
            }
        }
        bool allGroups;
        Button scopeButton,firstChoice,addItem;
        TextBlock searchHint,groupTitle;
        double ListHeight(int rows)
        {
            return Math.Min(screen.Height-76,Math.Min(508,Math.Max(324,151+rows*43.0)));
        }
        void ToggleSearchScope()
        {
            allGroups=!allGroups;
            groupTitle.Text=allGroups?"全部分组":Store.Groups[group];
            groupTitle.Cursor=allGroups?Cursors.Arrow:Cursors.Hand;
            groupTitle.ToolTip=allGroups?"先显示当前组，再按分组顺序显示其余入口":"单击修改分组名称";
            // Results have no single drop destination. The four sectors stay available.
            panel.AllowDrop=!allGroups;
            addItem.Visibility=allGroups?Visibility.Collapsed:Visibility.Visible;
            string label=allGroups?"只搜本组":"搜全部分组";
            ((TextBlock)scopeButton.Content).Text=label;
            System.Windows.Automation.AutomationProperties.SetName(scopeButton,label);
            searchHint.Text=allGroups?"搜索全部分组":"搜索本组";
            panel.Height=ListHeight(AllItems().Count(x=>allGroups||x.Group==group));
            Populate();Fit();search.Focus();search.CaretIndex=search.Text.Length;
        }
        internal List<Entry> Filtered()
        {
            string q=search==null?"":search.Text.Trim();
            var matches=AllItems().Where(e=>(allGroups||e.Group==group)&&(q.Length==0||e.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0));
            return allGroups?matches.OrderBy(e=>e.Group==group?0:e.Group).ToList():matches.ToList();
        }
        internal void SetQuery(string q){search.Text=q;}
        Entry pageFirst;
        SearchRows searchRows;
        int groupPage,groupPages;
        void TurnGroupPage(int step)
        {
            int next=groupPage+step;
            if(next>=0&&next<groupPages)Populate(next);
        }
        void Populate(int page=0)
        {
            var list=Filtered();
            const int portion=60;
            groupPages=Math.Max(1,(list.Count+portion-1)/portion);
            groupPage=page=Math.Max(0,Math.Min(page,groupPages-1));
            pageFirst=list.Count==0?null:list[page*portion];
            var visible=list.Skip(page*portion).Take(portion).ToArray();
            var repeated=new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            var names=new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach(var entry in list)if(!names.Add(entry.Name))repeated.Add(entry.Name);
            bool ambiguous=pageFirst!=null&&repeated.Contains(pageFirst.Name);
            if(ambiguous)pageFirst=null;
            search.ToolTip=ambiguous?"有同名结果，请按 ↓ 选择具体路径后回车":"Page Up / Page Down 翻页，回车打开本页第一项";
            System.Windows.Automation.AutomationProperties.SetHelpText(search,(string)search.ToolTip);
            count.Text=(allGroups?"全部 · ":"")+list.Count+" 项"+(groupPages>1?"  "+(page+1)+" / "+groupPages:allGroups?"":"  ·  "+(session.Demo?"体验区":session.Lease.Active?"含隐藏目录":"仅入口"));
            bool more=page+1<groupPages;
            if(searchRows!=null&&searchRows.Same(visible,repeated,page,more)){
                scroll.ScrollToTop();return;
            }
            firstChoice=null;searchRows=null;
            var s=new StackPanel();
            if(page>0)s.Children.Add(ui.TextButton("上一页",delegate{Populate(page-1);}));
            if(visible.Length>0){
                searchRows=new SearchRows(this,s,visible,repeated,page,more);
                searchRows.FillViewport();
            }
            if(more)s.Children.Add(ui.TextButton("下一页",delegate{Populate(page+1);}));
            if(list.Count==0)
            {
                s.Margin=new Thickness(0,8,0,0);
                var t=ui.Label(allGroups?"只搜索已添加的入口，未找到匹配项":search.Text.Length==0?"拖入文件或文件夹，原件留在原处":"本组没有匹配项",14,ui.Muted);
                t.HorizontalAlignment=HorizontalAlignment.Center;t.Margin=new Thickness(0,6,0,8);s.Children.Add(t);
                var add=ui.TextButton(search.Text.Length!=0?"换个关键词":allGroups?"返回本组":"添加文件…",delegate{
                    if(search.Text.Length!=0){search.Clear();search.Focus();}else if(allGroups)ToggleSearchScope();else PickItems(group,false);},true);
                add.HorizontalAlignment=HorizontalAlignment.Center;s.Children.Add(add);
                var links=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,7,0,0)};
                var browse=ui.TextButton("桌面待归组",ShowLooseFiles);browse.Margin=new Thickness(0,0,7,0);links.Children.Add(browse);
                links.Children.Add(ui.TextButton(session.Demo?"打开体验区":"打开桌面目录",OpenDesktop));
                s.Children.Add(links);
            }
            scroll.Content=s;scroll.ScrollToTop();
        }
        // Keep the 60-entry page and its keyboard target. Build the first screen now,
        // then materialize rows just ahead of the viewport, including keyboard scrolling.
        sealed class SearchRows
        {
            readonly Widget owner;
            readonly StackPanel stack;
            readonly Entry[] entries;
            readonly bool[] expanded;
            readonly bool all,more;
            readonly int page;
            readonly Border space=new Border{IsHitTestVisible=false};
            int built;
            internal SearchRows(Widget owner,StackPanel stack,Entry[] entries,HashSet<string> duplicates,int page,bool more)
            {
                this.owner=owner;this.stack=stack;this.entries=entries;this.more=more;this.page=page;
                all=owner.allGroups;expanded=entries.Select(e=>duplicates.Contains(e.Name)).ToArray();
                stack.Children.Add(space);
            }
            internal bool Same(Entry[] current,HashSet<string> duplicates,int index,bool hasNext)
            {
                return all==owner.allGroups&&page==index&&more==hasNext&&entries.SequenceEqual(current)
                    &&expanded.SequenceEqual(current.Select(e=>duplicates.Contains(e.Name)));
            }
            internal void FillViewport()
            {
                if(this!=owner.searchRows||built>=entries.Length)return;
                double end=built==0?0:owner.scroll.VerticalOffset+owner.scroll.ViewportHeight;
                int requested=Math.Max(12,(int)Math.Ceiling(end/43)+4);
                while(built<entries.Length&&built<requested)
                {
                    var button=owner.Row(entries[built],expanded[built]);
                    if(built==0)owner.firstChoice=button;
                    stack.Children.Insert(stack.Children.IndexOf(space),button);built++;
                }
                space.Height=(entries.Length-built)*43;
            }
        }
        Button Row(Entry entry,bool repeated)
        {
            var row=new DockPanel{Margin=new Thickness(9,0,11,0)};
            var glyph=new DrawingGroup();
            using(var dc=glyph.Open())
            {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,30,28));
                dc.DrawGeometry(null,Sakura.Stroke(ui.Night?"E8C4B6":"A06E65",1.7),Sakura.Path("M2,8V6Q2,4 4,4H11L14,7H25Q27,7 27,9V12 M2,8V21Q2,23 4,23H25Q27,23 27,21L28,12H6L4,21 M17,16H22"));
            }
            var image=new Image{Source=new DrawingImage(glyph),Width=25,Height=25,Margin=new Thickness(0,0,11,0)};
            if(entry.IsFile)image.Source=FileGlyph(entry.Path);
            row.Children.Add(image);
            var icon=Art.Symbol(Art.Launch,ui.Muted,16);icon.Opacity=.42;DockPanel.SetDock(icon,System.Windows.Controls.Dock.Right);row.Children.Add(icon);
            if(entry.Linked||allGroups||repeated){
                var lines=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                lines.Children.Add(ui.Label(entry.Name,14.6,ui.Ink,true));
                var parent=Path.GetDirectoryName(entry.Path);
                string detail=String.IsNullOrEmpty(parent)?entry.Path:LocalRecord.Title(parent);
                if(allGroups)detail=Store.Groups[entry.Group]+"  ·  "+(repeated?entry.Path:detail);
                else if(repeated)detail=entry.Path;
                var label=ui.Label(detail,12,ui.Muted);
                if(repeated){label.TextWrapping=TextWrapping.Wrap;label.TextTrimming=TextTrimming.None;}
                lines.Children.Add(label);
                row.Children.Add(lines);
            }
            else row.Children.Add(ui.Label(entry.Name,15.8,ui.Ink,true));
            var b=ui.ActionButton(row,allGroups?entry.Name+"，"+Store.Groups[entry.Group]+"，"+entry.Path:repeated?entry.Name+"，"+entry.Path:entry.Name,delegate{Access(entry,0);},12);
            b.MinHeight=42;b.Margin=new Thickness(0,.5,0,.5);
            b.ToolTip=(allGroups?Store.Groups[entry.Group]+"\n":"")+entry.Path+"\n右键查看更多操作";
            b.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;ItemMenu(entry);};
            b.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Apps){ItemMenu(entry);e.Handled=true;}};
            return b;
        }
        void Keys(object sender,KeyEventArgs e)
        {
            if(Fan.IsOpen && group==0 && (e.Key==Key.Up||e.Key==Key.Down)){Fan.Rotate(e.Key==Key.Up?-1:1);e.Handled=true;}
            if(e.Key==Key.Escape){if(MenuOpen)menu.Close();else Collapse();e.Handled=true;}
            if(e.Key==Key.F&&Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){
                if(group==0)SetGroup(previous);
                if(!e.IsRepeat)ToggleSearchScope();e.Handled=true;return;
            }
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control)
            {if(group==0)SetGroup(previous);search.Focus();search.SelectAll();e.Handled=true;}
            if(group>0&&search!=null&&search.IsKeyboardFocused)
            {
                if(e.Key==Key.Enter){
                    e.Handled=true;
                    if(!e.IsRepeat&&pageFirst!=null)Access(pageFirst,0);
                    else if(!e.IsRepeat&&firstChoice!=null)count.Text="同名 · 请按 ↓ 选择";
                }
                else if(e.Key==Key.Down&&firstChoice!=null){e.Handled=true;firstChoice.Focus();}
                else if(e.Key==Key.PageUp||e.Key==Key.PageDown)
                {e.Handled=true;TurnGroupPage(e.Key==Key.PageUp?-1:1);}
            }
        }
        bool MenuOpen{get{return menu!=null&&menu.IsOpen;}}
        void NewMenu(){if(MenuOpen)menu.Close();menu=new Menu(ui);}
        internal void MainMenu(){DockMenu(null);}
        void DockMenu(Pin selected)
        {
            NewMenu();
#if DECK_PREVIEW_ONLY
            menu.Primary("桌面待归组","只查看独立体验区中的样例",ShowLooseFiles);
            if(ReadIssue)menu.Add("重新读取布局",delegate{RetryReads(true);});
            menu.Add("打开体验区",OpenDesktop);
            menu.Add("分组与入口…",delegate{Configure(0);});
            menu.Line();
            menu.Add("退出体验版",Close,true);menu.Show();
#else
            bool paused=session.Blocked||ManualChange.Pending||GroupCommit.Pending;
            if(paused)
            {
                menu.Primary("重新读取布局","写入已暂停，原存档保留",delegate{RetryReads(true);});
                menu.Add("查看恢复详情…",delegate{Warn(session.Warning??"上次保存未完成，请重新读取布局。");});
                if(SetupActive)menu.Add("一键复原",ShowSetup);
                if(session.OfferKeep)menu.Add("保留文件并停用部署…",OfferKeepFiles,true);
                if(!LaunchScope.Preview)
                {
                    try{if(Login.UndoPending||LoginLink.Enabled)menu.Add("关闭开机自启动",delegate{ChangeLogin(false);});}
                    catch(Exception){}
                }
                menu.Add("打开桌面目录",delegate{Safe(delegate{OpenFolder(Store.Root(false));});});
                menu.Line();menu.Add("退出并还原",Close);menu.Show();return;
            }
            if(SetupActive)menu.Primary("一键复原","恢复部署前的桌面和分组",ShowSetup);
            else menu.Primary("一键部署","收起桌面图标，整理文件夹",ShowSetup);
            if(session.OfferKeep)menu.Add("保留文件并停用部署…",OfferKeepFiles,true);
            if(ReadIssue)menu.Add("重新读取布局",delegate{RetryReads(true);},true);
            if(selected!=null)menu.Add("从底栏移除",delegate{Safe(delegate{Dock.SetEntryHidden(selected,true);});},true);
            menu.Add("分组与入口…",delegate{Configure(0);},true);
            menu.Add("桌面待归组",ShowLooseFiles,true);
            menu.Add("添加文件到分组…",SelectDestination);
            menu.Add("管理文件夹…",Manage);
            menu.Add(session.Demo?"打开体验区":"打开桌面目录",OpenDesktop);
            if(!SetupActive)menu.Add(session.Lease.Active?"还原目录，保留入口":"重新收纳…",delegate{
                if(session.Lease.Active)Safe(delegate{session.Lease.Restore();Profile.Disarm();RefreshSetup();});
                else Manage();
            });
            menu.Line();
            menu.Add("外观设置   ›",Appearance,true);
            menu.Add("添加快捷方式…",PickLink);
            menu.Add("管理自选入口…",ManageUserPins);
            if(Dock!=null)foreach(var entry in Dock.Order.Removed)
            {
                var pin=entry;
                var name=pin.Name.Length>16?pin.Name.Substring(0,15)+"…":pin.Name;
                menu.Add("加回底栏 · "+name,delegate{Safe(delegate{Dock.SetEntryHidden(pin,false);});});
            }
            if(Dock!=null&&Dock.Order.Custom)menu.Add("恢复底栏默认顺序",delegate{
                if(MessageBox.Show(this,"恢复默认入口、任务栏应用和自选入口的排列顺序？已移除的入口仍不显示。",
                    "恢复底栏默认顺序",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                    Safe(Dock.ResetOrder);
            });
            menu.Add("刷新固定应用",delegate{Safe(delegate{RefreshLayers(true);});});
            if(!LaunchScope.Preview)
            {
                try
                {
                    bool configured=LoginLink.Configured;
                    if(LoginLink.DisabledByWindows)
                    {
                        menu.Add("Windows 已禁用自启动…",delegate{Warn("请在 Windows 设置的“应用 → 启动”中开启简桌。程序不会替你更改系统禁用状态。");});
                        if(configured)menu.Add("移除登录快捷方式",delegate{ChangeLogin(false);});
                        else menu.Add("创建登录快捷方式",delegate{ChangeLogin(true);});
                    }
                    else menu.Add(configured?"关闭开机自启动":"开启开机自启动",delegate{ChangeLogin(!configured);});
                }
                catch(Exception){menu.Add("登录设置暂不可读…",delegate{Warn("登录设置或启动项正在使用，保留原来的设置。请稍后重新打开菜单。");});}
            }
            menu.Line();menu.Add(CheckTitle(newer,updateBusy),delegate{BuildUpdateMenu().Show();},newer!=null);
            menu.Add("退出并还原",Close);menu.Show();
#endif
        }
        void PickLink()
        {
            if(dialog)return;
            dialog=true;
            try
            {
                var file=DesktopLinks.Picker("选择要显示在应用栏的快捷方式（可多选）",multiselect:true);
                if(file.ShowDialog(this)!=true)return;
                string[] selected=file.FileNames;
                if(selected.Length==0)return;
                AddUserPins(selected);
            }catch(Exception ex){Warn(ex.Message);}finally{dialog=false;}
        }
        internal void SelectStyle(FanShape shape)
        {
            prefs.Shape=shape;Fan.Updated();Redraw(false);
            if(live)Safe(prefs.Save);
        }
        internal void SelectDock(DockFinish finish)
        {
            prefs.Finish=finish;RefreshLayers(false);
            if(live)Safe(prefs.Save);
        }
        void ApplyAppearance()
        {
            Fan.Updated();Redraw(false);RefreshLayers(false);if(live)Safe(prefs.Save);
        }
        internal void Appearance(){BuildAppearance().Show();}
        internal Menu BuildAppearance()
        {
            NewMenu();
            menu.Options("右侧菜单",new[]{"A  半月","B  弦月","C  折扇"},(int)prefs.Shape,delegate(int k){SelectStyle((FanShape)k);});
            menu.Options("底部应用栏",new[]{"透明细边","透明无框","磨砂圆角"},(int)prefs.Finish,delegate(int k){SelectDock((DockFinish)k);});
            menu.Options("文件夹面板",new[]{"浅米白","透玻璃","石墨灰"},prefs.Material,delegate(int k){SetLook(k,DockHidden);});
            menu.Line();
            menu.Add(prefs.Motion?"关闭粒子和动效":"开启动效和粒子",delegate{prefs.Motion=!prefs.Motion;ApplyAppearance();});
            menu.Add(DockHidden?"显示应用栏":"隐藏应用栏",delegate{SetLook(prefs.Material,!DockHidden);});
            return menu;
        }
        internal void SetLook(int m,bool off)
        {
            Safe(delegate{
                session.EnsureWritable();
                if(session.Setup!=null&&session.Setup.DockOff!=off)session.Setup.Save(session.Entries,off);
                int originalMaterial=prefs.Material;
                bool originalOff=prefs.NoDock;
                prefs.Material=m;
                if(session.Setup==null)prefs.NoDock=off;
                if(live&&(m!=originalMaterial||prefs.NoDock!=originalOff))
                {
                    try{prefs.Save();}
                    catch{prefs.Material=originalMaterial;prefs.NoDock=originalOff;throw;}
                }
                Redraw(false);RefreshLayers(false);
            });
        }
        void ItemMenu(Entry entry)
        {
            NewMenu();menu.Add(entry.IsFile?"打开文件":"打开文件夹",delegate{Access(entry,0);},true);
            if(entry.IsFile)menu.Add("显示所在位置",delegate{Access(entry,3);});
            menu.Add("复制路径",delegate{Access(entry,1);});
            if(File.Exists(personal.Editor))
                menu.Add(personal.CopyFirst?"复制路径并启动 "+personal.EditorName:"用 "+personal.EditorName+" 打开",delegate{Access(entry,2);});
            menu.Add(personal.Editor==""?"设置打开程序…":"更换打开程序…",delegate{Configure(0);});
            menu.Line();
            for(int i=1;i<=4;i++)
            {
                int g=i;
                if(g!=entry.Group)menu.Add("归到“"+Store.Groups[i]+"”",delegate{Safe(delegate{Regroup(entry,g);});});
            }
            if(entry.Linked){
                menu.Line();menu.Add("移除入口，保留原件",delegate{Safe(delegate{session.EnsureWritable();library.Forget(entry);Redraw(false);});});
            }
            menu.Show();
        }
        internal static void OpenFolder(string path)
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),Personal.Quote(path)){UseShellExecute=false});
        }
        void Access(Entry e,int op)
        {
            Safe(delegate{
                if(op==1){Clipboard.SetText(e.Path);count.Text="路径已复制";return;}
                if(!e.Valid())throw new IOException("原件已移动、被替换或不可访问。请核对路径后重新添加。");
                if(op==2){
                    var start=personal.Launch(e);
                    if(personal.CopyFirst)Clipboard.SetText(e.Path);
                    using(Process.Start(start)){}
                }
                else if(op==3){using(Process.Start(new ProcessStartInfo(Pin.Shell,"/select,"+Personal.Quote(e.Path)){UseShellExecute=false})){}}
                else if(e.IsFile){using(Process.Start(FileLaunch(e))){}}
                else OpenFolder(e.Path);
                Collapse();
            });
        }
        internal void Restore(){Safe(delegate{UndoLayout(true,false);});}
        void Manage()
        {
            if(dialog)return;
            dialog=true;
            try
            {
                session.EnsureWritable();
                var manager=new Manager(session,ui){Owner=this};
                if(manager.ShowDialog()==true){group=previous;Fan.ShowFan(true,false);}
                Redraw(false);Activate();
            }catch(Exception ex){Warn(ex.Message);}
            finally{dialog=false;}
        }
        void Warn(string message)
        {
            bool prev=dialog;dialog=true;
            try{MessageBox.Show(this,message,"简桌",MessageBoxButton.OK,MessageBoxImage.Information);}finally{dialog=prev;}
        }
        void Safe(Action action){try{action();}catch(Exception ex){Warn(ex.Message);}}
    }
}
