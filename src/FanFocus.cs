using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Deck
{
    internal sealed partial class FanView
    {
        readonly double[] faceWeight=new double[4],faceStart=new double[4];
        readonly MatrixTransform[] faceTransform=new MatrixTransform[4];
        double faceTime;
        bool focusing;

        // Work in the original sector coordinates, never in the rectangle enlarged last frame.
        // Use exactly the same matrix for the opaque drawing and its transparent WPF button.
        Matrix FaceMatrix(int k,double angle,Point offset)
        {
            double amount=faceWeight[k];
            double scale=1+amount*(Folding?.095:.125);
            var anchor=Sakura.At(Folding?149:prefs.Crescent?79:60,angle);
            var matrix=Matrix.Identity;
            matrix.ScaleAt(scale,scale,anchor.X+offset.X,anchor.Y+offset.Y);
            if(!Folding)matrix.Translate(-3.5*amount,0);
            return matrix;
        }
        int FaceLayer(int k){return k==hot?2:faceWeight[k]>0?1:0;}
        void FitFaces()
        {
            for(int k=0;k<4;k++)
            {
                var b=buttons[k];
                if(faceWeight[k]<=0)faceTransform[k].Matrix=Matrix.Identity;
                else
                {
                    var offset=new Point(Hub-GetLeft(b),CY-GetTop(b));
                    faceTransform[k].Matrix=FaceMatrix(k,Angle(Kind(k+(int)Math.Round(spin))),offset);
                }
                if(Panel.GetZIndex(b)!=FaceLayer(k))Panel.SetZIndex(b,FaceLayer(k));
            }
        }
        void FocusFace(int k)
        {
            if(stopped||!IsOpen||opening||turning||dragging||hot==k)return;
            hot=k;faceTime=watch.Elapsed.TotalMilliseconds;
            Array.Copy(faceWeight,faceStart,4);
            focusing=prefs.Animate;
            FitFaces();Cadence();InvalidateVisual();
        }
        void ResetFaces()
        {
            hot=-1;focusing=false;
            Array.Clear(faceWeight,0,4);Array.Clear(faceStart,0,4);
            FitFaces();
        }
        void AdvanceFaces(double now)
        {
            bool pending=false;
            for(int k=0;k<4;k++)
            {
                double t=Bound((now-faceTime)/(k==hot?165:145));
                double target=k==hot?1:0;
                faceWeight[k]=t>=1?target:faceStart[k]+(target-faceStart[k])*Ease(t);
                pending|=t<1&&faceStart[k]!=target;
            }
            focusing=pending;FitFaces();
        }
#if DECK_TESTS
        internal void TestFocus(int index,double ms)
        {
            FocusFace(index);
            if(focusing)AdvanceFaces(faceTime+ms);
            Cadence();InvalidateVisual();
        }
        internal double FaceScale(int k){return faceTransform[k].Matrix.M11;}
        internal bool FaceStill {get{return !focusing;}}
        internal Rect FaceBounds(int k)
        {
            var b=buttons[k];
            Rect r=b.RenderTransform.TransformBounds(new Rect(0,0,b.Width,b.Height));
            r.Offset(GetLeft(b),GetTop(b));return r;
        }
        internal Point FaceEdge(int k,double radius)
        {
            double a=Angle(Kind(k+(int)Math.Round(spin)));
            var p=FaceMatrix(k,a,new Point()).Transform(Sakura.At(radius,a));
            return new Point(Hub+p.X,CY+p.Y);
        }
#endif
    }
}
