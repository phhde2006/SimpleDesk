using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;

namespace Deck
{
    // The GitHub path only reads response headers. A Tencent mirror serves the same two
    // files as a GitHub release. The executable never takes a download URL from the network.
    internal sealed partial class ReleaseCheck
    {
        internal const string Site="https://github.com/phhde2006/SimpleDesk/releases/";
        internal const string Latest=Site+"latest";
        internal static readonly Version Current=new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
        internal readonly Version Version;
        internal readonly string Package;
        internal readonly UpdateChannel Source;
        internal bool Newer { get {return Package!=null;} }
        internal string Page {get{return Source==UpdateChannel.Tencent?TencentBase+Package:Site+"tag/v"+Version;}}
        internal ReleaseCheck(Version version,string package,UpdateChannel source=UpdateChannel.GitHub)
        {
            Version=version;Package=package;Source=source;
        }
        internal static Version StableTag(string location)
        {
            const string prefix=Site+"tag/v";
            Version v;
            if(location==null||!location.StartsWith(prefix,StringComparison.Ordinal)||
               !System.Version.TryParse(location.Substring(prefix.Length),out v)||v.Build<0||v.Revision>=0||
               location!=prefix+v.ToString(3))
                throw new InvalidDataException("未能识别正式版标签。");
            return v;
        }
        static bool Redirect(int code){return code==301||code==302||code==303||code==307||code==308;}
        internal static bool AssetAvailable(int status,string location,long bytes)
        {
            if(status==200)return bytes>0;
            Uri uri;
            return Redirect(status)&&Uri.TryCreate(location,UriKind.Absolute,out uri)&&uri.Scheme==Uri.UriSchemeHttps&&
                   uri.IsDefaultPort&&String.IsNullOrEmpty(uri.UserInfo)&&
                   (uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com")&&
                   uri.AbsolutePath.Length>1;
        }
        static HttpWebResponse Request(string address,string method,int timeout,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(address);
            req.Method=method;req.AllowAutoRedirect=false;req.UserAgent="SimpleDesk";
            req.UseDefaultCredentials=false;req.Timeout=timeout;req.ReadWriteTimeout=timeout;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            req.MaximumResponseHeadersLength=64;
            try
            {
                using(cancel.Register(req.Abort))return (HttpWebResponse)req.GetResponse();
            }
            catch(WebException ex)
            {
                var response=ex.Response as HttpWebResponse;
                if(response!=null&&response.StatusCode==HttpStatusCode.NotFound)return response;
                if(response!=null)response.Dispose();
                throw;
            }
        }
        static string FindLatest(CancellationToken cancel)
        {
            using(var response=Request(Latest,"HEAD",7500,cancel))
            {
                if(!Redirect((int)response.StatusCode))throw new InvalidDataException("暂时无法读取发布页。");
                return response.Headers["Location"];
            }
        }
        static bool Exists(string address,CancellationToken cancel)
        {
            using(var response=Request(address,"HEAD",7500,cancel))
            {
                if(response.StatusCode==HttpStatusCode.NotFound)return false;
                if(AssetAvailable((int)response.StatusCode,response.Headers["Location"],response.ContentLength))return true;
                throw new InvalidDataException("暂时无法核实安装包。");
            }
        }
        internal static ReleaseCheck Query(Version current,Func<string> latest,Func<string,bool> exists)
        {
            var tag=StableTag(latest());
            if(tag<=current)return new ReleaseCheck(tag,null);
            string stem="SimpleDesk-v"+tag+"-win-x64";
            foreach(string suffix in new[]{".zip","-setup.exe",".msi",".exe"})
            {
                string name=stem+suffix;
                if(exists(Site+"download/v"+tag+"/"+name))return new ReleaseCheck(tag,name);
            }
            throw new InvalidDataException("新版本还没有可用的 Windows x64 安装包。");
        }
        static ReleaseCheck CheckGitHub(Version current,CancellationToken cancel)
        {
            return Query(current,()=>FindLatest(cancel),url=>Exists(url,cancel));
        }
    }

    internal sealed class UpdateRecord
    {
        const string Key="更新提醒";
        internal bool Enabled=true,Locked;
        internal DateTime Last=DateTime.MinValue;
        internal Version Notified;
        internal TimeSpan Remaining(DateTime now)
        {
            if(Last>now||Last==DateTime.MinValue||now-Last>=TimeSpan.FromDays(1))return TimeSpan.Zero;
            return TimeSpan.FromDays(1)-(now-Last);
        }
        internal bool Announce(ReleaseCheck result)
        {
            return Enabled&&result!=null&&result.Newer&&result.Version>ReleaseCheck.Current&&
                   (Notified==null||result.Version>Notified);
        }
        internal static UpdateRecord Load()
        {
            try
            {
                var fields=LocalRecord.Read(Key);
                if(fields.Length==0)return new UpdateRecord();
                if(fields.Length!=4||fields[0]!="update-1"||(fields[1]!="off"&&fields[1]!="on"))throw new InvalidDataException();
                return new UpdateRecord{Enabled=fields[1]=="on",Last=new DateTime(Int64.Parse(fields[2],CultureInfo.InvariantCulture),DateTimeKind.Utc),
                    Notified=fields[3]==""?null:ReleaseCheck.StableTag(ReleaseCheck.Site+"tag/v"+fields[3])};
            }
            catch{return new UpdateRecord{Enabled=false,Locked=true};}
        }
        internal void Save()
        {
            if(Locked)throw new IOException("无法读取更新设置，已保留原记录。");
            LocalRecord.Write(Key,new[]{"update-1",Enabled?"on":"off",Last.Ticks.ToString(CultureInfo.InvariantCulture),Notified==null?"":Notified.ToString(3)});
        }
    }
}
