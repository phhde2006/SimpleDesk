using System;
using System.Globalization;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Deck
{
    internal sealed partial class DockLayer
    {
        Canvas plane;
        Image titleArt;
        ScaleTransform plateZoom;
        TranslateTransform splitShift,backShift,nextShift;
        int splitIndex;
        double stride,mouseX,spread;
        Tile labelTile;
        bool pointing;
        readonly DispatcherTimer glide=new DispatcherTimer(DispatcherPriority.Render);
        readonly Stopwatch lastFrame=new Stopwatch();

        void InitLens()
        {
            glide.Interval=TimeSpan.FromMilliseconds(16);
            glide.Tick+=delegate{
                double elapsed=lastFrame.Elapsed.TotalMilliseconds;
                lastFrame.Restart();AdvanceLens(Math.Min(65,Math.Max(1,elapsed)));
            };
            MouseEnter+=TrackLens;
            PreviewMouseMove+=TrackLens;
            MouseLeave+=delegate{EndLens(false);};
            PreviewMouseRightButtonDown+=delegate{EndLens(false);};
        }
        void TrackLens(object sender,MouseEventArgs e)
        {
            if(plane==null||stopped||yielding||Jumping||dragPin!=null||tiles.Count==0||e.RightButton==MouseButtonState.Pressed)return;
            var p=e.GetPosition(plane);
            double side=spread/2+stride/2;
            if(p.Y>65 || p.Y<(pointing?-24:0) || p.X<tiles[0].X-side || p.X>tiles[tiles.Count-1].X+side)
            {
                EndLens(false);return;
            }
            AimLens(p.X);
        }
        // Use the resting centers for the curve, so width changes cannot feed back into the pointer.
        // Interpolate the actual button transforms, keeping pointer hit testing and UI Automation in sync.
        void AimLens(double px)
        {
            if(plane==null||stopped||yielding||Jumping||dragPin!=null||tiles.Count==0)return;
            if(pointing&&Math.Abs(mouseX-px)<.05)return;
            pointing=true;mouseX=px;
            double focus=Math.Max(tiles[0].X,Math.Min(tiles[tiles.Count-1].X,px));
            bool animate=prefs.Animate;
            foreach(var tile in tiles)
            {
                double d=Math.Abs(tile.X-focus)/(stride*2.52);
                tile.Aim=animate && d<1?.5+.5*Math.Cos(Math.PI*d):0;
            }
            ShowName();
            if(animate)WakeLens();
        }
        void WakeLens()
        {
            if(glide.IsEnabled)return;
            lastFrame.Restart();glide.Start();
        }
        void EndLens(bool now)
        {
            if(!pointing&&!now)return;
            pointing=false;labelTile=null;
            if(titleArt!=null){titleArt.Visibility=Visibility.Collapsed;titleArt.Source=null;}
            foreach(var tile in tiles)tile.Aim=0;
            if(now||!prefs.Animate)
            {
                glide.Stop();lastFrame.Reset();
                if(spread>0){
                    foreach(var tile in tiles)tile.Weight=0;
                    SpaceTiles();
                }
            }
            else if(spread>0||glide.IsEnabled)WakeLens();
        }
        void AdvanceLens(double ms)
        {
            double step=1-Math.Exp(-ms/(pointing?39:47));
            bool more=false;
            foreach(var tile in tiles)
            {
                double next=tile.Weight+(tile.Aim-tile.Weight)*step;
                if(Math.Abs(next-tile.Aim)<.0018)next=tile.Aim;
                else more=true;
                tile.Weight=next;
            }
            SpaceTiles();
            if(!more){glide.Stop();lastFrame.Reset();}
        }
        void SpaceTiles()
        {
            double sum=0;
            foreach(var tile in tiles)sum+=tile.Weight;
            // The glass, separator, paging controls and resting crab follow the ends of the same row.
            double factor=Math.Min(.405,Math.Max(0,Width/scale-plane.Width-18)/(stride*Math.Max(.001,sum)));
            spread=sum*factor*stride;
            double shift=-spread*.5;
            plateZoom.ScaleX=1+spread/plane.Width;
            backShift.X=shift;nextShift.X=-shift;
            for(int i=0;i<tiles.Count;i++)
            {
                if(i==splitIndex)splitShift.X=shift;
                var t=tiles[i];
                double grow=t.Weight*factor,extra=grow*stride;
                double sx=1+grow,sy=1+.50*t.Weight;
                t.Slide.X=shift+extra*.5;
                t.Lens.ScaleX=sx;t.Lens.ScaleY=sy;
                t.Aspect.ScaleX=sy/sx;
                shift+=extra;
            }
            if(!Jumping && crab!=null && tiles.Count>0)
            {
                double right=tiles[tiles.Count-1].Weight;
                SetCrab(homeX+spread*.5,homeY-right*20,1,1,0);
            }
            if(pointing)ShowName();
        }
        // The caption consists only of glyph contours. There is no tooltip window or rectangular plate.
        DrawingImage MakeName(string s)
        {
            var font=new Typeface(UI.Font,FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
            var text=new FormattedText(s.Replace('\r',' ').Replace('\n',' '),CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,font,14.5,Brushes.White,1.25);
            text.MaxTextWidth=Math.Min(325,Math.Max(48,Width/scale-40));
            text.MaxLineCount=1;text.Trimming=TextTrimming.CharacterEllipsis;
            var glyphs=text.BuildGeometry(new Point());
            var art=new DrawingGroup();
            using(var dc=art.Open()){
                dc.DrawGeometry(null,Sakura.Stroke("B01A2434",2.25),glyphs);
                dc.DrawGeometry(Brushes.White,null,glyphs);
            }
            art.Freeze();var result=new DrawingImage(art);result.Freeze();return result;
        }
        void ShowName()
        {
            if(titleArt==null||!pointing||tiles.Count==0)return;
            Tile active=null;
            foreach(var t in tiles)
            {
                if(Math.Abs(t.X+t.Slide.X-mouseX)<=.5*stride*t.Lens.ScaleX+.1){active=t;break;}
            }
            if(active==null){
                titleArt.Visibility=Visibility.Collapsed;labelTile=null;return;
            }
            if(labelTile!=active){
                labelTile=active;
                if(active.NameArt==null)active.NameArt=MakeName(String.IsNullOrWhiteSpace(active.Pin.Name)?"应用":active.Pin.Name);
                titleArt.Source=active.NameArt;
                titleArt.Visibility=Visibility.Visible;
            }
            double width=active.NameArt.Width,height=active.NameArt.Height;
            double pad=(Width/scale-plane.Width)*.5-8;
            double left=Math.Min(plane.Width+pad-width,Math.Max(-pad,active.X+active.Slide.X-width*.5));
            double top=32.5-(active.Lens.ScaleY-1)*22.1-21*active.Lens.ScaleY-10-height;
            if(tiles.Count>0 && left+width>homeX+spread*.5-23)
                top=Math.Min(top,homeY-tiles[tiles.Count-1].Weight*20-height-4);
            Canvas.SetLeft(titleArt,Math.Round(left));Canvas.SetTop(titleArt,Math.Round(top));
        }
#if DECK_TESTS
        internal void TestLens(double index,double milliseconds)
        {
            if(index<0)EndLens(false);
            else
            {
                int i=Math.Min(tiles.Count-1,(int)index),j=Math.Min(tiles.Count-1,i+1);
                AimLens(Mix(tiles[i].X,tiles[j].X,index-i));
            }
            AdvanceLens(milliseconds);
        }
        internal bool Gliding{get{return glide.IsEnabled;}}
        internal double FocusScale(int i){return tiles[i].Lens.ScaleY;}
        internal double CenterOf(int i){return tiles[i].X+tiles[i].Slide.X+tiles[i].Push.X;}
        internal double ExtraWidth{get{return spread;}}
        internal int NamedTile{get{return tiles.IndexOf(labelTile);}}
        internal bool CaptionTransparent{get{return titleArt!=null&&!titleArt.IsHitTestVisible&&tiles.TrueForAll(t=>t.Button.ToolTip==null);}}
        internal bool TilesAligned()
        {
            double left=(plane.Width-Width/scale)*.5;
            for(int i=0;i<tiles.Count;i++){
                var t=tiles[i];double half=t.Lens.ScaleX*stride*.5;
                if(CenterOf(i)-half<left-.01 || Math.Abs(t.Lens.ScaleX*t.Aspect.ScaleX-t.Lens.ScaleY)>.0001)return false;
                left=CenterOf(i)+half;
            }
            return left<=(plane.Width+Width/scale)*.5+.01;
        }
#endif
    }
}
