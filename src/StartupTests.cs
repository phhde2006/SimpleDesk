#if DECK_TESTS
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Threading;

namespace Deck
{
    internal static partial class Tests
    {
        static void StartupChecks()
        {
            if(!LaunchScope.Isolated||Store.Account!=Store.Home||File.Exists(LoginLink.Pathname)||
               Path.GetDirectoryName(LoginLink.Pathname)!=Path.Combine(Store.Home,"启动"))
                throw new InvalidOperationException("Startup tests require a fresh isolated account.");
            string settings=Path.Combine(Store.Data,"登录设置.bin");
            Check(Login.FirstLaunch(true)&&!Login.FirstLaunch(true),"only the first empty manual launch requests deployment");
            Login.AfterDeployment();
            Check(LoginLink.Enabled&&Login.Read()=="on"&&Store.Same(LoginLink.Target(),LoginLink.Executable),"first deployment registers a normal per-user startup link with quiet arguments");
            Login.Set(false);Login.Reconcile();Login.AfterDeployment();
            Check(!File.Exists(LoginLink.Pathname)&&Login.Read()=="off","manual opt-out survives a restart and later deployment");
            Login.Set(true);
            string moved=Path.Combine(Store.Home,"移出的启动项.lnk");
            File.Move(LoginLink.Pathname,moved);Login.Reconcile();Login.AfterDeployment();
            Check(Login.Read()=="off"&&!File.Exists(LoginLink.Pathname),"do not recreate an externally removed login shortcut");
            string foreign=PinSample(Path.GetDirectoryName(LoginLink.Pathname),"简桌","--other");
            var old=File.ReadAllBytes(foreign);
            Reject(LoginLink.Enable,"foreign startup link is never overwritten");
            LoginLink.Disable();
            Check(File.ReadAllBytes(foreign).SequenceEqual(old),"foreign link survives disable");
            File.Move(foreign,Path.Combine(Store.Home,"其他入口.lnk"));
            Login.Set(true);
            Reject(delegate{Login.Undo(delegate{throw new IOException("test");});},"interrupted undo persists its intent");
            Check(Login.UndoPending,"unfinished undo takes priority over resuming a deployment");
            Login.Undo(delegate{});
            Check(!Login.UndoPending&&!LoginLink.Enabled&&!Login.FirstLaunch(true),"explicit restoration persists without redeployment or automatic login");
            File.Delete(settings);
            Check(!Login.FirstLaunch(false),"setup preview or login is not a fresh manual launch");
            File.Delete(settings);
            var legacy=Path.Combine(Store.Data,"部署提示.txt");Store.Fresh(legacy,"1");
            Check(!Login.FirstLaunch(true),"a previously dismissed v1.0.2 preview is respected");
            File.Delete(legacy);File.Delete(settings);
            File.WriteAllText(settings,"broken");
            Reject(delegate{Login.FirstLaunch(true);},"corrupt login preferences are not a first run");
            bool undone=false;
            Login.Undo(delegate{undone=true;},true);
            var damaged=Directory.GetFiles(Store.Data,"登录设置.bin.*.bak").Single();
            Check(undone&&File.ReadAllText(damaged)=="broken"&&Login.Read()=="off",
                "an explicit restore archives unreadable login state and continues");
            File.Move(damaged,Path.Combine(Store.Home,"保留损坏记录.bin"));File.Delete(settings);
            Profile.Save(true,new System.Collections.Generic.List<Entry>(),true);
            Reject(delegate{Login.Undo(delegate{throw new IOException("interruption");},true);},"interrupted offline restore retains the disarm request");
            Profile.Save(true,new System.Collections.Generic.List<Entry>(),true);
            Login.Undo(delegate{});
            var restored=ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(Store.Data,"启动选择.bin")),
                Encoding.UTF8.GetBytes(Store.Key+".profile2"),DataProtectionScope.CurrentUser);
            Check(Encoding.UTF8.GetString(restored)=="demo-links","replayed offline restore disarms a previously hidden preview");
            File.Delete(Path.Combine(Store.Data,"启动选择.bin"));File.Delete(settings);
            MigrationChecks();
        }
        static void MigrationChecks()
        {
            string test=Path.Combine(Store.Home,"迁移验证"),source=Path.Combine(test,"旧版 A"),target=Path.Combine(test,"账户");
            string from=Path.Combine(source,"本地数据"),to=Path.Combine(target,"本地数据");
            Directory.CreateDirectory(from);Directory.CreateDirectory(target);
            var raw=Encoding.UTF8.GetBytes("fixture-A\n图标 B\n& files");
            var names=new[]{"自选入口","启动选择","一键部署","恢复记录","桌面图标恢复","分组与入口","分组收藏","更新来源","更新提醒"};
            var suffix=new[]{".apps",".profile2",".一键部署","",".桌面图标恢复",".分组与入口",".分组收藏",".更新来源",".更新提醒"};
            for(int i=0;i<names.Length;i++)
                File.WriteAllBytes(Path.Combine(from,names[i]+".bin"),ProtectedData.Protect(raw,
                    Encoding.UTF8.GetBytes(Store.MakeKey(source)+suffix[i]),DataProtectionScope.CurrentUser));
            Store.Fresh(Path.Combine(from,"界面.ini"),"2\r\non\r\nB\r\nfrost\r\nmotion");
            Store.Fresh(Path.Combine(from,"其他文件.txt"),"not part of a user profile");
            string before=Fingerprint(from);
            LegacyData.Initialize(source,target);
            bool ok=Fingerprint(from)==before&&File.Exists(Path.Combine(to,"界面.ini"))&&!File.Exists(Path.Combine(to,"其他文件.txt"));
            for(int i=0;i<names.Length;i++)
                ok&=ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(to,names[i]+".bin")),
                    Encoding.UTF8.GetBytes(Store.MakeKey(target)+suffix[i]),DataProtectionScope.CurrentUser).SequenceEqual(raw);
            Check(ok,"migrates all protected formats, includes only known files and leaves legacy bytes intact");
            var snapshot=Fingerprint(to);
            var bad=Path.Combine(test,"不可读账户");Directory.CreateDirectory(bad);
            File.WriteAllText(Path.Combine(from,"自选入口.bin"),"broken");
            LegacyData.Initialize(source,target);
            Check(snapshot==Fingerprint(to),"an alternate EXE directory cannot replace a shared profile");
            Reject(delegate{LegacyData.Initialize(source,bad);},"a damaged legacy record blocks an incomplete import");
            Check(!Directory.Exists(Path.Combine(bad,"本地数据"))&&File.ReadAllText(Path.Combine(from,"自选入口.bin"))=="broken",
                "failed migration is not mistaken for a new account");
        }
    }
}
#endif
