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
                if(!active)session.EnsureWritable();
                int folders=active?(session.Setup==null?-1:session.Setup.Added(session.Entries)):
                    Deployment.Collect(session,library).Count;
                int links=active?0:DesktopLinks.Read(DesktopLinks.Desktop,DesktopLinks.Shared).Count;
                bool hidden=session.Setup!=null?session.Setup.OriginallyHidden:!active&&Deployment.Hidden;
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
                    if(undo){UndoLayout(false,false);if(session.Blocked){Warn(session.Warning);return;}}
                    else
                    {
                        session.Warning=null;
                        Deployment.Begin(session,library,false,session.Lease.Active);
                        try{Login.AfterDeployment();}
                        catch(Exception ex){throw new IOException("桌面已部署，开机自启动设置失败。可在右键菜单重试。",ex);}
                    }
                }
                finally{if(!undo)RefreshSetup();}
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
                if(enable&&LoginLink.DisabledByWindows)
                {
                    Warn("已创建登录快捷方式。Windows 仍禁用了自启动，请在系统设置的“应用 → 启动”中开启简桌。");
                    return;
                }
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
