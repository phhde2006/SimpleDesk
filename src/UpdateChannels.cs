using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Deck
{
    internal enum UpdateChannel { Auto, Tencent, GitHub }

    internal sealed partial class ReleaseCheck
    {
        // The canonical public origin is part of the program. Never accept a remote URL in a manifest.
        internal const string TencentBase="https://square-skunk-d0gab3zbhc73fea03-1558121591.tcloudbaseapp.com/simpledesk/";
        const int Limit=512;
        internal static string ChannelName(UpdateChannel choice)
        {
            return choice==UpdateChannel.GitHub?"GitHub":choice==UpdateChannel.Tencent?"腾讯云":"自动";
        }
        internal static UpdateChannel LoadChannel()
        {
            try
            {
                var v=LocalRecord.Read("更新来源");
                if(v.Length==1 && v[0]=="github")return UpdateChannel.GitHub;
                if(v.Length==1 && v[0]=="tencent")return UpdateChannel.Tencent;
            }
            catch{ /* The previous account's notification settings are handled separately. */ }
            return UpdateChannel.Auto;
        }
        internal static void SaveChannel(UpdateChannel channel)
        {
            LocalRecord.Write("更新来源",new[]{channel==UpdateChannel.GitHub?"github":channel==UpdateChannel.Tencent?"tencent":"auto"});
        }
        internal static string ReadIndex(Stream stream)
        {
            var data=new byte[Limit+1];int used=0;
            while(used<data.Length)
            {
                int n=stream.Read(data,used,data.Length-used);
                if(n==0)break;
                used+=n;
            }
            if(used==0||used>Limit)throw new InvalidDataException("腾讯云版本清单长度异常。");
            return Encoding.ASCII.GetString(data,0,used);
        }
        static string ReadIndexUrl(string address,CancellationToken cancel)
        {
            using(var response=Request(address,"GET",4500,cancel))
            {
                if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>Limit)
                    throw new InvalidDataException("腾讯云版本清单不可用。");
                using(var stream=response.GetResponseStream())return ReadIndex(stream);
            }
        }
        internal static bool MirrorAssetAvailable(int status,long size,string contentType)
        {
            string kind=(contentType??"").Split(';')[0].Trim().ToLowerInvariant();
            return status==200&&size>0&&(kind==""||kind=="application/zip"||
                   kind=="application/x-zip-compressed"||kind=="application/octet-stream"||kind=="binary/octet-stream"||kind=="application/x-zip");
        }
        static bool MirrorExists(string address,CancellationToken cancel)
        {
            using(var response=Request(address,"HEAD",4500,cancel))
                return MirrorAssetAvailable((int)response.StatusCode,response.ContentLength,response.ContentType);
        }
        internal static ReleaseCheck QueryMirror(Version current,Func<string,string> index,Func<string,bool> exists)
        {
            // SHA256SUMS.txt is the only mutable object in the directory. Only consume the
            // canonical file name, and reconstruct every URL relative to the compiled root.
            string text=index(TencentBase+"SHA256SUMS.txt");
            if(text==null||text.Length>Limit)throw new InvalidDataException("腾讯云版本清单不可用。");
            var m=Regex.Match(text,@"\A[0-9a-fA-F]{64}  SimpleDesk-v([0-9]{1,10}\.[0-9]{1,10}\.[0-9]{1,10})-win-x64\.zip(?:\r?\n)?\z",RegexOptions.CultureInvariant);
            Version tag;
            if(!m.Success||!System.Version.TryParse(m.Groups[1].Value,out tag)||tag.ToString(3)!=m.Groups[1].Value)
                throw new InvalidDataException("腾讯云版本清单格式不正确。");
            if(tag<=current)return new ReleaseCheck(tag,null,UpdateChannel.Tencent);
            string file="SimpleDesk-v"+tag+"-win-x64.zip";
            if(!exists(TencentBase+file))throw new InvalidDataException("腾讯云安装包尚未就绪。");
            return new ReleaseCheck(tag,file,UpdateChannel.Tencent);
        }
        internal static ReleaseCheck Route(UpdateChannel choice,Func<ReleaseCheck> tencent,Func<ReleaseCheck> github)
        {
            if(choice==UpdateChannel.GitHub)return github();
            if(choice==UpdateChannel.Tencent)return tencent();
            try{return tencent();}
            catch(WebException){}
            catch(InvalidDataException){}
            catch(IOException){}
            catch(TimeoutException){}
            return github();
        }
        internal static ReleaseCheck Check(Version current,UpdateChannel choice)
        {
            return Check(current,choice,CancellationToken.None);
        }
        internal static ReleaseCheck Check(Version current,UpdateChannel choice,CancellationToken cancel)
        {
            return Route(choice,()=>QueryMirror(current,url=>ReadIndexUrl(url,cancel),url=>MirrorExists(url,cancel)),
                ()=>CheckGitHub(current,cancel));
        }
    }
}
