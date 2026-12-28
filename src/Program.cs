using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Globalization;

[assembly: AssemblyTitle("简桌")]
[assembly: AssemblyProduct("简桌 · SimpleDesk")]
[assembly: AssemblyInformationalVersion("1.0.3")]
// csc.exe does not infer the target from the installed runtime. Let Windows choose modern TLS.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyDescription("Windows 桌面旋展目录与应用栏，保留项目原路径")]
[assembly: AssemblyVersion("1.0.3.0")]
[assembly: AssemblyFileVersion("1.0.3.0")]
namespace Deck
{
    internal sealed class Guard
    {
        internal static string LockName {get{return @"Local\"+Store.Key;}}
        internal static Process Start()
        {
            string nonce=Guid.NewGuid().ToString("N");
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,LockName+nonce))
            using(var parent=Process.GetCurrentProcess())
            {
                var pi=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                    (LaunchScope.Preview?"--demo ":"")+"--watch "+parent.Id+" "+parent.StartTime.ToFileTimeUtc()+" "+nonce){UseShellExecute=false,CreateNoWindow=true};
                var guard=Process.Start(pi);
                if(!ready.WaitOne(5000) || guard.HasExited)
                {
                    guard.Dispose();
                    throw new IOException("恢复助手未能启动，本次未收纳图标。");
                }
                return guard;
            }
        }
        internal static int Watch(string[] args)
        {
            try
            {
                if(args.Length!=4) return 2;
                using(var p=Process.GetProcessById(Int32.Parse(args[1])))
                {
                    if(p.StartTime.ToFileTimeUtc()!=Int64.Parse(args[2]) || !Store.Same(p.MainModule.FileName,Assembly.GetExecutingAssembly().Location)) return 3;
                    using(var ev=EventWaitHandle.OpenExisting(LockName+Guid.ParseExact(args[3],"N").ToString("N"))) ev.Set();
                    p.WaitForExit();
                }
                using(var locked=new Mutex(false,LockName))
                {
                    try {if(!locked.WaitOne(3000)) return 0;}catch(AbandonedMutexException){}
                    try
                    {
                        if(File.Exists(Store.Journal)||Deployment.NeedsRecovery)
                        {
                            Store.Prepare();
                            try{Deployment.ReleaseIcons();}finally{Store.Recover();}
                        }
                    }
                    finally{locked.ReleaseMutex();}
                }
                return 0;
            }catch{return 4;}
        }
    }

    internal sealed class Session : IDisposable
    {
        internal readonly Lease Lease=new Lease();
        internal Deployment Setup;
        Process guardian;
        internal bool Demo=true; internal bool IsHidden {get{return Lease.Active;}}
        internal System.Collections.Generic.List<Entry> Entries;
        internal string Warning;
        internal Session(bool samples=false)
        {
            Store.Prepare();
            try{Deployment.ReleaseIcons();}finally{Store.Recover();}
            Demo=Profile.Exists?Profile.HasDemo():samples;
            if(!Demo){Entries=new System.Collections.Generic.List<Entry>();return;}
            Store.Seed();
            var all=Store.Scan(true);
            Entries=Choices.Selected(true,all);
            if(Entries.Count==0)Entries=all;
        }
        internal bool Quiet,JustDeployed;
        internal void Begin(bool normal=true,string recoveryIssue=null)
        {
            try
            {
                bool hide=Profile.Load(this); guardian=Guard.Start();
                CanHide=true;
                if(recoveryIssue!=null){Warning=recoveryIssue;return;}
                bool first=Login.FirstLaunch(normal&&!Demo&&!Quiet);
                if(Deployment.Exists)Deployment.Begin(this,null,true,hide);
                else if(first)
                {
                    Deployment.Begin(this,new Library(),false,hide);
                    JustDeployed=true;
                }
                else if(hide)Lease.Apply(Demo,Entries);
                if(!Quiet&&!LaunchScope.Preview)
                {
                    try
                    {
                        Login.Reconcile();
                        if(Setup!=null)Login.AfterDeployment();
                    }
                    catch(Exception ex){Warning="未能更新开机自启动。请在右键菜单重试。\n"+ex.Message;}
                }
            }
            catch(Exception ex){Warning=ex.Message;}
        }
        internal bool CanHide;
        internal bool LostGuard()
        {
            if(!CanHide || guardian==null || !guardian.HasExited)return false;
            CanHide=false;
            try{Deployment.ReleaseIcons();}finally{Lease.Restore();}
            return true;
        }
        internal void SaveGroups()
        {
            if(Setup==null)Choices.Save(Demo,Entries);
            else Setup.Save(Entries);
        }
        internal void Change(bool demo,System.Collections.Generic.List<Entry> next,bool hide)
        {
            if(next.Count==0 && (demo||hide))throw new InvalidOperationException("请至少选一个文件夹。");
            if(Setup!=null)
            {
                if(demo||hide)throw new IOException("请先一键复原，再切换体验区或使用目录隐藏。");
                Setup.Save(next);Entries=next;return;
            }
            if(hide && (LostGuard() || !CanHide))throw new IOException("恢复助手未启动，请重新打开简桌。");
            // Always restore the previous group before beginning a different one.
            Lease.Restore();
            if(hide) Lease.Apply(demo,next);
            Entries=next;Demo=demo;
            Choices.Save(Demo,Entries);Profile.Save(Demo,Entries,hide);
        }
        public void Dispose()
        {
            try{Deployment.ReleaseIcons();Deployment.UsingDock=false;}
            finally{Lease.Dispose();if(guardian!=null){guardian.Dispose();guardian=null;}}
        }
    }

    internal static class Program
    {
        static bool Take(Mutex mutex,int ms)
        {
            try{return mutex.WaitOne(ms);}catch(AbandonedMutexException){return true;}
        }
        static void WaitForDesktop()
        {
            if(LaunchScope.Isolated)return;
            // Explorer can start a login shortcut before its desktop view is ready.
            for(int i=0;i<40;i++)
            {
                try{if(Directory.Exists(Store.Root(false))){var hidden=DesktopIcons.Hidden;return;}}
                catch(InvalidOperationException){}
                Thread.Sleep(500);
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            if(args.Length>0&&args[0]=="--demo")
            {
                LaunchScope.Preview=true;
                var rest=new string[args.Length-1];Array.Copy(args,1,rest,0,rest.Length);args=rest;
            }
            if(args.Length>0 && args[0]=="--watch")return Guard.Watch(args);
            bool quit=args.Length==1 && args[0]=="--exit";bool recover=args.Length==1 && args[0]=="--restore";
            bool samples=LaunchScope.Preview;
            bool login=args.Length==1 && args[0]=="--startup";
            bool setup=args.Length==1 && args[0]=="--setup";
            if(args.Length>0 && !recover && !quit && !login && !setup)return 2;
            using(var instance=new Mutex(false,Guard.LockName))
            {
                int attempts=0;
                while(!Take(instance,attempts==0?0:100))
                {
                    if(login)return 0;
                    try
                    {
                        using(var e=EventWaitHandle.OpenExisting(Guard.LockName+(quit?".quit":recover?".restore":setup?".setup":".show")))e.Set();
                        return 0;
                    }
                    catch(WaitHandleCannotBeOpenedException){if(++attempts>50)return 3;}
                }
                try
                {
                    if(quit)return 0;
                    if(login&&!Directory.Exists(Store.Data))return 0;
                    Store.Prepare();
                    if(login)WaitForDesktop();
                    if(recover)
                    {
                        try{Login.Undo(Deployment.UndoOffline,true);}
                        finally{try{Deployment.ReleaseIcons();}finally{Store.Recover();}}
                        return 0;
                    }
                    string recoveryIssue=null;
                    try
                    {
                        if(Login.UndoPending)Login.Undo(Deployment.UndoOffline);
                        if(login&&Login.Read()!="on")return 0;
                    }
                    catch(Exception ex)
                    {
                        try{Deployment.ReleaseIcons();}finally{Store.Recover();}
                        if(login)return 1;
                        recoveryIssue="已暂停自动部署。请在右键菜单复原或重新设置开机自启动。\n"+ex.Message;
                    }
                    using(var quitEvent=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".quit")) using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".show"))
                    using(var restore=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".restore"))
                    using(var setupEvent=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".setup"))
                    using(var session=new Session(samples))
                    {
                        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                        session.Quiet=login;
                        session.Begin(!login&&!samples&&!setup,recoveryIssue);

                        var w=new Widget(session,true); app.MainWindow=w;
                        if(setup)w.RequestSetup=true;
                        var events=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
                        events.Tick+=delegate {if(quitEvent.WaitOne(0)){w.Close();return;}if(show.WaitOne(0)) w.Summon(); if(restore.WaitOne(0))w.Restore();if(setupEvent.WaitOne(0))w.ShowSetup();w.CheckDesktop();};
                        events.Start();
                        app.SessionEnding+=delegate {try{session.Dispose();}catch{}};
                        app.DispatcherUnhandledException+=delegate(object sender,DispatcherUnhandledExceptionEventArgs e)
                        {
                            e.Handled=true;
                            try{session.Dispose();}catch{}
                            if(!login)MessageBox.Show("简桌已停止本次收纳。\n"+e.Exception.Message,"简桌",MessageBoxButton.OK,MessageBoxImage.Warning);
                            app.Shutdown(1);
                        };
                        int code=app.Run(w);
                        events.Stop();
                        return code;
                    }
                }
                catch(Exception ex)
                {
                    if(!login)MessageBox.Show(ex.Message+"\n\n请保留本地数据目录，再次启动可重试还原。","简桌",MessageBoxButton.OK,MessageBoxImage.Warning);
                    return 1;
                }
                finally{instance.ReleaseMutex();}
            }
        }
    }
}
