using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Microsoft.Win32;

public static class SetupProgram {
 public static string State {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74Setup");}}
 public static byte[] Resource(string name){using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){if(input==null)throw new IOException("Компонент установки не найден: "+name);using(var data=new MemoryStream()){input.CopyTo(data);return data.ToArray();}}}
 public static string Quote(string s){return "\""+s.Replace("\"","\\\"")+"\"";}
 static string PSQuote(string path){return "'"+path.Replace("'","''")+"'";}
 public static bool Windows11(){int n;return Int32.TryParse(Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber","0")),out n)&&n>=22000&&Environment.Is64BitOperatingSystem;}
 static string PowerShell(string command){
  string script="$ErrorActionPreference='Stop'; try { "+command+" } catch { Write-Error $_.Exception.Message; exit 1 }";
  var p=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe"),"-NoProfile -NonInteractive -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(script))){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var proc=Process.Start(p)){var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();proc.WaitForExit();Task.WaitAll(stdout,stderr);if(proc.ExitCode!=0)throw new IOException((stderr.Result+"\n"+stdout.Result).Trim());return stdout.Result.Trim();}
 }
 public const string PublisherThumbprint="2F8FA82468D6B6C93F0540AB0881A96D819049F6";
 static string CertificateMarker{get{return Path.Combine(State,"publisher-trusted.txt");}}
 static X509Certificate2 PublisherCertificate(){var cert=new X509Certificate2(Resource("area74.cer"));if(!String.Equals(cert.Thumbprint,PublisherThumbprint,StringComparison.OrdinalIgnoreCase)||cert.Subject!="CN=Area74Local"){cert.Dispose();throw new IOException("Сертификат издателя не соответствует сборке.");}return cert;}
 public static bool PublisherTrusted(){using(var cert=PublisherCertificate())using(var store=new X509Store(StoreName.TrustedPeople,StoreLocation.LocalMachine)){store.Open(OpenFlags.ReadOnly);return store.Certificates.Find(X509FindType.FindByThumbprint,cert.Thumbprint,false).Count!=0;}}
 static bool TrustPublisher(){
  using(var cert=PublisherCertificate())using(var store=new X509Store(StoreName.TrustedPeople,StoreLocation.LocalMachine)){
   store.Open(OpenFlags.ReadWrite);if(store.Certificates.Find(X509FindType.FindByThumbprint,cert.Thumbprint,false).Count!=0)return false;
   store.Add(cert);try{if(store.Certificates.Find(X509FindType.FindByThumbprint,cert.Thumbprint,false).Count==0)throw new IOException("Не удалось подтвердить доверие сертификату AREA 74.");File.WriteAllText(CertificateMarker,cert.Thumbprint,Encoding.ASCII);return true;}catch{store.Remove(cert);throw;}
  }
 }
 static void RemovePublisherTrust(){
  if(!File.Exists(CertificateMarker)||File.ReadAllText(CertificateMarker).Trim()!=PublisherThumbprint)return;
  using(var store=new X509Store(StoreName.TrustedPeople,StoreLocation.LocalMachine)){store.Open(OpenFlags.ReadWrite);var found=store.Certificates.Find(X509FindType.FindByThumbprint,PublisherThumbprint,false);foreach(X509Certificate2 cert in found)using(cert)store.Remove(cert);}
  File.Delete(CertificateMarker);
 }
 static void InstallPackage(string state){
  string path=Path.Combine(state,"Area74.msix");File.WriteAllBytes(path,Resource("area74.msix"));bool added=false;
  try{
   added=TrustPublisher();
   PowerShell("$p=Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_eyf6348t1pfzr'}; if($p -and $p.Version -gt [version]'"+SetupCore.Version+"'){throw 'A newer AREA 74 is already installed.'}; if(!$p -or $p.Version -ne [version]'"+SetupCore.Version+"' -or $p.Status -ne 'Ok'){Add-AppxPackage -Path "+PSQuote(path)+"}; $p=Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_eyf6348t1pfzr'}; if(!$p -or $p.Version -ne [version]'"+SetupCore.Version+"' -or $p.Status -ne 'Ok' -or $p.SignatureKind -eq 'None'){throw 'Signed MSIX registration was not confirmed.'}");
   PowerShell("$legacy=Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_n9k1b5nx5z794'}; if($legacy){Remove-AppxPackage -Package $legacy.PackageFullName}");
  }catch{if(added){try{PowerShell("$p=Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_eyf6348t1pfzr'}; if($p){Remove-AppxPackage -Package $p.PackageFullName}");RemovePublisherTrust();}catch{}}throw;}
  finally{try{File.Delete(path);}catch(IOException){}}
 }
 static void UninstallPackage(){PowerShell("$p=Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_eyf6348t1pfzr'}; if($p){Remove-AppxPackage -Package $p.PackageFullName}; if(Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_eyf6348t1pfzr'}){throw 'Package removal was not confirmed.'}");RemovePublisherTrust();}
 static bool HudRunning(){var ps=Process.GetProcessesByName("Area74");try{return ps.Length!=0;}finally{foreach(var p in ps)p.Dispose();}}
 static void RequireClosed(){if(Area74Steam.AnyGameRunning())throw new IOException("Закрой Garry’s Mod полностью перед изменением ресурсов игры.");if(HudRunning())throw new IOException("Закрой AREA 74 через значок в трее → «Выход».");}
 public static int Worker(string action,string root,string ownerSid){
  Directory.CreateDirectory(State);string result=Path.Combine(State,"result.txt");
  try{
   var owner=new SecurityIdentifier(ownerSid);using(var identity=WindowsIdentity.GetCurrent()){
    if(!identity.User.Equals(owner))throw new IOException("Установка MSIX требует повышения прав текущей учётной записи Windows.");
    if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))throw new IOException("Не получены права администратора Windows.");
   }
   if(!Windows11())throw new IOException("Для этой сборки необходима Windows 11 x64 (сборка 22000 или новее).");RequireClosed();
   if(action=="install"){
    var game=Area74Steam.NormalizeGame(root);if(game==null)throw new IOException("Папка Garry’s Mod не обнаружена.");
    SetupCore.Apply(game,State,Resource("area74.font"),owner,()=>InstallPackage(State));
    using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Area74HUD"))key.SetValue("GameRoot",game);
   }else if(action=="remove"){
    var conflicts=SetupCore.Remove(State,UninstallPackage);if(conflicts.Count!=0)throw new IOException("После установки изменились файлы:\n"+String.Join("\n",conflicts)+"\nВосстановление приостановлено, чтобы сохранить эти изменения.");
    using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Area74HUD",true))if(key!=null)key.DeleteValue("GameRoot",false);
   }else throw new IOException("Неизвестная операция.");
   File.WriteAllText(result,"OK",Encoding.UTF8);return 0;
  }catch(Exception e){try{File.WriteAllText(result,"ERROR\r\n"+e.Message,Encoding.UTF8);}catch{}return 1;}
 }
 public static string RunWorker(string action,string root){
  Directory.CreateDirectory(State);string result=Path.Combine(State,"result.txt");if(File.Exists(result))File.Delete(result);
  string sid;using(var identity=WindowsIdentity.GetCurrent())sid=identity.User.Value;
  var launch=new ProcessStartInfo(Application.ExecutablePath,"--worker "+action+" "+Quote(root??"")+" "+Quote(sid)){Verb="runas",UseShellExecute=true,WindowStyle=ProcessWindowStyle.Hidden};
  using(var child=Process.Start(launch)){child.WaitForExit();if(!File.Exists(result))throw new IOException("Установка не завершена. Проверь разрешение Windows и учётную запись.");var text=File.ReadAllText(result);if(child.ExitCode!=0||!text.StartsWith("OK",StringComparison.Ordinal))throw new IOException(text.StartsWith("ERROR")?text.Substring(5).Trim():text);}
  return "OK";
 }
 public static bool OwnShortcut(string path,string target,string args){
  if(!File.Exists(path))return false;var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));var link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
  try{var type=link.GetType();return String.Equals(Convert.ToString(type.InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null)),target,StringComparison.OrdinalIgnoreCase)&&String.Equals(Convert.ToString(type.InvokeMember("Arguments",BindingFlags.GetProperty,null,link,null)),args,StringComparison.OrdinalIgnoreCase);}finally{System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);}
 }
 public static void Shortcut(string path,string target,string args,string icon){
  if(File.Exists(path)&&!OwnShortcut(path,target,args))return;
  var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));var link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
  try{var type=link.GetType();type.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});type.InvokeMember("Arguments",BindingFlags.SetProperty,null,link,new object[]{args});if(!String.IsNullOrEmpty(icon))type.InvokeMember("IconLocation",BindingFlags.SetProperty,null,link,new object[]{icon});type.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);}finally{System.Runtime.InteropServices.Marshal.FinalReleaseComObject(link);System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);}
 }
 public static void MakeShortcuts(bool desktop){
  string installed=Path.Combine(State,"Area74Setup.exe");if(!String.Equals(Application.ExecutablePath,installed,StringComparison.OrdinalIgnoreCase))File.Copy(Application.ExecutablePath,installed,true);
  string icon=Path.Combine(State,"Area74.ico");File.WriteAllBytes(icon,Resource("area74.ico"));
  Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Area 74 - настройка.lnk"),installed,"",icon);
  if(desktop)Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Area 74.lnk"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),Area74Steam.AppShell,icon);
 }
 public static void RemoveShortcuts(){string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Area 74 - настройка.lnk"),desktop=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Area 74.lnk");if(OwnShortcut(settings,Path.Combine(State,"Area74Setup.exe"),""))File.Delete(settings);if(OwnShortcut(desktop,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),Area74Steam.AppShell))File.Delete(desktop);}
 static string InstalledHudVersion(){return PowerShell("$p=Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_eyf6348t1pfzr'}; if(!$p){throw 'AREA 74 is not installed'}; $p.Version.ToString()");}
 static void UpdateAndLaunch(int oldPid){
  string downloaded=null;bool waitingForSetup=false;
  try{
   try{using(var old=Process.GetProcessById(oldPid)){if(!old.WaitForExit(15000))throw new IOException("HUD ещё завершает работу.");}}catch(ArgumentException){}
   string installed=InstalledHudVersion();var release=Area74Updates.Latest();
   if(Area74Updates.IsNewer(release,installed)){
    if(release.RequiresSetup){
     downloaded=Area74Updates.Download(release,true,State);Area74Updates.VerifySetup(downloaded);
     if(Area74Steam.AnyGameRunning())throw new IOException("Обновление игровых ресурсов скачано. Закрой GMod и запусти установщик новой версии из Releases.");
     Process.Start(new ProcessStartInfo(downloaded){UseShellExecute=true});waitingForSetup=true;return;
    }
    downloaded=Area74Updates.Download(release,false,State);Area74Updates.VerifyPackage(downloaded,release.Version);
    if(HudRunning())throw new IOException("HUD был запущен повторно во время обновления.");
    PowerShell("Add-AppxPackage -Path "+PSQuote(downloaded)+"; $p=Get-AppxPackage -Name 'Area74.LocalHUD' | Where-Object {$_.PackageFamilyName -eq 'Area74.LocalHUD_eyf6348t1pfzr'}; if(!$p -or $p.Version -ne [version]'"+release.Version+"' -or $p.Status -ne 'Ok'){throw 'Update was not confirmed.'}");
   }
  }catch(Exception e){if(!Area74Updates.SkipFor(5)){MessageBox.Show("Автообновление: "+e.Message+"\nЗапусти HUD повторно.","Area 74");return;}MessageBox.Show("Автообновление: "+e.Message+"\nБудет запущена установленная версия.","Area 74",MessageBoxButtons.OK,MessageBoxIcon.Information);}
  finally{if(!waitingForSetup&&downloaded!=null)try{File.Delete(downloaded);}catch(IOException){}}
  Area74Steam.OpenHud();
 }
 [STAThread] public static int Main(string[] args){int pid;if(args.Length==2&&args[0]=="--update-launch"&&Int32.TryParse(args[1],out pid)){UpdateAndLaunch(pid);return 0;}if(args.Length==4&&args[0]=="--worker")return Worker(args[1],args[2],args[3]);Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new SetupWindow());return 0;}
}
public sealed class SetupWindow:Form {
 static readonly Color Bg=Color.FromArgb(12,21,28),PanelColor=Color.FromArgb(18,31,40),Ink=Color.FromArgb(222,239,239),Mint=Color.FromArgb(32,195,170),Dim=Color.FromArgb(147,171,180),WarnColor=Color.FromArgb(255,176,93);
 readonly TextBox root=new TextBox();readonly Label status=new Label();readonly Button install=new Button(),remove=new Button(),browse=new Button();readonly CheckBox desktop=new CheckBox(),launch=new CheckBox();bool busy;
 public SetupWindow(){
  Text="Area 74 · Установка";ClientSize=new Size(650,430);MinimumSize=Size;MaximumSize=Size;StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;BackColor=Bg;ForeColor=Ink;Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Dpi;
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  Controls.Add(new PictureBox{Location=new Point(24,22),Size=new Size(61,61),Image=new Bitmap(Assembly.GetExecutingAssembly().GetManifestResourceStream("area74.badge")),SizeMode=PictureBoxSizeMode.Zoom});
  LabelAt("Area 74",100,19,400,38,new Font("Segoe UI",24,FontStyle.Bold),Ink);LabelAt("УСТАНОВКА HUD  /  2.48",102,60,460,24,new Font("Consolas",11,FontStyle.Regular),Mint);
  LabelAt("Garry’s Mod · папка игры",24,110,590,25,Font,Ink);
  root.SetBounds(24,141,490,30);root.BackColor=PanelColor;root.ForeColor=Ink;root.BorderStyle=BorderStyle.FixedSingle;Controls.Add(root);
  ButtonAt(browse,"Обзор",526,139,100,32,PanelColor,Ink);browse.Click+=delegate{using(var dialog=new FolderBrowserDialog{Description="Выбери папку GarrysMod в Steam",SelectedPath=Directory.Exists(root.Text)?root.Text:"",ShowNewFolderButton=false})if(dialog.ShowDialog(this)==DialogResult.OK){root.Text=Area74Steam.NormalizeGame(dialog.SelectedPath)??dialog.SelectedPath;RefreshState();}};
  LabelAt("Сервер  "+Area74Steam.Server,24,189,600,26,new Font("Consolas",12),Mint);
  LabelAt("Подготовка игрового чата, шрифта, горячих клавиш Y, U, F7 и F11. Исходные файлы сохраняются для восстановления при удалении.",24,221,600,58,Font,Dim);
  desktop.Text="Создать ярлык на рабочем столе";desktop.Checked=true;desktop.ForeColor=Ink;desktop.SetBounds(24,281,580,27);Controls.Add(desktop);
  launch.Text="Запустить Area 74 после установки";launch.Checked=true;launch.ForeColor=Ink;launch.SetBounds(24,310,580,27);Controls.Add(launch);
  status.SetBounds(24,341,602,35);status.ForeColor=Dim;status.TextAlign=ContentAlignment.MiddleLeft;Controls.Add(status);
  ButtonAt(remove,"Удалить",24,382,140,34,PanelColor,Ink);ButtonAt(install,"Установить / обновить",414,382,212,34,Mint,Bg);
  install.Click+=async delegate{await Perform(false);};remove.Click+=async delegate{await Perform(true);};root.TextChanged+=delegate{RefreshState();};
  var state=SafeRecord();root.Text=state!=null?state.GameRoot:Area74Steam.FindGame(Area74Steam.FindSteam())??"";RefreshState();
  FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
 }
 SetupRecord SafeRecord(){try{return SetupCore.Load(SetupProgram.State);}catch{return null;}}
 void LabelAt(string text,int x,int y,int w,int h,Font font,Color c){Controls.Add(new Label{Text=text,Location=new Point(x,y),Size=new Size(w,h),Font=font,ForeColor=c});}
 void ButtonAt(Button button,string title,int x,int y,int w,int h,Color back,Color fore){button.Text=title;button.SetBounds(x,y,w,h);button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=0;button.BackColor=back;button.ForeColor=fore;button.Cursor=Cursors.Hand;Controls.Add(button);}
 void RefreshState(){if(busy)return;var state=SafeRecord();bool valid=Area74Steam.NormalizeGame(root.Text)!=null;install.Enabled=valid&&SetupProgram.Windows11();remove.Enabled=state!=null;status.ForeColor=valid?Dim:WarnColor;status.Text=!SetupProgram.Windows11()?"Требуется Windows 11 x64.":state!=null?"Настройка установлена · "+state.Version:valid?"Игра найдена. Закрой GMod и старый HUD перед установкой.":"Выбери папку установленной игры.";}
 async Task Perform(bool removing){
  var record=SafeRecord();var selected=removing?(record==null?null:record.GameRoot):Area74Steam.NormalizeGame(root.Text);if(selected==null)return;
  if(removing&&MessageBox.Show(this,"Удалить AREA 74 и восстановить сохранённые настройки GMod?",Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
  if(!removing){
   try{if(!SetupProgram.PublisherTrusted()&&MessageBox.Show(this,"AREA 74 подписана собственным сертификатом издателя CN=Area74Local. Для установки Windows нужно добавить этот конкретный сертификат в хранилище «Доверенные лица» (Trusted People).\n\nОтпечаток: "+SetupProgram.PublisherThumbprint+"\n\nДоверять этому сертификату AREA 74?",Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;}
   catch(Exception e){MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);return;}
  }
  busy=true;install.Enabled=remove.Enabled=browse.Enabled=root.Enabled=false;status.ForeColor=Mint;status.Text=removing?"Восстановление настроек…":"Подготовка игры и установка MSIX…";
  try{await Task.Run(()=>SetupProgram.RunWorker(removing?"remove":"install",selected));
   if(removing){SetupProgram.RemoveShortcuts();status.Text="HUD удалён, исходные настройки восстановлены.";MessageBox.Show(this,status.Text,Text);}
   else{SetupProgram.MakeShortcuts(desktop.Checked);status.Text="Готово. Area 74 установлена.";if(launch.Checked){Area74Steam.OpenHud();CloseAfterWork();return;}MessageBox.Show(this,"Установка завершена. Area 74 доступна в меню Пуск.",Text);}
  }catch(Exception e){status.ForeColor=WarnColor;status.Text="Операция не завершена.";MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  finally{busy=false;if(!IsDisposed){browse.Enabled=root.Enabled=true;RefreshState();}}
 }
 void CloseAfterWork(){busy=false;Close();}
}
