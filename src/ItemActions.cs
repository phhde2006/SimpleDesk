using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Deck
{
    internal sealed partial class Widget
    {
        Personal personal=Personal.Load();
        readonly Library library=new Library();
#if DECK_TESTS
        internal Library Book {get{return library;}}
#endif
        IEnumerable<Entry> AllItems(){return library.Combined(session.Entries);}
        internal static ProcessStartInfo FileLaunch(Entry e)
        {
            if(!e.IsFile || !e.Valid())throw new IOException("原文件已不可用。");
            return new ProcessStartInfo(e.Path){UseShellExecute=true};
        }
        DrawingImage FileGlyph(string path)
        {
            string ext=Path.GetExtension(path).ToLowerInvariant();
            string color=ui.Night?"F1CBB8":
                new[]{".jpg",".jpeg",".png",".webp",".mp4",".gif",".mov",".mkv",".mp3",".wav"}.Contains(ext)?"886C99":
                new[]{".xls",".csv",".xlsx",".ods",".zip",".7z",".rar"}.Contains(ext)?"497E72":
                new[]{".pdf",".ppt",".pptx"}.Contains(ext)?"AD6052":"53738B";
            var ink=Sakura.Stroke(color,1.65);var g=new DrawingGroup();
            using(var dc=g.Open()){
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,30,28));
                dc.DrawGeometry(Art.B("12"+color),ink,Sakura.Path("M7,2 H17 L24,9 V24 Q24,26 22,26 H7 Q5,26 5,24 V4 Q5,2 7,2 Z M17,2 V9 H24"));
                dc.DrawGeometry(null,ink,Sakura.Path("M10,14 H19 M10,19 H16"));
            }
            g.Freeze();return new DrawingImage(g);
        }
        void Configure(int focus)
        {
            if(dialog)return;
            dialog=true;
            try{
                var settings=new PersonalWindow(personal,ui,focus){Owner=this};
                if(settings.ShowDialog()==true){
                    bool pinChange=!Store.Same(personal.Favorite,settings.Result.Favorite)||!Store.Same(personal.Priority,settings.Result.Priority);
                    personal=settings.Result;personal.ApplyNames();Fan.Updated();Redraw(false);
                    if(pinChange&&Dock!=null){Dock.PreferencesChanged();RefreshLayers(true);}
                }
                if(Expanded)Activate();
            }catch(Exception ex){Warn(ex.Message);}finally{dialog=false;}
        }
        void GroupMenu(int k)
        {
            if(k<1||k>4||dialog)return;
            NewMenu();menu.Add("添加文件…",delegate{PickItems(k,false);},true);
            menu.Add("添加文件夹…",delegate{PickItems(k,true);});
            menu.Line();menu.Add("重命名此分组…",delegate{Configure(k);});
            menu.Add("更多设置…",MainMenu);menu.Show();
        }
        void SelectDestination()
        {
            NewMenu();
            for(int i=1;i<=4;i++){int k=i;menu.Add(Store.Groups[k],delegate{GroupMenu(k);});}
            menu.Show();
        }
        void PickItems(int k,bool folder)
        {
            if(dialog)return;
            dialog=true;
            try{
                if(folder){
                    var path=PersonalWindow.ChooseFolder(this,"添加到「"+Store.Groups[k]+"」");
                    if(path!=null)AddReferences(k,new[]{path});
                }else{
                    var pick=new Microsoft.Win32.OpenFileDialog{Title="添加文件到「"+Store.Groups[k]+"」",Filter="所有文件 (*.*)|*.*",
                        CheckFileExists=true,Multiselect=true,DereferenceLinks=false,AddExtension=false};
                    if(pick.ShowDialog(this)==true)AddReferences(k,pick.FileNames);
                }
                if(Expanded)Activate();
            }catch(Exception ex){Warn(ex.Message);}finally{dialog=false;}
        }
        internal void Regroup(Entry e,int k)
        {
            if(k<1||k>4)throw new ArgumentOutOfRangeException("k");
            if(e.Linked)library.Regroup(e,k);
            else{e.Group=k;Choices.Save(session.Demo,session.Entries);}
            Redraw(false);
        }
        internal void AddReferences(int k,string[] paths)
        {
            Safe(delegate{
                var indexed=paths.Select(LocalRecord.Normalize).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var chosen=session.Entries.Where(item=>indexed.Contains(item.Path,StringComparer.OrdinalIgnoreCase)).ToArray();
                if(chosen.Any(item=>!item.Valid()))throw new IOException("原目录已更改，请先到“管理文件夹”重新确认。");
                int n=library.Add(indexed.Except(chosen.Select(item=>item.Path),StringComparer.OrdinalIgnoreCase),k,session.Entries);
                if(chosen.Length>0){
                    foreach(var item in chosen)item.Group=k;
                    Choices.Save(session.Demo,session.Entries);
                }
                if(n==0&&chosen.Length==0)return;
                SetGroup(k);
                count.Text="已归入 "+(n+chosen.Length)+" 项";
            });
        }
        void BindDropPanel(Border target,int k)
        {
            target.AllowDrop=true;
            target.PreviewDragOver+=delegate(object s,DragEventArgs e){DropItems.Accept(e);};
            target.PreviewDrop+=delegate(object s,DragEventArgs e){DropItems.Read(e,k,AddReferences);};
        }
    }

    internal static class DropItems
    {
        // A source must never receive a Move result, including a Shift drag from Explorer.
        internal static DragDropEffects Mode(DragDropEffects allowed,bool hasPaths)
        {
            if(!hasPaths)return DragDropEffects.None;
            if((allowed&DragDropEffects.Link)!=0)return DragDropEffects.Link;
            return (allowed&DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;
        }
        internal static bool Accept(DragEventArgs e)
        {
            e.Handled=true;
            e.Effects=Mode(e.AllowedEffects,e.Data.GetDataPresent(DataFormats.FileDrop,false));
            return e.Effects!=DragDropEffects.None;
        }
        internal static void Read(DragEventArgs e,int k,Action<int,string[]> add)
        {
            if(!Accept(e))return;
            var paths=e.Data.GetData(DataFormats.FileDrop,false) as string[];
            if(paths==null||paths.Length==0){e.Effects=DragDropEffects.None;return;}
            add(k,paths);
        }
    }

    internal sealed partial class FanView
    {
        double dropUntil;
        internal bool ReceivingDrop {get{return IsOpen&&watch.Elapsed.TotalMilliseconds<dropUntil;}}
        void KeepDropOpen(){dropUntil=watch.Elapsed.TotalMilliseconds+900;}
        internal void Connect(Action<int> menu,Action<int,string[]> add)
        {
            center.AllowDrop=true;
            center.DragEnter+=delegate(object o,DragEventArgs e){
                if(DropItems.Accept(e)){if(!IsOpen)ShowFan(true,false);KeepDropOpen();}
            };
            center.DragOver+=delegate(object o,DragEventArgs e){if(DropItems.Accept(e))KeepDropOpen();};
            center.Drop+=delegate(object o,DragEventArgs e){dropUntil=0;DropItems.Read(e,1,add);};
            for(int i=0;i<buttons.Length;i++){
                int k=i;
                var b=buttons[k];b.AllowDrop=true;
                b.MouseRightButtonUp+=delegate(object sender,MouseButtonEventArgs e){e.Handled=true;menu(k+1);};
                b.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.Key==Key.Apps || (e.Key==Key.F10&&Keyboard.Modifiers==ModifierKeys.Shift)){menu(k+1);e.Handled=true;}
                };
                b.DragOver+=delegate(object o,DragEventArgs e){if(DropItems.Accept(e)){KeepDropOpen();FocusFace(k);}};
                b.DragLeave+=delegate{if(hot==k)FocusFace(-1);};
                b.Drop+=delegate(object o,DragEventArgs e){dropUntil=0;FocusFace(-1);DropItems.Read(e,k+1,add);};
            }
        }
    }
}
