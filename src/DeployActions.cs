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
        static string Welcome {get{return Path.Combine(Store.Data,"部署提示.txt");}}
        void OfferSetup()
        {
            if(RequestSetup||(!session.Demo&&!SetupActive&&!File.Exists(Welcome)&&session.Warning==null))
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
                view.Closed+=delegate{
                    setupWindow=null;
                    if(!closing&&!File.Exists(Welcome))try{Store.Fresh(Welcome,"1");}catch(IOException){}catch(UnauthorizedAccessException){}
                };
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
                    if(undo)Deployment.Undo(session,true);
                    else Deployment.Begin(session,library,false,session.Lease.Active);
                }
                finally{RefreshSetup();}
                if(tray!=null)
                {
                    string title=undo?"简桌 · 已复原":"简桌 · 部署完成";
                    string text=undo?"已恢复原有分组、底栏和桌面图标设置。":
                        "已收纳 "+session.Entries.Count+" 个文件夹。按 Win+D 查看桌面，右击樱花可一键复原。";
                    try{tray.ShowBalloonTip(4400,title,text,Forms.ToolTipIcon.Info);}catch(InvalidOperationException){}
                }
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
