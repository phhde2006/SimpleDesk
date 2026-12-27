#if DECK_TESTS
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Deck
{
    internal static partial class Tests
    {
        static void FanFocusChecks(Widget w,DockLayer bar,Rect area,bool preview)
        {
            foreach(FanShape style in Enum.GetValues(typeof(FanShape))){
                w.SelectStyle(style);
                var fan=w.Fan;
                if(!fan.IsOpen)fan.ShowFan(true,false);
                var view=new Rect(0,0,fan.W,fan.H);
                double max=SystemParameters.ClientAreaAnimation?(style==FanShape.Folding?1.095:1.125):1;
                for(int k=0;k<4;k++){
                    fan.TestFocus(k,34);
                    double interim=fan.FaceScale(k);
                    fan.TestFocus(k,192);
                    Rect r=fan.FaceBounds(k);
                    double edge=style==FanShape.Folding?205:style==FanShape.Half?165:169;
                    if(!view.Contains(r))Console.WriteLine("bounds "+r+" fan "+view);
                    Check(Math.Abs(fan.FaceScale(k)-max)<.001&&fan.FaceStill&&view.Contains(r)&&
                        (max==1 || interim>1&&interim<max)&&fan.Covers(k,fan.PointAt(k))&&fan.Covers(k,fan.FaceEdge(k,edge))&&
                        Enumerable.Range(0,4).All(i=>i==k||fan.FaceScale(i)==1&&fan.Covers(i,fan.PointAt(i))),
                        "only the hovered leaf grows, stays in view, and receives its outer edge "+style+" #"+(k+1));
                    if(preview && k==2)Render("fan-"+style,area,w,bar,true,new Rect(1264,210,272,444));
                }
                fan.TestFocus(-1,190);
                Check(fan.FaceStill && Enumerable.Range(0,4).All(i=>fan.FaceScale(i)==1),"pointer leaves fan "+style);
                fan.TestFocus(0,80);fan.TestFocus(2,56);fan.Rotate(1);
                Check(fan.FaceStill&&Enumerable.Range(0,4).All(i=>fan.FaceScale(i)==1),"wheel cancels partial growth "+style);
                Pump(440);
                fan.TestFocus(1,200);
                Check(fan.Covers(1,fan.PointAt(1))&&Math.Abs(fan.FaceScale(1)-max)<.001,"rotated highlight aligns "+style);
                fan.Rotate(-1);Pump(430);fan.TestFocus(0,96);fan.ShowFan(false,false);
                Check(!fan.Painting && fan.FaceStill && fan.FaceScale(0)==1,"closing clears all highlights "+style);
                fan.ShowFan(true,false);
            }
            var quiet=new FanView(new Preferences{Motion=false},delegate{},delegate{},delegate{},delegate{});
            quiet.ShowFan(true,true);quiet.TestFocus(3,220);
            Check(!quiet.Painting&&quiet.FaceStill&&quiet.FaceScale(3)==1&&quiet.Covers(3,quiet.PointAt(3)),"reduced motion leaves fan geometry static");
            quiet.Stop();w.SelectStyle(FanShape.Crescent);
        }
    }
}
#endif
