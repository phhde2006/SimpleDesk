using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Runtime.InteropServices;
using System.Text;
using Image=System.Windows.Controls.Image;

namespace Deck
{
    internal static class Art
    {
        internal static Color ColorOf(string s) {return (Color)ColorConverter.ConvertFromString("#"+s);}
        internal static SolidColorBrush B(string s){var b=new SolidColorBrush(ColorOf(s));b.Freeze();return b;}
        internal static LinearGradientBrush Grad(string a,string b, double angle=90)
        {
            var g=new LinearGradientBrush(ColorOf(a),ColorOf(b),angle);g.Freeze();return g;
        }
        internal static DropShadowEffect Shadow(double blur, double depth, double opacity,string color="132443")
        {return new DropShadowEffect { Color=ColorOf(color), BlurRadius=blur, Opacity=opacity, Direction=270, ShadowDepth=depth, RenderingBias=RenderingBias.Quality };}
        internal static Pen Stroke(Brush b,double w)
        {return new Pen(b,w){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};}
        static Geometry G(string path){return Geometry.Parse(path);}
        // Each folder is assembled from its own rear tab, paper, curved lip, reflection and embossed mark.
        static readonly string[,] Colors={
            {"80DDFF","3189F1","286CCA"},{"C7AEFF","805BEE","603ED2"},{"78E7CA","1FBA9C","069581"},
            {"FFBF94","FC7759","DA5145"},{"9FACFF","5567EC","384DCA"},{"93DFFF","36ABDF","2079BA"},
            {"FFDB86","F5A332","D77B1D"},{"88E7F8","39B9DA","217FAC"},{"F8AAD0","E85F96","CC4379"},
            {"FFA695","FA606E","DB415C"},{"DCACFF","AA60E6","823CC7"},{"A0C4EA","567CA8","3D618C"}};
        static readonly string[] Marks={
            "M50,38 L53,47 62,50 53,53 50,63 47,53 38,50 47,47 Z M61,36 L61,42 M58,39 L64,39",
            "M37,49 L37,54 M42,44 L42,58 M47,38 L47,63 M52,42 L52,59 M57,46 L57,55 M62,43 L62,58",
            "M39,41 H47 V49 H39 Z M52,41 H60 V49 H52 Z M39,54 H47 V62 H39 Z M52,54 H60 V62 H52 Z",
            "M41,60 C31,56 35,46 42,46 C45,35 59,37 59,47 C69,48 68,60 60,60 Z",
            "M50,41 A10,10 0 1 1 49.99,41 M36,57 C27,52 63,35 65,44 C68,51 34,64 36,57",
            "M35,59 L46,41 52,51 56,45 65,59 Z M43,47 L46,49 49,47 M57,39 A2.5,2.5 0 1 0 57.01,39",
            "M44,44 L36,51 44,58 M56,44 L64,51 56,58 M53,39 L47,63",
            "M37,45 L50,39 63,45 50,51 Z M37,51 L50,57 63,51 M37,57 L50,63 63,57",
            "M50,44 C45,40 40,41 37,41 V59 Q43,58 50,62 Q57,58 63,59 V41 Q55,40 50,44 V62",
            "M63,49 C63,37 45,36 39,45 C32,54 41,64 50,62 C56,61 49,54 56,54 C60,54 63,53 63,49 Z M43,50 H43.3 M48,45 H48.3 M55,46 H55.3",
            "M46,56 V42 L61,39 V54 M46,56 C46,50 35,54 38,60 C40,63 46,61 46,56 M61,54 C61,48 51,51 53,57 C55,60 61,58 61,54",
            "M40,43 H60 Q63,43 63,46 V58 Q63,61 60,61 H40 Q37,61 37,58 V46 Q37,43 40,43 M45,43 V39 Q45,37 47,37 H53 Q55,37 55,39 V43 M37,50 Q50,55 63,50 M50,51 V55"
        };
        static void Folder(DrawingContext d,int i,bool mark)
        {
            i=Math.Abs(i)%12;
            string a=Colors[i,0],b=Colors[i,1],c=Colors[i,2];
            var back=G("M4,19 Q4,10 13,10 H34 C40,10 40,17 47,17 H87 Q96,17 96,26 V64 Q96,74 86,74 H14 Q4,74 4,64 Z");
            d.DrawGeometry(Grad(b,c),Stroke(B("40000000"),.7),back);
            d.DrawGeometry(null,Stroke(B("65FFFFFF"),1.1),G("M6,19 Q6,11 14,11 H33 C39,11 40,18 47,18 H86"));
            d.DrawRoundedRectangle(B("A9FFFFFF"),null,new Rect(12,21,75,41),4,4);
            d.DrawRoundedRectangle(B("FAFFFFFF"),null,new Rect(9,23,82,42),5,5);
            var lip=G("M3,35 Q3,27 11,27 H36 C43,27 45,22 52,22 H89 Q97,22 97,30 L95,66 Q94,75 85,75 H15 Q6,75 5,66 Z");
            d.PushTransform(new TranslateTransform(0,1.5));
            d.DrawGeometry(B(c),null,lip);d.Pop();
            d.DrawGeometry(Grad(a,b,82),Stroke(B("30000000"),.7),lip);
            d.DrawGeometry(null,Stroke(B("B8FFFFFF"),1.3),G("M4,36 Q4,28 11,28 H36 C43,28 45,23 52,23 H89 Q96,23 96,30"));
            d.DrawGeometry(null,Stroke(B("33FFFFFF"),1.2),G("M6,65 Q7,74 16,74 H84 Q93,74 94,65"));
            if(mark){
                var glyph=G(Marks[i]);
                d.PushTransform(new TranslateTransform(0,1));
                d.DrawGeometry(null,Stroke(B("62FFFFFF"),3.3),glyph);d.Pop();
                d.DrawGeometry(null,Stroke(B("AC"+c),3.3),glyph);
            }
        }
        static void Layer(DrawingContext d,int i,double x,double y,double s,double angle)
        {
            d.PushTransform(new TranslateTransform(x,y)); d.PushTransform(new ScaleTransform(s,s));
            d.PushTransform(new RotateTransform(angle,50,50));
            Folder(d,i,false);
            d.Pop();d.Pop();d.Pop();
        }
        internal static DrawingImage Drawing(int style)
        {
            var group=new DrawingGroup();
            using(var d=group.Open())
            {
                if(style<0)
                {
                    d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,110,104));
                    Layer(d,1,0,1,.95,-11);
                    Layer(d,3,15,11,.91,9);
                    Layer(d,0,5,22,.99,-1.5);
                    d.DrawGeometry(B("DAFFFFFF"),null,G("M55,56 C57,66 59,68 68,70 C59,72 57,74 55,84 C53,74 51,72 42,70 C51,68 53,66 55,56 Z"));
                    d.DrawGeometry(B("D0FFFFFF"),null,G("M66,53 Q67,58 71,59 Q67,60 66,65 Q65,60 61,59 Q65,58 66,53 Z"));
                }
                else {d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,100,83));Folder(d,style,true);}
            }
            var img=new DrawingImage(group); img.Freeze();return img;
        }
        internal static Image FolderIcon(int style,double w)
        {
            var img=new Image{Width=w,Height=style<0?w*.945:w*.83,Source=Drawing(style),Stretch=Stretch.Uniform};
            img.Effect=Shadow(w*.12,w*.055,.22,"263D65");
            return img;
        }
        internal static Image Symbol(string path, Brush ink,double size=18,double weight=1.8)
        {
            var g=new DrawingGroup();
            using(var d=g.Open())
            {
                d.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,24,24));
                d.DrawGeometry(null,Stroke(ink,weight),G(path));
            }
            return new Image{Width=size,Height=size,Source=new DrawingImage(g)};
        }
        internal const string Up="M6,15 L12,9 18,15",Down="M6,9 L12,15 18,9",More="M5,12 H5.1 M12,12 H12.1 M19,12 H19.1",
        Search="M10,3 A7,7 0 1 1 9.99,3 M15,15 L21,21",Close="M6,6 L18,18 M6,18 L18,6",
        Launch="M6,18 L18,6 M7,6 H18 V17",Sun="M12,7 A5,5 0 1 1 11.99,7 M12,2 V4 M12,20 V22 M2,12 H4 M20,12 H22 M5,5 L6,6 M18,18 L19,19 M5,19 L6,18 M18,6 L19,5",
        Moon="M20,15 A9,9 0 0 1 9,4 A9,9 0 1 0 20,15 Z", Back="M15,5 L8,12 15,19";
        internal static void SaveIcon(string path)
        {
            int[] sizes={16,24,32,48,64,128,256};
            using(var ms=new MemoryStream())
            using(var w=new BinaryWriter(ms))
            {
                w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
                int pos=6+16*sizes.Length;
                foreach(var s in sizes)
                {
                    var v=new DrawingVisual();
                    using(var d=v.RenderOpen()) d.DrawImage(Drawing(-1),new Rect(0,0,s,s));
                    var bmp=new RenderTargetBitmap(s,s,96,96,PixelFormats.Pbgra32); bmp.Render(v);
                    var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
                    using(var buffer=new MemoryStream())
                    {
                        encoder.Save(buffer);
                        w.Write((byte)s);w.Write((byte)s);w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)32);
                        w.Write((int)buffer.Length);w.Write(pos);
                        long back=ms.Position; ms.Position=pos;
                        w.Write(buffer.ToArray());pos+=(int)buffer.Length;ms.Position=back;
                    }
                }
                File.WriteAllBytes(path,ms.ToArray());
            }
        }
    }

}
