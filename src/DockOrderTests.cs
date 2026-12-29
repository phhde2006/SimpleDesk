#if DECK_TESTS
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;

namespace Deck
{
    internal sealed partial class DockLayer
    {
        internal void GrabTile(int i){BeginReorder(tiles[i],new Point(tiles[i].X,32.5));}
        internal void OverTile(int i){PreviewMove(i<0?new Point(-100,-100):new Point(tiles[i].X,32));}
        internal void DropTile(bool accept){FinishReorder(accept);}
        internal bool Dragging {get{return dragPin!=null;}}
        internal int VisiblePage {get{return page;}}
        internal double StrideForTest {get{return stride;}}
        internal bool GapAt(int i){return dragTo==ItemAt(i);}
        internal void FinishSliding(){AdvanceLens(800);AdvancePush(.8);}
        internal void CheckPushMotion(Action<bool,string> check)
        {
            if(prefs.Animate)
            {
                TestLens(5,500);
                double zoom=FocusScale(5);
                GrabTile(5);
                PreviewMove(new Point(tiles[5].X,32.5));
                check(zoom>1&&Math.Abs(liftZoom.ScaleX-zoom)<.001&&tiles[5].Button.Opacity==0,
                    "pickup is continuous with the magnified icon");
                FinishSliding();
                check(!pushClock.IsRunning&&Math.Abs(liftZoom.ScaleX-1.16)<.001,
                    "stationary pickup stops the rendering subscription");
                double source=tiles[5].X;
                PreviewMove(new Point(source+.39*stride,32));
                AdvancePush(.04);
                check(GapAt(5)&&tiles[6].Push.X<0&&tiles[6].Push.X>-.28*stride&&
                    Math.Abs(liftPosition.X-source-.39*stride)<.001,
                    "the pointer is tracked directly and nearby icons start yielding before a slot change");
                PreviewMove(new Point(source+.57*stride,32));
                FinishSliding();
                check(Math.Abs(tiles[6].Push.X+stride)<.001&&GapAt(6),"crossing the threshold automatically opens a full slot");
                PreviewMove(new Point(source+.49*stride,32));
                check(GapAt(6),"a small movement back over the midpoint does not alternate slots");
                PreviewMove(new Point(source+.43*stride,32));
                check(GapAt(5),"a deliberate reversal selects the earlier slot");
                OverTile(10);
                AdvancePush(.016);
                double x=tiles[8].Push.X;
                check(x<0&&x>-.4*stride&&Math.Abs(tiles[10].Push.X-x)<.001&&tiles[11].Push.X==0,
                    "a fast sweep slides all intervening icons, without shifting unrelated slots");
                double velocity=tiles[8].PushSpeed;
                OverTile(3);
                check(tiles[8].Push.X==x&&tiles[8].PushSpeed==velocity&&velocity<0,
                    "changing directions preserves position and velocity");
                AdvancePush(.1);
                check(tiles[8].PushSpeed>0&&tiles[4].Push.X>.85*stride&&tiles[4].Push.X<stride,
                    "the gap follows the latest direction without waiting for the original animation");
                FinishSliding();
                check(!pushClock.IsRunning&&Math.Abs(markerPosition.X-tiles[3].X)<.001&&
                    Math.Abs(tiles[3].Push.X-stride)<.001&&tiles[8].Push.X==0,"the opening settles exactly in the new slot");
                OverTile(6);AdvancePush(.05);
                double half=tiles[6].Push.X;
                AdvancePush(.05);
                double full=tiles[6].Push.X;
                OverTile(5);FinishSliding();
                OverTile(6);AdvancePush(.1);
                check(full<half&&Math.Abs(tiles[6].Push.X-full)<.001,"motion is independent of render frame intervals");
                OverTile(3);DropTile(false);
                check(!pushClock.IsRunning&&!Dragging&&TilesAligned(),"escape during motion cancels the rendering subscription");
            }
            prefs.Motion=false;
            GrabTile(5);OverTile(3);
            check(!pushClock.IsRunning&&Math.Abs(tiles[3].Push.X-stride)<.001&&Math.Abs(tiles[4].Push.X-stride)<.001&&GapAt(3),
                "disabling motion retains instant drag and placement");
            DropTile(false);
            prefs.Motion=true;
        }
    }

    internal static partial class Tests
    {
        static void DockOrderChecks()
        {
            string path=Path.Combine(Store.Data,DockOrder.Record+".bin");
            if(!LaunchScope.Isolated||Store.Account!=Store.Home||File.Exists(path))throw new IOException("Expected an unused dock order fixture.");
            string dir=Path.Combine(Store.Home,"底栏排序");
            Directory.CreateDirectory(dir);
            string a=PinSample(dir,"第一个","--first"),b=PinSample(dir,"第二个","--second");
            string userFile=Path.Combine(Store.Data,"自选入口.bin");
            var before=File.ReadAllBytes(userFile);
            var original=Fingerprint(dir);
            var explorer=new Pin{Name="Explorer",Target=Pin.Shell};
            var folder=new Pin{Name="Links",IsFolder=true,DesktopGroup=true};
            var favorite=new Pin{Name="Priority",Priority=true,Link=@"C:\favorite.lnk"};
            var raw=new List<Pin>{explorer,folder,favorite,new Pin{Name="App",AppId="Test.A!App"},Pins.Shortcut(a,false),Pins.Shortcut(b,false)};
            raw[4].Manual=true;raw[4].Name=raw[5].Name;
            var order=new DockOrder();
            Check(order.Arrange(raw).SequenceEqual(raw)&&!order.Custom&&!File.Exists(path),"no order file on an unmodified profile");
            Check(order.Move(raw,-1,4)==raw&&order.Move(raw,4,6)==raw&&
                order.Move(raw,4,4)==raw&&!File.Exists(path),"invalid and same-slot drops do not write");
            var clean=Pins.Compose(new List<Pin>(),"",new string[0]);
            Check(clean.Count==2&&clean[0].Explorer&&clean[1].DesktopGroup&&!clean.Any(p=>p.Priority||p.IsPmos),
                "a new account with no pinned apps has no personal PMOS entry or placeholder");
            LocalRecord.Write(DockOrder.Record,new[]{"dock-order-1","link:"+b,"app:Test.A!App","link:"+a});
            var legacy=File.ReadAllBytes(path);
            var oldLayout=order.Arrange(raw);
            Check(oldLayout.Take(3).SequenceEqual(raw.Take(3))&&oldLayout[3]==raw[5]&&oldLayout[4]==raw[3]&&
                File.ReadAllBytes(path).SequenceEqual(legacy),"read the previous trial order with its implicit defaults without writing");
            var edited=order.Move(oldLayout,0,4);
            Check(edited[4].Explorer&&new DockOrder().Arrange(raw).SequenceEqual(edited),"Explorer can cross the separator and retain its position");
            edited=order.Move(edited,0,5);
            Check(edited[5].DesktopGroup&&new DockOrder().Arrange(raw).SequenceEqual(edited),"shortcut panel moves independently of Explorer");
            edited=order.Move(edited,0,3);
            Check(edited[3].Priority&&new DockOrder().Arrange(raw).SequenceEqual(edited),"priority application is also movable");
            order.SetHidden(folder,true);order.SetHidden(explorer,true);order.SetHidden(favorite,true);
            var reload=new DockOrder();
            Check(reload.Arrange(raw).SequenceEqual(edited.Where(p=>!DockOrder.IsDefault(p)))&&reload.Removed.Count==3,
                "all default entries can be removed across restart without changing the other applications");
            var other=new Pin{Name="Other",Priority=true,Link=@"C:\Other.lnk"};
            Check(reload.Arrange(new List<Pin>{explorer,folder,other}).SequenceEqual(new[]{other}),
                "hiding one priority link does not hide a newly chosen one");
            var alternate=new Pin{Name="Other folder",IsFolder=true,Target=@"C:\Other"};
            Check(reload.Arrange(new List<Pin>{explorer,alternate}).SequenceEqual(new[]{alternate}),
                "removing the shortcuts panel does not hide a separate favorite directory");
            Check(!reload.Arrange(clean).Any()&&reload.Removed.Count==2,"both defaults can be hidden even on an otherwise empty dock");
            reload.SetHidden(folder,false);
            Check(reload.Arrange(raw).SequenceEqual(edited.Where(p=>p!=explorer&&p!=favorite)),
                "restore a single default to its saved position");
            reload.Reset();
            Check(!reload.Custom&&new DockOrder().Arrange(raw).SequenceEqual(raw.Where(p=>p!=explorer&&p!=favorite)),
                "resetting order leaves removed defaults out of the dock");
            reload.SetHidden(explorer,false);reload.SetHidden(favorite,false);
            Check(order.Arrange(raw).SequenceEqual(raw),"restore all default entries with their original identities");
            var moved=order.Move(raw,4,3);
            Check(moved.Take(3).SequenceEqual(raw.Take(3))&&moved[3].Manual&&moved[3].StartInfo().FileName==a&&
                moved[4]==raw[3]&&moved[5].StartInfo().FileName==b,"interleave taskbar and manual apps without mixing same-name profiles");
            var fresh=new DockOrder();
            var incoming=raw.Take(3).Concat(new[]{raw[5],new Pin{AppId="test.a!app"},raw[4]}).ToList();
            Check(fresh.Arrange(incoming).Select(x=>x.Link).SequenceEqual(moved.Select(x=>x.Link))&&fresh.Custom,
                "reload independent of the shell enumeration and app ID case");
            var more=new Pin{Name="New",AppId="Test.New!App"};
            var reduced=fresh.Arrange(raw.Where(p=>p!=raw[4]).Concat(new[]{more}).ToList());
            Check(reduced.Count==6&&reduced.Last()==more&&!reduced.Contains(raw[4]),"missing links are never resurrected and new pins append");
            var later=fresh.Move(reduced,5,4);
            var restored=fresh.Arrange(raw.Concat(new[]{more}).ToList());
            Check(restored[3]==raw[4]&&restored[5]==more&&restored.Where(x=>x!=raw[4]).SequenceEqual(later),
                "returning offline shortcut retains its place across another move");
            byte[] good=File.ReadAllBytes(path);
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None))
            {
                Check(fresh.Arrange(raw).SequenceEqual(moved)&&fresh.ReadFailed,"busy record keeps the last known order");
                Reject(delegate{fresh.Move(moved,3,5);},"busy order cannot be overwritten");
            }
            Check(fresh.Arrange(raw).SequenceEqual(moved)&&!fresh.ReadFailed&&File.ReadAllBytes(path).SequenceEqual(good),
                "unlock and retry without changing stored bytes");
            using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                Reject(delegate{fresh.Move(moved,3,4);},"sharing violation cannot partially replace the order");
            Check(File.ReadAllBytes(path).SequenceEqual(good)&&fresh.Arrange(raw).SequenceEqual(moved),"failed save retains the previous layout");
            try
            {
                LocalRecord.Write(DockOrder.Record,new[]{"dock-order-1","app:dup","app:DUP"});
                var bad=File.ReadAllBytes(path);
                Reject(fresh.Reset,"never overwrite a corrupt order on reset");
                Check(fresh.ReadFailed&&File.ReadAllBytes(path).SequenceEqual(bad),"damaged order bytes preserved");
            }
            finally{File.WriteAllBytes(path,good);}
            fresh.Reset();
            Check(new DockOrder().Arrange(incoming).SequenceEqual(incoming)&&!fresh.Custom,"reset restores live shell order");

            var area=new Rect(0,0,960,650);
            var bar=new DockLayer(new Preferences(),delegate{},delegate(string msg){throw new Exception(msg);},delegate{});
            try
            {
                bar.Items=raw.Concat(Enumerable.Range(0,50).Select(i=>new Pin{AppId="Test."+i+"!App",Name="Item"+i})).ToList();
                bar.Refresh(area,false);
                var first=bar.Items;
                var updated=first.Skip(1).ToList();
                bar.TestHop(3);bar.Inject(updated);
                Check(bar.Jumping&&bar.Items==first,"animation holds pending pins");
                bar.TestPage(1);
                Check(!bar.Jumping&&bar.VisiblePage==1&&bar.Items.SequenceEqual(updated),"paging consumes a pending pin refresh");
                bar.TestHop(3);bar.Inject(raw.Take(2).ToList());bar.TestPage(1);
                Check(bar.VisiblePage==0&&bar.VisibleCount==2,"paging clamps after a queued list shrinks");
                bar.Inject(first);
                bar.GrabTile(0);bar.OverTile(4);bar.FinishSliding();
                Check(bar.GapAt(4)&&Math.Abs(bar.CenterOf(3)-bar.CenterOf(2)-bar.StrideForTest)<.01,
                    "the slide across the divider uses the actual visual slot centers");
                bar.DropTile(true);
                Check(bar.Items[4].Explorer&&bar.Items[0].DesktopGroup,"the first item can be dragged into ordinary apps");
                bar.GrabTile(4);bar.OverTile(0);bar.DropTile(true);
                Check(bar.Items.SequenceEqual(first),"the Explorer tile can be returned to the front");
                bar.GrabTile(1);bar.TestPage(1);bar.OverTile(1);
                Check(bar.GapAt(1),"a repeated shortcut tile keeps its original index on later pages");
                bar.OverTile(6);bar.DropTile(true);
                Check(bar.VisiblePage==1&&bar.Items.IndexOf(folder)>bar.VisibleCount&&
                    new DockOrder().Arrange(first).SequenceEqual(bar.Items),"a default can move to the second page without duplication");
                bar.Order.Reset();bar.Inject(first);bar.TestPage(-1);
                Check(bar.VisiblePage==0&&bar.Items==first,"reset before ordinary application drag tests");
                var reset=File.ReadAllBytes(path);
                bar.CheckPushMotion(Check);
                double old=bar.CenterOf(4);
                bar.TestLens(5,500);bar.GrabTile(5);bar.OverTile(3);
                bar.FinishSliding();
                Check(bar.GapAt(3)&&Math.Abs(bar.CenterOf(3)-old)<.001&&bar.Items==first&&!bar.Gliding&&!bar.Jumping,
                    "drag opens the landing slot without mutating the model or launching");
                bar.DropTile(false);
                Check(!bar.Dragging&&bar.TilesAligned()&&bar.Items==first&&File.ReadAllBytes(path).SequenceEqual(reset),
                    "cancel restores alignment without saving");
                bar.GrabTile(4);bar.OverTile(3);bar.OverTile(-1);bar.DropTile(true);
                Check(bar.Items==first&&File.ReadAllBytes(path).SequenceEqual(reset),"dropping outside the bar cancels");
                bar.GrabTile(4);bar.OverTile(3);bar.YieldToBar(true);bar.YieldToBar(false);
                Check(!bar.Dragging&&bar.Items==first&&!bar.Jumping,"taskbar reveal cancels the drag");
                bar.GrabTile(4);bar.OverTile(5);bar.Refresh(area,false);
                Check(!bar.Dragging&&bar.Items==first&&bar.TilesAligned(),"relayout cancels and clears the drag");
                int count=bar.VisibleCount-3;
                bar.GrabTile(4);bar.TestPage(1);bar.OverTile(5);
                Check(bar.VisiblePage==1&&bar.GapAt(5),"landing slot across a page boundary");
                bar.DropTile(false);
                Check(bar.VisiblePage==0&&bar.Items==first,"cancel returns to the original page");
                bar.GrabTile(4);bar.TestPage(1);bar.OverTile(5);
                var incomingPins=new List<Pin>(first){more};
                bar.Inject(incomingPins);
                Check(bar.Items==first&&bar.Dragging,"native pin notification postponed while moving");
                bar.DropTile(true);
                Check(bar.VisiblePage==1&&bar.Items[5+count]==first[4]&&bar.Items.Last()==more&&
                    bar.Items.Count==incomingPins.Count&&bar.TilesAligned(),"cross-page drop survives queued refresh");
                bar.GrabTile(5);bar.TestPage(-1);bar.OverTile(0);bar.DropTile(true);
                Check(bar.Items[0]==raw[4]&&bar.Items.Skip(1).Take(3).SequenceEqual(raw.Take(3))&&bar.VisiblePage==0,
                    "a reverse page move can insert an ordinary app ahead of all defaults");
                Check(new DockOrder().Arrange(incomingPins).SequenceEqual(bar.Items),"fresh dock restores exact displayed order");
                bar.ResetOrder();
                Check(bar.VisiblePage==0&&!bar.Order.Custom&&bar.Items.Select(x=>x.Name).SequenceEqual(Pins.Read().Select(x=>x.Name)),
                    "reset re-reads the original live merge on page one");
                Check(File.ReadAllBytes(userFile).SequenceEqual(before)&&Fingerprint(dir)==original,
                    "reordering leaves the original manual list, links and their arguments untouched");
            }
            finally{bar.Close();}
        }
    }
}
#endif
