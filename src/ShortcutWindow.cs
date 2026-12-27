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
using System.Windows.Threading;

namespace Deck
{
    internal sealed class ShortcutWindow:FloatWindow
    {
        const int Portion=8;
        readonly UI ui;
        readonly List<Pin> links;
        readonly Action<Pin> open;
        readonly TextBlock count,empty,hint;
        readonly TextBox query;
        readonly Button previous,next;
        readonly UniformGrid grid=new UniformGrid{Rows=2,Columns=4};
        List<Pin> matches;
        int page;
        volatile int generation;
        internal ShortcutWindow(List<Pin> items,bool night,Action<Pin> activate,Action reveal):base("简桌 · 快捷方式",false)
        {
            ui=new UI{Night=night};links=items;open=activate;
            Width=466;Height=310;ShowActivated=true;Topmost=true;
            var scene=new Canvas();Content=scene;
            var edge=Finish.Edge(430,274,23,Finish.Back(new Rect(),night?2:0,true),night,14);
            var body=new Canvas();edge.Child=body;UI.Move(scene,edge,18,16);
            UI.Move(body,new Image{Source=Pins.PagesIcon(),Width=26,Height=26},19,18);
            UI.Move(body,ui.Label("快捷方式",18,ui.Ink,true),53,20);
            var search=new DockPanel{Margin=new Thickness(10,0,10,0)};
            var glass=Art.Symbol(Art.Search,ui.Muted,16);glass.Margin=new Thickness(0,0,6,0);search.Children.Add(glass);
            var overlay=new Grid();hint=ui.Label("搜索应用",13,ui.Muted);overlay.Children.Add(hint);
            query=new TextBox{FontSize=14,FontFamily=UI.Font,BorderThickness=new Thickness(0),Foreground=ui.Ink,Background=Brushes.Transparent,
                VerticalContentAlignment=VerticalAlignment.Center,CaretBrush=ui.Ink,MaxLength=128};
            AutomationProperties.SetName(query,"搜索快捷方式");overlay.Children.Add(query);search.Children.Add(overlay);
            var box=ui.Card(13,ui.Subtle,search);box.Width=178;box.Height=31;UI.Move(body,box,191,16);
            UI.Move(body,ui.Glyph(Art.Close,"关闭快捷方式",Close,29),382,17);
            grid.Width=404;grid.Height=166;UI.Move(body,grid,12,56);
            empty=ui.Label("",14,ui.Muted);empty.Width=404;empty.TextAlignment=TextAlignment.Center;UI.Move(body,empty,12,128);
            UI.Move(body,new Border{Background=ui.Divider,Width=382,Height=1},23,226);
            var full=ui.ActionButton(ui.Label("打开所在文件夹",13,ui.Accent,true),"打开所在文件夹",delegate{Close();reveal();},7);
            full.Height=29;full.Width=101;UI.Move(body,full,23,234);
            count=ui.Label("",13,ui.Muted);count.Width=151;count.TextAlignment=TextAlignment.Right;UI.Move(body,count,177,241);
            previous=ui.Glyph(Art.Back,"上一页",delegate{Turn(-1);},28);
            next=ui.Glyph("M9,5 L16,12 9,19","下一页",delegate{Turn(1);},28);
            UI.Move(body,previous,341,235);UI.Move(body,next,376,235);
            query.TextChanged+=delegate{Filter();};
            PreviewMouseWheel+=delegate(object o,MouseWheelEventArgs e){Turn(e.Delta<0?1:-1);e.Handled=true;};
            PreviewKeyDown+=delegate(object o,KeyEventArgs e){
                if(e.Key==Key.Escape){Close();e.Handled=true;}
                else if(e.Key==Key.PageUp||e.Key==Key.PageDown){Turn(e.Key==Key.PageUp?-1:1);e.Handled=true;}
                else if(e.Key==Key.Enter&&query.IsKeyboardFocused&&matches.Count>0){e.Handled=true;Pick(matches[page*Portion]);}
            };
            Loaded+=delegate{query.Focus();Keyboard.Focus(query);};
            Deactivated+=delegate{if(IsVisible)Close();};
            Closed+=delegate{generation++;};
            Filter();
        }
        internal void Place(Rect area,double anchor,double bottom)
        {
            double z=Math.Min(1.0,Math.Min(area.Width/466,Math.Max(1,bottom-area.Top)/310));
            ((Canvas)Content).RenderTransform=new ScaleTransform(z,z);
            Width=Math.Ceiling(466*z);Height=Math.Ceiling(310*z);
            Left=Math.Max(area.Left,Math.Min(area.Right-Width,anchor-Width*.5));
            Top=Math.Max(area.Top,Math.Min(area.Bottom,bottom)-Height);
        }
        void Pick(Pin item){Close();open(item);}
        void Filter()
        {
            string term=query.Text.Trim();
            hint.Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            matches=links.Where(p=>p.Name.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            page=0;Draw();
        }
        void Turn(int step)
        {
            int index=page+step;
            if(index<0||index*Portion>=matches.Count)return;
            page=index;Draw();
        }
        void Draw()
        {
            int stamp=++generation;
            int pages=Math.Max(1,(matches.Count+Portion-1)/Portion);
            count.Text=matches.Count+" 项"+(pages>1?"  ·  "+(page+1)+" / "+pages:"");
            previous.IsEnabled=page>0;next.IsEnabled=page+1<pages;
            previous.Opacity=previous.IsEnabled?1:.28;next.Opacity=next.IsEnabled?1:.28;
            empty.Text=matches.Count>0?"":links.Count==0?"桌面暂无快捷方式，添加后重新打开即可。":"没有找到匹配的应用";
            grid.Children.Clear();
            var pending=new List<KeyValuePair<Pin,Image>>();
            foreach(Pin link in matches.Skip(page*Portion).Take(Portion))
            {
                var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var icon=new Image{Source=link.Image??Pins.PagesIcon(),Width=39,Height=39,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);stack.Children.Add(icon);
                var label=ui.Label(link.Name,13.5,ui.Ink);label.Margin=new Thickness(5,5,5,0);label.TextAlignment=TextAlignment.Center;stack.Children.Add(label);
                var button=ui.ActionButton(stack,link.Name,delegate{Pick(link);},12);
                button.ToolTip=link.Link;grid.Children.Add(button);
                if(link.Image==null&&Store.Same(Path.GetExtension(link.Link),".lnk"))
                    pending.Add(new KeyValuePair<Pin,Image>(link,icon));
            }
            if(pending.Count==0)return;
            // Extract only visible icons. Do not read URL favicons. No polling or permanent worker.
            var worker=new Thread(new ThreadStart(delegate{
                foreach(var pair in pending){
                    if(generation!=stamp||Dispatcher.HasShutdownStarted)return;
                    try{
                        var image=Pins.GetIcon(pair.Key.Link);
                        if(image==null||!image.IsFrozen||generation!=stamp)continue;
                        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                            if(generation==stamp){pair.Key.Image=image;pair.Value.Source=image;}
                        }));
                    }catch(InvalidOperationException){return;}
                }
            })){IsBackground=true,Name="简桌 · 快捷方式图标"};
            worker.SetApartmentState(ApartmentState.STA);worker.Start();
        }
#if DECK_TESTS
        internal void TestQuery(string text){query.Text=text;}
        internal void TestTurn(int delta){Turn(delta);}
        internal IEnumerable<Button> Choices{get{return grid.Children.OfType<Button>();}}
        internal int CurrentPage{get{return page;}}
#endif
    }
}
