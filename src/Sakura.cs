using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Deck
{
    // All the small decorative plates live in their own coordinate space. The same
    // frozen resources are used for still frames, animation and alternate layouts.
    internal static class Sakura
    {
        internal const double Rad=Math.PI/180;
        internal static Point At(double radius,double angle){return new Point(radius*Math.Cos(angle*Rad),radius*Math.Sin(angle*Rad));}
        static string XY(double radius,double angle)
        {
            var p=At(radius,angle);
            return String.Format(CultureInfo.InvariantCulture,"{0:0.###},{1:0.###}",p.X,p.Y);
        }
        internal static Geometry Path(string path){var g=Geometry.Parse(path);g.Freeze();return g;}
        internal static Pen Stroke(string s,double thick)
        {
            var b=Art.Stroke(Art.B(s),thick);b.Freeze();return b;
        }
        internal static Geometry Wedge(FanShape style)
        {
            bool hollow=style==FanShape.Crescent,fold=style==FanShape.Folding;
            int r=fold?207:hollow?171:167,inner=fold?65:hollow?74:25;
            double a=fold?16.87:hollow?21.3:22.02,b=fold?16.68:hollow?20.4:20,rc=fold?1.5:hollow?13:4.4;
            return Path("M"+XY(r,-a+rc*.39)+" A"+r+","+r+" 0 0 1 "+XY(r,a-rc*.39)+" Q"+XY(r,a)+" "+XY(r-rc,a)+
              " L"+XY(inner+rc,b)+" Q"+XY(inner,b)+" "+XY(inner,b-rc*1.2)+" A"+inner+","+inner+" 0 0 0 "+XY(inner,-b+rc*1.2)+
              " Q"+XY(inner,-b)+" "+XY(inner+rc,-b)+" L"+XY(r-rc,-a)+" Q"+XY(r,-a)+" "+XY(r,-a+rc*.39)+"Z");
        }
        internal static Geometry Band(double r,double ri,double a,double b)
        {
            return Path(String.Format(CultureInfo.InvariantCulture,"M{0} A{1},{1} 0 0 1 {2} L{3} A{4},{4} 0 0 0 {5}Z",XY(r,a),r,XY(r,b),XY(ri,b),ri,XY(ri,a)));
        }
        // The four paper leaves share a pivot. Ribs stay at the pivot during a wheel turn.
        internal static DrawingGroup Paper()
        {
            var group=new DrawingGroup();
            using(var d=group.Open())
            {
                var light=Art.B("19FFFCEF");var dark=Art.B("12694037");
                for(int i=0;i<8;i++){
                    double a=-17+4.25*i;
                    d.DrawGeometry(i%2==0?dark:light,null,Band(207,65,a,a+4.25));
                }
                d.DrawGeometry(Art.B("A9FFF6E3"),null,Band(202.5,201.65,-15,15));
                d.DrawGeometry(Art.B("66F5CE9D"),null,Band(67.1,66.2,-16.6,16.6));
            }
            group.Freeze();return group;
        }
        internal static DrawingGroup Ribs()
        {
            var group=new DrawingGroup();
            using(var d=group.Open())
            {
                var bamboo=Path("M0,-3L78,-1.9V1.9L0,3Z");
                var stain=Stroke("714636",.55);
                var light=Art.Grad("F1C793","BC885F",7);
                var dark=Art.Grad("B17A60","78473B",7);
                for(int i=0;i<=16;i++){
                    d.PushTransform(new RotateTransform(-112-i*8.5));
                    d.DrawGeometry(i%4==0?dark:light,stain,bamboo);d.Pop();
                }
                d.DrawGeometry(null,Stroke("824A42",2.15),Path("M-6,0Q-18,29 -11,49T-18,77"));
                d.DrawGeometry(null,Stroke("F2BF93",.65),Path("M-6,0Q-18,29 -11,49T-18,77"));
                d.DrawGeometry(Art.Grad("C17C61","995244"),Stroke("764135",.55),Path("M-18,81Q-19,98 -24,108L-13,109Q-17,91 -18,81Z"));
                d.DrawGeometry(null,Stroke("DBAB90",.85),Path("M-19,86L-21,107 M-17,86L-16,109"));
                d.DrawEllipse(Art.B("B37362"),Stroke("F7E2B7",1.7),new Point(-18,77),5,5);
                d.DrawEllipse(Art.B("F6DAB5"),null,new Point(-19,75.6),1.3,1.3);
                d.DrawEllipse(Art.Grad("FFF6E4","E5C7A9"),Stroke("F6E6D4",1),new Point(),16.3,16.3);
                d.DrawEllipse(null,Stroke("AC8164",.6),new Point(),13.8,13.8);
            }
            group.Freeze();return group;
        }
        static Brush Gradient(Point a,Point b,params string[] colors)
        {
            var l=new LinearGradientBrush{StartPoint=a,EndPoint=b};
            for(int i=0;i<colors.Length;i++)l.GradientStops.Add(new GradientStop(Art.ColorOf(colors[i]),(double)i/(colors.Length-1)));
            l.Freeze();return l;
        }
        internal static readonly Brush[] Plates={
            Gradient(new Point(0,.1),new Point(.9,.8),"754948","905F58","B78571"),
            Gradient(new Point(0,1),new Point(.8,0),"E9B1BC","F6D6D0","FFF0DD"),
            Gradient(new Point(0,.48),new Point(.95,.25),"152844","35486C","7B7DA5","CE92A8"),
            Gradient(new Point(0,0),new Point(.78,.96),"93B4C8","C0D4DD","E0ECE4")
        };
        internal static readonly string[] Inks={"FFF2DF","703C4A","FFF9FD","284455"};
        static readonly Geometry Petal=Path("M0,-1.6 C-3.75,-3.9 -5,-8 -1.4,-10 L0,-8.6 1.4,-10 C5,-8 3.75,-3.9 0,-1.6Z");
        static void Bloom(DrawingContext d,double x,double y,double r,string fill,string stroke,double angle)
        {
            d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(r/10,r/10));
            var bg=Art.B(fill);var line=Stroke(stroke,.43);
            for(int i=0;i<5;i++){
                d.PushTransform(new RotateTransform(angle+72*i));d.DrawGeometry(bg,line,Petal);d.Pop();
            }
            d.DrawEllipse(Art.B(stroke),null,new Point(),1.5,1.5);
            d.Pop();d.Pop();
        }
        internal static DrawingImage MakeFlower()
        {
            var g=new DrawingGroup();
            using(var d=g.Open())
            {
                d.DrawRectangle(Brushes.Transparent,null,new Rect(-23,-23,46,46));
                var petal=Path("M0,0 C-4,-3 -12,-12 -5,-19 Q-2,-22 0,-17.7 Q2.5,-22 5.4,-18.8 C12,-11 4,-3 0,0Z");
                var fill=Gradient(new Point(.45,1),new Point(.45,0),"C36C78","E9A8AC","FFE1D7");
                var edge=Stroke("FFF0E3",1.13);
                for(int i=0;i<5;i++)
                {
                    d.PushTransform(new RotateTransform(72*i+11));d.DrawGeometry(fill,edge,petal);d.Pop();
                }
                var core=Art.B("994652");var stamen=Art.B("FFE8AC");
                d.DrawEllipse(core,null,new Point(),4.9,4.9);
                for(int i=0;i<10;i++){
                    d.PushTransform(new RotateTransform(36*i+11));
                    double y=i%2==0?-8.2:-6;
                    d.DrawLine(Stroke("FDEBC8",.73),new Point(0,-1.3),new Point(0,y));d.DrawEllipse(stamen,null,new Point(0,y),.85,.85);
                    d.Pop();
                }
                d.DrawEllipse(Art.B("FFF3D8"),null,new Point(),2.2,2.2);
            }
            g.Freeze();var img=new DrawingImage(g);img.Freeze();return img;
        }
        internal static DrawingGroup Label(int k)
        {
            var g=new DrawingGroup();
            string[] glyph={
                "M3,9L15,3 27,9V23H3Z M3,9L15,17 27,9 M3,23L11,14 M27,23L19,14",
                "M15,7C11,4 6,4 2,5V22C7,21 11,22 15,24C19,22 23,21 28,22V5C23,4 19,4 15,7Z M15,7V24 M7,10L11,10.8 M7,14L11,14.8",
                "M6,14A9,9 0 1 1 24,14 A9,9 0 1 1 6,14 M6,14C1,17 -1,21 3,21 C11,21 31,12 28,8 Q27.3,7 23,7.6 M22,2V6 M20,4H24",
                "M2,8V6Q2,4 4,4H11L14,7H25Q27,7 27,9V12 M2,8V21Q2,23 4,23H25Q27,23 27,21L28,12H6L4,21 M17,16H22"
            };
            using(var d=g.Open())
            {
                var ink=Art.B(Inks[k]);
                d.PushTransform(new TranslateTransform(-11.4,-21.6));d.PushTransform(new ScaleTransform(.76,.76));
                d.DrawGeometry(null,Art.Stroke(ink,1.87),Path(glyph[k]));d.Pop();d.Pop();
                var type=new Typeface(new FontFamily("SimSun, Microsoft YaHei UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
                var label=new FormattedText(Store.Groups[k+1],CultureInfo.GetCultureInfo("zh-CN"),FlowDirection.LeftToRight,type,16.4,ink,1.25);
                if(label.Width>61)label.SetFontSize(Math.Max(11.95,16.4*60/label.Width));
                if(label.Width>61){
                    label.SetFontSize(12.4);
                    var name=Store.Groups[k+1];
                    bool ideographs=true;
                    foreach(char c in name)if(c<0x3400||c>0x9fff)ideographs=false;
                    label.MaxTextWidth=ideographs&&name.Length<=6?39:61;label.MaxLineCount=2;label.LineHeight=13.2;
                    label.Trimming=TextTrimming.CharacterEllipsis;label.TextAlignment=TextAlignment.Center;
                    d.DrawGeometry(ink,Art.Stroke(ink,.17),label.BuildGeometry(new Point(-label.MaxTextWidth/2,10-label.Height/2)));
                }
                else d.DrawGeometry(ink,Art.Stroke(ink,.2),label.BuildGeometry(new Point(-label.Width/2,11-label.Height/2)));
            }
            g.Freeze();return g;
        }
        internal static DrawingGroup Illustration(int k)
        {
            var g=new DrawingGroup();
            using(var d=g.Open())
            {
                if(k==0){
                    d.PushOpacity(.78);
                    var twigs=Path("M-98,5C-63,-9 -42,1 -27,-48 M-58,-4Q-53,-18 -63,-35 M-47,-15Q-35,-9 -17,-17 M-37,-25Q-48,-27 -51,-43");
                    d.DrawGeometry(null,Stroke("582F32",2.1),twigs);d.DrawGeometry(null,Stroke("D1A18C",.57),twigs);
                    Bloom(d,-44,-18,7.6,"EFBDB0","FFF0D6",0);Bloom(d,-31,-33,5.5,"DFA297","FBD3B9",45);
                    Bloom(d,-54,-10,5,"FED6BF","FFDEC7",10);Bloom(d,-56,-28,4,"D49A93","F3C399",30);
                    d.DrawGeometry(Art.B("C8A187"),null,Path("M-59,-6Q-70,-8 -72,-19Q-62,-17 -59,-6 M-46,-15Q-34,-14 -30,-6 Q-40,-4 -46,-15 M-29,-36Q-35,-42 -31,-50Q-24,-44 -29,-36"));d.Pop();
                }else if(k==1){
                    d.PushOpacity(.48);
                    Bloom(d,44,-30,15,"FCEEE6","B8707A",10);Bloom(d,35,-10,6.5,"FDF0E7","BC7784",30);Bloom(d,-51,21,10,"FFEFE2","B67680",-25);
                    var wave=Path("M-75,61Q-28,26 4,51T83,42 M-76,56Q-28,21 4,46T84,37 M-72,51Q-28,16 4,41T84,32");
                    d.DrawGeometry(null,Stroke("AD6772",.58),wave);d.Pop();
                }else if(k==2){
                    d.PushTransform(new TranslateTransform(-5,14));d.PushTransform(new RotateTransform(-23));
                    d.DrawEllipse(null,Stroke("73F7E5F7",.64),new Point(),67,19);
                    d.DrawEllipse(null,Stroke("70D5DFFF",.37),new Point(),73,23);d.DrawEllipse(null,Stroke("5BFBE3ED",.46),new Point(),60,16);
                    d.Pop();d.Pop();
                }else{
                    d.DrawGeometry(Art.B("8A82A0B5"),null,Path("M-141,48L-74,23 -58,27 -40,18 -11,34 23,23 47,28 74,8 106,22 145,11 V133H-141Z"));
                    d.DrawGeometry(Art.B("BD698CA2"),null,Path("M-164,58L-84,36 -55,22 -41,6 -33,5 -24,14 -7,27 46,40 151,34 V136H-164Z"));
                    d.DrawGeometry(Art.B("DDF6F3EF"),null,Path("M-61,25L-41,6 -33,5 -24,14 -8,26 -28,18 -25,22 -33,18 -34,23 -39,14 -49,22 -47,17Z"));
                    d.DrawGeometry(Art.B("C36F91A4"),null,Path("M-150,36Q-90,18 -32,37T70,31 L150,22V126H-150Z"));
                    d.DrawGeometry(Art.B("82516F87"),null,Path("M-129,41Q-70,25 -10,42T122,33V128H-129Z"));
                    d.DrawGeometry(null,Stroke("B5F1F6EE",1.3),Path("M-89,27H-34 M-49,29H12 M22,32H71 M-10,35H-26"));
                }
            }
            g.Freeze();return g;
        }
        internal static DrawingImage MakeCrab()
        {
            var g=new DrawingGroup();
            using(var d=g.Open())
            {
                d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,44,32));
                d.DrawGeometry(null,Stroke("C86D50",2.55),Path("M13,23Q7,23 6,28 M17,23L13,29 M31,23Q37,23 38,28 M27,23L31,29 M14,21Q6,24 5,14 M30,21Q38,24 39,14"));
                d.DrawGeometry(Art.B("DB8262"),Stroke("A75342",.55),Path("M8,16C2,16 -1,9 3,5 Q4,4 4.5,6 L7,10 9,6Q10,5 11,7Q14,15 8,16Z M36,16C42,16 45,9 41,5 Q40,4 39.5,6L37,10 35,6 Q34,5 33,7 Q30,15 36,16Z"));
                d.DrawGeometry(Art.B("E18B69"),Stroke("AD5948",.65),Path("M11,11Q12,6 18,6H26Q32,6 33,11L35,19Q36,26 29,26H15Q8,26 9,19Z"));
                d.DrawGeometry(null,Stroke("F3B18D",1.1),Path("M12,12Q13,8 18,8H26"));
                d.DrawGeometry(null,Stroke("402F30",2.6),Path("M17,14V17 M27,14V17"));d.DrawGeometry(null,Stroke("703C38",1.2),Path("M20.7,19.6Q22,21.5 23.3,19.6"));
                d.DrawGeometry(null,Stroke("F5B59D",1.8),Path("M13.2,19H15.2 M28.8,19H30.8"));
            }
            g.Freeze();var img=new DrawingImage(g);img.Freeze();return img;
        }
    }
}
