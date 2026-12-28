using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Deck
{
    internal sealed partial class DockLayer
    {
        readonly Stopwatch pushClock=new Stopwatch();
        readonly TranslateTransform liftPosition=new TranslateTransform();
        readonly ScaleTransform liftZoom=new ScaleTransform();
        readonly TranslateTransform markerPosition=new TranslateTransform();
        bool animatePush;
        Point pointer;
        Vector pickupOffset;
        double pickup,pickupScale;

        void AddDragArt(double size)
        {
            animatePush=prefs.Animate;
            pickup=1;dragTo=dragSlot=-1;
            landing=new Image{Source=ringArt,Width=stride*1.08,Height=stride*1.08,
                RenderTransform=markerPosition,IsHitTestVisible=false,Opacity=0};
            lifted=IconFor(dragPin,size);lifted.IsHitTestVisible=false;
            var transform=new TransformGroup();
            transform.Children.Add(liftZoom);transform.Children.Add(liftPosition);
            lifted.RenderTransformOrigin=new Point(.5,.5);lifted.RenderTransform=transform;
            UI.Move(plane,landing,-landing.Width*.5,32.5-landing.Height*.5);
            UI.Move(plane,lifted,-size*.5,-size*.5);
            foreach(var t in tiles)
            {
                // A second drag can start before the previous landing has finished.
                if(!t.Push.HasAnimatedProperties)continue;
                double current=t.Push.X;
                t.Push.BeginAnimation(TranslateTransform.XProperty,null);
                t.Push.X=current;
            }
        }
        void PositionLift()
        {
            // The handle follows every pointer event directly. Only the initial lift eases.
            double f=Smooth(pickup);
            double px=Math.Max(tiles[0].X,Math.Min(tiles[tiles.Count-1].X,pointer.X));
            double py=16+Math.Max(-25,Math.Min(14,(pointer.Y-32.5)*.55));
            liftPosition.X=Mix(pointer.X+pickupOffset.X,px,f);
            liftPosition.Y=Mix(pointer.Y+pickupOffset.Y,py,f);
            liftZoom.ScaleX=liftZoom.ScaleY=Mix(pickupScale,1.16,f);
            lifted.Opacity=dragTo<0?0:1;
        }
        void SetPushTargets(double gap,bool inside)
        {
            bool moving=pickup<1;
            for(int i=0;i<tiles.Count;i++)
            {
                var t=tiles[i];
                int index=ItemAt(i);
                t.PushGoal=0;
                if(inside&&index<dragFrom)t.PushGoal=(SlotX(i+1)-t.X)*FanView.Bound(i+1-gap);
                if(inside&&index>dragFrom)t.PushGoal=(SlotX(i-1)-t.X)*FanView.Bound(gap+1-i);
                if(!animatePush)t.Push.X=t.PushGoal;
                if(t.Push.X!=t.PushGoal||t.PushSpeed!=0)moving=true;
            }
            PaintGap();
            if(!moving||pushClock.IsRunning)return;
            pushClock.Restart();
            CompositionTarget.Rendering+=PushFrame;
        }
        void StopPush()
        {
            if(!pushClock.IsRunning)return;
            CompositionTarget.Rendering-=PushFrame;
            pushClock.Reset();
        }
        void PushFrame(object sender,EventArgs e)
        {
            if(!pushClock.IsRunning)return;
            double dt=pushClock.Elapsed.TotalSeconds;
            pushClock.Restart();
            AdvancePush(dt);
        }
        void AdvancePush(double dt)
        {
            if(pickup<1){pickup=Math.Min(1,pickup+dt/.115);PositionLift();}
            // Exact critically damped response. Reversals keep the current velocity and
            // position. There is no queue of old animations to play through on a fast sweep.
            const double omega=39;
            double decay=Math.Exp(-omega*dt);
            bool more=pickup<1;
            for(int i=0;i<tiles.Count;i++)
            {
                var t=tiles[i];
                double dx=t.Push.X-t.PushGoal;
                if(dx==0&&t.PushSpeed==0)continue;
                double v=t.PushSpeed;
                double b=(v+omega*dx)*dt;
                double next=(dx+b)*decay;
                t.PushSpeed=(v-omega*b)*decay;
                if(Math.Abs(next)<.06&&Math.Abs(t.PushSpeed)<3)
                {
                    t.Push.X=t.PushGoal;t.PushSpeed=0;
                }
                else{t.Push.X=t.PushGoal+next;more=true;}
            }
            PaintGap();
            if(!more)StopPush();
        }
        void PaintGap()
        {
            // The slot outline tracks the opening made by the icons, including partial
            // moves. On another page the item leaving the row fades at the page boundary.
            int source=dragFrom<splitIndex?dragFrom:dragFrom-page*pageSize;
            if(dragFrom>=splitIndex&&source<splitIndex)source=dragSlot<splitIndex?splitIndex:splitIndex-1;
            double x=SlotX(source);
            for(int i=0;i<tiles.Count;i++)
            {
                var t=tiles[i];
                double dx=t.Push.X;
                x-=dx;
                bool leaves=dx>0&&(i==tiles.Count-1||page>0&&i==splitIndex-1) ||
                            dx<0&&(i==0||page>0&&i==splitIndex);
                double fade=leaves?FanView.Bound(Math.Abs(dx)/stride):0;
                t.Button.Opacity=dragTo>=0&&ItemAt(i)==dragFrom?0:1-fade;
            }
            markerPosition.X=x;
            landing.Opacity=dragTo<0?0:.46*pickup;
        }

        struct PoseAtDrop {internal double X,Y,Zoom;internal bool Lifted;}
        static PoseAtDrop PositionOf(Tile t)
        {
            double scale=t.Lens.ScaleY;
            return new PoseAtDrop{
                X=t.X+t.Slide.X+t.Push.X,
                Y=32.5+t.Push.Y-22.1*(scale-1)-.28*t.Image.Height*scale*(t.Size.ScaleY-1),
                Zoom=scale*t.Size.ScaleY
            };
        }
        Dictionary<Pin,PoseAtDrop> CapturePositions()
        {
            var positions=new Dictionary<Pin,PoseAtDrop>();
            foreach(var t in tiles)positions[t.Pin]=PositionOf(t);
            if(dragTo>=0)positions[dragPin]=new PoseAtDrop{X=liftPosition.X,Y=liftPosition.Y,Zoom=liftZoom.ScaleY,Lifted=true};
            return positions;
        }
        void Settle(Dictionary<Pin,PoseAtDrop> positions)
        {
            // Commit the real button order immediately. Animate from the last rendered
            // positions so that even an early release finishes the slide without a jump.
            foreach(var t in tiles)
            {
                PoseAtDrop start;
                if(!positions.TryGetValue(t.Pin,out start))continue;
                if(start.Lifted)t.Button.BeginAnimation(Panel.ZIndexProperty,
                    new Int32Animation(1,1,TimeSpan.FromMilliseconds(155)){FillBehavior=FillBehavior.Stop});
                double dx=start.X-t.X,dy=start.Y-32.5+.28*t.Image.Height*(start.Zoom-1);
                if(Math.Abs(dx)>.01)UI.Ease(t.Push,TranslateTransform.XProperty,dx,0,155);
                if(Math.Abs(dy)>.01)UI.Ease(t.Push,TranslateTransform.YProperty,dy,0,155);
                if(Math.Abs(start.Zoom-1)>.001)
                {
                    UI.Ease(t.Size,ScaleTransform.ScaleXProperty,start.Zoom,1,155);
                    UI.Ease(t.Size,ScaleTransform.ScaleYProperty,start.Zoom,1,155);
                }
            }
        }
    }
}
