using System;
using System.IO;
using System.Windows;
using Forms=System.Windows.Forms;

namespace Deck
{
    internal sealed partial class Widget
    {
        // Reuse the desktop dispatcher. One launch has one guard and at most
        // six automatic retries, even if a record remains locked indefinitely.
        static readonly int[] Backoff={500,1000,2000,4000,8000,15000};
        int retryCount;
        DateTime retryAt;
        bool prompted,retryRequested,retrying;
        bool retryUndo,retryDisarm,retryKeep;
        bool DockReadFailed {get{return UserPins.ReadFailed||Dock!=null&&Dock.Order.ReadFailed;}}
        bool ReadIssue {get{return session.Blocked||DockReadFailed||library.Locked||personal.Locked;}}
        bool CanRetry {get{return session.Retryable||DockReadFailed||library.Locked||personal.Locked;}}
        string IssueText
        {
            get
            {
                if(session.Blocked)return session.Warning;
                if(UserPins.ReadFailed)return "自选入口暂时无法读取，已保留原存档。可在右键菜单重新读取布局。";
                if(DockReadFailed)return "底栏顺序暂时无法读取，已保留原存档。可在右键菜单重新读取布局。";
                return "部分收藏或设置暂时无法读取，已保留原件。可在右键菜单重新读取布局。";
            }
        }
        void ReadStatus()
        {
            if(tray==null)return;
#if DECK_PREVIEW_ONLY
            tray.Text=ReadIssue?"简桌体验版 · 读取未完成，右击重试":"简桌体验版 · 右击可退出";
#else
            tray.Text=ReadIssue?"简桌 · 读取未完成，右击重试":"简桌 · 单击展开，右击设置";
#endif
            if(!ReadIssue){retryCount=0;prompted=false;retryRequested=false;return;}
            if(!prompted){retryAt=DateTime.UtcNow.AddMilliseconds(Backoff[0]);prompted=true;}
        }
        internal void RequestRetry(){if(ReadIssue)retryRequested=true;}
        void PollReads()
        {
            if(retrying)return;
            if(!ReadIssue){if(prompted)ReadStatus();return;}
            if(!prompted)ReadStatus();
            if(!retryRequested&&(!CanRetry||retryCount>=Backoff.Length||DateTime.UtcNow<retryAt))return;
            if(!retryRequested)retryCount++;
            retryRequested=false;
            RetryReads(false);
            if(!ReadIssue||closing)return;
            if(!CanRetry||retryCount>=Backoff.Length)
            {
                if(tray!=null)tray.ShowBalloonTip(5500,"简桌 · 读取未完成",IssueText,Forms.ToolTipIcon.Warning);
                return;
            }
            retryAt=DateTime.UtcNow.AddMilliseconds(Backoff[retryCount]);
        }
        void RetryReads(bool report)
        {
            if(retrying||closing)return;
            retrying=true;
            try
            {
                bool reload=session.Blocked||ManualChange.Pending||GroupCommit.Pending;
                if(retryUndo)UndoLayout(retryDisarm,retryKeep);
                else if(reload)session.Retry();
                if(session.ShouldExit){Close();return;}
                if(reload||library.Locked)library=new Library();
                if(reload||personal.Locked){personal=Personal.Load();personal.ApplyNames();Fan.Updated();}
                if(reload||!DockReadFailed)RefreshSetup();
                else RefreshLayers(true);
                ReadStatus();
                if(report&&ReadIssue)Warn(IssueText);
                else if(report&&tray!=null)tray.ShowBalloonTip(2500,"简桌","已重新读取布局和自选入口。",Forms.ToolTipIcon.Info);
            }
            catch(Exception ex){if(report)Warn(ex.Message);else session.Warning=ex.Message;}
            finally{retrying=false;}
        }
        void UndoLayout(bool disarm,bool keep)
        {
            try
            {
                // If even the intent file is busy, remember the requested operation
                // in this instance. An unlock must retry undo, not resume deployment.
                retryUndo=true;retryDisarm|=disarm;retryKeep|=keep;
                disarm=retryDisarm;keep=retryKeep;
                GroupCommit.Recover();
                ManualChange.Recover();
                if(disarm||keep)session.Lease.Restore();
                Login.Undo(delegate{Deployment.Undo(session,!disarm);},disarm,keep);
                retryUndo=false;retryDisarm=false;retryKeep=false;
                Deployment.End(session,false);
                session.Restored();
            }
            catch(Exception ex)
            {
                session.Pause(ex,true);
                ReadStatus();
                throw new IOException(session.Warning,ex);
            }
            finally{RefreshSetup();ReadStatus();}
        }
        void OfferKeepFiles()
        {
            bool previous=dialog;dialog=true;
            try
            {
                string text="确认停用部署和开机自启动？\n\n所有快捷方式和文件夹都会保留，部署记录将备份到本地数据目录。"+
                    "如果无法确认原来的图标状态，请在桌面右键菜单的“查看”中核对“显示桌面图标”。";
                if(MessageBox.Show(this,text,"保留文件并停用部署",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                UndoLayout(true,true);
                Warn("已停用部署和开机自启动，快捷方式与文件夹保留在原处。"+
                    (Deployment.IconUnknown?"请核对 Windows 的“显示桌面图标”。":""));
            }
            catch(Exception ex){Warn(ex.Message);}
            finally{dialog=previous;}
        }
    }
}
