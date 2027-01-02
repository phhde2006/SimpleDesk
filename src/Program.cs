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
[assembly: AssemblyInformationalVersion("1.0.8")]
// csc.exe does not infer the target from the installed runtime. Let Windows choose modern TLS.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyDescription("Windows 桌面旋展目录与应用栏，保留项目原路径")]
[assembly: AssemblyVersion("1.0.8.0")]
[assembly: AssemblyFileVersion("1.0.8.0")]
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
                    // A scanner can still hold the journal when the parent exits.
                    // Yield the instance lock between attempts so a new owner can
                    // take over recovery before applying its own layout.
                    for(int attempt=0;;attempt++)
                    {
                        try {if(!locked.WaitOne(attempt==0?3000:0))return 0;}catch(AbandonedMutexException){}
                        try
                        {
                            if(Deployment.NeedsRecovery||ManualFiles.Exists(Store.Journal))
                            {
                                Store.Prepare();
                                try{Deployment.ReleaseIcons();}finally{Store.Recover();}
                            }
                            return 0;
                        }
                        catch(Exception error)
                        {
                            if(attempt>=5||!Session.CanRetry(error))throw;
                        }
                        finally{locked.ReleaseMutex();}
                        Thread.Sleep(250<<attempt);
                    }
                }
            }catch{return 4;}
        }
    }

    internal sealed partial class Session : IDisposable
    {
        internal readonly Lease Lease=new Lease();
        internal Deployment Setup;
        Process guardian;
        internal bool Demo; internal bool IsHidden {get{return Lease.Active;}}
        internal System.Collections.Generic.List<Entry> Entries=new System.Collections.Generic.List<Entry>();
        internal string Warning;
        readonly bool samples;
        internal bool Quiet,JustDeployed,CanHide,Blocked,Retryable,ShouldExit,OfferKeep;
        bool normalStart;
        internal Session(bool samples=false)
        {
            this.samples=samples;
            Store.Prepare();
            try{PrepareLayout();}
            catch(Exception error){Pause(error,Deployment.NeedsRecovery);}
        }
        internal static void RecoverChanges()
        {
            Store.Recover();
            ManualChange.Recover();
            GroupCommit.Recover();
        }
        void PrepareLayout()
        {
            try{Deployment.ReleaseIcons();}finally{RecoverChanges();}
            Demo=Profile.Exists?Profile.HasDemo():samples;
            Entries=new System.Collections.Generic.List<Entry>();
            if(!Demo)return;
            Store.Seed();
            var all=Store.Scan(true);
            Entries=Choices.Selected(true,all);
            if(Entries.Count==0)Entries=all;
        }
        internal static bool CanRetry(Exception error)
        {
            return !LocalRecord.Damaged(error)&&(error is IOException||error is UnauthorizedAccessException||
                error is System.ComponentModel.Win32Exception||error is InvalidOperationException);
        }
        internal void Pause(Exception error,bool fromDeployment)
        {
            Blocked=true;CanHide=false;
            OfferKeep=fromDeployment&&LocalRecord.Damaged(error);
            Retryable=CanRetry(error);
            Warning=OfferKeep?"部署记录无法读取。可恢复备份后重试，或保留文件并停用部署。":
                "已暂停写入，原存档保留。请在右键菜单重新读取布局。\n"+error.Message;
        }
        internal void Begin(bool normal=true)
        {
            normalStart=normal;
            try
            {
                if(guardian==null)guardian=Guard.Start();
                if(Blocked)return;
                LoadLayout();
            }
            catch(Exception error){Pause(error,false);}
        }
        void LoadLayout()
        {
            bool deploying=false;
            try
            {
                if(Login.UndoPending)
                {
                    deploying=true;
                    Login.Undo(Deployment.UndoOffline);
                    deploying=false;
                }
                if(Quiet&&(Login.Read()!="on"||LoginLink.DisabledByWindows)){ShouldExit=true;return;}
                bool hide=Profile.Load(this);
                if(guardian==null||guardian.HasExited)throw new IOException("恢复助手未就绪，请退出并重新打开简桌。");
                CanHide=true;
                bool first=Login.FirstLaunch(normalStart&&!Demo&&!Quiet);
                deploying=true;
                if(ManualFiles.Exists(Deployment.PlanFile))Deployment.Begin(this,null,true,hide);
                else if(first)
                {
                    Deployment.Begin(this,new Library(),false,hide);
                    JustDeployed=true;
                }
                else if(hide)
                {
                    // A failed attribute lease must not prevent opening the manager.
                    try{Lease.Apply(Demo,Entries);}
                    catch(Exception ex){if(Lease.Active||File.Exists(Store.Journal))throw;Warning=ex.Message;}
                }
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
            catch(Exception error){Pause(error,deploying);}
        }
        internal void Retry()
        {
            // A dead helper cannot protect a new deployment. Finish only the
            // interrupted restoration and leave hiding disabled until restart.
            if(guardRestorePending){RestoreAfterGuardLoss();return;}
            if(!Blocked&&!ManualChange.Pending&&!GroupCommit.Pending)return;
            try
            {
                if(Lease.Active)Lease.Restore();
                Deployment.End(this,false);
                Warning=null;Blocked=false;Retryable=false;OfferKeep=false;CanHide=false;
                PrepareLayout();
                Begin(normalStart);
            }
            catch(Exception error){Pause(error,Deployment.NeedsRecovery);}
        }
        internal void Restored()
        {
            guardRestorePending=false;
            Warning=null;OfferKeep=false;Blocked=false;Retryable=false;
            CanHide=guardian!=null&&!guardian.HasExited;
            if(Setup==null&&!Lease.Active)
            {
                try{PrepareLayout();Profile.Load(this);}
                catch(Exception error){Pause(error,false);}
            }
        }
        internal bool GuardRestorePending {get{return guardRestorePending;}}
        bool guardRestorePending;
        void RestoreAfterGuardLoss()
        {
            try
            {
                try{Deployment.ReleaseIcons();}finally{Lease.Restore();}
                guardRestorePending=false;
                Blocked=Retryable=OfferKeep=false;
                Warning=null;
            }
            catch(Exception error)
            {
                guardRestorePending=true;
                Pause(error,Deployment.NeedsRecovery);
            }
        }
        internal bool LostGuard()
        {
            if(!CanHide || guardian==null || !guardian.HasExited)return false;
            CanHide=false;
            RestoreAfterGuardLoss();
            return true;
        }
        internal void Change(bool demo,System.Collections.Generic.List<Entry> next,bool hide)
        {
            EnsureWritable();
            if(next.Count==0 && (demo||hide))throw new InvalidOperationException("请至少选一个文件夹。");
            if(Setup!=null)
            {
                if(demo||hide)throw new IOException("请先一键复原，再切换体验区或使用目录隐藏。");
                Setup.Save(next);Entries=next;return;
            }
            if(hide && (LostGuard() || !CanHide))throw new IOException("恢复助手未启动，请重新打开简桌。");
            ManualChange.Commit(this,demo,next,hide);
        }
        public void Dispose()
        {
            try{if(!Blocked||guardRestorePending)Deployment.ReleaseIcons();Deployment.UsingDock=false;}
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
#if DECK_PREVIEW_ONLY
            // Even a double click with no arguments must use the isolated demo.
            LaunchScope.Preview=true;
#endif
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
                    if(login)
                    {
                        try{using(var e=EventWaitHandle.OpenExisting(Guard.LockName+".retry"))e.Set();}
                        catch(WaitHandleCannotBeOpenedException){}
                        return 0;
                    }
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
                        try
                        {
                            Session.RecoverChanges();
                            Login.Undo(Deployment.UndoOffline,true);
                        }
                        catch(Exception ex)
                        {
                            if(!LocalRecord.Damaged(ex))throw;
                            throw new IOException("记录异常，已保留文件。请正常打开简桌，在右键菜单核对后选择保留文件并停用部署。",ex);
                        }
                        finally{try{Deployment.ReleaseIcons();}finally{Store.Recover();}}
                        return 0;
                    }
                    using(var quitEvent=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".quit")) using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".show"))
                    using(var restore=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".restore"))
                    using(var setupEvent=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".setup"))
                    using(var retryEvent=new EventWaitHandle(false,EventResetMode.AutoReset,Guard.LockName+".retry"))
                    using(var session=new Session(samples))
                    {
                        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                        session.Quiet=login;
                        session.Begin(!login&&!samples&&!setup);
                        if(session.ShouldExit)return 0;

                        var w=new Widget(session,true); app.MainWindow=w;
                        if(setup)w.RequestSetup=true;
                        var events=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
                        events.Tick+=delegate {if(quitEvent.WaitOne(0)){w.Close();return;}if(retryEvent.WaitOne(0))w.RequestRetry();if(show.WaitOne(0)) w.Summon(); if(restore.WaitOne(0))w.Restore();if(setupEvent.WaitOne(0))w.ShowSetup();w.CheckDesktop();};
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
