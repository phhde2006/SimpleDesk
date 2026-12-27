using System;
using System.Windows;
using System.Windows.Media;

namespace Deck
{
    internal sealed class Petals
    {
        readonly Random r=new Random(72312);
        readonly double[,] seed=new double[185,6];
        readonly DrawingGroup stars=new DrawingGroup();
        readonly Brush[][] palettes=new Brush[6][];
        readonly Geometry petal=Sakura.Path("M0,4 Q-6,-1 -2.4,-4.2 L-.3,-3.2 1.4,-5.1 Q5.5,-.5 0,4Z");
        readonly Geometry glint=Sakura.Path("M0,5 Q-1,1 -4,0 Q-1,-1 0,-5 Q1,-1 4,0 Q1,1 0,5Z");
        readonly string[] colors={"FFE1A5","CC708A","FFF8F2","F9FBFF","F9D9EB","ECF8FF"};
        static double Fade(double x,double y){return Math.Min(1,Math.Max(.035,(Math.Sqrt(x*x*.78+y*y)-19)/14));}
        Brush Paint(int k,double a){return palettes[k][Math.Min(14,Math.Max(0,(int)(a*15)))];}
        internal Petals()
        {
            for(int k=0;k<colors.Length;k++){
                palettes[k]=new Brush[15];
                for(int a=0;a<15;a++)palettes[k][a]=Art.B(((a+1)*17).ToString("X2")+colors[k]);
            }
            for(int i=0;i<185;i++)for(int j=0;j<6;j++)seed[i,j]=r.NextDouble();
            using(var d=stars.Open())
            {
                for(int i=0;i<470;i++)
                {
                    double p=r.NextDouble()*Math.PI*2,w=(r.NextDouble()+r.NextDouble()+r.NextDouble()-1.5)*5.6;
                    double change=r.NextDouble(),band=change>.87?9:change>.70?-6:1;
                    double a=(65+w+band)*Math.Cos(p),b=(19+w*.73+band*.42)*Math.Sin(p);
                    double x=-5+.915*a+.404*b,y=14-.404*a+.915*b;
                    double size=.22+.51*Math.Pow(r.NextDouble(),2);
                    if(Fade(x,y)<.09)continue;
                    d.DrawEllipse(Paint(i%8==0?4:3,(.24+.52*r.NextDouble())*Fade(x,y)),null,new Point(x,y),size,size);
                }
            }
            stars.Freeze();
        }
        void Symbol(DrawingContext d,Geometry symbol,Brush ink,double x,double y,double scale,double rot,double flat)
        {
            double c=Math.Cos(rot)*scale,s=Math.Sin(rot)*scale;
            d.PushTransform(new MatrixTransform(c*flat,s*flat,-s,c,x,y));
            d.DrawGeometry(ink,null,symbol);d.Pop();
        }
        internal void Draw(DrawingContext d,int kind,double t,bool hot)
        {
            if(kind==2)d.DrawDrawing(stars);
            int count=kind==0?26:kind==1?19:kind==2?185:31;
            for(int i=0;i<count;i++)
            {
                double a=seed[i,0],b=seed[i,1],c=seed[i,2],q=seed[i,3],e=seed[i,4],f=seed[i,5];
                double phase=q*8+t*(.6+.7*e),x,y,size;
                if(kind==0)
                {
                    x=-85+a*165+Math.Sin(phase)*4;y=70-(b*140+t*(3+5*c))%140;
                    var color=Paint(0,(.32+.52*q)*Fade(x,y)*(.62+.36*Math.Sin(phase*2))*(hot?1.5:1));
                    if(i%5==0)Symbol(d,petal,color,x,y,(hot?.84:.6)*(.58+.45*c),phase*.6,1);
                    else{size=c*1.1+.34;d.DrawEllipse(color,null,new Point(x,y),size,size);}
                }
                else if(kind==1)
                {
                    x=-74+a*148+Math.Sin(phase*1.6)*(9+4*c);y=-64+(b*128+t*(9+9*c))%128;
                    var color=Paint(f<.62?1:2,(.6+.35*b)*Fade(x,y));
                    Symbol(d,petal,color,x,y,(hot?1.24:1)*(.55+.65*q),phase*1.25,.54+.45*Math.Cos(phase));
                }
                else if(kind==2)
                {
                    if(i<149){
                        double p=a*6.283+t*.255,w=(c+q-1)*4.9,band=f>.87?9:f>.70?-6:1;
                        double u=(65+w+band)*Math.Cos(p),v=(19+w*.72+band*.42)*Math.Sin(p);
                        x=-5+.915*u+.404*v;y=14-.404*u+.915*v;
                        double shade=Fade(x,y)*(.68+.32*Math.Cos(q*20+t*(1.5+c*2)))*(hot?1.18:.94);
                        if(shade<.09)continue;size=.34+c*c*(hot?.94:.67);
                        d.DrawEllipse(Paint(e<.83?3:4,shade),null,new Point(x,y),size,size);
                    }else{
                        x=a*152-76;y=b*144-72;
                        var color=Paint(3,Fade(x,y)*(.4+.56*q)*(.74+.23*Math.Sin(phase*3)));
                        if(i%8==0)Symbol(d,glint,color,x,y,c*.46+.24,.18,1);
                        else {size=.26+.46*c;d.DrawEllipse(color,null,new Point(x,y),size,size);}
                    }
                }
                else
                {
                    x=-68+a*136+Math.Sin(phase)*7;y=(b*126+t*(4+c*5))%126-63;
                    var color=Paint(5,Fade(x,y)*(.61+.38*q)*(.84+.15*Math.Cos(phase))*(hot?1.25:1));
                    if(i%7==0)Symbol(d,glint,color,x,y,.41+c*.3,phase*.18,1);
                    else {size=.42+.95*c;d.DrawEllipse(color,null,new Point(x,y),size,size);}
                }
            }
        }
    }
}
