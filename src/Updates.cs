using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace KOT {
  internal sealed class UpdateFile {
    public string path {get;set;}
    public string sha256 {get;set;}
    public long size {get;set;}
  }
  internal sealed class UpdateManifest {
    public int schema {get;set;}
    public string version {get;set;}
    public UpdateFile[] files {get;set;}
  }
  internal sealed class ReleaseAsset {
    public string name {get;set;}
    public string digest {get;set;}
    public string state {get;set;}
    public string browser_download_url {get;set;}
    public long size {get;set;}
  }
  internal sealed class GitHubRelease {
    public string tag_name {get;set;}
    public bool draft {get;set;}
    public bool prerelease {get;set;}
    public ReleaseAsset[] assets {get;set;}
  }
  internal sealed class UpdateOffer {
    public string Tag;
    public UpdateManifest Manifest;
    public List<UpdateFile> Changed;
    public Dictionary<string,ReleaseAsset> Assets;
    public long Bytes;
    public string Notes {get{return Updates.ReleasesPage+"/tag/"+Tag;}}
  }

  internal static class Updates {
    const string Api="https://api.github.com/repos/superboss555/KOT_Windows/releases/latest";
    internal const string ReleasesPage="https://github.com/superboss555/KOT_Windows/releases";
    internal const string ManifestName="kot-update-v2.json", LegacyManifestName="kot-update.json", ApplicationName="KOT Windows.exe";
    // The executable and the versioned artwork are distributed as separate files.
    internal const long MaxFile=128L*1024*1024, MaxExe=256L*1024*1024, MaxTotal=512L*1024*1024;
    static readonly Regex Hex=new Regex(@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant);
    static readonly Regex StableVersion=new Regex(@"\A(?:0|[1-9][0-9]{0,5})\.(?:0|[1-9][0-9]{0,5})\.(?:0|[1-9][0-9]{0,5})\z",RegexOptions.CultureInvariant);
    const string PhaseName=@"(?:dawn|day|dusk|night)";
    const string Slug=@"[a-z0-9](?:[a-z0-9-]{0,62}[a-z0-9])?";
    // These folders contain data only. Allow future art names, but never arbitrary
    // file extensions, subdirectories, relative paths or DOS device names.
    static readonly Regex ArtPath=new Regex(@"\Aassets/neon-(?:public|v[1-9][0-9]{0,2})/(?:"+
      PhaseName+@"\.jpg|signature\.png|"+
      @"(?:background|underlay|lockscreen|lockscreen-ring)/"+PhaseName+@"\.jpg|"+
      @"background/(?:photo-"+PhaseName+@"\.jpg|"+Slug+"-"+PhaseName+@"\.png)|"+
      @"foreground/(?!(?:con|prn|aux|nul|com[1-9]|lpt[1-9])\.)"+Slug+@"\.png|"+
      @"(?:shade|static)/"+PhaseName+@"\.png|stars/"+PhaseName+@"\.txt)\z",RegexOptions.CultureInvariant);
    internal static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=1024*1024,RecursionLimit=24};}
    internal static bool Allowed(string p){
      return p==ApplicationName||p=="assets/kot.ico"||p=="README.md"||p=="ART-CREDITS.md"||p=="LOCATION-DATA-LICENSE.md"||p=="Restart-KOT.ps1"||
        (p!=null&&ArtPath.IsMatch(p));
    }
    internal static bool IsNewer(string next,string current){
      return next!=null&&current!=null&&StableVersion.IsMatch(next)&&StableVersion.IsMatch(current)&&new Version(next)>new Version(current);
    }
    internal static bool CanInstall(string next,string current,bool bridge){
      return IsNewer(next,current)||(bridge&&next!=null&&next==current&&StableVersion.IsMatch(next));
    }
    internal static bool IsBridge {
      get {
#if KOT_UPDATE_BRIDGE
        return true;
#else
        return false;
#endif
      }
    }
    internal static void ValidateLegacyBridge(UpdateManifest m,string version){
      Validate(m,version);
      // The 1.1.4 validator accepts only its original paths, a maximum of
      // 100 entries and 128 MiB per file. An EXE-only manifest is compatible.
      if(m.files.Length!=1||m.files[0].path!=ApplicationName||m.files[0].size>MaxFile)
        throw new InvalidDataException("The 1.1.4 bridge manifest must contain only a compatible executable.");
    }
    internal static bool HashValid(string hash){return hash!=null&&Hex.IsMatch(hash);}
    internal static string AssetName(string hash){return "kot-file-"+hash+".bin";}
    internal static string Digest(string path){
      using(var file=File.OpenRead(path))return Digest(file);
    }
    static string Digest(Stream input){
      using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    static string Digest(byte[] bytes){using(var s=new MemoryStream(bytes,false))return Digest(s);}
    internal static string Destination(string root,string relative){
      if(!Allowed(relative))throw new InvalidDataException("Недопустимый путь файла обновления.");
      string here=Path.GetFullPath(root);
      SafeEntry(here);
      foreach(string part in relative.Split('/')){
        here=Path.Combine(here,part);
        SafeEntry(here);
      }
      return here;
    }
    internal static void SafeEntry(string path){
      try{
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Обновление через ссылки и точки перенаправления не поддерживается.");
      }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
    }
    internal static void Validate(UpdateManifest m,string version){
      if(m==null||m.schema!=1||m.version!=version||version==null||!StableVersion.IsMatch(version)||m.files==null||m.files.Length<1||m.files.Length>512)
        throw new InvalidDataException("Некорректный список файлов обновления.");
      var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      long total=0;
      foreach(var f in m.files){
        if(f==null||!Allowed(f.path)||!paths.Add(f.path)||!HashValid(f.sha256)||f.size<0||
           (f.path==ApplicationName?f.size==0||f.size>MaxExe:f.size>MaxFile))
          throw new InvalidDataException("Некорректное описание файла обновления.");
        total+=f.size;
        if(total>MaxTotal)throw new InvalidDataException("Слишком большой пакет обновления.");
      }
      if(!paths.Contains(ApplicationName))throw new InvalidDataException("В списке нет KOT Windows.exe.");
    }
    internal static bool Matches(string path,UpdateFile file){
      return File.Exists(path)&&new FileInfo(path).Length==file.size&&Digest(path)==file.sha256;
    }
    internal static List<UpdateFile> Changes(string root,UpdateManifest m){
      var changed=new List<UpdateFile>();
      foreach(var file in m.files)if(!Matches(Destination(root,file.path),file))changed.Add(file);
      return changed;
    }
    internal static UpdateOffer Check(string root,string current){
      return Check(root,current,(url,limit)=>Read(url,limit),IsBridge);
    }
    internal static UpdateOffer Check(string root,string current,Func<string,int,byte[]> read,bool bridge=false){
      var json=Json();
      var release=json.Deserialize<GitHubRelease>(Encoding.UTF8.GetString(read(Api,1024*1024)));
      if(release==null||release.draft||release.prerelease||release.tag_name==null||!release.tag_name.StartsWith("v",StringComparison.Ordinal)
        ||!CanInstall(release.tag_name.Substring(1),current,bridge))return null;
      var offer=new UpdateOffer{Tag=release.tag_name};
      var assets=new Dictionary<string,ReleaseAsset>(StringComparer.Ordinal);
      foreach(var a in release.assets??new ReleaseAsset[0]){
        if(a==null||a.name==null||a.state!="uploaded")continue;
        if(assets.ContainsKey(a.name))throw new InvalidDataException("В релизе повторяются имена файлов.");
        assets.Add(a.name,a);
      }
      ReleaseAsset list;
      if(!assets.TryGetValue(ManifestName,out list))return offer;
      if(list.size<1||list.size>1024*1024||!DigestValid(list.digest))throw new InvalidDataException("Не удалось подтвердить контрольную сумму списка файлов.");
      var bytes=read(Link(offer.Tag,list),(int)list.size);
      if(bytes.Length!=list.size||list.digest!="sha256:"+Digest(bytes))throw new InvalidDataException("Контрольная сумма списка файлов не совпала.");
      var m=json.Deserialize<UpdateManifest>(Encoding.UTF8.GetString(bytes));
      Validate(m,offer.Tag.Substring(1));
      foreach(var f in m.files){
        ReleaseAsset asset;
        if(!assets.TryGetValue(AssetName(f.sha256),out asset)||asset.size!=f.size||asset.digest!="sha256:"+f.sha256)
          throw new InvalidDataException("В релизе нет проверенного файла: "+f.path);
        Link(offer.Tag,asset);
      }
      offer.Manifest=m;offer.Assets=assets;offer.Changed=Changes(root,m);
      if(bridge&&!offer.Changed.Exists(file=>file.path==ApplicationName))
        throw new InvalidDataException("В релизе нет основного приложения для завершения обновления.");
      var needed=new HashSet<string>(StringComparer.Ordinal);
      foreach(var f in offer.Changed)if(needed.Add(f.sha256))offer.Bytes+=f.size;
      return offer;
    }
    static bool DigestValid(string value){return value!=null&&value.StartsWith("sha256:",StringComparison.Ordinal)&&HashValid(value.Substring(7));}
    internal static string Link(string tag,ReleaseAsset file){
      string expected=ReleasesPage+"/download/"+tag+"/"+file.name;
      if(file.browser_download_url!=expected)throw new InvalidDataException("Ссылка на файл не совпадает с релизом KOT Windows.");
      return expected;
    }
    static bool TrustedUrl(Uri uri){
      return uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&
        (uri.Host=="api.github.com"||uri.Host=="github.com"||uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com");
    }
    static Updates(){
      // Old .NET Framework executables default to legacy TLS even when 4.8 is installed.
      ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
    }
    static void Fetch(string url,long limit,Stream output){
      Uri uri=new Uri(url);
      for(int i=0;i<5;i++){
        if(!TrustedUrl(uri))throw new IOException("GitHub перенаправил загрузку на неподдерживаемый адрес.");
        var req=(HttpWebRequest)WebRequest.Create(uri);
        req.AllowAutoRedirect=false;req.Timeout=20000;req.ReadWriteTimeout=25000;req.UserAgent="KOT-Windows/"+ReleaseInfo.Version;
        if(uri.Host=="api.github.com"){req.Accept="application/vnd.github+json";req.Headers["X-GitHub-Api-Version"]="2022-11-28";}
        using(var response=(HttpWebResponse)req.GetResponse()){
          int code=(int)response.StatusCode;
          if(code>=300&&code<400){
            string location=response.Headers["Location"];
            if(String.IsNullOrEmpty(location))throw new IOException("GitHub не указал адрес загрузки.");
            uri=new Uri(uri,location);continue;
          }
          if(code!=200||response.ContentLength>limit)throw new IOException("Ответ GitHub не соответствует ожидаемому размеру.");
          using(var stream=response.GetResponseStream()){
            byte[] buffer=new byte[65536];long total=0;int n;
            while((n=stream.Read(buffer,0,buffer.Length))>0){
              total+=n;if(total>limit)throw new IOException("Файл GitHub превышает ожидаемый размер.");
              output.Write(buffer,0,n);
            }
          }
          return;
        }
      }
      throw new IOException("Слишком много перенаправлений GitHub.");
    }
    static byte[] Read(string url,int max){using(var output=new MemoryStream()){Fetch(url,max,output);return output.ToArray();}}
    internal static void Download(string tag,ReleaseAsset a,string path){
      using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))Fetch(Link(tag,a),a.size,output);
    }
  }
}
