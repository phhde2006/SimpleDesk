using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading;

namespace Deck
{
    internal static class LaunchScope
    {
        internal static bool Preview=false;
        internal static bool Isolated
        {
            get {
#if DECK_TESTS || DECK_PROCESS_TESTS
                return true;
#else
                return Preview;
#endif
            }
        }
        internal static string AccountDirectory(string home)
        {
            if(Preview)return Path.Combine(home,"体验会话");
#if DECK_TESTS
            return home;
#elif DECK_PROCESS_TESTS
            return Path.Combine(Directory.GetParent(home).FullName,"模拟账户");
#else
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(String.IsNullOrEmpty(local))throw new IOException("无法访问当前账户的本地应用数据目录。");
            return Path.Combine(local,"SimpleDesk");
#endif
        }
    }

    // The executable may move. Import an adjacent v1.0.2 (or older) profile exactly once.
    // Never trade a missing or unreadable record for a partial or empty migration.
    internal static class LegacyData
    {
        static readonly string[] Records={"启动选择","自选入口","分组与入口","分组收藏","一键部署",
            "更新提醒","更新来源","恢复记录","桌面图标恢复"};
        static readonly string[] Plain={"桌面分组.ini","体验分组.ini","示例标识.txt","界面.ini","部署提示.txt"};
        const string DemoKey="原体验区";
        static string demoDirectory;
        internal static string DemoDirectory
        {
            get
            {
                if(demoDirectory!=null)return demoDirectory;
                var value=LocalRecord.Read(DemoKey);
                if(value.Length==0)return Path.Combine(Store.Account,"体验区");
                if(value.Length!=1||!LocalRecord.LocalPath(value[0])||Path.GetFileName(value[0])!="体验区")
                    throw new InvalidDataException("原体验区位置无效，请保留存档。");
                if(Directory.Exists(value[0]))Store.Local(value[0]);
                else if(!File.Exists(Store.Journal))return Path.Combine(Store.Account,"体验区");
                return demoDirectory=value[0];
            }
        }
        static byte[] Entropy(string key,string name)
        {
            string suffix=name=="恢复记录"?"":name=="启动选择"?".profile2":name=="自选入口"?".apps":"."+name;
            return Encoding.UTF8.GetBytes(key+suffix);
        }
        static byte[] ReadRegular(string path)
        {
            var file=new FileInfo(path);
            if((file.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0 || file.Length>16*1024*1024)
                throw new IOException("旧存档存在异常文件。原存档已保留。");
            return File.ReadAllBytes(path);
        }
        static void Stage(string dir,string name,byte[] data)
        {
            using(var f=new FileStream(Path.Combine(dir,name),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { f.Write(data,0,data.Length); f.Flush(true); }
        }
        static void Seal(string dir,string key,string name,byte[] raw)
        {
            var salt=Entropy(key,name);
            var blob=ProtectedData.Protect(raw,salt,DataProtectionScope.CurrentUser);
            Stage(dir,name+".bin",blob);
            var proof=ProtectedData.Unprotect(ReadRegular(Path.Combine(dir,name+".bin")),salt,DataProtectionScope.CurrentUser);
            if(!System.Linq.Enumerable.SequenceEqual(raw,proof))throw new IOException("存档迁移校验失败。");
        }
        internal static void Initialize(string home,string account)
        {
            string from=Path.Combine(home,"本地数据"),to=Path.Combine(account,"本地数据");
            if(Directory.Exists(to))return;
            if(LaunchScope.Preview || Store.Same(home,account))
            {Directory.CreateDirectory(to);return;}
            try
            {
                if((File.GetAttributes(from)&FileAttributes.Directory)==0)throw new IOException("旧存档位置被同名文件占用。");
            }
            catch(FileNotFoundException){Directory.CreateDirectory(to);return;}
            catch(DirectoryNotFoundException){Directory.CreateDirectory(to);return;}
            Store.Local(from);
            string oldKey=Store.MakeKey(home),key=Store.MakeKey(account);
            using(var old=new Mutex(false,@"Local\"+oldKey))
            {
                try{if(!old.WaitOne(0))throw new IOException("请先退出同目录正在运行的旧版简桌，再打开新版。");}
                catch(AbandonedMutexException){}
                try
                {
                    // Enumerate up front so access failures cannot masquerade as an empty profile.
                    var files=new System.Collections.Generic.HashSet<string>(Directory.GetFileSystemEntries(from),StringComparer.OrdinalIgnoreCase);
                    var stage=Path.Combine(account,"导入-"+Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(stage);Store.Local(stage);
                    foreach(var name in Records)
                    {
                        string path=Path.Combine(from,name+".bin");
                        if(!files.Contains(path))continue;
                        var data=ProtectedData.Unprotect(ReadRegular(path),Entropy(oldKey,name),DataProtectionScope.CurrentUser);
                        Seal(stage,key,name,data);
                    }
                    foreach(var name in Plain)
                    {
                        string path=Path.Combine(from,name);
                        if(files.Contains(path))Stage(stage,name,ReadRegular(path));
                    }
                    string demo=Path.Combine(home,"体验区");
                    if(Directory.Exists(demo)&&files.Contains(Path.Combine(from,"示例标识.txt")))
                    {
                        Store.Local(demo);
                        Seal(stage,key,DemoKey,Encoding.UTF8.GetBytes(demo));
                    }
                    Directory.Move(stage,to);
                }
                catch(CryptographicException ex)
                {
                    throw new IOException("旧版存档无法读取。请在原 Windows 账户和旧版程序目录中升级。未覆盖原存档。",ex);
                }
                finally{old.ReleaseMutex();}
            }
        }
    }
}
