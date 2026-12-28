using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using Forms=System.Windows.Forms;

namespace Deck
{
    internal sealed class PersonalWindow:Window
    {
        readonly UI ui;
        internal readonly Personal Result;
        readonly TextBox[] edits=new TextBox[4];
        readonly CheckBox copy;
        readonly TextBlock[] names=new TextBlock[3];
        readonly Button[] clears=new Button[3];
        readonly StackPanel body=new StackPanel();
        readonly TextBlock error;
        internal PersonalWindow(Personal current,UI theme,int focus)
        {
            ui=theme;Result=current.Copy();
            Title="分组与入口";FontFamily=UI.Font;Width=Math.Min(584,SystemParameters.WorkArea.Width-12);
            Height=Math.Min(536,SystemParameters.WorkArea.Height-12);WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowStyle=WindowStyle.None;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
            var card=ui.Surface(Width-44,Height-44,22);card.Margin=new Thickness(22);Content=card;
            var stack=new DockPanel{Margin=new Thickness(23,17,23,19)};card.Child=stack;
            var head=new DockPanel{Height=34};DockPanel.SetDock(head,Dock.Top);
            var close=ui.Glyph(Art.Close,"关闭",Close,29);DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
            var title=ui.Label(Title,20,ui.Ink,true);title.MouseLeftButtonDown+=delegate{DragMove();};head.Children.Add(title);stack.Children.Add(head);
            var bottom=new DockPanel{Margin=new Thickness(0,10,0,0),Height=38};DockPanel.SetDock(bottom,Dock.Bottom);
            var save=ui.TextButton("保存",Save,true);save.Width=80;DockPanel.SetDock(save,Dock.Right);bottom.Children.Add(save);
            var cancel=ui.TextButton("取消",Close);cancel.Margin=new Thickness(0,0,8,0);DockPanel.SetDock(cancel,Dock.Right);bottom.Children.Add(cancel);
            error=ui.Label("",12.5,ui.Accent);error.TextWrapping=TextWrapping.Wrap;bottom.Children.Add(error);
            stack.Children.Add(bottom);
            stack.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            var line=new DockPanel{Margin=new Thickness(0,11,0,6)};
            var reset=ui.ActionButton(ui.Label("恢复默认名称",13,ui.Accent,true),"恢复默认名称",delegate{for(int k=0;k<4;k++)edits[k].Text=Store.Defaults[k+1];});
            DockPanel.SetDock(reset,Dock.Right);reset.Height=24;line.Children.Add(reset);
            line.Children.Add(ui.Label("扇区名称",14,ui.Ink,true));body.Children.Add(line);
            var boxes=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=4};
            for(int i=0;i<4;i++){
                var row=new DockPanel{Margin=new Thickness(9,0,8,0)};
                row.Children.Add(new Border{Width=10,Height=10,CornerRadius=new CornerRadius(5),Background=Sakura.Plates[i],Margin=new Thickness(0,0,8,0)});
                var t=edits[i]=new TextBox{FontSize=15,FontFamily=UI.Font,VerticalContentAlignment=VerticalAlignment.Center,
                    Background=Brushes.Transparent,BorderThickness=new Thickness(0),CaretBrush=ui.Ink,Foreground=ui.Ink,Text=Result.Labels[i+1],Padding=new Thickness(0),MaxLength=32};
                AutomationProperties.SetName(t,"扇区 "+(i+1)+" 名称");row.Children.Add(t);
                var cell=ui.Card(10,ui.Subtle,row);cell.Height=36;cell.Margin=new Thickness(0,0,i==3?0:6,0);boxes.Children.Add(cell);
            }
            body.Children.Add(boxes);Hint("最多 16 个字符，短名称在扇面上更清晰。改名保留原有内容。");
            Section("底部应用栏");
            Location(0,"常用文件夹","留空时自动显示桌面快捷方式");
            if(Deployment.UsingDock)Hint("部署期间使用快捷方式面板，常用文件夹在一键复原后生效。");
            Location(1,"优先应用","选填，选择一个 .lnk 快捷方式");
            Hint("底栏图标可拖动排序。右击默认入口可移除，右击樱花可加回。");
            Section("右键打开方式");
            Location(2,"打开程序","选填，指定编辑器或其他程序");
            var suggestions=new WrapPanel{Margin=new Thickness(0,1,0,2)};
            foreach(string path in Personal.Candidates().Take(5)){
                string item=path;
                string label=new Personal{Editor=item}.EditorName;
                var b=ui.ActionButton(ui.Label(label,13,ui.Accent,true),label,delegate{SetPath(2,item);},7);
                b.Margin=new Thickness(0,1,15,1);b.Height=25;b.ToolTip=item;suggestions.Children.Add(b);
            }
            body.Children.Add(suggestions);
            copy=ui.Check(ui.Label("复制路径再启动程序",14,ui.Ink),"复制路径再启动程序");
            copy.IsChecked=Result.CopyFirst;copy.Margin=new Thickness(0,5,0,0);body.Children.Add(copy);
            Hint("默认把原路径作为一个参数传给程序。程序不支持路径参数时可勾选此项。");
            RefreshNames();
            PreviewKeyDown+=delegate(object o,KeyEventArgs e){
                if(e.Key==Key.Escape){Close();e.Handled=true;}
                if(e.Key==Key.Enter&&e.OriginalSource is TextBox){Save();e.Handled=true;}
            };
            if(focus>0&&focus<=4)Loaded+=delegate{edits[focus-1].Focus();edits[focus-1].SelectAll();};
        }
        void Section(string title)
        {
            var t=ui.Label(title,14,ui.Ink,true);t.Margin=new Thickness(0,14,0,5);body.Children.Add(t);
        }
        void Hint(string title)
        {
            var t=ui.Label(title,12.7,ui.Muted);t.Margin=new Thickness(0,6,0,0);t.TextWrapping=TextWrapping.Wrap;body.Children.Add(t);
        }
        void Location(int k,string title,string placeholder)
        {
            var row=new DockPanel{Height=38,Margin=new Thickness(0,1,0,1)};
            var tag=ui.Label(title,14);tag.Width=91;row.Children.Add(tag);
            var choose=ui.TextButton("选择…",delegate{Pick(k);});choose.Height=31;choose.Width=77;
            AutomationProperties.SetName(choose,"选择"+title);DockPanel.SetDock(choose,Dock.Right);row.Children.Add(choose);
            var clear=clears[k]=ui.Glyph(Art.Close,"清除"+title,delegate{SetPath(k,"");},25);
            clear.Margin=new Thickness(4,0,6,0);DockPanel.SetDock(clear,Dock.Right);row.Children.Add(clear);
            var name=names[k]=ui.Label("",13.5,ui.Muted);name.Tag=placeholder;row.Children.Add(name);body.Children.Add(row);
        }
        void RefreshNames()
        {
            string[] paths={Result.Favorite,Result.Priority,Result.Editor};
            for(int i=0;i<3;i++)
            {
                bool set=paths[i].Length>0;
                names[i].Text=set?LocalRecord.Title(paths[i]):(string)names[i].Tag;names[i].Foreground=set?ui.Ink:ui.Muted;
                names[i].ToolTip=set?paths[i]:null;clears[i].Visibility=set?Visibility.Visible:Visibility.Hidden;
            }
            copy.IsEnabled=Result.Editor!="";copy.Opacity=copy.IsEnabled?1:.6;
        }
        void SetPath(int k,string path)
        {
            if(k==0)Result.Favorite=path;
            else if(k==1)Result.Priority=path;
            else{Result.Editor=path;copy.IsChecked=false;}
            RefreshNames();
        }
        sealed class NativeOwner:Forms.IWin32Window
        {
            public IntPtr Handle{get;private set;}
            internal NativeOwner(Window window){Handle=new WindowInteropHelper(window).Handle;}
        }
        internal static string ChooseFolder(Window owner,string prompt)
        {
            using(var dlg=new Forms.FolderBrowserDialog{Description=prompt,ShowNewFolderButton=false})
                return dlg.ShowDialog(new NativeOwner(owner))==Forms.DialogResult.OK?dlg.SelectedPath:null;
        }
        void Pick(int k)
        {
            try{
                string path=null;
                if(k==0)path=ChooseFolder(this,"选择底栏的常用文件夹");
                else{
                    var dialog=k==1?DesktopLinks.Picker("选择优先应用的快捷方式"):
                        new Microsoft.Win32.OpenFileDialog{Title="选择打开文件或文件夹的程序",
                            Filter="应用程序 (*.exe)|*.exe",CheckFileExists=true,DereferenceLinks=true};
                    if(dialog.ShowDialog(this)==true)path=dialog.FileName;
                }
                if(!String.IsNullOrEmpty(path)){
                    if(k==1)
                    {
                        var choice=UserPins.Inspect(path);
                        if(choice.Pin==null)throw new IOException(choice.Issue+"。");
                        if(choice.Pin.Explorer)throw new IOException("请选择资源管理器以外的应用快捷方式。");
                        if(choice.Issue!=null && new UserPinWindow(ui,"优先应用目标待确认",
                            "保留后，目标恢复可用时仍可通过原快捷方式启动。",new System.Collections.Generic.List<UserPins.Choice>{choice},true)
                            {Owner=this}.ShowDialog()!=true)return;
                    }
                    SetPath(k,LocalRecord.Normalize(path));error.Text="";
                }
            }catch(Exception ex){error.Text=ex.Message;}
        }
        void Save()
        {
            try{
                for(int i=0;i<4;i++)Result.Labels[i+1]=edits[i].Text;
                Result.CopyFirst=Result.Editor!="" && copy.IsChecked==true;
                Result.Save();DialogResult=true;
            }catch(Exception ex){error.Text=ex.Message;}
        }
    }
}
