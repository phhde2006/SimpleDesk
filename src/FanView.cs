using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Deck
{
    internal sealed partial class FanView : Canvas
    {
        internal bool Folding {get{return prefs.Shape==FanShape.Folding;}}
        internal double W {get{return Folding?238:202;}}
        internal double H {get{return Folding?412:374;}}
        double FlowerX {get{return W-23;}}
        double CY {get{return H/2;}}
        double Step {get{return Folding?34:45;}}
        double Angle(double slot){return -180+(1.5-slot)*Step;}
        readonly Preferences prefs;
        readonly UI ui=new UI();
        readonly Action toggle,hideList,fit;
        readonly Action<int> select;
        readonly Stopwatch watch=Stopwatch.StartNew();
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Render);
        readonly DrawingGroup[] labels=new DrawingGroup[4],decor=new DrawingGroup[4];
        readonly Button[] buttons=new Button[4];
        readonly Button center;
        readonly Image flower;
        readonly RotateTransform roseTurn=new RotateTransform();
        readonly ScaleTransform roseZoom=new ScaleTransform();
        readonly Geometry[] shape={Sakura.Wedge(FanShape.Half),Sakura.Wedge(FanShape.Crescent),Sakura.Wedge(FanShape.Folding)};
        static readonly Geometry arc=Sakura.Band(211,.1,-248,-112);
        static readonly DrawingGroup ribs=Sakura.Ribs(),paper=Sakura.Paper();
        readonly Geometry rim=Sakura.Band(162.2,161.35,-20,20);
        readonly Brush rimInk=Art.B("85FFF6E3");
        readonly Brush sheen=Art.B("18FFFFFF");
        readonly Pen outline=Sakura.Stroke("D8FFF1E9",1);
        readonly Pen trace=Sakura.Stroke("FFFFE9",2.25);
        readonly Pen shade=Sakura.Stroke("50392435",2);
        readonly Petals petals=new Petals();
        bool opening,turning,tracking,dragging,stopped;
        double startTime,initial,span,spin,goal,progress,fromAngle,turnStart,lastWheel=-1000;
        Point down;
        int hot=-1;
        internal int Active;
        internal bool IsOpen{get;private set;}
        internal bool Large{get{return IsOpen||opening||progress>.001;}}
        internal bool Painting{get{return timer.IsEnabled;}}
        internal double Progress{get{return progress;}}
        internal double Spin{get{return spin;}}
        internal double Hub{get{return Folding?FlowerX:prefs.Crescent?199:193;}}
        internal double LabelRadius{get{return Folding?147:prefs.Crescent?121:111;}}
        Geometry Plate{get{return shape[(int)prefs.Shape];}}
        internal static double Bound(double p){return Math.Max(0,Math.Min(1,p));}
        internal static double Ease(double t){return 1-(1-t)*(1-t)*(1-t);}
        static double Smooth(double t){return t*t*(3-2*t);}
        static int Kind(int x){return ((x%4)+4)%4;}
        internal FanView(Preferences p,Action flip,Action<int> open,Action dismiss,Action size)
        {
            prefs=p;toggle=flip;select=open;hideList=dismiss;fit=size;Width=W;Height=H;
            ClipToBounds=true;
            for(int i=0;i<4;i++)
            {
                int k=i;
                labels[i]=Sakura.Label(i);decor[i]=Sakura.Illustration(i);
                var b=ui.ActionButton(new Border(),Store.Groups[k+1],delegate{if(IsOpen&&!dragging&&!turning&&!opening)select(k+1);},0,Brushes.Transparent,Brushes.Transparent);
                b.ToolTip=null;b.Visibility=Visibility.Collapsed;
                b.RenderTransform=faceTransform[k]=new MatrixTransform();
                b.RenderTransformOrigin=new Point();
                b.MouseEnter+=delegate{FocusFace(k);};
                b.MouseLeave+=delegate{if(hot==k)FocusFace(-1);};
                b.GotKeyboardFocus+=delegate{if(!IsMouseOver)FocusFace(k);};
                b.LostKeyboardFocus+=delegate{if(hot==k&&!b.IsMouseOver)FocusFace(-1);};
                buttons[i]=b;Children.Add(b);
            }
            flower=new Image{Source=Sakura.MakeFlower(),Width=43,Height=43,Stretch=Stretch.Uniform,RenderTransformOrigin=new Point(.5,.5),Effect=Art.Shadow(4,1.3,.46,"44212D")};
            var tx=new TransformGroup();tx.Children.Add(roseZoom);tx.Children.Add(roseTurn);flower.RenderTransform=tx;
            center=ui.ActionButton(flower,"展开菜单",toggle,22,Brushes.Transparent,Brushes.Transparent);
            center.Width=center.Height=46;center.ToolTip=null;
            Panel.SetZIndex(center,10);
            center.MouseEnter+=delegate{ZoomFlower(true);};center.MouseLeave+=delegate{ZoomFlower(false);};
            UI.Move(this,center,FlowerX-23,CY-23);
            PreviewMouseWheel+=Wheel;PreviewMouseLeftButtonDown+=Down;PreviewMouseMove+=MovePointer;
            PreviewMouseLeftButtonUp+=Up;
            LostMouseCapture+=delegate{if(dragging && !IsMouseCaptured)EndDrag();};
            timer.Tick+=delegate{Tick();};
        }
        void ZoomFlower(bool hover)
        {
            if(opening||turning||!prefs.Animate)return;
            double initialValue=roseZoom.ScaleX;
            roseZoom.ScaleX=roseZoom.ScaleY=(IsOpen?(Folding?.63:.89):1)*(hover?1.065:1);
            UI.Ease(roseZoom,ScaleTransform.ScaleXProperty,initialValue,roseZoom.ScaleX,140);
            UI.Ease(roseZoom,ScaleTransform.ScaleYProperty,initialValue,roseZoom.ScaleY,140);
        }
        internal void Stop(){stopped=true;timer.Stop();ResetFaces();}
        void Cadence()
        {
            if(stopped||!prefs.Animate||(!Large&&!turning)){timer.Stop();return;}
            double delay=(turning||opening||focusing)?16:dragging?32:hot>=0?48:68;
            if(timer.Interval.TotalMilliseconds!=delay)timer.Interval=TimeSpan.FromMilliseconds(delay);
            if(!timer.IsEnabled)timer.Start();
        }
        void Tick()
        {
            double now=watch.Elapsed.TotalMilliseconds;
            if(focusing)AdvanceFaces(now);
            if(opening)
            {
                double t=Bound((now-startTime)/span);
                progress=IsOpen?initial+(1-initial)*t:initial*Math.Pow(1-t,1.35);
                if(t>=1){progress=IsOpen?1:0;opening=false;Targets();fit();}
            }
            if(turning)
            {
                double t=Bound((now-turnStart)/360);
                spin=fromAngle+(goal-fromAngle)*Smooth(t);
                if(t>=1){turning=false;spin=goal=Kind((int)goal);Targets();}
            }
            RefreshRose();Cadence();InvalidateVisual();
        }
        void RefreshRose()
        {
            double t=Ease(progress);
            roseTurn.Angle=216*t-Step*spin;
            if(opening || !prefs.Animate || !center.IsMouseOver)roseZoom.ScaleX=roseZoom.ScaleY=1-(Folding?.37:.11)*t;
        }
        internal void ShowFan(bool yes,bool animate)
        {
            if(dragging||tracking){dragging=tracking=false;if(IsMouseCaptured)ReleaseMouseCapture();}
            if(turning || !yes){spin=goal=Kind((int)Math.Round(spin));turning=false;}
            IsOpen=yes;initial=progress;ResetFaces();if(!yes)dropUntil=0;
            AutomationProperties.SetName(center,yes?"收起菜单":"展开菜单");
            startTime=watch.Elapsed.TotalMilliseconds;
            span=(yes?556:386)*(.38+.62*Math.Abs((yes?1:0)-initial));
            opening=prefs.Animate&&animate&&Math.Abs((yes?1:0)-progress)>.001;
            if(!opening)progress=yes?1:0;
            roseZoom.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            roseZoom.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            Targets();RefreshRose();fit();Cadence();InvalidateVisual();
        }
        internal void Updated()
        {
            Width=W;Height=H;
            for(int k=0;k<4;k++){
                labels[k]=Sakura.Label(k);
                AutomationProperties.SetName(buttons[k],Store.Groups[k+1]);
            }
            UI.Move(this,center,FlowerX-23,CY-23);
            ShowFan(IsOpen,false);
        }
        internal void Rotate(int d)
        {
            if(!IsOpen||opening)return;
            ResetFaces();
            hideList();fromAngle=spin;goal=d==0?Math.Round(spin):Math.Round(goal)+d;
            turning=prefs.Animate&&Math.Abs(goal-spin)>.001;
            if(!turning)spin=goal=Kind((int)goal);
            turnStart=watch.Elapsed.TotalMilliseconds;Targets();Cadence();RefreshRose();InvalidateVisual();
        }
        void Wheel(object sender,MouseWheelEventArgs e)
        {
            e.Handled=true;
            if(!IsOpen){toggle();return;}
            if(opening||e.Delta==0||watch.Elapsed.TotalMilliseconds-lastWheel<165)return;
            lastWheel=watch.Elapsed.TotalMilliseconds;
            Rotate(e.Delta>0?-1:1);
        }
        void Down(object sender,MouseButtonEventArgs e)
        {
            if(!IsOpen||opening||turning||center.IsMouseOver)return;
            tracking=true;down=e.GetPosition(this);fromAngle=spin;
        }
        void MovePointer(object sender,MouseEventArgs e)
        {
            if(!tracking)return;
            if(e.LeftButton!=MouseButtonState.Pressed){if(dragging)EndDrag();tracking=false;return;}
            double delta=e.GetPosition(this).Y-down.Y;
            if(!dragging && Math.Abs(delta)>6)
            {
                if(!CaptureMouse())return;dragging=true;
                ResetFaces();hideList();Targets();
            }
            if(dragging){spin=fromAngle+delta/74;RefreshRose();InvalidateVisual();e.Handled=true;}
        }
        void Up(object sender,MouseButtonEventArgs e)
        {
            tracking=false;
            if(dragging){e.Handled=true;EndDrag();}
        }
        void EndDrag()
        {
            tracking=dragging=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
            Rotate(0);
        }
        internal Point PointAt(int index)
        {
            var p=Sakura.At(LabelRadius,Angle(Kind(index+(int)Math.Round(spin))));
            return new Point(Hub+p.X,CY+p.Y);
        }
#if DECK_TESTS
        internal bool Covers(int k,Point p)
        {
            var b=buttons[k];
            return b.Visibility==Visibility.Visible && b.Clip!=null &&
                b.Clip.FillContains(b.RenderTransform.Inverse.Transform(new Point(p.X-Canvas.GetLeft(b),p.Y-Canvas.GetTop(b))));
        }
#endif
        void Targets()
        {
            for(int k=0;k<4;k++)
            {
                var b=buttons[k];
                if(!IsOpen||opening||turning||dragging){b.Visibility=Visibility.Collapsed;continue;}
                double angle=Angle(Kind(k+(int)Math.Round(spin)));
                var clip=Plate.Clone();
                var mat=Matrix.Identity;mat.Rotate(angle);mat.Translate(Hub,CY);clip.Transform=new MatrixTransform(mat);
                var box=clip.Bounds;mat.Translate(-box.X,-box.Y);clip.Transform=new MatrixTransform(mat);clip.Freeze();
                UI.Move(this,b,box.X,box.Y);b.Width=box.Width;b.Height=box.Height;b.Clip=clip;b.Visibility=Visibility.Visible;
            }
        }
        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d);if(progress<.001)return;
            int n=(int)Math.Floor(spin+.000001);
            double shift=spin-n,t=prefs.Animate?watch.Elapsed.TotalSeconds:2.6;
            d.PushTransform(new TranslateTransform(Hub,CY));
            if(Folding)
            {
                double growth=Ease(progress);
                d.PushOpacity(Bound(progress*4.2));
                d.PushTransform(new ScaleTransform(growth,growth));
                d.DrawDrawing(ribs);
                d.Pop();d.Pop();
            }
            // Clip travelling leaves at the rim. At rest each leaf has room to grow beyond it.
            bool travelling=opening||turning||dragging||progress<1;
            if(travelling)d.PushClip(Folding?arc:(Geometry)new RectangleGeometry(new Rect(-Hub,-CY,Hub,H)));
            for(int pass=0;pass<(travelling?1:3);pass++)
            for(int j=-1;j<4;j++)
            {
                double slot=j+shift;if(slot<-.99999 || slot>=3.99999)continue;
                int k=Kind(j-n);
                if(!travelling && FaceLayer(k)!=pass)continue;
                double phase=Bound((progress-(3-slot)*.052)/.844);
                if(phase<=.001)continue;
                double angle=Angle(slot)+(1-Ease(phase))*(84-slot*8);
                double scale=1-.917*Math.Pow(1-phase,3)*Math.Cos(phase*3.45);
                bool selected=k+1==Active;
                d.PushOpacity(Bound(phase*3.9));
                if(faceWeight[k]>0)d.PushTransform(new MatrixTransform(FaceMatrix(k,angle,new Point())));
                d.PushTransform(new RotateTransform(angle));
                d.PushTransform(new ScaleTransform(scale,scale));
                d.DrawGeometry(null,shade,Plate);
                d.DrawGeometry(Sakura.Plates[k],null,Plate);
                if(k==hot||selected)d.DrawGeometry(sheen,null,Plate);
                if(prefs.Shape==FanShape.Half)d.DrawGeometry(rimInk,null,rim);
                d.PushClip(Plate);
                d.PushTransform(new TranslateTransform(LabelRadius,0));d.PushTransform(new RotateTransform(-angle));
                d.DrawDrawing(decor[k]);
                if(Folding){
                    d.Pop();d.Pop();d.DrawDrawing(paper);
                    d.PushTransform(new TranslateTransform(LabelRadius,0));d.PushTransform(new RotateTransform(-angle));
                }
                if(phase>.72&&prefs.Motion)petals.Draw(d,k,t,k==hot||selected);
                if(phase>.38){
                    d.PushOpacity(Smooth(Bound((phase-.38)*2)));
                    d.DrawDrawing(labels[k]);d.Pop();
                }
                d.Pop();d.Pop();d.Pop();
                d.DrawGeometry(null,selected?trace:outline,Plate);
                d.Pop();d.Pop();
                if(faceWeight[k]>0)d.Pop();
                d.Pop();
            }
            if(travelling)d.Pop();
            d.Pop();
        }
    }
}
