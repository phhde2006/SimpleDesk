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

namespace Deck
{
    internal static partial class Tests
    {
        static string PinSample(string folder,string name,string argument)
        {
            string path=Path.Combine(folder,name+".lnk");
            object shell=null,link=null;
            try
            {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
                link.GetType().InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{typeof(Tests).Assembly.Location});
                link.GetType().InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{argument});
                link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
                return path;
            }
            finally{if(link!=null)Marshal.ReleaseComObject(link);if(shell!=null)Marshal.ReleaseComObject(shell);}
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
