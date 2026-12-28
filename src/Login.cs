using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Linq;

namespace Deck
{
    // A normal per-user "Startup" shortcut. It remains visible in Windows Startup apps.
    // Do not touch other shortcuts, machine policies, or Windows' user-disabled flags.
    internal static class LoginLink
    {
        const string Description="简桌 · 登录时恢复桌面 (SimpleDesk)";
        internal static string Executable { get{return Assembly.GetExecutingAssembly().Location;} }
        internal static string Pathname
        {
            get
            {
                string root=LaunchScope.Isolated?Path.Combine(Store.Account,"启动"):
                    Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify);
                if(!LocalRecord.LocalPath(root))throw new IOException("无法访问当前账户的启动文件夹。");
                return Path.Combine(root,"简桌.lnk");
            }
        }
        static string Access(string path,string target)
        {
            object shell=null,link=null;
            try
            {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
                Func<string,string> get=key=>(string)link.GetType().InvokeMember(key,BindingFlags.GetProperty,null,link,null);
                if(target!=null)
                {
                    Action<string,string> put=(key,value)=>link.GetType().InvokeMember(key,BindingFlags.SetProperty,null,link,new object[]{value});
                    put("TargetPath",target);put("Arguments","--startup");
                    put("WorkingDirectory",Path.GetDirectoryName(target));put("Description",Description);
                    link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
                    return target;
                }
                if(get("Description")!=Description||get("Arguments")!="--startup")return null;
                string file=get("TargetPath");
                return LocalRecord.LocalPath(file)?file:null;
            }
            finally
            {
                if(link!=null)Marshal.ReleaseComObject(link);
                if(shell!=null)Marshal.ReleaseComObject(shell);
            }
        }
        internal static string Target()
        {
            var file=Pathname;
            if(!ManualFiles.Exists(file))return null;
            // WScript can report an empty link for a sharing violation.
            using(new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){}
            return Access(file,null);
        }
#if DECK_TESTS
        internal static bool SimulatedDisabled;
#endif
        internal static bool DisabledByWindows
        {
            get
            {
#if DECK_TESTS
                return SimulatedDisabled;
#else
                if(LaunchScope.Isolated)return false;
                // Read the current user's decision only. Never change Windows' approval flags.
                try
                {
                    var value=Microsoft.Win32.Registry.GetValue(
                        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder",
                        Path.GetFileName(Pathname),null) as byte[];
                    return value!=null&&value.Length>0&&(value[0]==3||value[0]==7);
                }
                catch(System.Security.SecurityException){return false;}
                catch(UnauthorizedAccessException){return false;}
                catch(IOException){return false;}
#endif
            }
        }
        internal static bool Configured {get{return Login.Read()=="on"&&Store.Same(Target(),Executable);}}
        internal static bool Enabled
        {
            get{try{return Configured&&!DisabledByWindows;}catch{return false;}}
        }
        internal static void Enable()
        {
            string file=Pathname,folder=Path.GetDirectoryName(file);
            Directory.CreateDirectory(folder);
            string previous=Target();
            if(previous==null&&File.Exists(file))
                throw new IOException("启动文件夹中已有其他同名快捷方式，已保留原件。");
            if(Store.Same(previous,Executable))return;
            string temp=Path.Combine(folder,".SimpleDesk-"+Guid.NewGuid().ToString("N")+".lnk");
            try
            {
                Access(temp,Executable);
                if(!Store.Same(Access(temp,null),Executable))throw new IOException("开机自启动快捷方式验证失败。");
                if(previous==null)File.Move(temp,file);
                else if(Store.Same(Target(),previous))File.Replace(temp,file,null);
                else throw new IOException("启动项已更改，请重新打开菜单。");
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        internal static void Disable()
        {
            if(Target()!=null)File.Delete(Pathname);
        }
    }

    internal static class Login
    {
        const string Key="登录设置";
        internal static string Read()
        {
            var v=LocalRecord.Read(Key);
            if(v.Length==0)return "";
            if(v.Length!=2||v[0]!="login-1"||!new[]{"manual","on","off","undo","undo-off","restore","restore-off","keep","keep-off"}.Contains(v[1]))
                throw new InvalidDataException("登录设置无法读取，已保留原存档。");
            return v[1];
        }
        static string ForExplicitChange()
        {
            try{return Read();}
            catch(System.Security.Cryptography.CryptographicException){}
            catch(InvalidDataException){}
            catch(System.Text.DecoderFallbackException){}
            // A corrupt preference must never prevent an explicit restore. Preserve it for recovery.
            LocalRecord.Archive(Key+".bin");
            return "off";
        }
        static void Save(string value){LocalRecord.Write(Key,new[]{"login-1",value});}

        // Only a genuinely empty first normal launch may auto-deploy. Mark it before
        // attempting setup, so a failed operation cannot keep taking over the desktop.
        internal static bool FirstLaunch(bool normal)
        {
            if(LaunchScope.Preview||Read()!="")return false;
            bool first=normal&&!Directory.EnumerateFileSystemEntries(Store.Data).Any();
            Save("manual");
            return first;
        }
        internal static void Set(bool enabled)
        {
            if(LaunchScope.Preview)throw new IOException("体验模式不会修改开机自启动。");
            string previous=Read();
            if(Pending(previous)&&enabled)throw new IOException("复原尚未完成，请先完成复原，再开启自启动。");
            string desired=Pending(previous)?previous.Split('-')[0]+"-off":enabled?"on":"off";
            string path=Path.Combine(Store.Data,Key+".bin");
            byte[] old=ManualFiles.Read(path),next=LocalRecord.Protect(Key,new[]{"login-1",desired});
            // Commit the preference first. A blocked preference must not create
            // an orphan shortcut. Preserve the original bytes if the link fails.
            ManualChange.Replace(path,old,next);
            try{if(enabled)LoginLink.Enable();else LoginLink.Disable();}
            catch{ManualChange.Replace(path,next,old);throw;}
        }
        internal static void AfterDeployment()
        {
            if(LaunchScope.Preview)return;
            string preference=Read();
            if(preference==""||preference=="manual")Set(true);
        }
        internal static void Reconcile()
        {
            if(LaunchScope.Preview)return;
            string state=Read();
            if(state=="off"||state=="manual"){LoginLink.Disable();return;}
            if(state!="on")return;
            string original=LoginLink.Target();
            // Respect a shortcut explicitly removed outside SimpleDesk.
            if(original==null){Save("off");return;}
            if(Store.Same(original,LoginLink.Executable))return;
            if(!File.Exists(original)){LoginLink.Enable();return;}
            var old=System.Diagnostics.FileVersionInfo.GetVersionInfo(original);
            Version version;
            if(old.ProductName=="简桌 · SimpleDesk"&&Version.TryParse(old.ProductVersion,out version)&&version<ReleaseCheck.Current)
                LoginLink.Enable();
        }
        static bool Pending(string s)
        {
            return s.StartsWith("undo",StringComparison.Ordinal)||s.StartsWith("restore",StringComparison.Ordinal)||
                s.StartsWith("keep",StringComparison.Ordinal);
        }
        internal static bool UndoPending {get{return Pending(Read());}}
        internal static void Undo(Action undoDeployment,bool disarm=false,bool keep=false)
        {
            if(LaunchScope.Preview){if(keep)Deployment.KeepFiles();else undoDeployment();if(disarm||keep)Profile.Disarm();return;}
            string before=ForExplicitChange();
            bool optedOut=before=="off"||before.EndsWith("-off",StringComparison.Ordinal);
            keep|=before.StartsWith("keep",StringComparison.Ordinal);
            disarm|=keep||before.StartsWith("restore",StringComparison.Ordinal);
            string intent=(keep?"keep":disarm?"restore":"undo")+(optedOut?"-off":"");
            if(before!=intent)Save(intent);
            // A pending intent always wins over resuming the layout. Detach the
            // login link even if icon restoration or receipt validation fails.
            try
            {
                try{if(keep)Deployment.KeepFiles();else undoDeployment();}
                finally{if(disarm)Profile.Disarm();}
            }
            finally{LoginLink.Disable();}
            Save(optedOut?"off":"manual");
        }
    }
}
