using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;

namespace Deck
{
    internal static class Finish
    {
        internal static Brush Back(Rect pos,int material,bool panel)
        {
            if(material==2)return Art.Grad("F732313B","F0272630",76);
            return material==1?Art.Grad("E8FFF8F1","E3F9F4F0",67):Art.Grad("FCFFFCF7","F9F6F1EC",80);
        }
        internal static Border Edge(double w,double h,double radius,Brush back,bool dark,double blur)
        {
            return new Border{Width=w,Height=h,CornerRadius=new CornerRadius(radius),Background=back,BorderThickness=new Thickness(1),
                BorderBrush=Art.Grad(dark?"6AFFFFFF":"EAFFFFFF",dark?"2DFFFFFF":"85FFFFFF",68),
                Effect=Art.Shadow(blur,blur*.22,dark?.28:.20,"131A24")};
        }
    }

}
