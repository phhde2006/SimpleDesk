using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Deck
{
    internal sealed class Manager:Window
    {
        readonly Session session;
        readonly UI ui;
        readonly StackPanel rows=new StackPanel();
        readonly ScrollViewer scroller=new ScrollViewer();
        readonly List<Tuple<Entry,CheckBox>> options=new List<Tuple<Entry,CheckBox>>();
        readonly CheckBox hide;
        readonly TextBlock summary,details;
        readonly Button demoTab,liveTab,apply;
        bool demo;
        bool busy,loaded;
        internal Manager(Session s,UI theme)
        {
            ui=theme;session=s;demo=s.Demo;
            Title="管理文件夹";FontFamily=UI.Font;Width=Math.Min(560,SystemParameters.WorkArea.Width-12);Height=Math.Min(SystemParameters.WorkArea.Height-36,640);
            WindowStartupLocation=WindowStartupLocation.CenterScreen;ShowInTaskbar=false;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
            var card=ui.Surface(Width-44,Height-44,22);card.Margin=new Thickness(22);
            var main=new DockPanel{Margin=new Thickness(22,17,22,18)};card.Child=main;Content=card;
            var head=new DockPanel{Height=37};DockPanel.SetDock(head,Dock.Top);
            var close=ui.Glyph(Art.Close,"关闭",Close);DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
            var title=ui.Label("管理文件夹",20,null,true);title.MouseLeftButtonDown+=delegate{DragMove();};
            head.Children.Add(title);main.Children.Add(head);
            var source=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,10)};DockPanel.SetDock(source,Dock.Top);
            demoTab=ui.TextButton("体验区",delegate{if(!demo)Refresh(true);});
            if(s.Setup!=null){demoTab.IsEnabled=false;demoTab.Opacity=.45;}
            liveTab=ui.TextButton("本机桌面",delegate{if(demo)Refresh(false);});
            liveTab.Margin=new Thickness(8,0,0,0);
            source.Children.Add(demoTab);source.Children.Add(liveTab);
            summary=ui.Label("",13,ui.Muted);summary.Margin=new Thickness(18,0,0,0);source.Children.Add(summary);
            main.Children.Add(source);
            var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);
            hide=ui.Check(ui.Label("隐藏所选目录（资源管理器也会隐藏）",14,ui.Ink,true),"隐藏所选目录（资源管理器也会隐藏）");
            hide.Margin=new Thickness(0,13,0,5);hide.IsEnabled=s.Setup==null && s.CanHide && !Store.SuperHidden;
            hide.Opacity=hide.IsEnabled?1:.55;
            bottom.Children.Add(hide);
            details=ui.Label("",13,ui.Muted);details.TextWrapping=TextWrapping.Wrap;details.LineHeight=20;details.MinHeight=61;
            bottom.Children.Add(details);
            var buttons=new DockPanel{Margin=new Thickness(0,11,0,0)};
            apply=ui.TextButton("应用",Apply,true);apply.Width=82;DockPanel.SetDock(apply,Dock.Right);buttons.Children.Add(apply);
            var cancel=ui.TextButton("取消",Close);cancel.Margin=new Thickness(0,0,8,0);DockPanel.SetDock(cancel,Dock.Right);buttons.Children.Add(cancel);
            var root=ui.ActionButton(ui.Label("查看原目录  ↗",13,ui.Accent,true),"查看原目录",delegate{
                try{Widget.OpenFolder(Store.Root(demo));}catch(Exception ex){Explain(ex.Message);}
            });root.Width=103;root.HorizontalAlignment=HorizontalAlignment.Left;
            buttons.Children.Add(root);bottom.Children.Add(buttons);main.Children.Add(bottom);
            scroller.Content=rows;scroller.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
            main.Children.Add(ui.Card(12,ui.Subtle,scroller));
            hide.Checked+=delegate{State();};hide.Unchecked+=delegate{State();};
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape) Close();};
            Refresh(demo);
        }
        void State()
        {
            if(busy)return;
            int n=options.Count(o=>o.Item2.IsChecked==true);
            summary.Text="已选 "+n+" / "+options.Count;
            apply.IsEnabled=loaded&&(n>0||(!demo&&hide.IsChecked!=true&&session.Entries.Count>0));apply.Opacity=apply.IsEnabled?1:.45;
            details.Text=hide.IsChecked==true?
                "仅给所选顶层目录临时添加“隐藏”和“系统”属性。资源管理器和部分同步、搜索工具可能忽略它们。退出时还原，文件位置不变。":
                "只保留入口，资源管理器和开发工具可以正常找到这些目录。要保持桌面整洁，可在桌面右键的“查看”中关闭“显示桌面图标”。";
            if(!hide.IsEnabled)details.Text="当前仅可创建入口。请检查恢复助手或系统“显示受保护文件”设置。";
            if(session.Setup!=null)details.Text="一键部署中，目录属性保持不变。此处的选择和改组仅用于本次部署。一键复原后将使用原有分组。";
        }
        void GroupOptions(StackPanel bar,Entry e)
        {
            bar.Children.Clear();
            for(int i=1;i<=4;i++)
            {
                int index=i;bool chosen=e.Group==index;
                var label=ui.Label(Store.Groups[i],12.7,chosen?ui.Accent:ui.Muted,chosen);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                var choice=ui.ActionButton(label,e.Name+" · "+Store.Groups[i],delegate{e.Group=index;GroupOptions(bar,e);},8,chosen?ui.Fill:null,chosen?ui.Fill:null);
                choice.Width=49;choice.Height=27;choice.ToolTip=Store.Groups[i];label.MaxWidth=46;
                if(chosen)choice.Effect=Art.Shadow(4,1,.08);
                bar.Children.Add(choice);
            }
        }
        void Refresh(bool sample)
        {
            busy=true;loaded=false;demo=sample;options.Clear();rows.Children.Clear();scroller.ScrollToTop();
            ((TextBlock)demoTab.Content).Foreground=demo?ui.Accent:ui.Muted;
            ((TextBlock)liveTab.Content).Foreground=!demo?ui.Accent:ui.Muted;
            hide.IsChecked=hide.IsEnabled && (session.Demo==demo?session.Lease.Active:demo);
            try
            {
                if(demo)Store.Seed(); var available=Store.Scan(demo);
                if(session.Demo==demo)
                {
                    foreach(var old in session.Entries.Where(x=>x.Valid()))
                    {
                        available.RemoveAll(x=>x.Id==old.Id);
                        available.Add(old.Copy());
                    }
                }
                var chosen=session.Demo==demo?session.Entries:Choices.Selected(demo,available);
                foreach(var e in available.OrderBy(x=>x.Style))
                {
                    var row=new Grid{Height=43,Margin=new Thickness(10,0,10,0)};
                    row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
                    row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(198)});
                    var content=new StackPanel{Orientation=Orientation.Horizontal};
                    content.Children.Add(Art.FolderIcon(e.Style,30));
                    var name=ui.Label(e.Name,14);name.MaxWidth=166;name.Margin=new Thickness(9,0,3,0);content.Children.Add(name);
                    var selected=ui.Check(content,e.Name);
                    selected.ToolTip=e.Path;selected.IsChecked=chosen.Any(x=>x.Id==e.Id);
                    var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                    GroupOptions(group,e);
                    Grid.SetColumn(group,1);row.Children.Add(selected);row.Children.Add(group);
                    rows.Children.Add(row);options.Add(Tuple.Create(e,selected));
                    selected.Checked+=delegate{State();};selected.Unchecked+=delegate{State();};
                }
                loaded=true;
                if(options.Count==0){var t=ui.Label("没有可以收纳的普通文件夹",14,ui.Muted);t.Margin=new Thickness(18);rows.Children.Add(t);}
            }
            catch(Exception ex){Explain(ex.Message);}
            finally{busy=false;State();}
        }
        void Explain(string message){MessageBox.Show(this,message,"简桌",MessageBoxButton.OK,MessageBoxImage.Information);}
        void Apply()
        {
            var selected=options.Where(o=>o.Item2.IsChecked==true).Select(o=>o.Item1.Copy()).ToList();
            bool change=hide.IsChecked==true;
            if(!demo && change)
            {
                string names=String.Join("\n",selected.Take(10).Select(e=>"• "+e.Name))+(selected.Count>10?"\n…":"");
                string text="仅收纳所选的 "+selected.Count+" 个真实桌面文件夹？\n\n"+names+
                    "\n\n将临时添加“隐藏”和“系统”属性，资源管理器也会隐藏它们。部分开发工具和备份软件可能跳过这些目录。不会移动文件或修改子项。退出时还原，重新打开本程序将再次收纳同一批目录。选择“还原目录，保留入口”可停止自动收纳。";
                if(MessageBox.Show(this,text,"确认处理本机桌面",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            }
            try{session.Change(demo,selected,change);DialogResult=true;}
            catch(Exception ex){Explain(ex.Message);Refresh(demo);}
        }
    }
}
