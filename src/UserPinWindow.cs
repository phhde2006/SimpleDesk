using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace Deck
{
    // A manager lists the protected paths, even when the dock cannot draw a tile.
    // The same scrollable view exposes the individual results of a mixed selection.
    internal sealed class UserPinWindow:Window
    {
        readonly UI ui;
        readonly Action refresh;
        readonly StackPanel rows=new StackPanel();
        readonly TextBlock note,count;
        readonly string hint;
        internal UserPinWindow(UI theme,Action changed):this(theme,"管理自选入口",
            "移除只取消自选入口，快捷方式和目标文件都会保留。",null,false,changed){}
        internal UserPinWindow(UI theme,string title,string description,List<UserPins.Choice> choices,bool confirm=false,Action changed=null)
        {
            ui=theme;refresh=changed;hint=description;
            Title=title;FontFamily=UI.Font;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Width=Math.Min(628,SystemParameters.WorkArea.Width-12);
            Height=Math.Min(choices==null?540:Math.Min(540,244+choices.Count*64),SystemParameters.WorkArea.Height-12);
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;
            AllowsTransparency=true;Background=Brushes.Transparent;
            var card=ui.Surface(Width-44,Height-44,22);card.Margin=new Thickness(22);Content=card;
            var panel=new DockPanel{Margin=new Thickness(22,17,22,19)};card.Child=panel;
            var head=new DockPanel{Height=34};DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);
            var close=ui.Glyph(Art.Close,"关闭",Close,29);DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
            count=ui.Label("",13,ui.Muted);count.Margin=new Thickness(10,0,8,0);DockPanel.SetDock(count,Dock.Right);head.Children.Add(count);
            head.Children.Add(new Image{Source=Sakura.MakeFlower(),Width=25,Height=25,Margin=new Thickness(0,0,8,0)});
            var label=ui.Label(Title,20,ui.Ink,true);label.MouseLeftButtonDown+=delegate{DragMove();};head.Children.Add(label);
            note=ui.Label(hint,13,ui.Muted);note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,7,0,12);
            DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);
            var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,13,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom);panel.Children.Add(footer);
            if(refresh!=null)footer.Children.Add(ui.TextButton("重新检查",delegate{Reload();}));
            if(confirm)footer.Children.Add(ui.TextButton("跳过这些入口",Close));
            var done=ui.TextButton(confirm?"保留这些入口":"完成",delegate{if(confirm)DialogResult=true;else Close();},true);
            done.Margin=new Thickness(9,0,0,0);done.MinWidth=82;footer.Children.Add(done);
            panel.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
            if(refresh!=null)LoadChoices();else RenderRows(choices);
        }
        void RenderRows(List<UserPins.Choice> choices)
        {
            rows.Children.Clear();
            if(refresh!=null)count.Text=choices.Count+" / "+UserPins.Limit;
            if(choices.Count==0)rows.Children.Add(ui.Label("暂无自选入口。可在右键菜单中添加快捷方式。",14,ui.Muted));
            foreach(var item in choices)
            {
                var row=new DockPanel{Margin=new Thickness(11,8,11,8)};
                string name=Path.GetFileNameWithoutExtension(item.Path);
                if(refresh!=null)
                {
                    var remove=ui.TextButton("移除入口",delegate{Remove(item.Path);});
                    remove.Height=32;remove.Margin=new Thickness(10,0,0,0);
                    AutomationProperties.SetName(remove,"移除入口 "+name);AutomationProperties.SetHelpText(remove,item.Path);
                    AutomationProperties.SetItemStatus(remove,item.Issue??"可用");
                    DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                }
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var line=new DockPanel();
                var state=ui.Label(item.Issue??"可用",12.5,item.Issue==null?ui.Muted:ui.Accent,item.Issue!=null);
                state.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(state,Dock.Right);line.Children.Add(state);
                line.Children.Add(ui.Label(name,14.5,ui.Ink,true));text.Children.Add(line);
                var path=ui.Label(item.Path,12.5,ui.Muted);path.Margin=new Thickness(0,4,0,0);text.Children.Add(path);
                text.ToolTip=item.Path+(item.Issue!=null && item.Pin!=null?"\n目标　"+item.Pin.Target:"");
                row.Children.Add(text);
                var tile=ui.Card(10,ui.Subtle,row);tile.Margin=new Thickness(0,0,5,6);rows.Children.Add(tile);
            }
        }
        void LoadChoices()
        {
            try
            {
                var current=UserPins.Saved().Select(UserPins.Inspect).ToList();
                RenderRows(current);note.Text=hint;note.Foreground=ui.Muted;
            }
            catch
            {
                rows.Children.Clear();count.Text="";
                note.Text="暂时无法读取自选入口，原记录已保留。请稍后重新检查。";note.Foreground=ui.Accent;
            }
        }
        void Reload()
        {
            LoadChoices();
            try{refresh();}catch(Exception ex){note.Text="应用栏刷新失败。"+ex.Message;note.Foreground=ui.Accent;}
        }
        void Remove(string path)
        {
            try{UserPins.Change(path,true);}
            catch(Exception ex){note.Text="未能移除入口。"+ex.Message;note.Foreground=ui.Accent;return;}
            Reload();
        }
    }

    internal sealed partial class Widget
    {
        void ManageUserPins()
        {
            if(dialog)return;
            dialog=true;
            try{new UserPinWindow(ui,delegate{RefreshLayers(true);}){Owner=this}.ShowDialog();}
            catch(Exception ex){Warn(ex.Message);}
            finally{dialog=false;}
        }
        void AddUserPins(string[] selected)
        {
            var added=UserPins.AddMany(selected,Dock==null?null:Dock.Items,delegate(List<UserPins.Choice> offline){
                return new UserPinWindow(ui,"部分目标暂时无法确认",
                    "以下快捷方式可以读取。保留后会占用自选名额，跳过不影响其他选择。",offline,true){Owner=this}.ShowDialog()==true;
            });
            if(added.Added>0)RefreshLayers(true);
            if(selected.Length==1&&added.Added==1)return;
            string message=added.Summary();
            if(added.Added>0&&Dock!=null&&Dock.PageCount>1)message+="在底栏滚动鼠标滚轮可翻页。";
            if(added.OverLimit>0)message+="可在“管理自选入口”中移除不再需要的入口。";
            if(added.Unavailable+added.Offline+added.OverLimit>0)
            {
                new UserPinWindow(ui,"未添加的快捷方式",message,added.Skipped){Owner=this}.ShowDialog();
                return;
            }
            if(tray!=null)
            {
                try{tray.ShowBalloonTip(4000,"简桌 · 添加快捷方式",message,Forms.ToolTipIcon.Info);}
                catch(InvalidOperationException){if(added.Added==0)Warn(message);}
            }
            else if(added.Added==0)Warn(message);
        }
    }
}
