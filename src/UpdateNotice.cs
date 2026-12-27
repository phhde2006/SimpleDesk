using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Deck
{
    internal sealed partial class Widget
    {
        readonly UpdateRecord reminders=UpdateRecord.Load();
        readonly DispatcherTimer updateTimer=new DispatcherTimer(DispatcherPriority.Background);
        bool updateBusy,manualCheck;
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
        void OpenUpdate(ReleaseCheck found)
        {
            bool before=dialog;dialog=true;
            try
            {
                var content="当前版本 v"+ReleaseCheck.Current+"，可更新至 v"+found.Version+"。\n\n"+found.Package+
                    "\n\n打开 GitHub 正式发布页下载？\n请先退出简桌，在原目录更新，并保留“本地数据”。";
                if(MessageBox.Show(this,content,"简桌 · 发现新版本",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)==MessageBoxResult.Yes)
                    Safe(delegate{using(Process.Start(new ProcessStartInfo(found.Page){UseShellExecute=true})){}});
            }
            finally{dialog=before;}
        }
        void RequestCheck(bool manual)
        {
            if(closing||!live||(!manual&&!reminders.Enabled))return;
            if(updateBusy){manualCheck|=manual;return;}
            var now=DateTime.UtcNow;
            if(!manual&&reminders.Remaining(now)>TimeSpan.Zero){ArmChecks();return;}
            updateTimer.Stop();updateBusy=true;manualCheck=manual;
            reminders.Last=now;
            try{reminders.Save();}catch{ /* A read-only record must never interrupt the desktop. */ }
            ThreadPool.QueueUserWorkItem(delegate{
                ReleaseCheck result=null;string error=null;
                try{result=ReleaseCheck.Check(ReleaseCheck.Current);}
                catch(InvalidDataException ex){error=ex.Message;}
                catch{error="无法连接 GitHub，请检查网络后重试。";}
                try{
                    if(!Dispatcher.HasShutdownStarted)Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                        FinishCheck(result,error);
                    }));
                }catch(InvalidOperationException){}
            });
        }
        void FinishCheck(ReleaseCheck result,string error)
        {
            bool manual=manualCheck;updateBusy=manualCheck=false;
            if(closing)return;
            ArmChecks();
            if(!manual&&!reminders.Enabled)return;
            if(error!=null){if(manual)Warn(error);return;}
            if(!result.Newer)
            {
                SetUpdate(null);
                if(manual)Warn("简桌 v"+ReleaseCheck.Current+"\n当前已是最新正式版。");
                return;
            }
            bool announce=reminders.Announce(result);
            SetUpdate(result);
            if(manual)OpenUpdate(result);
            else if(announce&&tray!=null)
            {
                try{tray.ShowBalloonTip(7500,"简桌 v"+result.Version+" 可更新","右击桌面樱花或托盘图标，选择「发现新版」查看下载。",Forms.ToolTipIcon.Info);}
                catch(InvalidOperationException){return;}
            }
            if(announce){reminders.Notified=result.Version;try{reminders.Save();}catch{}}
        }
        internal Menu BuildUpdateMenu()
        {
            NewMenu();
            if(newer!=null)menu.Add("查看新版 v"+newer.Version,delegate{if(newer!=null)OpenUpdate(newer);},true);
            menu.Add(updateBusy?"正在检查更新…":"立即检查  ·  v"+ReleaseCheck.Current,delegate{RequestCheck(true);},newer==null);
            menu.Line();
            menu.Add(reminders.Enabled?"关闭每日更新提醒":"开启每日更新提醒",ToggleChecks);
            return menu;
        }
    }
}
