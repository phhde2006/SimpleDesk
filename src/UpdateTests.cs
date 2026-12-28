#if DECK_TESTS
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Deck
{
    internal static partial class Tests
    {
        static ReleaseCheck ChannelChecks(Version running,ReleaseCheck git)
        {
            const string root=ReleaseCheck.TencentBase;
            string file="SimpleDesk-v"+git.Version+"-win-x64.zip";
            string sum=new string('a',64)+"  ";
            string index=sum+file;
            int gets=0,heads=0;
            Func<string,string> read=url=>{gets++;return url==root+"SHA256SUMS.txt"?index+"\r\n":null;};
            Func<string,bool> head=url=>{heads++;return url==root+file;};
            var cloud=ReleaseCheck.QueryMirror(running,read,head);
            Check(cloud.Source==UpdateChannel.Tencent&&cloud.Newer&&cloud.Version==git.Version&&cloud.Page==root+file&&
                cloud.Package==file&&gets==1&&heads==1&&root.StartsWith("https://",StringComparison.Ordinal),
                "Tencent reads one SHA256SUMS.txt and confirms the exact HTTPS ZIP in the same directory");
            Check(git.Source==UpdateChannel.GitHub&&git.Page==ReleaseCheck.Site+"tag/v"+git.Version,
                "GitHub opens the confirmed release page, never an asset redirect");
            var equal=ReleaseCheck.QueryMirror(git.Version,url=>index,head);
            var older=ReleaseCheck.QueryMirror(running,url=>sum+"SimpleDesk-v0.9.1-win-x64.zip\n",head);
            Check(!equal.Newer&&!older.Newer&&heads==1&&older.Source==UpdateChannel.Tencent&&
                Widget.VersionStatus(older).Contains("腾讯云")&&Widget.VersionStatus(older).Contains("0.9.1")&&
                !Widget.VersionStatus(older).Contains("最新正式版")&&
                Widget.VersionStatus(ReleaseCheck.Query(running,()=>ReleaseCheck.Site+"tag/v"+running,head)).Contains("GitHub"),
                "equal and older versions skip HEAD and identify the actual source without claiming an unpublished version");
            using(var stream=new MemoryStream(Encoding.ASCII.GetBytes(index)))
                Check(ReleaseCheck.ReadIndex(stream)==index,"read bounded single-line SHA256 manifest");
            Reject(()=>ReleaseCheck.ReadIndex(new MemoryStream()),"reject empty manifest stream");
            Reject(()=>ReleaseCheck.ReadIndex(new MemoryStream(new byte[513])),"reject oversized manifest even without Content-Length");
            foreach(string bad in new[]{null,"","<html>not found</html>",index+"\n"+index,"\ufeff"+index,
                index.Substring(1),"g"+index.Substring(1),sum+"https://example.invalid/"+file,sum+"../"+file,
                sum+file+"?url=other",sum+file+"#other",sum+file+".exe",sum+file.Replace("x64","arm64"),
                sum+"SimpleDesk-v01.2.3-win-x64.zip",sum+"SimpleDesk-v9999999999.2.3-win-x64.zip",
                sum+"SimpleDesk-v1.2.3-rc-win-x64.zip",index+"\n\n",index+"\0",new string('a',513)})
                Reject(()=>ReleaseCheck.QueryMirror(running,url=>bad,head),"reject malformed or untrusted Tencent manifest");
            Check(heads==1,"invalid manifests cannot trigger ZIP requests");
            Reject(()=>ReleaseCheck.QueryMirror(running,read,url=>false),"a missing Tencent ZIP cannot be announced");
            Check(ReleaseCheck.MirrorAssetAvailable(200,1,"application/zip")&&
                ReleaseCheck.MirrorAssetAvailable(200,50,"Application/Octet-Stream; charset=binary")&&
                !ReleaseCheck.MirrorAssetAvailable(200,20,"text/html")&&
                !ReleaseCheck.MirrorAssetAvailable(200,0,"application/zip")&&
                !ReleaseCheck.MirrorAssetAvailable(200,-1,"application/zip")&&
                !ReleaseCheck.MirrorAssetAvailable(302,20,"application/zip")&&
                !ReleaseCheck.MirrorAssetAvailable(404,20,"application/zip"),
                "Tencent HEAD rejects redirects, error pages, missing and empty ZIPs");
            int t=0,g=0;
            Func<ReleaseCheck> tencent=()=>{t++;return cloud;},github=()=>{g++;return git;};
            Check(ReleaseCheck.Route(UpdateChannel.Auto,tencent,github)==cloud&&t==1&&g==0&&
                ReleaseCheck.Route(UpdateChannel.Auto,()=>older,github)==older&&g==0,
                "automatic checks stop on any valid Tencent response, including an older version");
            Func<ReleaseCheck> offline=delegate{t++;throw new WebException("offline");};
            Check(ReleaseCheck.Route(UpdateChannel.Auto,offline,github)==git&&t==2&&g==1&&
                ReleaseCheck.Route(UpdateChannel.Auto,()=>ReleaseCheck.QueryMirror(running,url=>"404",head),github)==git&&g==2&&
                ReleaseCheck.Route(UpdateChannel.Auto,()=>ReleaseCheck.QueryMirror(running,read,url=>false),github)==git&&g==3,
                "automatic mode falls back once for network errors, malformed manifests and missing ZIPs");
            Check(ReleaseCheck.Route(UpdateChannel.GitHub,tencent,github)==git&&t==2&&g==4&&
                ReleaseCheck.Route(UpdateChannel.Tencent,tencent,github)==cloud&&t==3&&g==4,
                "manual choices contact only the selected channel");
            Reject(()=>ReleaseCheck.Route(UpdateChannel.Tencent,offline,github),"manual Tencent failure is reported");
            Reject(()=>ReleaseCheck.Route(UpdateChannel.GitHub,tencent,delegate{throw new TimeoutException();}),"manual GitHub failure is reported");
            Check(t==4&&g==4,"manual failures never switch channels");
            var activity=new UpdateActivity();
            Check(activity.Channel==UpdateChannel.Auto,"default channel is automatic");
            var stale=activity.Begin(true);
            activity.Select(UpdateChannel.Tencent);
            Check(stale.IsCancellationRequested&&!activity.Busy&&ReleaseCheck.LoadChannel()==UpdateChannel.Tencent,
                "switching channels cancels the previous request and persists the new choice");
            activity.Select(UpdateChannel.Auto);
            var current=activity.Begin(false);
            bool manual;
            Check(!activity.Finish(stale,out manual)&&!manual&&activity.Busy&&activity.Begin(true)==null&&
                activity.Finish(current,out manual)&&manual&&!activity.Busy,
                "late A-B-A results cannot clear a newer request and repeated clicks share one check");
            return cloud;
        }
        static void UpdateChecks(Widget w)
        {
            const string prefix=ReleaseCheck.Site+"tag/v";
            var running=ReleaseCheck.Current;
            Check(running.ToString(3)=="1.0.3","update comparisons use the three-part product version");
            Check(AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName==".NETFramework,Version=v4.8" &&
                System.Net.ServicePointManager.SecurityProtocol==System.Net.SecurityProtocolType.SystemDefault,
                "standalone test process targets .NET Framework 4.8 and uses Windows TLS defaults");
            var target=new Version(running.Major,running.Minor+1,10);
            string latest=prefix+target;
            int checks=0;
            Func<string,bool> asset=delegate(string url){checks++;return url==ReleaseCheck.Site+"download/v"+target+"/SimpleDesk-v"+target+"-win-x64.zip";};
            Check(!ReleaseCheck.Query(running,()=>prefix+running,asset).Newer&&
                !ReleaseCheck.Query(running,()=>prefix+"0.9.9",asset).Newer&&checks==0,"same or older release never triggers an asset request");
            var newer=ReleaseCheck.Query(running,()=>latest,asset);
            Check(newer.Newer&&newer.Page==latest&&checks==1,"match exact official tag, ZIP, platform and version");
            Check(ReleaseCheck.Query(new Version("1.2.9"),()=>prefix+"1.2.10",s=>s.EndsWith("-setup.exe")).Newer&&
                ReleaseCheck.Query(running,()=>latest,s=>s.EndsWith(".msi")).Newer,"numeric ordering and future installer package names");
            Reject(delegate{ReleaseCheck.Query(running,()=>latest,s=>false);},"later tag without a matching Windows package is not announced");
            Check(ReleaseCheck.Query(running,()=>latest,s=>s.EndsWith("-win-x64.exe")).Newer,"standalone x64 executable under the exact release tag is recognized");
            bool probed=false;
            try{
                ReleaseCheck.Query(running,delegate{throw new System.Net.WebException("offline");},delegate{probed=true;return true;});
                throw new InvalidOperationException("offline check returned a fabricated success");
            }
            catch(System.Net.WebException){Check(!probed,"offline connection cannot be reported as a new or a current release");}
            foreach(string bad in new[]{"https://example.invalid/download/v2.0.0",prefix+"2.0.0-rc.1",prefix+"2.0.0?x=1",prefix+"02.0.0",prefix+"2.0",prefix+"1.1.1.1",null})
                Reject(delegate{ReleaseCheck.StableTag(bad);},"reject noncanonical or untrusted tag");
            Check(ReleaseCheck.AssetAvailable(302,"https://release-assets.githubusercontent.com/assets/file",0)
                &&ReleaseCheck.AssetAvailable(200,null,200)&&!ReleaseCheck.AssetAvailable(404,null,0)
                &&!ReleaseCheck.AssetAvailable(302,"https://release-assets.githubusercontent.com.example.invalid/file",0)
                &&!ReleaseCheck.AssetAvailable(302,"http://objects.githubusercontent.com/file",0)
                &&!ReleaseCheck.AssetAvailable(200,null,0),"accept only a real asset response or an expected HTTPS release redirect");
            var cloud=ChannelChecks(running,newer);
            var now=DateTime.UtcNow;var state=UpdateRecord.Load();
            Check(state.Enabled&&state.Remaining(now)==TimeSpan.Zero&&state.Announce(newer),"first launch is eligible for a background check");
            state.Last=now;state.Notified=target;state.Save();state=UpdateRecord.Load();
            Check(!state.Announce(cloud)&&!state.Announce(newer),"no duplicate reminders for the same version on different channels");
            Check(state.Last==now&&!state.Announce(newer)&&state.Remaining(now.AddHours(23))==TimeSpan.FromHours(1)
                &&state.Remaining(now.AddDays(1))==TimeSpan.Zero,"persist 24-hour interval and suppress duplicate notices across restarts");
            Check(state.Remaining(now.AddHours(-1))==TimeSpan.Zero&&state.Announce(new ReleaseCheck(new Version(target.Major+1,0,0),"next.zip")),
                "clock correction and a newer release can trigger a new notice");
            var menu=w.BuildUpdateMenu().TestSurface;
            menu.Measure(new Size(1024,760));menu.Arrange(new Rect(menu.DesiredSize));menu.UpdateLayout();
            var buttons=ButtonTree(menu).ToDictionary(b=>AutomationProperties.GetName(b));
            Check(buttons.ContainsKey("立即检查  ·  v"+running)&&buttons.ContainsKey("关闭每日更新提醒"),"manual update action and opt-out are both available");
            Check(AutomationProperties.GetItemStatus(buttons["自动"])=="已选中","automatic channel is selected in the menu by default");
            foreach(var choice in new[]{UpdateChannel.Tencent,UpdateChannel.GitHub,UpdateChannel.Auto})
            {
                var chosen=buttons[ReleaseCheck.ChannelName(choice)];
                chosen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(ReleaseCheck.LoadChannel()==choice&&AutomationProperties.GetItemStatus(chosen)=="已选中"&&
                    buttons.Values.Count(b=>AutomationProperties.GetItemStatus(b)=="已选中")==1,
                    "menu selection survives restart: "+choice);
            }
            Check(UpdateRecord.Load().Notified==target&&UpdateRecord.Load().Last==now,
                "changing channels keeps the reminder history and 24-hour interval");
            buttons["关闭每日更新提醒"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!UpdateRecord.Load().Enabled&&Widget.CheckTitle(newer,false).Contains(target.ToString()),"opt-out survives restarts and an available version has a visible menu entry");
            var optout=UpdateRecord.Load();
            Check(!optout.Announce(new ReleaseCheck(new Version(target.Major+1,0,0),"new.zip")),"disabled checks never produce background alerts");
            state.Save();
        }
    }
}
#endif
