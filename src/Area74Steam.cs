using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using Microsoft.Win32;

public static class Area74Steam {
 public const string Server="62.122.213.162:27015";
 public const string AppId="4000";
 public const string AppShell="shell:AppsFolder\\Area74.LocalHUD_eyf6348t1pfzr!Hud";
 public static string FindSteam(){
  var paths=new List<string>();
  foreach(string key in new[]{@"HKEY_CURRENT_USER\Software\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam",@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam"}){
   try{var exe=Registry.GetValue(key,"SteamExe",null) as string;if(!String.IsNullOrEmpty(exe))paths.Add(exe);var home=Registry.GetValue(key,"InstallPath",null) as string??Registry.GetValue(key,"SteamPath",null) as string;if(!String.IsNullOrEmpty(home))paths.Add(Path.Combine(home,"steam.exe"));}catch{}
  }
  paths.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam","steam.exe"));
  return paths.FirstOrDefault(File.Exists);
 }
 public static List<string> Libraries(string steam){
  var roots=new List<string>();if(String.IsNullOrEmpty(steam))return roots;
  string home=Path.GetDirectoryName(steam);roots.Add(home);
  foreach(string path in new[]{Path.Combine(home,"steamapps","libraryfolders.vdf"),Path.Combine(home,"config","libraryfolders.vdf")}){
   if(!File.Exists(path))continue;
   try{foreach(Match m in Regex.Matches(File.ReadAllText(path),@"(?im)^\s*""(?:path|\d+)""\s*""([^""\r\n]+)""")){
    string value=m.Groups[1].Value.Replace(@"\\",@"\");if(Path.IsPathRooted(value)&&Directory.Exists(value)&&!roots.Any(x=>String.Equals(x,value,StringComparison.OrdinalIgnoreCase)))roots.Add(value);
   }}catch(IOException){}
  }
  return roots;
 }
 public static bool IsGame(string root){
  if(String.IsNullOrWhiteSpace(root))return false;
  return Directory.Exists(root)&&File.Exists(Path.Combine(root,"garrysmod","gameinfo.txt"))&&(File.Exists(Path.Combine(root,"gmod.exe"))||File.Exists(Path.Combine(root,"gmod_win64.exe"))||File.Exists(Path.Combine(root,"bin","win64","gmod.exe"))||File.Exists(Path.Combine(root,"bin","win64","gmod_win64.exe"))||File.Exists(Path.Combine(root,"hl2.exe")));
 }
 public static string NormalizeGame(string path){
  if(String.IsNullOrWhiteSpace(path))return null;
  string root;try{root=Path.GetFullPath(path.Trim(' ','"')).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}catch(ArgumentException){return null;}catch(NotSupportedException){return null;}catch(PathTooLongException){return null;}
  if(String.Equals(Path.GetFileName(root),"garrysmod",StringComparison.OrdinalIgnoreCase)&&File.Exists(Path.Combine(root,"gameinfo.txt")))root=Path.GetDirectoryName(root);
  return IsGame(root)?root:null;
 }
 public static string FindGame(string steam){
  var libraries=Libraries(steam);
  foreach(string library in libraries){
   string apps=Path.Combine(library,"steamapps"),manifest=Path.Combine(apps,"appmanifest_4000.acf");if(!File.Exists(manifest))continue;
   try{var m=Regex.Match(File.ReadAllText(manifest),@"(?i)""installdir""\s*""([^""]+)""");if(m.Success){string candidate=Path.Combine(apps,"common",m.Groups[1].Value);if(IsGame(candidate))return candidate;}}catch(IOException){}
  }
  try{string configured=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Area74HUD","GameRoot",null) as string;if(IsGame(configured))return configured;}catch{}
  foreach(string library in libraries){string candidate=Path.Combine(library,"steamapps","common","GarrysMod");if(IsGame(candidate))return candidate;}
  return null;
 }
 public static Process FindRunningGame(){
  foreach(string n in new[]{"gmod_win64","gmod","hl2"})foreach(var p in Process.GetProcessesByName(n)){
   try{if(p.MainWindowHandle!=IntPtr.Zero&&p.MainWindowTitle.StartsWith("Garry",StringComparison.OrdinalIgnoreCase))return p;}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}p.Dispose();
  }
  return null;
 }
 public static bool AnyGameRunning(){using(var p=FindRunningGame()){if(p!=null)return true;}foreach(string n in new[]{"gmod","gmod_win64"})foreach(var p in Process.GetProcessesByName(n)){using(p){try{if(!p.HasExited)return true;}catch(InvalidOperationException){}}}return false;}
 public static bool OnTarget(string root){
  if(String.IsNullOrEmpty(root))return false;string path=Path.Combine(root,"garrysmod","console.log");
  try{using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   long end=f.Length;while(end>0){long from=Math.Max(0,end-1024*1024);int count=(int)(end-from);var bytes=new byte[count];f.Position=from;int read=f.Read(bytes,0,count);
    var changes=Regex.Matches(Encoding.UTF8.GetString(bytes,0,read),@"(?im)^(?:Connected to\s+([^\s]+)|Connecting to[^\r\n]*|Disconnect(?:ed|ing)?:[^\r\n]*|Disconnect from server[^\r\n]*)");
    if(changes.Count!=0){var last=changes[changes.Count-1];return last.Groups[1].Success&&last.Groups[1].Value.TrimEnd('.')==Server;}
    if(from==0)break;end=from+512;
   }return false;
  }}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 public static string LaunchArguments(bool prepared){return "-applaunch "+AppId+" -condebug -windowed -noborder"+(prepared?" +exec area74_boot.cfg":"")+" +connect "+Server;}
 public static void Connect(){
  string steam=FindSteam(),root=FindGame(steam);using(var running=FindRunningGame()){
   if(running!=null){if(OnTarget(root))return;Process.Start(new ProcessStartInfo("steam://connect/"+Server){UseShellExecute=true});return;}
  }
  if(steam==null||root==null)throw new IOException("Steam или Garry’s Mod не найдены. Проверь установку игры в Steam.");
  bool prepared=File.Exists(Path.Combine(root,"garrysmod","cfg","area74_boot.cfg"));
  Process.Start(new ProcessStartInfo(steam,LaunchArguments(prepared)){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(steam)});
 }
 public static void OpenHud(){Process.Start(new ProcessStartInfo("explorer.exe",AppShell){UseShellExecute=true});}
}
// Resource layout in the same 480-unit coordinate system as the game chat.
public sealed class HudChatLayout {
 public const int Minimum=70,Maximum=130,Default=100;
 public readonly int Percent,Width,Height,ChatX,ChatY,ChatWidth,ChatHeight,HistoryX,HistoryY,HistoryWidth,HistoryHeight;
 public HudChatLayout(int percent){
  Percent=Math.Max(Minimum,Math.Min(Maximum,percent));
  Width=Scale(236);Height=Scale(198);ChatX=Scale(5);ChatY=480-Height+Scale(10);
  ChatWidth=Scale(226);ChatHeight=Scale(178);HistoryX=Scale(10);HistoryY=Scale(17);HistoryWidth=Scale(206);HistoryHeight=Scale(133);
 }
 int Scale(int v){return (int)Math.Round(v*Percent/100.0,MidpointRounding.AwayFromZero);}
 static readonly Encoding EncodingResource=Encoding.GetEncoding(28591);
 static string Block(string text,string name,Func<string,string> transform){
  var pattern=new Regex(@"(?im)(^[ \t]*""?"+Regex.Escape(name)+@"""?[ \t]*(?:\r?\n[ \t]*)?\{)([^{}]*)(\})");
  if(!pattern.IsMatch(text))throw new IOException("Отсутствует блок игрового чата: "+name);
  return pattern.Replace(text,m=>m.Groups[1].Value+transform(m.Groups[2].Value)+m.Groups[3].Value,1);
 }
 static string Fields(string text,params object[] fields){
  for(int i=0;i<fields.Length;i+=2){var re=new Regex(@"(?im)^([ \t]*""?"+Regex.Escape((string)fields[i])+@"""?[ \t]+)(""[^""\r\n]*""|[^\s]+)");if(!re.IsMatch(text))throw new IOException("Нет параметра "+fields[i]);string value=fields[i+1].ToString();text=re.Replace(text,m=>m.Groups[1].Value+"\""+value+"\"",1);}return text;
 }
 public byte[] Resize(byte[] input){
  string s=EncodingResource.GetString(input);
  s=Block(s,"HudChat",b=>Fields(b,"xpos",ChatX,"ypos",ChatY,"wide",ChatWidth,"tall",ChatHeight));
  s=Block(s,"ChatInputLine",b=>Fields(b,"xpos",ChatX,"ypos",480-Scale(10),"wide",HistoryWidth,"tall",2));
  foreach(string panel in new[]{"Area74ChatBackdrop","HudChatHistory"})s=Block(s,panel,b=>Fields(b,"xpos",HistoryX,"ypos",HistoryY,"wide",HistoryWidth,"tall",HistoryHeight));
  return EncodingResource.GetBytes(s);
 }
 public static int Detect(byte[] bytes){
  for(int p=Minimum;p<=Maximum;p+=5)if(new HudChatLayout(p).Resize(bytes).SequenceEqual(bytes))return p;
  throw new IOException("Игровой чат имеет неподдерживаемую раскладку. Восстанови настройку через AREA 74 Setup.");
 }
}

