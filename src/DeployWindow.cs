using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Deck
{
    internal sealed class DeployWindow : Window
    {
        readonly UI ui;
        const string Screen="M3,4 H21 V17 H3 Z M12,17 V21 M8,21 H16 M7,8 H9 M7,12 H9";
        const string Groups="M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z";
        const string Bar="M4,6 H20 Q22,6 22,8 V16 Q22,18 20,18 H4 Q2,18 2,16 V8 Q2,6 4,6 Z M7,11 V13 M12,11 V13 M17,11 V13";
        const string Undo="M3,11 A9,9 0 1 1 6,19 M3,5 V11 H9 M12,7 V12 L16,14";
        const string Spark="M10,3 Q11,11 18,12 Q11,13 10,21 Q9,13 2,12 Q9,11 10,3 Z M19,2 V8 M16,5 H22";

        internal DeployWindow(UI theme,bool active,int folders,int links,bool originallyHidden,Action run)
        {
            ui=theme;
            string action=active?"一键复原":"一键部署";
            Title="简桌 · "+action;FontFamily=UI.Font;
            WindowStyle=WindowStyle.None;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;Background=Brushes.Transparent;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            var area=SystemParameters.WorkArea;
            Width=Math.Min(492,area.Width);Height=Math.Min(416,area.Height);
            var card=ui.Surface(448,372,23);card.Margin=new Thickness(22);
            card.Background=ui.Night?Art.Grad("443C50","2D3447",60):Art.Grad("FFF0E9","FCFAF5",60);
            Content=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=card};
            var layout=new DockPanel();card.Child=layout;

            var header=new Grid{Height=98,Background=Brushes.Transparent};
            header.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
                if(e.ButtonState==MouseButtonState.Pressed)DragMove();
            };
            var branch=new Image{Source=Blossoms(),Width=153,Height=96,HorizontalAlignment=HorizontalAlignment.Right,IsHitTestVisible=false};
            header.Children.Add(branch);
            var intro=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(25,5,0,0)};
            intro.Children.Add(ui.Label(Title,24,ui.Ink,true));
            var counts=ui.Label(active?(folders<0?"部署记录未读完，入口数量未知":"将撤回 "+folders+" 个文件夹入口"):
                folders+" 个桌面文件夹 · "+links+" 个快捷方式",15,ui.Accent,true);
            counts.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            if(counts.DesiredSize.Width>265){
                branch.Width=96;branch.Height=60;branch.Margin=new Thickness(0,0,37,0);
                branch.VerticalAlignment=VerticalAlignment.Top;
            }
            counts.Margin=new Thickness(0,10,0,0);intro.Children.Add(counts);header.Children.Add(intro);
            var close=ui.Glyph(Art.Close,"关闭",Close,30);
            close.HorizontalAlignment=HorizontalAlignment.Right;close.VerticalAlignment=VerticalAlignment.Top;
            close.Margin=new Thickness(0,10,10,0);header.Children.Add(close);
            DockPanel.SetDock(header,Dock.Top);layout.Children.Add(header);

            var footer=new DockPanel{Margin=new Thickness(22,18,22,20),Height=46};
            var later=ui.TextButton(active?"取消":"稍后",Close);later.Width=105;later.Height=46;
            later.Margin=new Thickness(0,0,10,0);footer.Children.Add(later);
            var title=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            var ink=ui.Night?Art.B("402A30"):Brushes.White;
            var symbol=Art.Symbol(active?Undo:Spark,ink,21);symbol.Margin=new Thickness(0,0,9,0);
            title.Children.Add(symbol);title.Children.Add(ui.Label(action,17,ink,true));
            Brush normal=ui.Night?Art.Grad("FFD9C8","EEA8B4",22):Art.Grad("A34F5F","88443F",22);
            Brush hot=Art.B(ui.Night?"FFE0D6":"773842");
            bool closed=false;
            Closed+=delegate{closed=true;};
            var apply=ui.ActionButton(title,action,delegate{if(closed)return;Close();if(closed)run();},11,normal,hot);
            apply.MouseLeave+=delegate{apply.Background=apply.IsKeyboardFocused?hot:normal;};
            apply.ToolTip=null;footer.Children.Add(apply);
            DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);

            var rows=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            if(active){
                AddRow(rows,Screen,folders<0?"核对原桌面图标设置":originallyHidden?"桌面图标保持隐藏":"重新显示桌面图标",
                    "恢复部署前的 Windows 设置，原文件仍在原处。");
                AddRow(rows,Groups,"保留已有分组和收藏","只移除本次部署时新增的入口，保留原文件夹。");
                AddRow(rows,Bar,"恢复底栏，关闭开机自启动","保留手动添加的快捷方式，下次打开不再自动部署。");
            }else{
                AddRow(rows,Screen,originallyHidden?"桌面图标保持隐藏":"隐藏所有桌面图标",
                    "关闭 Windows「显示桌面图标」，原文件路径不变。");
                AddRow(rows,Groups,"从右侧樱花打开文件夹","保留已有分组，新文件夹均分到四组。");
                AddRow(rows,Bar,"底栏第二格 · 快捷方式","复制桌面快捷方式，保留原件。登录后自动启动。");
            }
            var sheet=ui.Card(15,Art.B(ui.Night?"480F182A":"BAFFFFFF"),rows);
            sheet.Margin=new Thickness(20,0,20,0);layout.Children.Add(sheet);
            PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
        }

        void AddRow(StackPanel rows,string icon,string heading,string description)
        {
            var row=new DockPanel{Height=60,Margin=new Thickness(15,0,10,0)};
            var badge=ui.Card(11,Art.B(ui.Night?"20FFDBCF":"FFF0EB"),Art.Symbol(icon,ui.Accent,21));
            badge.Width=badge.Height=36;badge.Margin=new Thickness(0,0,12,0);row.Children.Add(badge);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(ui.Label(heading,15.5,ui.Ink,true));
            var note=ui.Label(description,13.5,ui.Muted);note.Margin=new Thickness(0,5,0,0);
            text.Children.Add(note);row.Children.Add(text);rows.Children.Add(row);
        }

        DrawingImage Blossoms()
        {
            var group=new DrawingGroup();
            using(var d=group.Open()){
                d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,153,96));
                var twig=Art.B(ui.Night?"CFD9ABB1":"B996615C");
                d.DrawGeometry(twig,null,Sakura.Path("M153,51 C115,46 99,38 72,45 Q44,54 17,39 Q44,52 71,42 C100,32 126,44 153,46 Z"));
                d.DrawGeometry(null,Art.Stroke(twig,1.6),Sakura.Path("M113,42 Q94,34 80,11 M80,42 Q72,61 44,70 M99,39 Q112,52 116,71"));
                var flower=Sakura.MakeFlower();
                d.DrawImage(flower,new Rect(66,6,30,30));
                d.DrawImage(flower,new Rect(25,31,24,24));
                d.DrawImage(flower,new Rect(92,35,39,39));
                d.DrawImage(flower,new Rect(39,55,27,27));
                d.DrawImage(flower,new Rect(51,26,43,43));
                d.DrawGeometry(Art.B("D9E9A4A9"),null,Sakura.Path("M13,61 Q14,69 4,71 Q4,63 13,61 Z M85,75 Q93,73 96,82 Q87,82 85,75 Z M52,18 Q44,19 42,11 Q50,11 52,18 Z"));
            }
            group.Freeze();return new DrawingImage(group);
        }
    }
}
