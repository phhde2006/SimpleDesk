#if DECK_TESTS
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Deck
{
    internal static partial class Tests
    {
        static void UpdateChecks(Widget w)
        {
            const string prefix=ReleaseCheck.Site+"tag/v";
            var running=ReleaseCheck.Current;
            Check(running.ToString(3)=="1.0.1","update comparisons use the three-part product version");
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
            var now=DateTime.UtcNow;var state=UpdateRecord.Load();
            Check(state.Enabled&&state.Remaining(now)==TimeSpan.Zero&&state.Announce(newer),"first launch is eligible for a background check");
            state.Last=now;state.Notified=target;state.Save();state=UpdateRecord.Load();
            Check(state.Last==now&&!state.Announce(newer)&&state.Remaining(now.AddHours(23))==TimeSpan.FromHours(1)
                &&state.Remaining(now.AddDays(1))==TimeSpan.Zero,"persist 24-hour interval and suppress duplicate notices across restarts");
            Check(state.Remaining(now.AddHours(-1))==TimeSpan.Zero&&state.Announce(new ReleaseCheck(new Version(target.Major+1,0,0),"next.zip")),
                "clock correction and a newer release can trigger a new notice");
            var menu=w.BuildUpdateMenu().TestSurface;
            menu.Measure(new Size(1024,760));menu.Arrange(new Rect(menu.DesiredSize));menu.UpdateLayout();
            var buttons=ButtonTree(menu).ToDictionary(b=>AutomationProperties.GetName(b));
            Check(buttons.ContainsKey("立即检查  ·  v"+running)&&buttons.ContainsKey("关闭每日更新提醒"),"manual update action and opt-out are both available");
            buttons["关闭每日更新提醒"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!UpdateRecord.Load().Enabled&&Widget.CheckTitle(newer,false).Contains(target.ToString()),"opt-out survives restarts and an available version has a visible menu entry");
            var optout=UpdateRecord.Load();
            Check(!optout.Announce(new ReleaseCheck(new Version(target.Major+1,0,0),"new.zip")),"disabled checks never produce background alerts");
            state.Save();
        }
    }
}
#endif
