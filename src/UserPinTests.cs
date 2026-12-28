#if DECK_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Deck
{
    internal static partial class Tests
    {
        static string PinSample(string folder,string name,string argument,string target=null,string start=null)
        {
            string path=Path.Combine(folder,name+".lnk");
            object shell=null,link=null;
            try
            {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
                link.GetType().InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target??typeof(Tests).Assembly.Location});
                link.GetType().InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{argument});
                if(start!=null)link.GetType().InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{start});
                link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
                return path;
            }
            finally{if(link!=null)Marshal.ReleaseComObject(link);if(shell!=null)Marshal.ReleaseComObject(shell);}
        }

        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern int SHParseDisplayName(string item,IntPtr context,out IntPtr pidl,uint flags,out uint attributes);
        static string NamespacePin(string folder)
        {
            string path=Path.Combine(folder,"此电脑.lnk");
            var obj=Pins.NewShellLink();IntPtr id=IntPtr.Zero;
            try
            {
                uint attributes;
                Marshal.ThrowExceptionForHR(SHParseDisplayName("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",IntPtr.Zero,out id,0,out attributes));
                ((Pins.IShellLinkW)obj).SetIDList(id);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)obj).Save(path,true);
                return path;
            }
            finally{if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);Marshal.ReleaseComObject(obj);}
        }
        static string LongPin(string folder,string name,string argument)
        {
            string path=PinSample(folder,name,"");
            var obj=Pins.NewShellLink();
            try
            {
                var file=(System.Runtime.InteropServices.ComTypes.IPersistFile)obj;
                file.Load(path,2);((Pins.IShellLinkW)obj).SetArguments(argument);file.Save(path,true);
                return path;
            }
            finally{Marshal.ReleaseComObject(obj);}
        }
        static void PinIdentityChecks(string folder,string file)
        {
            if(!LaunchScope.Isolated || Store.Account!=Store.Home || UserPins.List().Count!=0)
                throw new IOException("Pin identities require an empty isolated test account.");
            var baseline=File.ReadAllBytes(file);
            string good=PinSample(folder,"可用","--sample"),bad=Path.Combine(folder,"文本.lnk"),empty=Path.Combine(folder,"空文件.lnk");
            File.WriteAllText(bad,"ordinary text");File.WriteAllBytes(empty,new byte[0]);
            string missing=PinSample(folder,"目标离线","--offline",Path.Combine(folder,"未连接.exe")),system=NamespacePin(folder);
            // This desktop-absolute parsing name is returned by GetIDList on a real
            // Windows 11 taskbar link. SHParseDisplayName cannot create it on all builds.
            var shellFolder=new Pin{Name="文件浏览测试",NamespaceTarget="::{52205FD8-5DFB-447D-801A-D0B52F2E83E1}"};
            Check(shellFolder.Explorer&&shellFolder.Equivalent(new Pin{Target=Pin.Shell})&&
                !Pins.Shortcut(system,false).Explorer,"recognize the taskbar Explorer shell object without merging other virtual folders");
            try
            {
                var salt=Encoding.UTF8.GetBytes(Store.Key+".apps");
                File.WriteAllBytes(file,ProtectedData.Protect(Encoding.UTF8.GetBytes(good),salt,DataProtectionScope.CurrentUser));
                using(var held=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None))
                    Check(!UserPins.List().Any()&&UserPins.ReadFailed,"a locked record is reported even before any usable list has been cached");
                Check(UserPins.List().SequenceEqual(new[]{good})&&!UserPins.ReadFailed,"a later successful read clears the cold-start failure flag");
                using(var held=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None))
                    Check(UserPins.List().Single()==good&&UserPins.ReadFailed,"a warm read failure keeps the cached entry and sets the retry flag");
                UserPins.Change(good,true);
                Check(!UserPins.ReadFailed,"a successful write clears the pending read error");
                var before=Fingerprint(folder);
                var mixed=UserPins.AddMany(new[]{bad,empty,missing,good},null);
                Check(mixed.Added==1&&mixed.Unavailable==2&&mixed.Offline==1&&UserPins.Saved().Single()==good &&
                    mixed.Skipped.Select(c=>c.Path).SequenceEqual(new[]{bad,empty,missing})&&mixed.Skipped.Last().Issue.Contains("离线"),
                    "reject text and empty links, identify an offline target separately and expose skipped paths");
                var kept=UserPins.AddMany(new[]{missing,system},null,choices=>choices.Count==1&&choices[0].Path==missing);
                var pc=Pins.Shortcut(system,false);
                Check(kept.Added==2&&kept.KeptOffline==1&&UserPins.Saved().SequenceEqual(new[]{good,missing,system})&&
                    pc.NamespaceTarget!=null&&pc.TargetIssue==null&&pc.StartInfo().FileName==system&&Fingerprint(folder)==before,
                    "explicitly keep an offline target in order and accept a valid non-file Shell PIDL without changing originals");
                File.WriteAllBytes(file,baseline);
                string x=Directory.CreateDirectory(Path.Combine(folder,"X")).FullName,y=Directory.CreateDirectory(Path.Combine(folder,"Y")).FullName;
                string one=PinSample(folder,"配置甲","config.json",start:x),two=PinSample(folder,"配置乙","config.json",start:y),
                    copy=PinSample(folder,"配置甲副本","config.json",start:x),fake=PinSample(folder,"File Explorer","--other");
                string prefix="--url="+new string('a',1100);
                string longA=LongPin(folder,"长参数甲",prefix+"A"),longB=LongPin(folder,"长参数乙",prefix+"B");
                var left=Pins.Shortcut(longA,false);var right=Pins.Shortcut(longB,false);
                Check(left.Arguments==prefix+"A"&&right.Arguments==prefix+"B"&&!left.Equivalent(right)&&!Pins.Shortcut(fake,false).Explorer,
                    "read the complete 1107 character arguments and verify Explorer by target, not filename");
                var distinct=UserPins.AddMany(new[]{one,two,copy,longA,longB,fake},new[]{new Pin{Target=Pin.Shell}});
                Check(distinct.Added==5&&distinct.Duplicates==1&&UserPins.Saved().SequenceEqual(new[]{one,two,longA,longB,fake}),
                    "working directories and argument tails distinguish links in a batch while exact aliases still collapse");
                File.WriteAllBytes(file,baseline);
                UserPins.AddMany(new[]{one,longA},null);
                distinct=UserPins.AddMany(new[]{two,longB,copy},null);
                Check(distinct.Added==2&&distinct.Duplicates==1&&UserPins.Saved().SequenceEqual(new[]{one,longA,two,longB}),
                    "saved working directories and argument tails remain distinct between batches");
                File.WriteAllBytes(file,baseline);
                string original=PinSample(folder,"可修改","--before"),oldCopy=PinSample(folder,"旧配置","--before"),
                    newCopy=PinSample(folder,"新配置","--after");
                UserPins.Change(original,false);
                var stale=Pins.Shortcut(original,false);
                PinSample(folder,"可修改","--after");
                Check(UserPins.AddMany(new[]{oldCopy},new[]{stale}).Added==1&&UserPins.AddMany(new[]{newCopy},new[]{stale}).Duplicates==1&&
                    UserPins.Saved().SequenceEqual(new[]{original,oldCopy})&&
                    Pins.Compose(new List<Pin>(),"",UserPins.Saved()).Where(p=>p.Manual).Select(p=>p.Arguments).SequenceEqual(new[]{"--after","--before"}),
                    "external link edits supersede stale dock snapshots, preserving distinct configurations in saved order");
                var plain=Pins.Shortcut(PinSample(folder,"默认配置",""),false);
                var custom=Pins.Shortcut(PinSample(folder,"自选位置","",start:y),false);
                var profiles=new[]{left,right,plain};
                int lookups=0;
                Func<IntPtr> firstWindow=delegate{lookups++;return new IntPtr(1001);};
                Check(right.WindowForClick(false,profiles,firstWindow)==IntPtr.Zero&&right.WindowForClick(true,profiles,firstWindow)==IntPtr.Zero&&
                    plain.WindowForClick(false,profiles,firstWindow)==IntPtr.Zero&&custom.WindowForClick(false,null,firstWindow)==IntPtr.Zero&&
                    lookups==0&&right.StartInfo().FileName==longB&&right.StartInfo().UseShellExecute,
                    "avoid switching to a different profile or working directory and invoke the exact selected link");
                Check(plain.WindowForClick(false,new[]{plain},firstWindow)==new IntPtr(1001)&&
                    plain.WindowForClick(true,new[]{plain},firstWindow)==IntPtr.Zero&&lookups==1,
                    "ordinary single-instance shortcuts may reuse a window while Shift bypasses discovery");
            }
            finally{File.WriteAllBytes(file,baseline);UserPins.List();}
        }
        static void OfflineManagerChecks(string folder,string next)
        {
            var ordered=UserPins.Saved();
            var before=Fingerprint(folder);
            int refreshed=0;
            UserPinWindow manager=null;
            try
            {
                foreach(string path in ordered)File.Move(path,path+".offline");
                Check(ordered.Count==UserPins.Limit&&UserPins.AddMany(new[]{next},null).OverLimit==1&&
                    UserPins.Saved().SequenceEqual(ordered),"offline links keep all 64 reserved slots until the user removes one");
                manager=new UserPinWindow(new UI(),delegate{refreshed++;});
                var root=(FrameworkElement)manager.Content;
                var size=new Size(manager.Width,manager.Height);
                root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
                var remove=ButtonTree(root).Where(b=>AutomationProperties.GetName(b).StartsWith("移除入口 ")).ToList();
                Check(remove.Select(b=>AutomationProperties.GetHelpText(b)).SequenceEqual(ordered)&&
                    remove.All(b=>AutomationProperties.GetItemStatus(b).Contains("离线")),
                    "the manager lists every offline path in saved order with an accessible removal control");
                remove[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));root.UpdateLayout();
                Check(refreshed==1&&UserPins.Saved().SequenceEqual(ordered.Where((p,i)=>i!=1))&&File.Exists(ordered[1]+".offline")&&
                    UserPins.AddMany(new[]{next},null).Added==1,"one explicit removal refreshes the dock once and releases exactly one slot");
            }
            finally
            {
                if(manager!=null)manager.Close();
                foreach(string path in ordered)if(File.Exists(path+".offline"))File.Move(path+".offline",path);
            }
            Check(UserPins.Saved().SequenceEqual(ordered.Where((p,i)=>i!=1).Concat(new[]{next}))&&Fingerprint(folder)==before,
                "returning offline entries preserve order and every original including the removed selection");
        }

        static void BatchPinChecks(string folder,string file)
        {
            if(!LaunchScope.Isolated||UserPins.Saved().Count!=0)throw new IOException("Use a fresh pin test profile.");
            var baseline=File.ReadAllBytes(file);
            string existing=PinSample(folder,"已添加","--old"),taskbar=PinSample(folder,"任务栏已有","--taskbar");
            string first=PinSample(folder,"第一 项","--a"),copy=PinSample(folder,"第一项副本","--a"),
                second=PinSample(folder,"第二项","--b"),third=PinSample(folder,"第三项","--c");
            string[] chosen={first,second,third};
            var original=Fingerprint(folder);
            try
            {
                UserPins.Change(existing,false);
                var prior=File.ReadAllBytes(file);
                using(var held=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                    Reject(delegate{UserPins.AddMany(chosen,null);},"failed batch write cannot partially add links");
                Check(prior.SequenceEqual(File.ReadAllBytes(file))&&UserPins.Saved().SequenceEqual(new[]{existing}),
                    "original pins stay intact after a failed batch write");
                var displayed=new[]{Pins.Shortcut(taskbar)};
                var result=UserPins.AddMany(new[]{existing,first,taskbar,copy,second,first.ToUpperInvariant(),
                    Path.Combine(folder,"缺少.lnk"),Path.Combine(folder,"普通文件.txt"),third},displayed);
                Check(result.Added==3&&result.Duplicates==4&&result.Unavailable==2&&result.OverLimit==0,
                    "batch skips saved, taskbar, equivalent and repeated links without dropping later choices");
                Check(UserPins.Saved().SequenceEqual(new[]{existing,first,second,third}),
                    "one protected record retains existing order and all three different startup arguments");
                var composed=Pins.Compose(displayed.ToList(),"",UserPins.Saved());
                Check(composed.Where(x=>x.Manual).Select(x=>x.Arguments).SequenceEqual(new[]{"--old","--a","--b","--c"})&&
                    composed.Count(x=>x.Equivalent(displayed[0]))==1,"dock and taskbar keep the correct distinct entries");
                var saved=File.ReadAllBytes(file);
                result=UserPins.AddMany(new[]{copy,second,taskbar},composed);
                Check(result.Duplicates==3&&result.Added==0&&saved.SequenceEqual(File.ReadAllBytes(file)),
                    "duplicate-only selection leaves the saved file untouched");
                Check(UserPins.AddMany(new string[0],null).Added==0&&saved.SequenceEqual(File.ReadAllBytes(file)),
                    "empty selection does not change the protected file");
                UserPins.Change(second,true);
                Check(UserPins.Saved().SequenceEqual(new[]{existing,first,third})&&original==Fingerprint(folder),
                    "removing a single selection preserves its siblings and all files");
                var bulk=Enumerable.Range(1,UserPins.Limit).Select(n=>PinSample(folder,"批量入口 "+n,"--bulk-"+n)).ToArray();
                result=UserPins.AddMany(bulk,null);
                Check(result.Added==UserPins.Limit-3&&result.OverLimit==3&&result.Summary().Contains("3 个未添加")&&
                    UserPins.Saved().SequenceEqual(new[]{existing,first,third}.Concat(bulk.Take(UserPins.Limit-3))),
                    "a large selection fills available slots once, reports overflow and never evicts prior choices");
                saved=File.ReadAllBytes(file);
                result=UserPins.AddMany(new[]{bulk[0],bulk.Last()},null);
                Check(result.Duplicates==1&&result.OverLimit==1&&result.Added==0&&saved.SequenceEqual(File.ReadAllBytes(file)),
                    "a full dock still distinguishes duplicates and does not rewrite the record");
                OfflineManagerChecks(folder,bulk.Last());
            }
            finally{File.WriteAllBytes(file,baseline);}
            Check(UserPins.List().Count==0,"batch fixture restored the original isolated pin list");
        }

        static void UserPinChecks()
        {
            string folder=Path.Combine(Store.Home,"自选入口测试");
            Directory.CreateDirectory(folder);
            string first=PinSample(folder,"乙","--first"),second=PinSample(folder,"甲","--second"),
                third=PinSample(folder,"丙","--third"),copy=PinSample(folder,"任务栏副本","--second");
            string file=Path.Combine(Store.Data,"自选入口.bin");
            var salt=Encoding.UTF8.GetBytes(Store.Key+".apps");
            Check(!UserPins.List().Any(),"manual pin fixture starts empty");
            UserPins.Change(first,false);UserPins.Change(second,false);UserPins.Change(first.ToUpperInvariant(),false);
            Check(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),salt,DataProtectionScope.CurrentUser))
                ==first+"\n"+second,"legacy protected pin record retains exact paths and insertion order");
            File.Move(first,first+".offline");
            try
            {
                UserPins.Change(third,false);
                Check(UserPins.List().SequenceEqual(new[]{first,second,third})&&
                    Pins.Compose(new List<Pin>(),"",UserPins.List()).Where(x=>x.Manual).Select(x=>x.Link).SequenceEqual(new[]{second,third}),
                    "editing while a shortcut is offline preserves its original slot");
            }
            finally{File.Move(first+".offline",first);}
            var saved=File.ReadAllBytes(file);
            var duplicate=Pins.Shortcut(copy);
            var a=new Pin{Name="Taskbar A",AppId="Test.A!App"};
            var b=new Pin{Name="Taskbar B",AppId="Test.B!App"};
            var raw=new List<Pin>{b,duplicate,a,duplicate,b};
            var merged=Pins.Compose(raw,"",UserPins.List());
            Check(merged.Skip(2).Select(x=>x.Name).SequenceEqual(new[]{b.Name,a.Name,"乙","甲","丙"})&&
                merged.Where(x=>x.Manual).Select(x=>x.StartInfo().FileName).SequenceEqual(new[]{first,second,third}),
                "taskbar refresh preserves original manual links and order, including distinct arguments");
            var promoted=Pins.Compose(raw,"",UserPins.List(),copy);
            Check(promoted[2].Priority&&promoted[2].Link==copy&&promoted.Count(x=>x.Equivalent(duplicate))==1&&
                promoted.Where(x=>x.Manual).Select(x=>x.Link).SequenceEqual(new[]{first,third}),
                "priority shortcut wins without deleting a matching manual entry");
            Check(Pins.Compose(new List<Pin>(),"",UserPins.List()).Where(x=>x.Manual).Select(x=>x.Link)
                .SequenceEqual(new[]{first,second,third})&&File.ReadAllBytes(file).SequenceEqual(saved),
                "refreshing and unpinning taskbar apps never rewrite the manual record");
            using(var busy=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None))
            {
                Check(UserPins.List().SequenceEqual(new[]{first,second,third}),"a busy record keeps the last good pin list");
                Reject(delegate{UserPins.Change(second,true);},"never edit a record that cannot be read");
            }
            Check(File.ReadAllBytes(file).SequenceEqual(saved),"failed manual edit preserves the protected record");
            var pending=Directory.GetFiles(Store.Data,"*.tmp");
            using(var readOnly=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                Reject(delegate{UserPins.Change(second,true);},"sharing violation prevents a partial replacement");
            Check(File.ReadAllBytes(file).SequenceEqual(saved)&&!Directory.GetFiles(Store.Data,"*.tmp").Except(pending).Any(),
                "a failed replacement keeps the original and discards only its own temporary file");
            var broken=new byte[]{0,1,2,3};
            try
            {
                File.WriteAllBytes(file,broken);
                Reject(delegate{UserPins.Change(copy,false);},"a damaged pin file cannot be replaced by an unrelated addition");
                Check(File.ReadAllBytes(file).SequenceEqual(broken),"damaged bytes remain available for recovery");
            }
            finally{File.WriteAllBytes(file,saved);}
            UserPins.Change(second,true);
            Check(Pins.Compose(raw,"",UserPins.List()).Single(x=>x.Equivalent(duplicate)).Link==copy&&File.Exists(second),
                "manual removal reveals the taskbar copy and leaves the source file in place");
            UserPins.Change(first,true);UserPins.Change(third,true);
            Check(UserPins.List().Count==0,"manual pin fixture leaves the dock empty of extras");
            PinIdentityChecks(folder,file);
            BatchPinChecks(folder,file);

            // Hold the dispatcher while an old snapshot is being prepared, then supersede it.
            int deliveries=0;
            using(var started=new ManualResetEvent(false))
            using(var watch=new PinChanges(delegate{deliveries++;},
                delegate{started.Set();return merged;},@"Software\DeckPinTest_"+Guid.NewGuid().ToString("N"),null,null))
            {
                watch.Request();
                Check(started.WaitOne(4000),"asynchronous pin read started");
                watch.Invalidate();Pump(180);
                Check(deliveries==0,"a synchronous refresh supersedes an older queued snapshot");
                watch.Request();
                Await(delegate{return deliveries==1;},"new taskbar updates are still delivered after a synchronous refresh");
            }
        }
    }
}
#endif
