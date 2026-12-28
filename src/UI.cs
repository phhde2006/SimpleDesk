using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media.Animation;

namespace Deck
{
    internal class UI
    {
        internal bool Night;
        internal Brush Ink{get{return Art.B(Night?"F2F6FF":"3B3332");}}
        internal Brush Muted{get{return Art.B(Night?"B8C3DA":"786C68");}}
        internal Brush Accent{get{return Art.B(Night?"FFC5B5":"965951");}}
        internal Brush Hover{get{return Art.B(Night?"22FFFFFF":"137D453E");}}
        internal Brush Divider{get{return Art.B(Night?"23FFFFFF":"235E453E");}}
        internal Brush Fill{get{return Art.B(Night?"333B50":"FAF7F2");}}
        internal Brush Subtle{get{return Art.B(Night?"232C40":"F1ECE7");}}
        internal static FontFamily Font=new FontFamily("Consolas, SimSun, Microsoft YaHei UI");
        internal static void Move(Canvas parent,FrameworkElement child,double x,double y)
        { Canvas.SetLeft(child,x);Canvas.SetTop(child,y);if(!parent.Children.Contains(child))parent.Children.Add(child); }
        internal static void Ease(Animatable x,DependencyProperty p,double from,double to,int ms)
        {
            if(!SystemParameters.ClientAreaAnimation)return;
            x.BeginAnimation(p,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        internal TextBlock Label(string text,double size,Brush color=null,bool bold=false)
        {
            var t=new TextBlock{Text=text,FontFamily=Font,FontSize=size,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,Foreground=color??Ink,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap};
            TextOptions.SetTextFormattingMode(t,TextFormattingMode.Ideal);
            return t;
        }
        internal Border Card(double radius,Brush fill,UIElement child)
        {return new Border{CornerRadius=new CornerRadius(radius),Background=fill,Child=child};}
        internal Button ActionButton(UIElement view,string name,Action invoke,double radius=10,Brush normal=null,Brush hot=null)
        {
            var edge=new FrameworkElementFactory(typeof(Border));
            edge.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
            edge.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=RelativeSource.TemplatedParent});
            var cp=new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Stretch);
            edge.AppendChild(cp);
            var b=new Button{Content=view,Template=new ControlTemplate(typeof(Button)){VisualTree=edge},Background=normal??Brushes.Transparent,
                BorderThickness=new Thickness(0),Cursor=Cursors.Hand,FocusVisualStyle=null,ToolTip=name,Padding=new Thickness(0),RenderTransformOrigin=new Point(.5,.5)};
            AutomationProperties.SetName(b,name);
            ToolTipService.SetInitialShowDelay(b,680);
            b.MouseEnter+=delegate{b.Background=hot??Hover;};
            b.MouseLeave+=delegate{b.Background=b.IsKeyboardFocused?Hover:normal??Brushes.Transparent;};
            b.GotKeyboardFocus+=delegate{b.Background=hot??Hover;};
            b.LostKeyboardFocus+=delegate{b.Background=b.IsMouseOver?hot??Hover:normal??Brushes.Transparent;};
            b.Click+=delegate{invoke();};
            return b;
        }
        internal Button Glyph(string path,string tip,Action invoke,double size=32)
        {
            var b=ActionButton(Art.Symbol(path,Muted,18,path==Art.More?3.7:1.9),tip,invoke,size*.5);
            b.Width=b.Height=size;return b;
        }
        internal Button TextButton(string name,Action invoke,bool primary=false)
        {
            var txt=Label(name,14,primary?Brushes.White:Ink,true);txt.HorizontalAlignment=HorizontalAlignment.Center;
            txt.Margin=new Thickness(14,0,14,0);
            var b=ActionButton(txt,name,invoke,10,primary?Art.B("985F52"):Subtle,primary?Art.B("815045"):Hover);
            b.Height=36;
            return b;
        }
        internal CheckBox Check(UIElement content,string title)
        {
            var template=new ControlTemplate(typeof(CheckBox));
            var grid=new FrameworkElementFactory(typeof(Grid));
            grid.SetValue(Panel.BackgroundProperty,Brushes.Transparent);
            var mark=new FrameworkElementFactory(typeof(Border),"box");
            mark.SetValue(FrameworkElement.WidthProperty,17d);mark.SetValue(FrameworkElement.HeightProperty,17d);
            mark.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);
            mark.SetValue(Border.BackgroundProperty,Fill);mark.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));
            mark.SetValue(Border.BorderBrushProperty,Art.B(Night?"8192AC":"9AADC1"));mark.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            var tick=new FrameworkElementFactory(typeof(System.Windows.Shapes.Path),"tick");
            tick.SetValue(System.Windows.Shapes.Path.DataProperty,Geometry.Parse("M1,5 L4,8 10,1"));
            tick.SetValue(System.Windows.Shapes.Shape.StrokeProperty,Brushes.White);
            tick.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty,2d);
            tick.SetValue(FrameworkElement.WidthProperty,12d);tick.SetValue(FrameworkElement.HeightProperty,10d);
            tick.SetValue(UIElement.VisibilityProperty,Visibility.Hidden);
            mark.AppendChild(tick);grid.AppendChild(mark);
            var slot=new FrameworkElementFactory(typeof(ContentPresenter));
            slot.SetValue(FrameworkElement.MarginProperty,new Thickness(25,0,0,0));
            slot.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            grid.AppendChild(slot);template.VisualTree=grid;
            var on=new Trigger{Property=ToggleButton.IsCheckedProperty,Value=true};
            on.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"tick"));
            on.Setters.Add(new Setter(Border.BackgroundProperty,Art.B("2673E9"),"box"));
            on.Setters.Add(new Setter(Border.BorderBrushProperty,Art.B("2673E9"),"box"));
            template.Triggers.Add(on);
            var c=new CheckBox{Content=content,Template=template,Cursor=Cursors.Hand};
            AutomationProperties.SetName(c,title);
            return c;
        }
        internal Border Surface(double w,double h,double radius,Action toggle=null)
        {
            return new AccessibleCard(toggle){Width=w,Height=h,CornerRadius=new CornerRadius(radius),Background=Fill,BorderThickness=new Thickness(1),
                BorderBrush=Art.Grad(Night?"58FFFFFF":"FFFFFFFF",Night?"20FFFFFF":"AAFFFFFF",68),
                Effect=Art.Shadow(24,7,Night?.35:.20,"152236")};
        }
    }

    internal sealed class AccessibleCard:Border
    {
        readonly Action action;
        internal AccessibleCard(Action callback){action=callback;}
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer()
        {return action==null?base.OnCreateAutomationPeer():new StackPeer(this);}
        sealed class StackPeer:System.Windows.Automation.Peers.FrameworkElementAutomationPeer,System.Windows.Automation.Provider.IInvokeProvider
        {
            internal StackPeer(AccessibleCard card):base(card){}
            protected override string GetClassNameCore(){return "Button";}
            protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore()
            {return System.Windows.Automation.Peers.AutomationControlType.Button;}
            public override object GetPattern(System.Windows.Automation.Peers.PatternInterface p)
            {return p==System.Windows.Automation.Peers.PatternInterface.Invoke?this:base.GetPattern(p);}
            public void Invoke(){var card=(AccessibleCard)Owner;card.Dispatcher.BeginInvoke(card.action);}
        }
    }

    internal sealed class Menu
    {
        readonly Popup popup;
        readonly StackPanel items;
        readonly UI ui;
        internal Menu(UI ui)
        {
            this.ui=ui;
            items=new StackPanel{Margin=new Thickness(5),MinWidth=171};
            var viewport=new ScrollViewer{Content=items,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(135,SystemParameters.WorkArea.Height-48)};
            var card=ui.Card(14,ui.Fill,viewport);card.Effect=Art.Shadow(19,5,.24);
            card.Margin=new Thickness(16);
            popup=new Popup{AllowsTransparency=true,StaysOpen=false,Placement=PlacementMode.MousePoint,HorizontalOffset=-16,VerticalOffset=-15,Child=card};
            card.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){popup.IsOpen=false;e.Handled=true;}};
        }
        internal void Primary(string label,string hint,Action action)
        {
            var ink=ui.Night?Art.B("402A30"):Brushes.White;
            var row=new DockPanel{Margin=new Thickness(11,8,11,8)};
            var flower=new Image{Source=Sakura.MakeFlower(),Width=29,Height=29,Margin=new Thickness(0,0,9,0)};
            row.Children.Add(flower);
            var arrow=Art.Symbol("M9,5 L16,12 9,19",ink,16);
            arrow.Margin=new Thickness(9,0,0,0);DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
            var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            words.Children.Add(ui.Label(label,16,ink,true));
            if(!String.IsNullOrEmpty(hint)){
                var note=ui.Label(hint,12.5,ink);note.Margin=new Thickness(0,4,0,0);words.Children.Add(note);
            }
            row.Children.Add(words);
            var fill=ui.Night?Art.Grad("FFD9C8","EEA8B4",22):Art.Grad("964D5C","87473F",22);
            var hot=Art.B(ui.Night?"FFE0D6":"773842");
            var b=ui.ActionButton(row,label,delegate{popup.IsOpen=false;action();},10,fill,hot);
            b.MouseLeave+=delegate{b.Background=b.IsKeyboardFocused?hot:(Brush)fill;};
            b.ToolTip=null;b.Margin=new Thickness(0,0,0,4);
            AutomationProperties.SetHelpText(b,hint??"");
            items.Children.Insert(0,b);
        }
        internal void Add(string title,Action action,bool prominent=false)
        {
            var t=ui.Label(title,14,prominent?ui.Accent:ui.Ink,prominent);
            t.Margin=new Thickness(12,0,12,0);
            var b=ui.ActionButton(t,title,delegate{popup.IsOpen=false;action();},8);
            b.Height=33;b.ToolTip=null;
            items.Children.Add(b);
        }
        internal void Options(string caption,string[] names,int current,Action<int> choose)
        {
            var title=ui.Label(caption,13,ui.Muted,true);
            title.Margin=new Thickness(12,8,8,6);items.Children.Add(title);
            var strip=new UniformGrid{Rows=1,Columns=names.Length,Margin=new Thickness(3)};
            var frame=ui.Card(11,ui.Subtle,strip);
            frame.Margin=new Thickness(7,0,7,4);items.Children.Add(frame);
            var labels=new TextBlock[names.Length];
            var swatches=new Border[names.Length];
            var toggles=new Button[names.Length];
            Action paint=delegate{
                for(int i=0;i<names.Length;i++)
                {
                    bool selected=i==current;
                    swatches[i].Background=selected?ui.Accent:Brushes.Transparent;
                    labels[i].Foreground=selected?(ui.Night?Art.B("412C29"):Brushes.White):ui.Ink;
                    labels[i].FontWeight=selected?FontWeights.Bold:FontWeights.Normal;
                    AutomationProperties.SetItemStatus(toggles[i],selected?"已选中":"可选");
                }
            };
            for(int i=0;i<names.Length;i++)
            {
                int choice=i;
                var label=ui.Label(names[i],14);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                var cell=ui.Card(8,Brushes.Transparent,label);
                var control=ui.ActionButton(cell,names[i],delegate{
                    if(choice==current)return;
                    choose(choice);current=choice;paint();
                },8);
                control.Height=33;control.Width=82;control.ToolTip=null;
                labels[i]=label;swatches[i]=cell;toggles[i]=control;
                strip.Children.Add(control);
            }
            paint();
        }
        internal void Line(){items.Children.Add(new Border{Height=1,Background=ui.Divider,Margin=new Thickness(10,4,10,4)});}
#if DECK_TESTS
        internal FrameworkElement TestSurface{get{return (FrameworkElement)popup.Child;}}
#endif
        internal void Show(){popup.IsOpen=true;}
        internal void Close(){popup.IsOpen=false;}
        internal bool IsOpen{get{return popup.IsOpen;}}
    }
}
