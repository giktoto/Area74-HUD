using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using Microsoft.Win32;

[DataContract]
public sealed class ReleaseManifest {
 [DataMember(Name="version",IsRequired=true)] public string Version;
 [DataMember(Name="sha256",IsRequired=true)] public string Sha256;
 [DataMember(Name="setup_sha256",IsRequired=true)] public string SetupSha256;
 [DataMember(Name="requires_setup")] public bool RequiresSetup;
}
[DataContract]
sealed class GitHubLatest {[DataMember(Name="tag_name")]public string Tag;[DataMember(Name="draft")]public bool Draft;[DataMember(Name="prerelease")]public bool Prerelease;}
public static class Area74Updates {
 public const string Repository="https://github.com/giktoto/Area74-HUD";
 public const string PublisherThumbprint="2F8FA82468D6B6C93F0540AB0881A96D819049F6";
 public const string Family="Area74.LocalHUD_eyf6348t1pfzr";
 public const string Version="2.59.0.0";
 public static string StateDirectory{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74Setup");}}
 static string SkipValue{get{return "UpdateSkipUntilUtc";}}
 public static bool SkipCheck(){try{var value=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Area74HUD",SkipValue,"") as string;long ticks;return Int64.TryParse(value,out ticks)&&DateTime.UtcNow.Ticks<ticks;}catch{return false;}}
 public static bool SkipFor(int minutes){try{using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Area74HUD"))key.SetValue(SkipValue,DateTime.UtcNow.AddMinutes(minutes).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));return true;}catch{return false;}}
 static bool IsSha(string hash){return hash!=null&&hash.Length==64&&hash.All(c=>Uri.IsHexDigit(c));}
 public static ReleaseManifest Parse(byte[] bytes){
  if(bytes==null||bytes.Length>16384)throw new InvalidDataException("Некорректный манифест обновления.");
  ReleaseManifest value;using(var stream=new MemoryStream(bytes))value=(ReleaseManifest)new DataContractJsonSerializer(typeof(ReleaseManifest)).ReadObject(stream);
  Version version;if(value==null||!System.Version.TryParse(value.Version,out version)||version.Revision<0||version.ToString()!=value.Version||!IsSha(value.Sha256)||!IsSha(value.SetupSha256))throw new InvalidDataException("Неверные данные версии или SHA-256.");return value;
 }
 static bool Allowed(Uri uri){return uri.Scheme==Uri.UriSchemeHttps&&(uri.Host.Equals("github.com",StringComparison.OrdinalIgnoreCase)||uri.Host.Equals("api.github.com",StringComparison.OrdinalIgnoreCase)||uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase));}
 static HttpWebResponse Open(string url,int timeout){
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  var uri=new Uri(url);if(!Allowed(uri))throw new InvalidDataException("Недопустимый адрес обновления.");
  for(int i=0;i<5;i++){
   if(!Allowed(uri))throw new InvalidDataException("Недопустимый адрес перенаправления.");
   var req=(HttpWebRequest)WebRequest.Create(uri);req.UserAgent="AREA74-HUD/"+Version;req.Timeout=timeout;req.ReadWriteTimeout=timeout;req.AllowAutoRedirect=false;req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);req.Headers[HttpRequestHeader.CacheControl]="no-cache";
   var response=(HttpWebResponse)req.GetResponse();int code=(int)response.StatusCode;if(code>=300&&code<400){string location=response.Headers[HttpResponseHeader.Location];response.Dispose();if(String.IsNullOrEmpty(location))throw new IOException("GitHub не вернул адрес файла.");uri=new Uri(uri,location);continue;}return response;
  }
  throw new IOException("Слишком много перенаправлений.");
 }
 static void CopyBounded(Stream source,Stream target,long max){byte[] buffer=new byte[32768];long total=0;int n;while((n=source.Read(buffer,0,buffer.Length))>0){total+=n;if(total>max)throw new IOException("Файл обновления превышает допустимый размер.");target.Write(buffer,0,n);}}
 static byte[] FetchSmall(string url,int max){using(var response=Open(url,5000))using(var stream=response.GetResponseStream())using(var bytes=new MemoryStream()){CopyBounded(stream,bytes,max);return bytes.ToArray();}}
 public static ReleaseManifest Latest(){
  string tag=null;
  try{var data=FetchSmall("https://api.github.com/repos/giktoto/Area74-HUD/releases/latest",256*1024);using(var stream=new MemoryStream(data)){
   var release=(GitHubLatest)new DataContractJsonSerializer(typeof(GitHubLatest)).ReadObject(stream);System.Version v;
   if(release!=null&&!release.Draft&&!release.Prerelease&&release.Tag!=null&&release.Tag.StartsWith("v")&&System.Version.TryParse(release.Tag.Substring(1),out v)&&v.Revision>=0&&release.Tag=="v"+v.ToString())tag=release.Tag;
  }}catch(WebException){}catch(IOException){}catch(SerializationException){}
  if(tag==null)return Parse(FetchSmall(Repository+"/releases/latest/download/update.json?check="+DateTime.UtcNow.Ticks,16384));
  var manifest=Parse(FetchSmall(Repository+"/releases/download/"+tag+"/update.json",16384));if("v"+manifest.Version!=tag)throw new InvalidDataException("Версия манифеста не совпадает с тегом GitHub.");return manifest;
 }

 public static bool IsNewer(ReleaseManifest release,string installed){return new System.Version(release.Version)>new System.Version(installed);}
 public static string HashFile(string path){using(var input=File.OpenRead(path))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();}
 public static string Download(ReleaseManifest release,bool setup,string directory){
  Directory.CreateDirectory(directory);string name=setup?"Area74-Setup.exe":"Area74.msix",hash=setup?release.SetupSha256:release.Sha256;
  string path=Path.Combine(directory,"area74-"+release.Version+"-"+Guid.NewGuid().ToString("N")+(setup?".exe":".msix"));
  try{using(var response=Open(Repository+"/releases/download/v"+release.Version+"/"+name,15000))using(var source=response.GetResponseStream())using(var target=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){CopyBounded(source,target,100*1024*1024);}if(!String.Equals(HashFile(path),hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Контрольная сумма обновления не совпадает.");return path;}catch{if(File.Exists(path))File.Delete(path);throw;}
 }
 public static void VerifyPackage(string path,string version){
  using(var zip=ZipFile.OpenRead(path)){
   var manifest=zip.GetEntry("AppxManifest.xml");var signature=zip.GetEntry("AppxSignature.p7x");if(manifest==null||signature==null||manifest.Length>128*1024||signature.Length>1024*1024)throw new InvalidDataException("MSIX не содержит ожидаемую подпись или манифест.");
   using(var stream=manifest.Open())using(var xml=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})){
    xml.MoveToContent();if(!xml.ReadToDescendant("Identity",xml.NamespaceURI)||xml.GetAttribute("Name")!="Area74.LocalHUD"||xml.GetAttribute("Publisher")!="CN=Area74Local"||xml.GetAttribute("Version")!=version||xml.GetAttribute("ProcessorArchitecture")!="x64")throw new InvalidDataException("Идентификатор MSIX не соответствует AREA 74.");
   }
   using(var input=signature.Open())using(var buffer=new MemoryStream()){
    input.CopyTo(buffer);byte[] signed=buffer.ToArray();if(signed.Length<8||Encoding.ASCII.GetString(signed,0,4)!="PKCX")throw new InvalidDataException("Неизвестный формат подписи MSIX.");
    var cms=new SignedCms();cms.Decode(signed.Skip(4).ToArray());cms.CheckSignature(true);
    if(cms.SignerInfos.Count!=1||cms.SignerInfos[0].Certificate==null||!String.Equals(cms.SignerInfos[0].Certificate.Thumbprint,PublisherThumbprint,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Обновление подписано другим издателем.");
   }
  }
  // Add-AppxPackage independently validates the signed content and block map.
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct TrustFile{public uint Size;[MarshalAs(UnmanagedType.LPWStr)]public string Path;public IntPtr File,KnownSubject;}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct TrustData{public uint Size;public IntPtr Policy,Client;public uint UI,Revocation,Choice;public IntPtr File;public uint StateAction;public IntPtr State;public IntPtr Url;public uint Flags,UIContext;public IntPtr SignatureSettings;}
 [DllImport("wintrust.dll",ExactSpelling=true,PreserveSig=true,SetLastError=false)] static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,ref TrustData data);
 public static void VerifySetup(string path){
  var file=new TrustFile{Size=(uint)Marshal.SizeOf(typeof(TrustFile)),Path=path};IntPtr pointer=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFile)));
  try{Marshal.StructureToPtr(file,pointer,false);var data=new TrustData{Size=(uint)Marshal.SizeOf(typeof(TrustData)),UI=2,Choice=1,File=pointer,Flags=0x1000};var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");int result=WinVerifyTrust(new IntPtr(-1),ref action,ref data);if(result!=0)throw new InvalidDataException("Windows не подтвердила подпись установщика: "+result.ToString("X8"));}
  finally{Marshal.DestroyStructure(pointer,typeof(TrustFile));Marshal.FreeHGlobal(pointer);}
  using(var raw=X509Certificate.CreateFromSignedFile(path))using(var cert=new X509Certificate2(raw))if(!String.Equals(cert.Thumbprint,PublisherThumbprint,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Установщик подписан другим издателем.");
 }
 public static bool DelegateIfNew(){
  if(SkipCheck())return false;
  try{var release=Latest();if(!IsNewer(release,Version))return false;string launcher=Path.Combine(StateDirectory,"Area74Setup.exe");if(!File.Exists(launcher))return false;
   System.Version helper;if(!System.Version.TryParse(FileVersionInfo.GetVersionInfo(launcher).FileVersion,out helper)||helper<new System.Version("2.50.0.0"))return false;VerifySetup(launcher);
   Process.Start(new ProcessStartInfo(launcher,"--update-launch "+Process.GetCurrentProcess().Id){UseShellExecute=true});return true;
  }catch(Exception){return false;}
 }
}








