using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Deck
{
    // All state transitions run on the UI thread. A request's identity survives A -> B -> A.
    internal sealed class UpdateActivity
    {
        CancellationTokenSource active;
        bool requested;
        internal UpdateChannel Channel {get;private set;}
        internal bool Busy {get{return active!=null;}}
        internal UpdateActivity(){Channel=ReleaseCheck.LoadChannel();}
        internal void Select(UpdateChannel choice)
        {
            if(choice==Channel)return;
            ReleaseCheck.SaveChannel(choice);
            Channel=choice;
            var old=active;active=null;
            if(old!=null)old.Cancel();
        }
        internal CancellationTokenSource Begin(bool manual)
        {
            if(Busy){requested|=manual;return null;}
            requested=manual;
            active=new CancellationTokenSource();
            return active;
        }
        internal bool Finish(CancellationTokenSource attempt,out bool manual)
        {
            attempt.Dispose();
            manual=false;
            if(attempt!=active)return false;
            active=null;manual=requested;
            return true;
        }
    }

    internal sealed partial class Widget
    {
        readonly UpdateRecord reminders=UpdateRecord.Load();
        readonly DispatcherTimer updateTimer=new DispatcherTimer(DispatcherPriority.Background);
        readonly UpdateActivity updates=new UpdateActivity();
        bool updateBusy {get{return updates.Busy;}}
        ReleaseCheck newer;
        internal static string CheckTitle(ReleaseCheck available,bool busy)
        {
            if(busy)return "正在检查更新…";
            return available==null?"检查更新…":"发现新版 v"+available.Version+"  ›";
        }
        void StartChecks()
        {
            updateTimer.Tick+=delegate{updateTimer.Stop();RequestCheck(false);};
            ArmChecks();
        }
        void ArmChecks()
        {
            updateTimer.Stop();
            if(!live||closing||!reminders.Enabled||updateBusy)return;
            var due=reminders.Remaining(DateTime.UtcNow);
            updateTimer.Interval=due<TimeSpan.FromMinutes(1)?TimeSpan.FromMinutes(1):due;
            updateTimer.Start();
        }
        void ToggleChecks()
        {
            bool previous=reminders.Enabled;reminders.Enabled=!previous;
            try{reminders.Save();}
            catch(Exception ex){reminders.Enabled=previous;Warn("更新设置未保存。\n"+ex.Message);return;}
            if(!reminders.Enabled)SetUpdate(null);
            ArmChecks();
        }
        void SetUpdate(ReleaseCheck found)
        {
            newer=found;
            if(tray!=null)tray.Text=found==null?"简桌 · 单击展开，右击设置":"简桌 · 有新版 v"+found.Version+"，右击查看";
        }
        void SelectUpdateChannel(int option)
        {
            bool stale=updateBusy||newer!=null;
            try{updates.Select((UpdateChannel)option);}
            catch{menu.Close();Warn("更新来源未保存，请检查本地数据目录是否可写。");return;}
            if(stale)menu.Close();
            SetUpdate(null);
            ArmChecks();
        }
        internal static string VersionStatus(ReleaseCheck result)
        {
            string source=ReleaseCheck.ChannelName(result.Source);
            if(result.Version<ReleaseCheck.Current)
                return "本机 v"+ReleaseCheck.Current+" 高于"+source+"当前提供的 v"+result.Version+"。无需更新。";
            return "简桌 v"+ReleaseCheck.Current+" 已是"+source+"提供的最新正式版。";
        }
        void OpenUpdate(ReleaseCheck found)
        {
            bool before=dialog;dialog=true;
            try
            {
                string action=found.Source==UpdateChannel.Tencent?"通过浏览器从腾讯云下载此 ZIP？":"打开 GitHub 正式发布页下载？";
                var content="当前版本 v"+ReleaseCheck.Current+"，可更新至 v"+found.Version+"。\n\n"+found.Package+
                    "\n\n"+action+"\n请先退出简桌，在原目录更新，并保留“本地数据”。";
                if(MessageBox.Show(this,content,"简桌 · 发现新版本",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)==MessageBoxResult.Yes&&newer==found&&!closing)
                    Safe(delegate{using(Process.Start(new ProcessStartInfo(found.Page){UseShellExecute=true})){}});
            }
            finally{dialog=before;}
        }
        void RequestCheck(bool manual)
        {
            if(closing||!live||(!manual&&!reminders.Enabled))return;
            var now=DateTime.UtcNow;
            if(!manual&&reminders.Remaining(now)>TimeSpan.Zero){ArmChecks();return;}
            var attempt=updates.Begin(manual);
            if(attempt==null)return;
            var choice=updates.Channel;
            updateTimer.Stop();
            reminders.Last=now;
            try{reminders.Save();}catch{ /* A read-only record must never interrupt the desktop. */ }
            ThreadPool.QueueUserWorkItem(delegate{
                ReleaseCheck result=null;string error=null;
                string source=choice==UpdateChannel.Auto?"腾讯云和 GitHub":ReleaseCheck.ChannelName(choice);
                try{result=ReleaseCheck.Check(ReleaseCheck.Current,choice,attempt.Token);}
                catch(InvalidDataException ex){error="无法从"+source+"确认版本。\n"+ex.Message;}
                catch{error="无法连接"+source+"，请检查网络后重试。";}
                try{
                    if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                        FinishCheck(attempt,result,error);
                    }));
                }catch(InvalidOperationException){}
            });
        }
        void FinishCheck(CancellationTokenSource attempt,ReleaseCheck result,string error)
        {
            bool manual;
            if(!updates.Finish(attempt,out manual)||closing)return;
            ArmChecks();
            if(!manual&&!reminders.Enabled)return;
            if(error!=null){SetUpdate(null);if(manual)Warn(error);return;}
            if(!result.Newer)
            {
                SetUpdate(null);
                if(manual)Warn(VersionStatus(result));
                return;
            }
            bool announce=reminders.Announce(result);
            SetUpdate(result);
            if(manual)OpenUpdate(result);
            else if(announce&&tray!=null)
            {
                try{tray.ShowBalloonTip(7500,"简桌 v"+result.Version+" 可更新 · "+ReleaseCheck.ChannelName(result.Source),"右击桌面樱花或托盘图标，选择「发现新版」查看下载。",Forms.ToolTipIcon.Info);}
                catch(InvalidOperationException){return;}
            }
            else return;
            if(announce){reminders.Notified=result.Version;try{reminders.Save();}catch{}}
        }
        internal Menu BuildUpdateMenu()
        {
            NewMenu();
            menu.Options("更新来源（自动优先腾讯云）",new[]{"自动","腾讯云","GitHub"},(int)updates.Channel,SelectUpdateChannel);
            var found=newer;
            if(found!=null)menu.Add("查看新版 v"+found.Version+"  ·  "+ReleaseCheck.ChannelName(found.Source),delegate{if(newer==found)OpenUpdate(found);},true);
            menu.Add(updateBusy?"正在检查更新…":"立即检查  ·  v"+ReleaseCheck.Current,delegate{RequestCheck(true);},newer==null);
            menu.Line();
            menu.Add(reminders.Enabled?"关闭每日更新提醒":"开启每日更新提醒",ToggleChecks);
            return menu;
        }
    }
}
