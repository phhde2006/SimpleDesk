using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;

namespace Deck
{
    // Sample the local system wallpaper file only when the frosted style is requested.
    // Keep one small blurred bitmap in memory. Never capture other windows or the desktop.
    internal static class Frost
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool SystemParametersInfo(int action,int n,StringBuilder value,int flags);
        static string lastPath;
        static long lastTime;
        static int lastHeight;
        static BitmapSource sample;
        static readonly ImageBrush grain=Grain();
        static ImageBrush Grain()
        {
            var random=new Random(601);
            const int size=64;
            var rgba=new byte[size*size*4];
            for(int i=0;i<rgba.Length;i+=4)
            {
                byte luminance=(byte)(random.Next(2)==0?0:255);
                rgba[i]=rgba[i+1]=rgba[i+2]=luminance;
                rgba[i+3]=(byte)random.Next(1,10);
            }
            var source=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,rgba,size*4);source.Freeze();
            var brush=new ImageBrush(source){ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,52,52),TileMode=TileMode.Tile};
            brush.Freeze();return brush;
        }
        static BitmapSource Get(double sw,double sh)
        {
            try
            {
                var path=new StringBuilder(1024);
                if(!SystemParametersInfo(115,path.Capacity,path,0)||path.Length<3||path[1]!=':'||path[2]!='\\')return null;
                string file=path.ToString();
                if(new DriveInfo(file.Substring(0,3)).DriveType!=DriveType.Fixed)return null;
                var info=new FileInfo(file);
                if(!info.Exists||info.Length>64*1024*1024||(info.Attributes&FileAttributes.ReparsePoint)!=0)return null;
                const int width=420;
                int height=Math.Max(40,Math.Min(1200,(int)Math.Round(width*sh/sw)));
                long stamp=info.LastWriteTimeUtc.Ticks;
                if(sample!=null && lastHeight==height && stamp==lastTime && file==lastPath)return sample;
                var src=new BitmapImage();
                using(var str=info.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    src.BeginInit();src.CacheOption=BitmapCacheOption.OnLoad;src.DecodePixelWidth=width;
                    src.StreamSource=str;src.EndInit();src.Freeze();
                }
                var scene=new DrawingVisual();
                using(var d=scene.RenderOpen()){
                    d.DrawRectangle(new ImageBrush(src){Stretch=Stretch.UniformToFill},null,new Rect(0,0,width,height));
                }
                scene.Effect=new BlurEffect{Radius=9,KernelType=KernelType.Gaussian};
                var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(scene);bmp.Freeze();
                // A live wallpaper app can use an entirely different palette from Windows.
                // Keep only low-frequency luminance from the system wallpaper.
                var light=new FormatConvertedBitmap(bmp,PixelFormats.Gray8,null,0);
                light.Freeze();
                lastPath=file;lastTime=stamp;lastHeight=height;sample=light;
                return light;
            }catch{return null;}
        }
        internal static Brush Sample(Rect pos)
        {
            var group=new DrawingGroup();
            double sw=SystemParameters.PrimaryScreenWidth,sh=SystemParameters.PrimaryScreenHeight;
            var image=Get(sw,sh);
            var extent=new Rect(0,0,pos.Width,pos.Height);
            using(var d=group.Open())
            {
                // A little of the live wallpaper shows through the static blur.
                d.DrawRectangle(Art.Grad("86546E8B","94354354",72),null,extent);
                if(image!=null){
                    var lit=new ImageBrush(image){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,
                        Viewbox=new Rect(pos.X/sw,pos.Y/sh,pos.Width/sw,pos.Height/sh),Opacity=.24};
                    d.DrawRectangle(lit,null,extent);
                }
                d.DrawRectangle(Art.Grad("2DFAEDE4","0DF3DEDB",80),null,extent);
                d.DrawRectangle(grain,null,extent);
            }
            group.Freeze();var brush=new DrawingBrush(group);brush.Freeze();return brush;
        }
    }
}
