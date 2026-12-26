using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Reflection;
using System.Linq;

namespace Next {
internal sealed class ReleaseClient {
    internal const string Repo="bboyJohnn/SF3-Next";
    const string Api="https://api.github.com/repos/"+Repo+"/releases";
    // Portable builds without app.config can inherit older CLR defaults.
    // Preserve OS negotiation when active. Only extend a legacy protocol list
    // missing TLS 1.2. The normal Windows certificate checks are unchanged.
    static void EnsureTls(){
        var enabled=ServicePointManager.SecurityProtocol;
        if(enabled!=SecurityProtocolType.SystemDefault&&(enabled&SecurityProtocolType.Tls12)==0)
            ServicePointManager.SecurityProtocol=enabled|SecurityProtocolType.Tls12;
    }
    internal sealed class HttpFailure:IOException {
        internal readonly int Status;
        internal HttpFailure(int status){Status=status;}
    }

    internal sealed class RateLimited:IOException {
        internal readonly DateTimeOffset RetryAt;
        internal RateLimited(DateTimeOffset retryAt){RetryAt=retryAt;}
    }
    static long pauseUntil;
    // Respect both secondary limits (Retry-After) and a depleted API quota.
    // Called for HTTP errors only, never on a successful or redirected request.
    internal static DateTimeOffset? RetryTime(int status,string retry,string remaining,string reset,DateTimeOffset now){
        if(retry!=null){
            if(int.TryParse(retry,out var seconds)&&seconds>=0)
                return now.AddSeconds(Math.Max(1,seconds));
            if(DateTimeOffset.TryParseExact(retry,"r",System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal,out var stamp)&&stamp>now)return stamp;
        }
        if((status==429||status==403)&&remaining=="0"&&long.TryParse(reset,out var epoch)&&
            epoch>now.ToUnixTimeSeconds()&&epoch<=DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            return DateTimeOffset.FromUnixTimeSeconds(epoch);
        if(status==429||(status==403&&remaining=="0")||retry!=null)return now.AddMinutes(1);
        return null;
    }
    const string Downloads="https://github.com/"+Repo+"/releases/download/";
    const int MaxZip=256*1024*1024;
    internal static readonly Version Current=Assembly.GetExecutingAssembly().GetName().Version;
    internal Version Version {get; private set;}
    internal string Digest {get; private set;}
    internal string Url {get; private set;}
    internal long Size {get; private set;}
    internal string Notes {get; private set;}
    // GitHub body is untrusted text. Render a short preview, never XAML or HTML.
    static string Preview(string markdown){
        if(string.IsNullOrWhiteSpace(markdown))return "";
        var text=markdown.Length>4096?markdown.Substring(0,4096)+"…":markdown;
        text=Regex.Replace(text,@"[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f\u202a-\u202e\u2066-\u2069]","");
        text=Regex.Replace(text.Replace("\r",""),@"(?m)^#{1,6}[ \t]+","");
        text=Regex.Replace(text,@"(?m)^[ \t]*[-*][ \t]+","• ");
        return text.Replace("**","").Replace("\x60","").Trim();
    }
    public sealed class Entry {
        public string body {get;set;}
        public string tag_name {get;set;}
        public bool? draft {get;set;}
        public bool? prerelease {get;set;}
        public Asset[] assets {get;set;}
    }
    public sealed class Asset {
        public string name {get;set;}
        public string digest {get;set;}
        public string browser_download_url {get;set;}
        public string state {get;set;}
        public long size {get;set;}
    }
    static Entry[] Parse(string json){
        var parser=new JavaScriptSerializer {MaxJsonLength=2*1024*1024, RecursionLimit=48};
        return parser.Deserialize<Entry[]>(json)??throw new InvalidDataException();
    }
    internal static ReleaseClient Select(string json, Version installed)=>Choose(Parse(json),installed);
    static ReleaseClient Choose(Entry[] items, Version installed){
        ReleaseClient best=null;
        Version newest=null;
        foreach(var item in items){
            if(!IsStable(item))continue;
            string tag=item.tag_name,number=tag.TrimStart('v');
            var v=new Version(number+".0");
            if(v<=installed)continue;
            if(newest==null||v>newest)newest=v;
            // Old launchers only understand the flat -x64.zip. Never bypass
            // validation of a published portable build by silently downgrading.
            var assets=item.assets??new Asset[0];
            string prefix="SF3-Next-"+number;
            string filename=prefix+(UpdateInstall.InSystem?"-windows-x64.zip":"-portable-x64.zip");
            if(!UpdateInstall.InSystem && !assets.Any(a=>a!=null&&a.name==filename))filename=prefix+"-x64.zip";
            var found=assets.Where(a=>a!=null&&a.name==filename).ToArray();
            if(found.Length!=1)continue;
            var asset=found[0];
            string url=Downloads+tag+"/"+filename;
            if(asset.state!="uploaded"||asset.size<=0||asset.size>MaxZip||
                !string.Equals(asset.browser_download_url,url,StringComparison.OrdinalIgnoreCase)||
                !Regex.IsMatch(asset.digest??"", @"\Asha256:[0-9a-fA-F]{64}\z"))continue;
            if(best==null||v>best.Version)best=new ReleaseClient{Version=v,Url=url,Digest=asset.digest.Substring(7),Size=asset.size,Notes=Preview(item.body)};
        }
        if(newest!=null&&best?.Version!=newest)throw new InvalidDataException("Release asset unavailable");
        return best;
    }
    internal static ReleaseClient Check(CancellationToken cancel){
        return Resolve(Current,latest=>{
            cancel.ThrowIfCancellationRequested();
            using(var m=new MemoryStream()){
                Fetch(Api+(latest?"/latest":"?per_page=30"),m,0,cancel,null);
                return Encoding.UTF8.GetString(m.ToArray());
            }
        });
    }

    static bool IsStable(Entry item){
        if(item==null||item.draft!=false||item.prerelease!=false)return false;
        string tag=item.tag_name??"";
        if(!Regex.IsMatch(tag,@"\Av?(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\.(?:0|[1-9][0-9]{0,4})\z"))return false;
        var v=new Version(tag.TrimStart('v'));
        return v.Major<=65534&&v.Minor<=65534&&v.Build<=65534;
    }
    // A single list request covers both a pending update and an up-to-date
    // installation. /latest is a bounded fallback, not a second poll per boot.
    internal static ReleaseClient Resolve(Version installed,Func<bool,string> read){
        Entry[] first=null;
        try{
            first=Parse(read(false));
            if(first.Any(IsStable))return Choose(first,installed);
        }catch(RateLimited){throw;}
        catch(HttpFailure error) when(error.Status==403||error.Status==407){throw;}
        catch(WebException error) when(error.Status==WebExceptionStatus.TrustFailure||
            error.Status==WebExceptionStatus.SecureChannelFailure){throw;}
        catch(Exception ex) when(ex is WebException||ex is IOException||ex is InvalidDataException||
                                 ex is ArgumentException||ex is InvalidOperationException){
            // A partial response, transient error, or incomplete asset list.
        }
        Entry[] second=Parse("["+read(true)+"]");
        if(second.Length!=1||!IsStable(second[0]))throw new InvalidDataException("Release metadata unavailable");
        // Preserve the highest observed version if the fall-back endpoint is stale.
        return Choose(first==null?second:first.Concat(second).ToArray(),installed);
    }
    internal sealed class Transfer {
        long received;
        internal long Bytes=>Interlocked.Read(ref received);
        internal void Report(long bytes)=>Interlocked.Exchange(ref received,bytes);
    }
    internal string Download(CancellationToken cancel, Transfer progress){
        var path=Path.Combine(Path.GetTempPath(),"sf3-release-"+Guid.NewGuid().ToString("N")+".zip");
        bool created=false;
        try{
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                for(int attempt=0;;attempt++){
                    try{Fetch(Url,output,Size,cancel,progress);break;}
                    catch(Exception error) when(attempt<2 && !cancel.IsCancellationRequested &&
                        (error is EndOfStreamException || error is HttpFailure failure&&failure.Status>=500 ||
                         error is WebException we&&we.Status!=WebExceptionStatus.TrustFailure&&
                         we.Status!=WebExceptionStatus.SecureChannelFailure)){
                        // Resume only from bytes actually written to our private temporary file.
                        if(output.Length==Size)break; // Prepare still checks full SHA-256.
                        if(cancel.WaitHandle.WaitOne(500<<attempt))cancel.ThrowIfCancellationRequested();
                    }
                }
            }
            cancel.ThrowIfCancellationRequested();
            progress?.Report(Size);
            return UpdateInstall.Prepare(path,Digest,Version,UpdateInstall.InSystem || Url.EndsWith("-portable-x64.zip",StringComparison.Ordinal));
        }finally{
            if(created)try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
#if INSTALL_TEST
    // Only the test executable can substitute a loopback transport for GitHub.
    internal void SetTestEndpoint(int port){Url="http://127.0.0.1:"+port+"/test-portable-x64.zip";}
    internal static void TestMetadata(int port){
        using(var m=new MemoryStream())Fetch("http://127.0.0.1:"+port+"/releases",m,0,CancellationToken.None,null);
    }
    internal static void ResetTestPause(){Interlocked.Exchange(ref pauseUntil,0);}
#endif
    static HttpWebResponse Response(HttpWebRequest request,CancellationToken cancel){
        var until=Interlocked.Read(ref pauseUntil);
        if(until>DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            throw new RateLimited(DateTimeOffset.FromUnixTimeSeconds(until));
        try{return (HttpWebResponse)request.GetResponse();}
        catch(WebException error){
            using(var response=error.Response as HttpWebResponse){
                cancel.ThrowIfCancellationRequested();
                if(response!=null){
                    var retry=RetryTime((int)response.StatusCode,response.Headers["Retry-After"],
                        response.Headers["X-RateLimit-Remaining"],response.Headers["X-RateLimit-Reset"],DateTimeOffset.UtcNow);
                    if(retry.HasValue){
                        Interlocked.Exchange(ref pauseUntil,retry.Value.ToUnixTimeSeconds()+1);
                        throw new RateLimited(retry.Value);
                    }
                    // Do not hand a disposed response to a catch filter or the UI.
                    throw new HttpFailure((int)response.StatusCode);
                }
            }
            throw;
        }
    }
    static void Fetch(string url, Stream target,long expected,CancellationToken cancel,Transfer progress){
        bool zip=expected!=0;
        var uri=new Uri(url);
        if(uri.Scheme==Uri.UriSchemeHttps)EnsureTls();
        for(int hops=0;hops<=3;hops++){
            cancel.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.AllowAutoRedirect=false;
            long offset=zip?target.Position:0;
            if(offset>0)req.AddRange((int)offset);
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            req.Timeout=req.ReadWriteTimeout=zip?60000:5500;
            req.UserAgent="SF3-Next/"+Current.ToString(3);
            req.Accept=zip?"application/octet-stream":"application/vnd.github+json";
            using(cancel.Register(req.Abort))
            using(var res=Response(req,cancel)){
                int code=(int)res.StatusCode;
                if(zip&&(code==301||code==302||code==303||code==307||code==308)){
                    Uri next;
                    if(!Uri.TryCreate(uri,res.Headers["Location"],out next)||next.Scheme!="https"||
                       !next.IsDefaultPort||next.UserInfo.Length!=0||
                       !(next.Host=="release-assets.githubusercontent.com"||next.Host=="objects.githubusercontent.com"||
                         next.Host=="github.com"&&next.AbsoluteUri.StartsWith(Downloads,StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException();
                    uri=next;continue;
                }
                long max=zip?expected:2*1024*1024;
                if(code==206 && offset>0){
                    string range="bytes "+offset+"-"+(expected-1)+"/"+expected;
                    if(res.Headers["Content-Range"]!=range)throw new InvalidDataException();
                }else if(code==200){
                    // Some object stores ignore Range. Discard the partial bytes first.
                    if(offset>0){target.SetLength(0);target.Position=0;offset=0;progress?.Report(0);}
                }else throw new InvalidDataException();
                if(res.ContentLength>max-offset)throw new InvalidDataException();
                using(var input=res.GetResponseStream()){
                    var buf=new byte[65536];int n;long total=offset;
                    for(;;){
                        try{n=input.Read(buf,0,buf.Length);}
                        catch(IOException error) when(zip){throw new EndOfStreamException("Transfer interrupted",error);}
                        if(n==0)break;
                        cancel.ThrowIfCancellationRequested();
                        if((total+=n)>max)throw new InvalidDataException();
                        target.Write(buf,0,n);
                        if(zip)progress?.Report(total);
                    }
                    if(zip&&total!=expected)throw new EndOfStreamException();
                    if(total==0)throw new InvalidDataException();
                }
                return;
            }
        }
        throw new InvalidDataException();
    }
}
}
