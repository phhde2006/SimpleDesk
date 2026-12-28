using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Deck
{
    internal sealed partial class DockLayer
    {
        internal readonly DockOrder Order=new DockOrder();
        Tile pressed;
        Point down,pressPoint;
        Pin dragPin;
        int dragFrom,dragTo,dragSlot,originalPage;
        FrameworkElement lifted;
        Image landing;

        void EnableReorder(Tile tile)
        {
            var button=tile.Button;
            AutomationProperties.SetHelpText(button,"拖动调整顺序，滚轮跨页，Esc 取消。也可按 Ctrl 加左右方向键移动。");
            // Leave capture and clicks to Button until the system drag threshold is crossed.
            button.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(dragPin==null){pressed=tile;down=e.GetPosition(this);pressPoint=e.GetPosition(plane);}
            };
            button.LostMouseCapture+=delegate{if(pressed==tile)pressed=null;};
            button.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(dragPin!=null||Keyboard.Modifiers!=ModifierKeys.Control)return;
                int from=Items.IndexOf(tile.Pin),to;
                switch(e.Key)
                {
                    case Key.Left:to=from-1;break;
                    case Key.Right:to=from+1;break;
                    case Key.Home:to=0;break;
                    case Key.End:to=Items.Count-1;break;
                    default:return;
                }
                e.Handled=true;
                if(from<0||to<0||to>=Items.Count||from==to)return;
                StopHop(false);
                CommitMove(from,to);
                var moved=tiles.FirstOrDefault(t=>t.Pin==tile.Pin);
                if(moved!=null)moved.Button.Focus();
            };
        }
        void InitReorder()
        {
            PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                if(e.LeftButton!=MouseButtonState.Pressed){pressed=null;CancelReorder();return;}
                if(dragPin==null)
                {
                    if(pressed==null||!pressed.Button.IsMouseCaptured)return;
                    Vector delta=e.GetPosition(this)-down;
                    if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance &&
                       Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                    var tile=pressed;pressed=null;
                    if(!CaptureMouse())return;
                    BeginReorder(tile,pressPoint);
                }
                e.Handled=true;PreviewMove(e.GetPosition(plane));
            };
            PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                pressed=null;
                if(dragPin==null)return;
                e.Handled=true;
                PreviewMove(e.GetPosition(plane));
                FinishReorder(true);
            };
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                if(dragPin==null)return;
                if(e.Key==Key.Escape){e.Handled=true;CancelReorder();}
                else if(e.Key==Key.PageUp||e.Key==Key.PageDown){e.Handled=true;Flip(e.Key==Key.PageUp?-1:1);}
            };
            PreviewMouseRightButtonDown+=delegate{CancelReorder();};
            LostMouseCapture+=delegate{if(!IsMouseCaptured)CancelReorder();};
            Deactivated+=delegate{CancelReorder();};
        }
        void BeginReorder(Tile tile,Point grab)
        {
            StopHop(false);
            // Pick up exactly where the magnified icon was, including a grab near its edge.
            var start=PositionOf(tile);
            EndLens(false);
            dragPin=tile.Pin;originalPage=page;dragFrom=Items.IndexOf(dragPin);
            AddDragArt(tile.Image.Width);
            dragTo=dragFrom;
            dragSlot=tiles.IndexOf(tile);
            pickupOffset=new Vector(start.X-grab.X,start.Y-grab.Y);
            pickupScale=start.Zoom;
            pickup=animatePush?0:1;
        }
        int ItemAt(int slot){return slot<splitIndex?slot:slot+page*pageSize;}
        double SlotX(int i)
        {
            if(i<0)return tiles[0].X-stride;
            if(i>=tiles.Count)return tiles[tiles.Count-1].X+stride;
            return tiles[i].X;
        }
        double SlotAt(double x)
        {
            // The separator is wider than the normal gap. Interpolate between actual
            // resting centers so neither hover nor a moving button shifts the hit area.
            if(x<=tiles[0].X)return 0;
            for(int i=1;i<tiles.Count;i++)
                if(x<=tiles[i].X)return i-1+(x-tiles[i-1].X)/(tiles[i].X-tiles[i-1].X);
            return tiles.Count-1;
        }
        void PreviewMove(Point p)
        {
            bool inside=p.Y>=-48 && p.Y<=plane.Height+10 && p.X>=-14 && p.X<=plane.Width+14;
            double slot=SlotAt(p.X);
            // A narrow dead band at each midpoint prevents jitter when the pointer pauses.
            if(!inside)dragSlot=-1;
            else if(dragSlot<0||Math.Abs(slot-dragSlot)>.55)dragSlot=(int)Math.Floor(slot+.5);
            dragTo=dragSlot<0?-1:ItemAt(dragSlot);
            Cursor=inside?Cursors.Hand:Cursors.No;
            pointer=p;
            PositionLift();
            // Begin making room before the midpoint, then pull the gap into the chosen slot.
            double distance=slot-dragSlot;
            double gap=dragSlot;
            if((dragTo-dragFrom)*distance>=0)
                gap+=.28*Math.Sign(distance)*Smooth((Math.Abs(distance)-.14)/.41);
            SetPushTargets(gap,inside);
        }
        void CancelReorder(){if(dragPin!=null)FinishReorder(false);}
        void ClearReorder()
        {
            StopPush();dragPin=null;lifted=null;landing=null;Cursor=null;
            if(IsMouseCaptured)ReleaseMouseCapture();
        }
        void FinishReorder(bool drop)
        {
            var positions=animatePush&&IsVisible&&!stopped&&!yielding&&
                (page==originalPage||drop&&dragTo>=0)?CapturePositions():null;
            ClearReorder();
            if(stopped)return;
            if(drop&&dragTo>=0&&dragTo!=dragFrom)CommitMove(dragFrom,dragTo);
            else{page=originalPage;Refresh(work,false);}
            if(positions!=null)Settle(positions);
        }
        void CommitMove(int from,int to)
        {
            try
            {
                Items=Order.Move(Items,from,to);
                page=PageFor(to);
            }
            catch(Exception ex)
            {
                page=PageFor(from);
                Refresh(work,false);warn("未能保存底栏顺序。\n"+ex.Message);return;
            }
            // A change notification received while dragging still carries the raw
            // shell snapshot. Refresh applies the newly saved order to it once.
            Refresh(work,false);
        }
        internal void ResetOrder()
        {
            Order.Reset();page=0;Refresh(work,true);
        }
        internal void SetEntryHidden(Pin pin,bool hide)
        {
            Order.SetHidden(pin,hide);
            if(hide&&pin.DesktopGroup&&shortcuts!=null)shortcuts.Close();
            Refresh(work,true);
            if(hide)return;
            int restored=Items.FindIndex(p=>p.Equivalent(pin));
            if(restored>=0&&PageFor(restored)!=page){page=PageFor(restored);Draw();}
        }
    }
}
