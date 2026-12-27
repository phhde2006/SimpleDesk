using System;
using System.Windows;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Media;

namespace Deck
{
    internal static class Win
    {
        internal delegate bool EnumProc(IntPtr h,IntPtr l);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc fn,IntPtr p);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr h,int code);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int idx);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int idx,int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box box);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out XY pt);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int idx);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(XY pt);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,uint id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h,ref uint size,StringBuilder app);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h,int flags,StringBuilder s,ref int length);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int val,int len);
        [StructLayout(LayoutKind.Sequential)] internal struct Box{public int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)] internal struct XY{public int X,Y;}
        [StructLayout(LayoutKind.Sequential)] struct Bar{public int Size;public IntPtr Hwnd;public uint Msg,Edge;public Box Rect;public IntPtr Param;}
        [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint action,ref Bar data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder title,int capacity);
        internal static bool PmosWindow(IntPtr h)
        {
            var caption=new StringBuilder(160);
            GetWindowText(h,caption,caption.Capacity);
            if(caption.ToString()!="记忆工坊 · Project Memory OS" && caption.ToString()!="Project Memory OS")return false;
            uint pid;GetWindowThreadProcessId(h,out pid);
            var exe=System.IO.Path.GetFileName(FileName(pid));
            return Store.Same(exe,"pythonw.exe") || Store.Same(exe,"ProjectMemoryOS.exe") || Store.Same(exe,"pmos.exe");
        }
        internal static void PassWhileAnimating(Window w,bool pass)
        {
            var h=Handle(w); if(h==IntPtr.Zero)return;
            int flags=GetWindowLong(h,-20);
            int next=pass?flags|0x20:flags&~0x20;
            if(flags!=next)SetWindowLong(h,-20,next);
        }
        internal static string Class(IntPtr h){var b=new StringBuilder(256);GetClassName(h,b,256);return b.ToString();}
        internal static string FileName(uint id)
        {
            var h=OpenProcess(0x1000,false,id);
            if(h==IntPtr.Zero)return null;
            try{int n=1024;var s=new StringBuilder(n);return QueryFullProcessImageName(h,0,s,ref n)?s.ToString():null;}finally{CloseHandle(h);}
        }
        internal static string ApplicationId(uint id)
        {
            var h=OpenProcess(0x1000,false,id);
            if(h==IntPtr.Zero)return null;
            try{uint n=512;var s=new StringBuilder((int)n);return GetApplicationUserModelId(h,ref n,s)==0?s.ToString():null;}finally{CloseHandle(h);}
        }
        internal static bool UserWindow(IntPtr h)
        {
            int hidden;
            return IsWindowVisible(h) && (GetWindowLong(h,-20)&0x80)==0 && GetWindowTextLength(h)>0 &&
                (DwmGetWindowAttribute(h,14,out hidden,4)!=0||hidden==0);
        }
        internal static bool AutoHide()
        {
            var b=new Bar{Size=Marshal.SizeOf(typeof(Bar))};
            return (SHAppBarMessage(4,ref b).ToUInt64()&1)!=0;
        }
        internal static bool Yield(bool autoHide,int screenWidth,int screenHeight,int x,int y,int top,int bottom,bool underMouse)
        {
            bool visible=top>=screenHeight-240 && top<screenHeight-3 && bottom>=screenHeight-4;
            return autoHide && ((x>=0 && x<screenWidth && y>=screenHeight-2 && y<screenHeight) || visible || underMouse);
        }
        internal static bool TaskbarShowing()
        {
            XY point;Box rect;
            var h=FindWindow("Shell_TrayWnd",null);
            if(h==IntPtr.Zero || !GetWindowRect(h,out rect)||!GetCursorPos(out point))return false;
            int y=GetSystemMetrics(1);
            bool over=point.Y>y-200 && GetAncestor(WindowFromPoint(point),2)==h;
            return Yield(true,GetSystemMetrics(0),y,point.X,point.Y,rect.T,rect.B,over);
        }
        internal static bool IsDesk(IntPtr h)
        {
            string type=Class(h);
            return type=="Progman"||type=="WorkerW"||type=="SHELLDLL_DefView";
        }
        internal static IntPtr Handle(Window w){return new WindowInteropHelper(w).Handle;}
        internal static void Style(Window w,bool pass)
        {
            IntPtr h=Handle(w);
            SetWindowLong(h,-20,GetWindowLong(h,-20)|0x80|(pass?0x08000020:0));
        }
        internal static void Layer(Window w,bool reveal)
        {
            if(!w.IsVisible)return;
            if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
            var hwnd=Handle(w);
            SetWindowPos(hwnd,reveal?IntPtr.Zero:new IntPtr(1),0,0,0,0,0x13);
        }
    }

    internal class FloatWindow:Window
    {
        internal FloatWindow(string title,bool pass)
        {
            Title=title;WindowStyle=WindowStyle.None;AllowsTransparency=true;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;
            ShowActivated=false;WindowStartupLocation=WindowStartupLocation.Manual;Background=Brushes.Transparent;FontFamily=UI.Font;
            SourceInitialized+=delegate{Win.Style(this,pass);};
        }
    }
}
