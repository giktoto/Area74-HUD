using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Xml.Serialization;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;

public sealed class SetupFile {
 public string Relative,Hash,OriginalAcl,InstalledAcl;
 public bool Existed;
 public byte[] Original;
}
public sealed class SetupSetting {public string Key,Original,Managed;}
public sealed class SetupRecord {
 public string GameRoot,Version,LogAcl,LogInstalledAcl;
 public List<SetupFile> Files=new List<SetupFile>();
 public List<SetupSetting> Settings=new List<SetupSetting>();
}
public static class SetupCore {
 public const string Version="2.62.0.0";
 public const string FontName="Area74Mini63";
 public static readonly string[] RelativeFiles={@"resource\ChatScheme.res",@"resource\ClientScheme.res",@"resource\ui\BaseChat.res",@"resource\Area74Mini63.ttf",@"cfg\area74_menu.cfg",@"cfg\area74_history.cfg",@"cfg\area74_send.cfg",@"cfg\area74_boot.cfg"};
 static readonly Encoding Bytes=Encoding.GetEncoding(28591);
 static string Hash(byte[] bytes){using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(bytes));}
 public static string GameDir(string root){return Path.Combine(root,"garrysmod");}
 static string Full(string root,string relative){if(!RelativeFiles.Contains(relative,StringComparer.OrdinalIgnoreCase))throw new IOException("Неизвестный путь в резервной копии.");return Path.Combine(GameDir(root),relative);}
 public static string StatePath(string state){return Path.Combine(state,"installation.xml");}
 public static SetupRecord Load(string state){string p=StatePath(state);if(!File.Exists(p))return null;using(var f=File.OpenRead(p))return (SetupRecord)new XmlSerializer(typeof(SetupRecord)).Deserialize(f);}
 public static void Save(string state,SetupRecord record){Directory.CreateDirectory(state);string path=StatePath(state),tmp=path+".tmp";using(var f=File.Create(tmp))new XmlSerializer(typeof(SetupRecord)).Serialize(f,record);if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}
 sealed class Block {public int Start,End;}
 static Block FindBlock(string text,string key,bool required=true){
  var m=Regex.Match(text,@"(?im)^\s*""?"+Regex.Escape(key)+@"""?[ \t]*(?:\r?\n[ \t]*)?\{");
  if(!m.Success){if(required)throw new IOException("В ресурсах GMod отсутствует блок "+key+". Проверь целостность игры в Steam.");return null;}
  int open=m.Index+m.Length-1,depth=0;bool quote=false;
  for(int i=open;i<text.Length;i++){
   char c=text[i];if(c=='"'&&(i==0||text[i-1]!='\\')){quote=!quote;continue;}if(quote)continue;
   if(c=='/'&&i+1<text.Length&&text[i+1]=='/'){while(i<text.Length&&text[i]!='\n')i++;continue;}
   if(c=='{')depth++;else if(c=='}'&&--depth==0)return new Block{Start=open+1,End=i};
  }
  throw new IOException("Незавершённый ресурс: "+key);
 }
 static string Replace(string text,Block b,string body){return text.Substring(0,b.Start)+body+text.Substring(b.End);}
 static string Values(string text,string block,params string[] pairs){var b=FindBlock(text,block);string body=text.Substring(b.Start,b.End-b.Start);for(int i=0;i<pairs.Length;i+=2){string key=pairs[i],value=pairs[i+1];var pattern=new Regex(@"(?im)^([ \t]*""?"+Regex.Escape(key)+@"""?[ \t]+)(""[^""\r\n]*""|[^\s]+)");if(!pattern.IsMatch(body))throw new IOException("В "+block+" отсутствует "+key);body=pattern.Replace(body,m=>m.Groups[1].Value+"\""+value+"\"",1);}return Replace(text,b,body);}
 static string FontRegistration(string text){
  var block=FindBlock(text,"CustomFontFiles");string body=text.Substring(block.Start,block.End-block.Start);
  if(body.Contains("resource/"+FontName+".ttf"))return text;
  string entry="\n        \"file\"\n        {\n            \"font\" \"resource/"+FontName+".ttf\"\n            \"name\" \""+FontName+"\"\n            \"russian\" { \"range\" \"0x0000 0x26FF\" }\n            \"english\" { \"range\" \"0x0000 0x26FF\" }\n            \"ukrainian\" { \"range\" \"0x0000 0x26FF\" }\n        }\n";
  return Replace(text,block,entry+body);
 }
 public static byte[] ChatScheme(byte[] input,bool chat){
  string s=Bytes.GetString(input);if(chat){
   var b=FindBlock(s,"ChatFont");var font=new StringBuilder("\n");string[] range={"480 599","600 767","768 1023","1024 1199","1200 10000"};
   for(int i=0;i<range.Length;i++)font.AppendFormat("\t\t\t\"{0}\"\n\t\t\t{{\n\t\t\t\t\"name\" \"{1}\"\n\t\t\t\t\"tall\" \"12\"\n\t\t\t\t\"weight\" \"400\"\n\t\t\t\t\"yres\" \"{2}\"\n\t\t\t\t\"dropshadow\" \"0\"\n\t\t\t\t\"antialias\" \"0\"\n\t\t\t\t\"custom\" \"1\"\n\t\t\t\t\"range\" \"0x0000 0x26FF\"\n\t\t\t}}\n",i+1,FontName,range[i]);font.Append("\t\t");s=Replace(s,b,font.ToString());
  }
  return Bytes.GetBytes(FontRegistration(s));
 }
 public static byte[] BaseChat(byte[] input){
  string s=Bytes.GetString(input);
  s=Values(s,"HudChat","xpos","5","ypos","292","wide","226","tall","178");
  s=Values(s,"ChatInputLine","xpos","5","ypos","470","wide","206","tall","2");
  s=Values(s,"ChatFiltersButton","xpos","171");
  s=Values(s,"HudChatHistory","xpos","10","ypos","17","wide","206","tall","133","font","ChatFont");
  string backdrop="\n\t\"Area74ChatBackdrop\"\n\t{\n\t\t\"ControlName\" \"ImagePanel\"\n\t\t\"fieldName\" \"Area74ChatBackdrop\"\n\t\t\"xpos\" \"10\"\n\t\t\"ypos\" \"17\"\n\t\t\"wide\" \"206\"\n\t\t\"tall\" \"133\"\n\t\t\"autoResize\" \"1\"\n\t\t\"pinCorner\" \"1\"\n\t\t\"zpos\" \"-5\"\n\t\t\"visible\" \"1\"\n\t\t\"enabled\" \"1\"\n\t\t\"mouseinputenabled\" \"0\"\n\t\t\"keyboardinputenabled\" \"0\"\n\t\t\"fillcolor\" \"141 77 255 255\"\n\t}\n";
  var existing=FindBlock(s,"Area74ChatBackdrop",false);
  if(existing!=null)s=Replace(s,existing,backdrop.Substring(backdrop.IndexOf('{')+1,backdrop.LastIndexOf('}')-backdrop.IndexOf('{')-1));
  else{var history=Regex.Match(s,@"(?im)^[ \t]*""?HudChatHistory""?[ \t]*\r?\n");if(!history.Success)throw new IOException("Не найден HudChatHistory.");s=s.Insert(history.Index,backdrop);}
  return Bytes.GetBytes(s);
 }
 public static string Boot(){return "// AREA 74 - session configuration\r\nbind \"y\" \"exec area74_menu.cfg\"\r\nbind \"u\" \"exec area74_history.cfg\"\r\nbind \"F11\" \"exec area74_send.cfg\"\r\nunbind \"F7\"\r\ncl_showhints 0\r\ngmod_drawhelp 0\r\nfps_max_nofocus 0\r\nsnd_mute_losefocus 0\r\n";}
 public static Dictionary<string,byte[]> Prepare(string root,byte[] font){
  if(!Area74Steam.IsGame(root))throw new IOException("Выбранная папка не является установкой Garry’s Mod.");
  var result=new Dictionary<string,byte[]>();
  foreach(string relative in RelativeFiles.Take(3))if(!File.Exists(Full(root,relative)))throw new IOException("Отсутствует "+relative+". Проверь целостность файлов GMod в Steam.");
  result[RelativeFiles[0]]=ChatScheme(File.ReadAllBytes(Full(root,RelativeFiles[0])),true);
  result[RelativeFiles[1]]=ChatScheme(File.ReadAllBytes(Full(root,RelativeFiles[1])),false);
  result[RelativeFiles[2]]=BaseChat(File.ReadAllBytes(Full(root,RelativeFiles[2])));
  result[RelativeFiles[3]]=font;
  result[RelativeFiles[4]]=Encoding.ASCII.GetBytes("messagemode\r\n");
  result[RelativeFiles[5]]=Encoding.ASCII.GetBytes("messagemode2\r\n");
  result[RelativeFiles[6]]=Encoding.ASCII.GetBytes("echo AREA74_IDLE\r\n");
  result[RelativeFiles[7]]=Encoding.ASCII.GetBytes(Boot());return result;
 }
 static Regex SettingPattern(string key){return new Regex(key.StartsWith("bind:")?@"(?im)^[ \t]*bind\s+""?"+Regex.Escape(key.Substring(5))+@"""?\s+[^\r\n]+(?=\r?$)":@"(?im)^[ \t]*"+Regex.Escape(key)+@"\s+[^\r\n]+(?=\r?$)");}
 static readonly string[] Keys={"bind:y","bind:u","bind:F11","bind:F7","cl_showhints","gmod_drawhelp","fps_max_nofocus","snd_mute_losefocus"};
 static List<SetupSetting> Settings(string root){string p=Path.Combine(GameDir(root),"cfg","config.cfg"),fallback=Path.Combine(GameDir(root),"cfg","config_default.cfg");string config=File.Exists(p)?Bytes.GetString(File.ReadAllBytes(p)):File.Exists(fallback)?Bytes.GetString(File.ReadAllBytes(fallback)):"";
  string boot=Boot();return Keys.Select(k=>new SetupSetting{Key=k,Original=SettingPattern(k).Match(config).Value,Managed=SettingPattern(k).Match(boot).Value}).ToList();}
 static string Acl(string path){return File.GetAccessControl(path,AccessControlSections.Access).GetSecurityDescriptorSddlForm(AccessControlSections.Access);}
 static void RestoreAcl(string path,string sddl){if(String.IsNullOrEmpty(sddl))return;var a=File.GetAccessControl(path,AccessControlSections.Access);a.SetSecurityDescriptorSddlForm(sddl,AccessControlSections.Access);File.SetAccessControl(path,a);}
 static string AllowRuntimeWrite(string path,SecurityIdentifier owner){var acl=File.GetAccessControl(path,AccessControlSections.Access);acl.AddAccessRule(new FileSystemAccessRule(owner,FileSystemRights.Modify,AccessControlType.Allow));File.SetAccessControl(path,acl);return Acl(path);}
 static SetupFile Snapshot(string root,string relative){string file=Full(root,relative);bool exists=File.Exists(file);return new SetupFile{Relative=relative,Existed=exists,Original=exists?File.ReadAllBytes(file):null,OriginalAcl=exists?Acl(file):null};}
 static void Restore(string root,SetupFile entry){string path=Full(root,entry.Relative);if(entry.Existed){File.WriteAllBytes(path,entry.Original);RestoreAcl(path,entry.OriginalAcl);}else if(File.Exists(path))File.Delete(path);}
 public static SetupRecord Apply(string root,string state,byte[] font,SecurityIdentifier owner,Action installPackage){
  root=Path.GetFullPath(root);var changes=Prepare(root,font);var old=Load(state);
  if(old!=null&&!String.Equals(old.GameRoot,root,StringComparison.OrdinalIgnoreCase))throw new IOException("HUD уже настроен для другой папки GMod. Сначала удали прежнюю настройку.");
  if(old!=null)foreach(var entry in old.Files){string path=Full(root,entry.Relative);if(File.Exists(path)){byte[] current=File.ReadAllBytes(path);if(Hash(current)!=entry.Hash&&!ManagedRuntime(entry.Relative,current,entry.Hash)&&!(entry.Existed&&current.SequenceEqual(entry.Original)))throw new IOException("После установки изменился файл "+entry.Relative+". Настройка не перезаписана.");}}
  var before=RelativeFiles.Select(x=>Snapshot(root,x)).ToList();
  var record=old??new SetupRecord{GameRoot=root,Settings=Settings(root)};
  if(old==null)record.Files=before.Select(x=>new SetupFile{Relative=x.Relative,Existed=x.Existed,Original=x.Original,OriginalAcl=x.OriginalAcl}).ToList();
  if(record.Files.Count!=RelativeFiles.Length||RelativeFiles.Any(x=>!record.Files.Any(f=>f.Relative==x)))throw new IOException("Резервная копия установки повреждена.");
  var oldSerialized=old!=null?File.ReadAllBytes(StatePath(state)):null;
  string log=Path.Combine(GameDir(root),"console.log");bool logExisted=File.Exists(log);string priorLogAcl=logExisted?Acl(log):null;
  if(old==null)record.LogAcl=priorLogAcl;record.Version=Version;
  foreach(var item in record.Files)item.Hash=Hash(changes[item.Relative]);
  Save(state,record);var written=new List<SetupFile>();bool logChanged=false;
  try{
   foreach(var item in before){string path=Full(root,item.Relative);written.Add(item);File.WriteAllBytes(path,changes[item.Relative]);if(item.Relative==RelativeFiles[2]||item.Relative==RelativeFiles[4]||item.Relative==RelativeFiles[5]||item.Relative==RelativeFiles[6])record.Files.First(x=>x.Relative==item.Relative).InstalledAcl=AllowRuntimeWrite(path,owner);if(Hash(File.ReadAllBytes(path))!=Hash(changes[item.Relative]))throw new IOException("Ошибка проверки "+item.Relative);}
   if(!logExisted){using(File.Create(log)){}if(old==null)record.LogAcl=Acl(log);}logChanged=true;record.LogInstalledAcl=AllowRuntimeWrite(log,owner);
   Save(state,record);installPackage();return record;
  }catch{
   bool recovered=true;foreach(var item in written.AsEnumerable().Reverse())try{Restore(root,item);}catch{recovered=false;}
   if(logChanged&&logExisted)try{RestoreAcl(log,priorLogAcl);}catch{recovered=false;}
   if(recovered){if(oldSerialized!=null)File.WriteAllBytes(StatePath(state),oldSerialized);else if(File.Exists(StatePath(state)))File.Delete(StatePath(state));}throw;
  }
 }
 static bool ManagedRuntime(string relative,byte[] bytes,string installedHash){if(relative==RelativeFiles[2]){try{HudChatLayout.Detect(bytes);return Hash(new HudChatLayout(100).Resize(bytes))==installedHash;}catch(IOException){return false;}}string s=Encoding.ASCII.GetString(bytes).Trim();if(relative==RelativeFiles[4])return s=="messagemode"||s=="echo AREA74_OPEN_Y";if(relative==RelativeFiles[5])return s=="messagemode2"||s=="echo AREA74_OPEN_U";if(relative==RelativeFiles[6])return Regex.IsMatch(s,@"\Aecho AREA74_(?:IDLE|TEST_\d+|CHECK_[a-f0-9]+)\z");return false;}
 static string Norm(string text){return Regex.Replace(text.Trim().Replace("\"",""),@"\s+"," ").ToLowerInvariant();}
 static void RestoreSettings(SetupRecord r){
  string path=Path.Combine(GameDir(r.GameRoot),"cfg","config.cfg");if(!File.Exists(path))return;string config=Bytes.GetString(File.ReadAllBytes(path));
  foreach(var setting in r.Settings){if(!Keys.Contains(setting.Key))continue;var regex=SettingPattern(setting.Key);var found=regex.Match(config);
   if(found.Success&&Norm(found.Value)==Norm(setting.Managed))config=regex.Replace(config,m=>setting.Original,1);
   else if(!found.Success&&setting.Key=="bind:F7"&&!String.IsNullOrEmpty(setting.Original))config=config.TrimEnd('\r','\n')+"\r\n"+setting.Original+"\r\n";
  }
  File.WriteAllBytes(path,Bytes.GetBytes(config));
 }
 public static List<string> Remove(string state,Action uninstallPackage){
  var r=Load(state);if(r==null)throw new IOException("Резервная копия установки не найдена.");if(!Area74Steam.IsGame(r.GameRoot))throw new IOException("Папка игры перемещена. Восстанови её расположение перед удалением.");
  var conflicts=new List<string>();foreach(var item in r.Files){string p=Full(r.GameRoot,item.Relative);if(File.Exists(p)){byte[] bytes=File.ReadAllBytes(p);if(Hash(bytes)!=item.Hash&&!ManagedRuntime(item.Relative,bytes,item.Hash)&&!(item.Existed&&bytes.SequenceEqual(item.Original)))conflicts.Add(item.Relative);}}
  if(conflicts.Count!=0)return conflicts;
  RestoreSettings(r);
  foreach(var item in r.Files)Restore(r.GameRoot,item);
  string log=Path.Combine(GameDir(r.GameRoot),"console.log");if(File.Exists(log)&&!String.IsNullOrEmpty(r.LogAcl)&&Acl(log)==r.LogInstalledAcl)RestoreAcl(log,r.LogAcl);
  uninstallPackage();File.Delete(StatePath(state));return conflicts;
 }
}








