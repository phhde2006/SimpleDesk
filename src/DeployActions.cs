using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Deck
{
    internal sealed partial class Widget
    {
        internal bool RequestSetup;
        DeployWindow setupWindow;
        bool SetupActive {get{return session.Setup!=null||Deployment.Exists||Deployment.NeedsRecovery;}}
        bool DockHidden {get{return session.Setup==null?prefs.NoDock:session.Setup.DockOff;}}
        void OfferSetup()
        {
            if(RequestSetup)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
                    if(!closing&&IsLoaded)ShowSetup();
                }));
        }
        internal void ShowSetup()
        {
            if(closing)return;
            if(setupWindow!=null){setupWindow.Activate();return;}
            if(dialog)return;
            Safe(delegate{
                bool active=SetupActive;
                int folders=active?(session.Setup==null?0:session.Setup.Added(session.Entries)):
                    Deployment.Collect(session,library).Count;
                int links=active?0:DesktopLinks.Read(DesktopLinks.Desktop,DesktopLinks.Shared).Count;
                bool hidden=session.Setup!=null?session.Setup.OriginallyHidden:!Deployment.NeedsRecovery&&Deployment.Hidden;
                var view=new DeployWindow(ui,active,folders,links,hidden,delegate{ApplySetup(active);}){Owner=this};
                view.Closed+=delegate{setupWindow=null;};
                setupWindow=view;
                try{view.Show();view.Activate();}
                catch{setupWindow=null;throw;}
            });
        }
        void ApplySetup(bool undo)
        {
            Safe(delegate{
                if(undo!=SetupActive)throw new IOException("部署状态已变化，请重新打开菜单。");
                try
                {
                    if(undo)Login.Undo(delegate{Deployment.Undo(session,true);});
                    else
                    {
                        session.Warning=null;
                        Deployment.Begin(session,library,false,session.Lease.Active);
                        try{Login.AfterDeployment();}
                        catch(Exception ex){throw new IOException("桌面已部署，开机自启动设置失败。可在右键菜单重试。",ex);}
                    }
                }
                finally{RefreshSetup();}
                if(tray!=null)
                {
                    string title=undo?"简桌 · 已复原":session.Warning==null?"简桌 · 部署完成":"简桌 · 部分完成";
                    string text=undo?"已恢复原有分组、底栏和桌面图标设置，并关闭开机自启动。":
                        "已收纳 "+session.Entries.Count+" 个文件夹。按 Win+D 查看桌面，右击樱花可一键复原。";
                    try{tray.ShowBalloonTip(4400,title,!undo&&session.Warning!=null?session.Warning:text,Forms.ToolTipIcon.Info);}catch(InvalidOperationException){}
                }
            });
        }
        void ChangeLogin(bool enable)
        {
            Safe(delegate{
                Login.Set(enable);
                if(tray!=null)tray.ShowBalloonTip(3500,"简桌",enable?
                    "已开启开机自启动，下次登录自动恢复本次布局。":"已关闭开机自启动，桌面布局和快捷方式仍会保存。",Forms.ToolTipIcon.Info);
            });
        }
        void RefreshSetup()
        {
            if(setupWindow!=null)setupWindow.Close();
            Collapse();Redraw(false);
            if(Dock!=null){Dock.PreferencesChanged();RefreshLayers(true);}
        }
    }
}
