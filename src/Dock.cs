using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Deck
{
    internal sealed partial class DockLayer:FloatWindow
    {
        readonly Preferences prefs;
        readonly UI ui=new UI();
        readonly Action<Pin> menu;
        readonly Action close;
        readonly Action<string> warn;
        readonly DispatcherTimer edgeTimer=new DispatcherTimer(DispatcherPriority.Background);
        readonly DispatcherTimer motion=new DispatcherTimer(DispatcherPriority.Render);
        readonly Stopwatch time=new Stopwatch();
        readonly DrawingImage crabArt=Sakura.MakeCrab();
        readonly DrawingImage ringArt=Ring();
        readonly Brush surface=Art.B("01FFFFFF");
        readonly List<Tile> tiles=new List<Tile>();
        sealed class Tile
        {
            internal Pin Pin;
            internal FrameworkElement Image;
            internal Image Halo;
            internal Button Button;
            internal double X,Weight,Aim;
            internal readonly ScaleTransform Lens=new ScaleTransform();
            internal readonly ScaleTransform Aspect=new ScaleTransform();
            internal readonly TranslateTransform Slide=new TranslateTransform();
            // Reordering and hover magnification can run together without moving the slot centers.
            internal readonly TranslateTransform Push=new TranslateTransform();
            internal double PushGoal,PushSpeed;
            internal DrawingImage NameArt;
            internal readonly ScaleTransform Size=new ScaleTransform();
            internal readonly RotateTransform Turn=new RotateTransform();
        }
        PinChanges changes;
        Rect work;
        bool yielding,auto,stopped;
        DateTime stay;
        int page,pages=1,pageSize;
        double scale,homeX,homeY,x0,y0,x,y,travel;
        Image crab;
        readonly ScaleTransform squash=new ScaleTransform();
        readonly RotateTransform lean=new RotateTransform();
        readonly TranslateTransform move=new TranslateTransform();
        Tile target;
        List<Pin> queued;
        Menu quickMenu;
        ShortcutWindow shortcuts;
        internal bool IsShortcutWindow(IntPtr handle){return shortcuts!=null && handle==Win.Handle(shortcuts);}
        internal List<Pin> Items=new List<Pin>();
        internal bool Yielding{get{return yielding;}}
        internal bool Jumping{get{return target!=null;}}
        internal int VisibleCount{get{return tiles.Count;}}
        internal int PageCount{get{return pages;}}
        internal double JumpY{get{return y;}}
        internal double Travel{get{return travel;}}
        internal bool Borderless{get{return prefs.Borderless;}}
        internal bool Frosted{get{return prefs.Finish==DockFinish.Frosted;}}
        internal DockLayer(Preferences p,Action<Pin> open,Action<string> error,Action onClose):base("简桌应用栏",false)
        {
            prefs=p;menu=open;warn=error;close=onClose;
            InitLens();InitReorder();
            edgeTimer.Interval=TimeSpan.FromMilliseconds(82);
            edgeTimer.Tick+=delegate{
                if(auto&&IsVisible){
                    bool over=Win.TaskbarShowing();
                    if(over)stay=DateTime.UtcNow.AddMilliseconds(200);
                    YieldToBar(over||DateTime.UtcNow<stay);
                }
            };
            motion.Interval=TimeSpan.FromMilliseconds(16);
            motion.Tick+=delegate{Pose(time.Elapsed.TotalMilliseconds);};
            IsVisibleChanged+=delegate{edgeTimer.IsEnabled=IsVisible&&auto&&!stopped;if(!IsVisible){CancelReorder();if(shortcuts!=null)shortcuts.Close();EndLens(true);StopHop(false);}};
            Closed+=delegate{
                stopped=true;CancelReorder();EndLens(true);edgeTimer.Stop();motion.Stop();if(quickMenu!=null)quickMenu.Close();if(shortcuts!=null)shortcuts.Close();
                if(changes!=null)changes.Dispose();
            };
            MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){if(!e.Handled){e.Handled=true;menu(null);}};
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.F4 && Keyboard.Modifiers==ModifierKeys.Alt){e.Handled=true;close();}};
            PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){if(pages>1){Flip(e.Delta>0?-1:1);e.Handled=true;}};
        }
        internal void StartWatching()
        {
            if(changes==null)changes=new PinChanges(Receive);
        }
        internal void PreferencesChanged()
        {
            if(changes!=null){changes.Dispose();changes=null;StartWatching();}
        }
        void Receive(List<Pin> pins)
        {
            if(stopped||pins==null||pins.Count==0)return;
            if(Jumping||dragPin!=null){queued=pins;return;}
            queued=null;Items=Order.Arrange(pins);Refresh(work,false);
        }
        internal void Layer(bool raised)
        {
            if(stopped)return;
            if(Jumping){Win.PassWhileAnimating(this,!raised&&Win.GetForegroundWindow()!=Win.Handle(this));return;}
            Win.Layer(this,raised);
        }
        internal void Refresh(Rect rect,bool read)
        {
            if(stopped)return;
            if(dragPin!=null){page=originalPage;ClearReorder();}
            work=rect;
            if(read){
                if(changes!=null)changes.Invalidate();
                queued=null;Items=Order.Arrange(Pins.Read());
            }
            else if(queued!=null){Items=Order.Arrange(queued);queued=null;}
            if(Jumping)StopHop(false);
            auto=Win.AutoHide();
            edgeTimer.IsEnabled=IsVisible&&auto;
            if(!auto)YieldToBar(false);
            Draw();
        }
        void Flip(int delta)
        {
            if(Jumping)StopHop(false);
            if(dragPin==null&&queued!=null)Refresh(work,false);
            page=(page+delta+pages)%pages;Draw();
            if(dragPin!=null){UpdateLayout();PreviewMove(Mouse.GetPosition(plane));}
        }
        static DrawingImage Ring()
        {
            var art=new DrawingGroup();
            using(var dc=art.Open()){
                string[] inks={"D19380","F1BECD","B2B3DA","C3E1E9"};
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(-40,-40,80,80));
                for(int i=0;i<4;i++){
                    dc.DrawGeometry(Art.B(inks[i]),null,Sakura.Band(33+i%2*2,28+i%2*2,90*i+5,90*i+73));
                    dc.DrawGeometry(Art.B("FFF5DF"),null,Sakura.Band(37,36,90*i+12,90*i+54));
                }
            }
            art.Freeze();var image=new DrawingImage(art);image.Freeze();return image;
        }
        // Only default entries still at the front repeat across pages. Moving one
        // into the application list frees it from the repeated section.
        int LeadingCount(){return Items.TakeWhile(DockOrder.IsDefault).Count();}
        int PageFor(int index)
        {
            int first=LeadingCount();
            return Math.Max(0,index-first)/Math.Max(1,capacity-first);
        }
        int capacity;
        void Draw()
        {
            StopPush();
            EndLens(true);
            pressed=null;
            int n=Items.Count,first=LeadingCount();
            scale=Math.Min(1.34,Math.Max(.8,Math.Min(work.Width/1536,work.Height/764)));
            double room=work.Width/scale-152;
            capacity=(int)((room-57)/45);
            pageSize=Math.Max(1,capacity-first);
            pages=Math.Max(1,(int)Math.Ceiling(Math.Max(0,n-first)/(double)pageSize));
            page=Math.Min(pages-1,page);
            var slice=Items.Take(first).Concat(Items.Skip(first+page*pageSize).Take(pageSize)).ToList();
            double arrow=pages>1?28:0;
            double unit=Math.Min(60,Math.Max(25,(room-arrow*2)/Math.Max(1,slice.Count)));
            double size=Math.Min(42,unit*.7),extra=first>0 && slice.Count>first?17:0;
            double w=unit*slice.Count+extra+26+arrow*2,h=65;
            Width=Math.Min(Math.Floor(work.Width),Math.Ceiling((w+146)*scale));Height=Math.Ceiling(150*scale);
            Left=Math.Round(work.Left+(work.Width-Width)*.5);
            Top=Math.Round(work.Bottom-Height-Math.Max(7,scale*13));
            var area=new Canvas();Content=area;
            plane=new Canvas{Width=w,Height=h,RenderTransform=new ScaleTransform(scale,scale)};
            stride=unit;splitIndex=first;
            plateZoom=new ScaleTransform();splitShift=new TranslateTransform();
            backShift=new TranslateTransform();nextShift=new TranslateTransform();
            UI.Move(area,plane,(Width-w*scale)/2,Height-(h+9)*scale);
            plane.Visibility=n==0?Visibility.Hidden:Visibility.Visible;
            if(prefs.Borderless)
            {
                plane.Background=surface;
                var line=Art.Grad("00FFFFFF","00FFFFFF",0).Clone();
                line.GradientStops.Add(new GradientStop(Art.ColorOf("A5FFF8EE"),.11));
                line.GradientStops.Add(new GradientStop(Art.ColorOf("A5FFF8EE"),.89));line.Freeze();
                UI.Move(plane,new Border{Background=line,Width=w-16,Height=1,IsHitTestVisible=false},8,h-1.5);
            }
            else if(Frosted)
            {
                var pos=new Rect(Left+(Width-w*scale)/2,Top+Height-(h+9)*scale,w*scale,h*scale);
                var capsule=Finish.Edge(w,h,h*.5,Frost.Sample(pos),true,16);
                capsule.BorderBrush=Art.Grad("98FFFAF4","56FFF9F2",80);
                UI.Move(plane,capsule,0,0);
            }
            else
            {
                var border=Finish.Edge(w,h,24,Art.Grad("25F6F3EE","127E94B3",74),true,11);
                border.BorderBrush=Art.Grad("68FFFCF0","46FFFCF0");
                UI.Move(plane,border,0,0);
            }
            var backplate=(FrameworkElement)plane.Children[0];
            backplate.RenderTransformOrigin=new Point(.5,.5);backplate.RenderTransform=plateZoom;
            if(pages>1){
                var back=ui.ActionButton(Art.Symbol(Art.Back,Brushes.White),"上一页",delegate{Flip(-1);});
                var next=ui.ActionButton(Art.Symbol(Art.Back,Brushes.White),"下一页",delegate{Flip(1);});
                next.RenderTransformOrigin=new Point(.5,.5);
                var arrowMotion=new TransformGroup();arrowMotion.Children.Add(new RotateTransform(180));arrowMotion.Children.Add(nextShift);
                next.RenderTransform=arrowMotion;back.RenderTransform=backShift;
                back.Width=next.Width=25;back.Height=next.Height=37;
                UI.Move(plane,back,6,14);UI.Move(plane,next,w-31,14);
            }
            tiles.Clear();
            double cursor=13+arrow;
            foreach(var app in slice)
            {
                if(tiles.Count==first&&extra>0){
                    UI.Move(plane,new Border{Width=1,Height=27,Background=Art.B("85FFFCF6"),IsHitTestVisible=false,RenderTransform=splitShift},cursor+8,19);
                    cursor+=extra;
                }
                AddTile(plane,app,cursor+unit*.5,unit,size);cursor+=unit;
            }
            crab=new Image{Source=crabArt,Width=39,Height=29,IsHitTestVisible=false,Effect=Art.Shadow(2,1,.36,"301521")};
            var tx=new TransformGroup();tx.Children.Add(squash);tx.Children.Add(lean);tx.Children.Add(move);
            crab.RenderTransform=tx;
            squash.CenterX=lean.CenterX=19.5;squash.CenterY=lean.CenterY=27;
            homeX=w-(Frosted?34:prefs.Borderless?25:28);homeY=prefs.Borderless?-18:-22.5;
            UI.Move(plane,crab,0,0);SetCrab(homeX,homeY,1,1,0);
            titleArt=new Image{IsHitTestVisible=false,Stretch=Stretch.None,Visibility=Visibility.Collapsed,Effect=Art.Shadow(4.4,1.1,.94,"050F20")};
            UI.Move(plane,titleArt,0,0);
            if(dragPin!=null)AddDragArt(IconExtent(dragPin,size));
        }
        static double IconExtent(Pin pin,double size)
        {
            return size*(pin.IsFolder?46/42.0:pin.IsPmos?54/42.0:pin.AppId!=null&&pin.AppId.StartsWith("OpenAI.",StringComparison.OrdinalIgnoreCase)?.936:1);
        }
        void AddTile(Canvas plane,Pin pin,double cx,double unit,double size)
        {
            Tile tile=new Tile{Pin=pin,X=cx};
            double extent=IconExtent(pin,size);
            var halo=new Image{Source=ringArt,Width=size*1.86,Height=size*1.86,RenderTransformOrigin=new Point(.5,.5),IsHitTestVisible=false,RenderTransform=tile.Turn,Opacity=0};
            tile.Halo=halo;UI.Move(plane,halo,cx-halo.Width/2,30.5-halo.Height/2);
            FrameworkElement img=IconFor(pin,extent);
            img.RenderTransformOrigin=new Point(.5,.78);
            var artScale=new TransformGroup();artScale.Children.Add(tile.Aspect);artScale.Children.Add(tile.Size);
            img.RenderTransform=artScale;
            tile.Image=img;
            var button=ui.ActionButton(img,pin.Name,delegate{Run(tile);},0,surface,surface);
            button.Width=unit;button.Height=65;
            button.ToolTip=null;
            button.RenderTransformOrigin=new Point(.5,.84);
            var lens=new TransformGroup();lens.Children.Add(tile.Lens);lens.Children.Add(tile.Slide);lens.Children.Add(tile.Push);
            button.RenderTransform=lens;
            button.GotKeyboardFocus+=delegate{if(!IsMouseOver&&Keyboard.FocusedElement==button)AimLens(tile.X);};
            button.LostKeyboardFocus+=delegate{if(!IsMouseOver)EndLens(false);};
            if(pin.Manual)button.MouseRightButtonUp+=delegate(object o,MouseButtonEventArgs e){
                e.Handled=true;EndLens(false);quickMenu=new Menu(ui);
                quickMenu.Add("从底栏移除",delegate{
                    try{UserPins.Change(pin.Link,true);Refresh(work,true);}
                    catch(Exception ex){warn(ex.Message);}
                },true);
                quickMenu.Add("更多设置…",delegate{menu(null);});quickMenu.Show();
            };
            else if(DockOrder.IsDefault(pin))button.MouseRightButtonUp+=delegate(object o,MouseButtonEventArgs e){
                e.Handled=true;EndLens(false);menu(pin);
            };
            tile.Button=button;tiles.Add(tile);UI.Move(plane,button,cx-unit/2,0);
            EnableReorder(tile);
        }
        FrameworkElement IconFor(Pin pin,double extent)
        {
            FrameworkElement img;
            if(pin.Image!=null){
                img=new Image{Source=pin.Image,Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
            }else{
                var initial=ui.Label(String.IsNullOrEmpty(pin.Name)?"?":pin.Name.Substring(0,1),extent*.52,Brushes.White,true);
                initial.HorizontalAlignment=HorizontalAlignment.Center;img=ui.Card(11,Art.B("645763"),initial);
            }
            img.Width=img.Height=extent;img.HorizontalAlignment=HorizontalAlignment.Center;img.VerticalAlignment=VerticalAlignment.Center;
            img.Effect=Art.Shadow(4,1.5,.32,"06132B");
            return img;
        }
        void Run(Tile tile)
        {
            if(dragPin!=null||!tiles.Contains(tile))return;
            bool fresh=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
            BeginHop(tile);
            try{
                if(tile.Pin.DesktopGroup&&!fresh){ShowDesktopLinks(tile);return;}
                tile.Pin.Activate(fresh,Items);
            }
            catch(Exception ex){StopHop(true);warn(tile.Pin.Name+" 打开失败。\n"+ex.Message);}
        }
        void ShowDesktopLinks(Tile tile)
        {
            if(shortcuts!=null){shortcuts.Close();return;}
            var source=DesktopLinks.Desktop;
            var shared=DesktopLinks.Shared;
            var popup=new ShortcutWindow(DesktopLinks.Read(source,shared),prefs.Material==2,delegate(Pin link){
                try{DesktopLinks.Activate(link,(Keyboard.Modifiers&ModifierKeys.Shift)!=0);}
                catch(Exception ex){warn(link.Name+" 打开失败。\n"+ex.Message);}
            },delegate{
                try{DesktopLinks.Slot("",source,shared).Activate(true);}
                catch(Exception ex){warn(ex.Message);}
            });
            shortcuts=popup;
            popup.Closed+=delegate{if(shortcuts==popup)shortcuts=null;};
            popup.Place(work,Left+Width*.5+(tile.X-plane.Width*.5)*scale,Top+Height-88*scale);
            popup.Show();popup.Activate();
        }
        void SetCrab(double px,double py,double sx,double sy,double angle)
        {
            x=px;y=py;
            squash.ScaleX=sx;squash.ScaleY=sy;lean.Angle=angle;move.X=px-19.5;move.Y=py;
        }
        void Release(Tile tile)
        {
            tile.Halo.Opacity=0;tile.Size.ScaleX=tile.Size.ScaleY=1;
        }
        void BeginHop(Tile tile)
        {
            EndLens(false);
            if(!prefs.Animate||yielding)return;
            x0=x;y0=y;
            if(target!=null)Release(target);
            target=tile;
            travel=230+145*FanView.Bound(Math.Abs(x0-tile.X)/480);
            if(IsVisible)Topmost=true;
            time.Restart();Pose(0);motion.Start();
        }
        static double Smooth(double t){t=FanView.Bound(t);return t*t*(3-2*t);}
        static double Mix(double a,double b,double f){return a+(b-a)*f;}
        internal void Pose(double elapsed)
        {
            var t=target;if(t==null)return;
            double land=elapsed-travel,px=t.X,py=homeY,rot=0,w=1,h=1,boost=1;
            const double first=354,second=285,hold=105,both=first+second,end=both+hold;
            double zoom=Smooth(elapsed/145)*Smooth((end-land)/205);
            double head=t.Pin.IsPmos?-21:-(29-((65-t.Image.Height)/2-6));
            if(land<0){
                double f=FanView.Bound(elapsed/travel),air=Math.Sin(f*Math.PI);
                px=Mix(x0,t.X,Smooth(f));py=Mix(y0,head,f)-air*8.8;
                rot=air*(t.X>x0?5:-5)*Math.Cos(4*f*Math.PI);
            }else if(land<=both){
                bool jump1=land<first;double q=jump1?land/first:(land-first)/second;
                double arc=4*q*(1-q),z=Math.Pow(Math.Abs(Math.Cos(q*Math.PI)),12);
                py=head-(jump1?26:16.8)*arc;h=1-.19*z+.04*Math.Sin(q*Math.PI*2);w=1+.15*z;
                rot=(jump1?-6:5)*Math.Sin(q*Math.PI);boost+=.027*arc-.036*z;
            }else if(land<end){
                double f=(land-both)/hold;
                w=1+.13*Math.Pow(1-f,3);h=1-.17*Math.Pow(1-f,3);py=Mix(head,homeY,Smooth(f));
            }else{
                double f=FanView.Bound((land-end)/(travel*.84+65));
                if(f>=1){StopHop(true);return;}
                px=Mix(t.X,homeX,Smooth(f));py=homeY-Math.Sin(f*Math.PI)*7;
                rot=Math.Sin(f*Math.PI)*5*Math.Cos(f*Math.PI*4);
            }
            t.Size.ScaleX=t.Size.ScaleY=boost+.118*zoom;
            t.Halo.Opacity=.9*Smooth(elapsed/135)*Smooth((end-land)/230);
            t.Turn.Angle=Mix(-26,166,1-Math.Pow(1-FanView.Bound(elapsed/(travel+end)),1.7));
            SetCrab(px,py,w,h,rot);
        }
        void StopHop(bool redraw)
        {
            if(target==null)return;
            motion.Stop();time.Stop();
            Release(target);target=null;
            SetCrab(homeX,homeY,1,1,0);
            if(IsVisible && !stopped){
                Topmost=false;Win.PassWhileAnimating(this,false);
                var fg=Win.GetForegroundWindow();Layer(Win.IsDesk(fg)||fg==Win.Handle(this));
            }
            if(redraw&&queued!=null){var latest=queued;queued=null;Receive(latest);}
        }
        internal void YieldToBar(bool value)
        {
            if(value==yielding)return;yielding=value;
            if(value){CancelReorder();EndLens(true);StopHop(true);}
            var from=Opacity;BeginAnimation(OpacityProperty,null);
            IsHitTestVisible=!value;Opacity=value?0:1;
            if(prefs.Animate)BeginAnimation(OpacityProperty,new DoubleAnimation(from,Opacity,TimeSpan.FromMilliseconds(value?90:150)){FillBehavior=FillBehavior.Stop});
        }
#if DECK_TESTS
        internal void TestHop(int index){BeginHop(tiles[index]);}
        internal void Inject(List<Pin> pins){Receive(pins);}
        internal void TestPage(int delta){Flip(delta);}
        internal void TestRun(int index){Run(tiles[index]);}
        internal ShortcutWindow TestShortcuts{get{return shortcuts;}}
#endif
    }
}
