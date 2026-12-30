using System.Drawing.Drawing2D;
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

using System.Runtime.InteropServices.WindowsRuntime;

using Windows.Graphics.Imaging;

using System.Drawing.Imaging;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using System.Threading.Tasks;
using Windows.Security.Authorization.AppCapabilityAccess;
class PermissionWindow:Form {
 public static bool Approved;
 public static string State="Не запрошено";
 public static bool Waiting;
 public PermissionWindow(){
  Text="SCP HUD  /  Захват окна GMod";
  StartPosition=FormStartPosition.CenterScreen;
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;
  BackColor=Color.FromArgb(17,26,30);ForeColor=Color.White;ClientSize=new Size(500,195);
  Font=new Font("Segoe UI",10);
  Controls.Add(new Label{Text="SCP HUD    /    РАСПОЗНАВАНИЕ ЧАТА",ForeColor=Color.Turquoise,Location=new Point(23,18),AutoSize=true});
  Controls.Add(new Label{Text="В окне Windows разрешите захват без рамки. HUD получает кадры окна Garry’s Mod и читает область чата. При скрытии панели распознавание продолжается. Пауза — в меню трея.",Location=new Point(22,52),Size=new Size(455,99)});
  Controls.Add(new Label{Text="Ожидание ответа Windows…",Location=new Point(23,154),AutoSize=true,ForeColor=Color.Silver});
  Shown+=async delegate{
   Waiting=true;
   try{
    Activate();await Task.Delay(250);
    var op=GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless);
    var result=await (Task<AppCapabilityAccessStatus>)typeof(WindowsRuntimeSystemExtensions).GetMethods().First(a=>a.Name=="AsTask"&&a.IsGenericMethodDefinition&&a.GetGenericArguments().Length==1&&a.GetParameters().Length==1&&a.GetParameters()[0].ParameterType.Name=="IAsyncOperation`1").MakeGenericMethod(typeof(AppCapabilityAccessStatus)).Invoke(null,new object[]{op});
    Approved=result==AppCapabilityAccessStatus.Allowed;
    State=result.ToString();
   }catch(Exception e){Approved=false;State=e.GetBaseException().HResult.ToString("X8");}
   finally{Waiting=false;Close();}
  };
  FormClosing+=delegate(object o,FormClosingEventArgs e){if(Waiting&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
 }
 public static void Ask(){
  using(var w=new PermissionWindow())w.ShowDialog();
  Report();
  if(!Approved)MessageBox.Show("Windows не разрешила захват без рамки ("+State+"). HUD продолжит работу с рамкой. Повторный запрос — через значок в трее.","Area 74");
 }
 public static void Report(){
  try{
   var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74HUD");
   Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"capture-status.txt"),State);
  }catch(Exception){}
 }
}

[ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface CaptureFactory {
 [PreserveSig] int CreateForWindow(IntPtr hwnd,ref Guid iid,out IntPtr item);
}
class GameCapture:IDisposable {
 [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr a,int driver,IntPtr sw,uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,out int level,out IntPtr ctx);
 [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr d,out IntPtr device);
 [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle r);
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int id,out Rectangle r,int size);
 static IDirect3DDevice Device(){
  IntPtr d=IntPtr.Zero,ctx=IntPtr.Zero,dx=IntPtr.Zero,obj=IntPtr.Zero;int level;
  try{
   Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out d,out level,out ctx));
   var id=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
   Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d,ref id,out dx));
   Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dx,out obj));
   return (IDirect3DDevice)Marshal.GetObjectForIUnknown(obj);
  }finally{foreach(var p in new[]{obj,dx,ctx,d})if(p!=IntPtr.Zero)Marshal.Release(p);}
 }
 public readonly IntPtr Window;
 IDirect3DDevice device;
 GraphicsCaptureItem item;
 Direct3D11CaptureFramePool pool;
 GraphicsCaptureSession session;
 Windows.Graphics.SizeInt32 size;
 Rectangle region;
 public HudChatLayout Layout=new HudChatLayout(100);public double GameScale{get;private set;}
 public GameCapture(IntPtr hwnd){
  Window=hwnd;
  var f=(CaptureFactory)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
  Guid id=new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");IntPtr p;
  Marshal.ThrowExceptionForHR(f.CreateForWindow(hwnd,ref id,out p));
  try{item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(p);}finally{Marshal.Release(p);}
  try{
   device=Device();size=item.Size;
   pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);
   session=pool.CreateCaptureSession(item);
   if(PermissionWindow.Approved){
    try{session.IsBorderRequired=false;
     PermissionWindow.State=session.IsBorderRequired?"BorderRequired":"BorderlessRequested";}
    catch(Exception e){PermissionWindow.State=e.HResult.ToString("X8");}
    PermissionWindow.Report();
   }
   session.StartCapture();
  }catch{Dispose();throw;}
 }
 public void Dispose(){
  if(session!=null)session.Dispose();session=null;
  if(pool!=null)pool.Dispose();pool=null;
  if(device!=null)device.Dispose();device=null;
 }
 public async Task<Bitmap> Next(){
  var frame=pool.TryGetNextFrame();
  if(frame==null)return null;
  var newer=pool.TryGetNextFrame();
  if(newer!=null){frame.Dispose();frame=newer;}
  using(frame){
   var s=frame.ContentSize;
   if(s.Width<440||s.Height<230)return null;
   if(size.Width!=s.Width||size.Height!=s.Height){
    size=s;pool.Recreate(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);return null;
   }
   if(!IsIconic(Window)){
    Rectangle c,w;Point pt=new Point();
    if(!GetClientRect(Window,out c)||!ClientToScreen(Window,ref pt))return null;
    int x=0,y=0;
    if(DwmGetWindowAttribute(Window,9,out w,16)==0){x=Math.Max(0,pt.X-w.X);y=Math.Max(0,pt.Y-w.Y);}
    double k=c.Height/480.0;GameScale=k;
    region=new Rectangle(x,y+c.Height-(int)(Layout.Height*k),(int)(Layout.Width*k),(int)(Layout.Height*k));
   }
   if(region.Width<=0||region.Right>s.Width||region.Bottom>s.Height)return null;
   var op=SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
   using(var img=await (Task<SoftwareBitmap>)typeof(WindowsRuntimeSystemExtensions).GetMethods().First(a=>a.Name=="AsTask"&&a.IsGenericMethodDefinition&&a.GetGenericArguments().Length==1&&a.GetParameters().Length==1&&a.GetParameters()[0].ParameterType.Name=="IAsyncOperation`1").MakeGenericMethod(typeof(SoftwareBitmap)).Invoke(null,new object[]{op})){
    using(var buffer=img.LockBuffer(BitmapBufferAccessMode.Read))
    using(var reference=buffer.CreateReference()){
     var plane=buffer.GetPlaneDescription(0);
     IntPtr ptr;uint len;((Bytes)(object)reference).GetBuffer(out ptr,out len);
     if(plane.Stride<=0||plane.StartIndex+(region.Bottom-1L)*plane.Stride+region.Right*4L>len)return null;

     var copy=new Bitmap(region.Width,region.Height,PixelFormat.Format32bppArgb);
     var bits=copy.LockBits(new Rectangle(0,0,region.Width,region.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
     try{
      byte[] row=new byte[region.Width*4];
      for(int y=0;y<region.Height;y++){
       Marshal.Copy(IntPtr.Add(ptr,plane.StartIndex+(region.Y+y)*plane.Stride+region.X*4),row,0,row.Length);
       Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);
      }
     }finally{copy.UnlockBits(bits);}
     return copy;
    }
   }
  }
 }
 [ComImport,Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface Bytes{void GetBuffer(out IntPtr pointer,out uint capacity);}
}


static class SpeechProtocol {
 static readonly Regex Header=new Regex(@"(?i)^\s*[\[(]\s*(?<mode>ш[еёë]пот|крик|whisper|yell)\s*[\])]\s*");
 public static bool IsTagged(string line){return Header.IsMatch(line);}
 public static Match Match(string line){
  var header=Header.Match(line);if(!header.Success)return System.Text.RegularExpressions.Match.Empty;
  var match=Regex.Match(line.Substring(header.Length),@"^(?<name>.{1,70}?)\s*[:;]\s+(?<body>.+)$");
  if(!match.Success)match=Regex.Match(line.Substring(header.Length),@"^(?<name>.{1,70}?)\s*[:;]\s*(?<body>\S.+|\S)$");
  if(!match.Success)return System.Text.RegularExpressions.Match.Empty;
  // Match groups in the full row to preserve glyph color indices.
  return Regex.Match(line,@"(?i)^\s*[\[(]\s*(?<mode>ш[еёë]пот|крик|whisper|yell)\s*[\])]\s*(?<name>"+Regex.Escape(match.Groups["name"].Value)+@")\s*[:;]\s*(?<body>.+)$");
 }
 public static string Role(Match match){string value=match.Groups["mode"].Value;return value.StartsWith("к",StringComparison.OrdinalIgnoreCase)||value.Equals("yell",StringComparison.OrdinalIgnoreCase)?"крик":"шёпот";}
 public static bool IsSpeech(string role){return role=="речь"||role=="шёпот"||role=="крик";}
 public static string Label(string role){return role=="шёпот"?"(Шёпот) ":role=="крик"?"(Крик) ":"";}
}
static class LocalAction {
 public static bool Is(string line){
  return Regex.IsMatch(line,@"(?i)^[\p{L}\d_][^:\[\]\r\n]{0,64}?\s+(?:выполнил|отдал|сделал|взял|поднял|посмотрел|достал|положил|открыл|закрыл|передал|улыбнул|кивнул|надел|снял|осмотрел|показал|нажал|протянул|подош[её]л|сел|встал|вздохнул|попробовал|использовал|забрал|выдал|телепортировал|заспавнил|удалил|заморозил|разморозил|забанил|разбанил|кикнул|переместил|подлечил|вылечил|воскресил)\p{L}*\b");
 }
 public static bool Admin(string line){
  return Regex.IsMatch(line,@"(?i)^\s*(?:\*\s*(?:Console|Консоль)\b|\[(?:ULX|Админ(?:истрация)?|Admin|FAdmin)\]|(?:Администратор|Модератор)\s+|.{1,70}?\s+(?:телепортировал|заспавнил|заморозил|разморозил|забанил|разбанил|кикнул|воскресил|добавил\s+для|установил[аи]?\s+для\s+.+?\s+роль|вернул[аи]?\s+на\s+изначальное\s+место|выдал[аи]?\s+(?:наказание|предупреждение|бан)|назначил[аи]?\s+.+?\s+роль)\b)")||AdminMetadata(line);
 }
 public static bool AdminMetadata(string line){return Regex.IsMatch(line,@"(?i)^\s*(?:Причина|Срок наказания|Длительность наказания)\s*[:;]");}
 public static bool AdminIncomplete(string line){return Admin(line)&&Regex.IsMatch(line,@"(?i)\bроль\s*[-–—:]\s*$");}
 public static bool AdminCanJoin(string prior,string next){
  if(!Admin(prior))return false;
  if(AdminMetadata(next))return !Regex.IsMatch(prior.TrimEnd(),@"[.!?]$")||Regex.IsMatch(prior,@"(?i)\b(?:забанил|кикнул|выдал[аи]?\s+(?:наказание|предупреждение|бан))\b");
  if(!AdminIncomplete(prior)||SpeechProtocol.IsTagged(next)||Admin(next)||Is(next))return false;
  return !Regex.IsMatch(next,@"^\s*(?:[\[(<>#►◄*]|[^:]{1,70}:\s)");
 }
 public static bool Complete(string line){
  return Regex.IsMatch(line,@"(?i)^(?:администратор|модератор)\s+|\s+(?:открыл|закрыл)[аи]?\s+(?:ящик|аптечку|аптечка)[.!]?$" );
 }
 public static bool Starts(string line){
  return Is(line)||Admin(line)||SpeechProtocol.IsTagged(line)||Regex.IsMatch(line,@"(?i)^\s*(?:~|/(?:me|do|try|roll)\b|\*|Колесо\s+Фортуны\b|[^:|]+\s*\|\s*[^:|]{2,44}$|(?:администратор|модератор)\s+)");
 }
}
sealed class PhysicalChatRow {
 public int Y,First,Last,Pitch,Right;public string Text;public bool Damaged;public Color FirstColor,LastColor;public List<Color> Colors;
}
sealed class GridFrame {
 public bool Trackable,ClearBackdrop;public readonly List<PhysicalChatRow> Physical=new List<PhysicalChatRow>();
 public string Text;
 public readonly HashSet<string> Damaged=new HashSet<string>(StringComparer.Ordinal);
}
class GridReader {
 const string Table="\u0021\u0022\u0023\u0024\u0025\u0026\u0027\u0028\u0029\u002a\u002b\u002c\u002d\u002e\u002f\u0030\u0031\u0032\u0033\u0034\u0035\u0036\u0037\u0038\u0039\u003a\u003b\u003c\u003d\u003e\u003f\u0040\u0041\u0042\u0043\u0044\u0045\u0046\u0047\u0048\u0049\u004a\u004b\u004c\u004d\u004e\u004f\u0050\u0051\u0052\u0053\u0054\u0055\u0056\u0057\u0058\u0059\u005a\u005b\u005c\u005d\u005e\u005f\u0060\u0061\u0062\u0063\u0064\u0065\u0066\u0067\u0068\u0069\u006a\u006b\u006c\u006d\u006e\u006f\u0070\u0071\u0072\u0073\u0074\u0075\u0076\u0077\u0078\u0079\u007a\u007b\u007c\u007d\u007e\u00a1\u00a2\u00a3\u00a4\u00a5\u00a6\u00a7\u00a8\u00a9\u00aa\u00ab\u00ac\u00ad\u00ae\u00af\u00b0\u00b1\u00b2\u00b3\u00b4\u00b5\u00b6\u00b7\u00b8\u00b9\u00ba\u00bb\u00bc\u00bd\u00be\u00bf\u00c0\u00c1\u00c2\u00c3\u00c4\u00c5\u00c6\u00c7\u00c8\u00c9\u00ca\u00cb\u00cc\u00cd\u00ce\u00cf\u00d0\u00d1\u00d2\u00d3\u00d4\u00d5\u00d6\u00d7\u00d8\u00d9\u00da\u00db\u00dc\u00dd\u00de\u00df\u00e0\u00e1\u00e2\u00e3\u00e4\u00e5\u00e6\u00e7\u00e8\u00e9\u00ea\u00eb\u00ec\u00ed\u00ee\u00ef\u00f0\u00f1\u00f2\u00f3\u00f4\u00f5\u00f6\u00f7\u00f8\u00f9\u00fa\u00fb\u00fc\u00fd\u00fe\u00ff\u0400\u0401\u0402\u0403\u0404\u0405\u0406\u0407\u0408\u0409\u040a\u040b\u040c\u040d\u040e\u040f\u0410\u0411\u0412\u0413\u0414\u0415\u0416\u0417\u0418\u0419\u041a\u041b\u041c\u041d\u041e\u041f\u0420\u0421\u0422\u0423\u0424\u0425\u0426\u0427\u0428\u0429\u042a\u042b\u042c\u042d\u042e\u042f\u0430\u0431\u0432\u0433\u0434\u0435\u0436\u0437\u0438\u0439\u043a\u043b\u043c\u043d\u043e\u043f\u0440\u0441\u0442\u0443\u0444\u0445\u0446\u0447\u0448\u0449\u044a\u044b\u044c\u044d\u044e\u044f\u0450\u0451\u0452\u0453\u0454\u0455\u0456\u0457\u0458\u0459\u045a\u045b\u045c\u045d\u045e\u045f\u0460\u0461\u0462\u0463\u0464\u0465\u0466\u0467\u0468\u0469\u046a\u046b\u046c\u046d\u046e\u046f\u0470\u0471\u0472\u0473\u0474\u0475\u0476\u0477\u0478\u0479\u047a\u047b\u047c\u047d\u047e\u047f\u0480\u0481\u0482\u0483\u0484\u0485\u0486\u0487\u0488\u0489\u048a\u048b\u048c\u048d\u048e\u048f\u0490\u0491\u0492\u0493\u0494\u0495\u0496\u0497\u0498\u0499\u049a\u049b\u049c\u049d\u049e\u049f\u04a0\u04a1\u04a2\u04a3\u04a4\u04a5\u04a6\u04a7\u04a8\u04a9\u04aa\u04ab\u04ac\u04ad\u04ae\u04af\u04b0\u04b1\u04b2\u04b3\u04b4\u04b5\u04b6\u04b7\u04b8\u04b9\u04ba\u04bb\u04bc\u04bd\u04be\u04bf\u04c0\u04c1\u04c2\u04c3\u04c4\u04c5\u04c6\u04c7\u04c8\u04c9\u04ca\u04cb\u04cc\u04cd\u04ce\u04cf\u04d0\u04d1\u04d2\u04d3\u04d4\u04d5\u04d6\u04d7\u04d8\u04d9\u04da\u04db\u04dc\u04dd\u04de\u04df\u04e0\u04e1\u04e2\u04e3\u04e4\u04e5\u04e6\u04e7\u04e8\u04e9\u04ea\u04eb\u04ec\u04ed\u04ee\u04ef\u04f0\u04f1\u04f2\u04f3\u04f4\u04f5\u04f6\u04f7\u04f8\u04f9\u04fa\u04fb\u04fc\u04fd\u04fe\u04ff\u0500\u0501\u0502\u0503\u0504\u0505\u0506\u0507\u0508\u0509\u050a\u050b\u050c\u050d\u050e\u050f\u0510\u0511\u0512\u0513\u0514\u0515\u0516\u0517\u0518\u0519\u051a\u051b\u051c\u051d\u051e\u051f\u0520\u0521\u0522\u0523\u0524\u0525\u0526\u0527\u0528\u0529\u052a\u052b\u052c\u052d\u052e\u052f\u2010\u2011\u2012\u2013\u2014\u2015\u2016\u2017\u2018\u2019\u201a\u201b\u201c\u201d\u201e\u201f\u2020\u2021\u2022\u2023\u2024\u2025\u2026\u2027\u2030\u2031\u2032\u2033\u2034\u2035\u2036\u2037\u2038\u2039\u203a\u203b\u203c\u203d\u203e\u203f\u2040\u2041\u2042\u2043\u2044\u2045\u2046\u2047\u2048\u2049\u204a\u204b\u204c\u204d\u204e\u204f\u2050\u2051\u2052\u2053\u2054\u2055\u2056\u2057\u2058\u2059\u205a\u205b\u205c\u205d\u205e\u205f\u20ac\u20b4\u20bd\u2116\u2122\u2190\u2191\u2192\u2193\u2194\u2195\u2196\u2197\u2198\u2199\u219a\u219b\u219c\u219d\u219e\u219f\u21a0\u21a1\u21a2\u21a3\u21a4\u21a5\u21a6\u21a7\u21a8\u21a9\u21aa\u21ab\u21ac\u21ad\u21ae\u21af\u21b0\u21b1\u21b2\u21b3\u21b4\u21b5\u21b6\u21b7\u21b8\u21b9\u21ba\u21bb\u21bc\u21bd\u21be\u21bf\u21c0\u21c1\u21c2\u21c3\u21c4\u21c5\u21c6\u21c7\u21c8\u21c9\u21ca\u21cb\u21cc\u21cd\u21ce\u21cf\u21d0\u21d1\u21d2\u21d3\u21d4\u21d5\u21d6\u21d7\u21d8\u21d9\u21da\u21db\u21dc\u21dd\u21de\u21df\u21e0\u21e1\u21e2\u21e3\u21e4\u21e5\u21e6\u21e7\u21e8\u21e9\u21ea\u21eb\u21ec\u21ed\u21ee\u21ef\u21f0\u21f1\u21f2\u21f3\u21f4\u21f5\u21f6\u21f7\u21f8\u21f9\u21fa\u21fb\u21fc\u21fd\u21fe\u21ff\u221e\u2500\u2501\u2502\u2503\u2504\u2505\u2506\u2507\u2508\u2509\u250a\u250b\u250c\u250d\u250e\u250f\u2510\u2511\u2512\u2513\u2514\u2515\u2516\u2517\u2518\u2519\u251a\u251b\u251c\u251d\u251e\u251f\u2520\u2521\u2522\u2523\u2524\u2525\u2526\u2527\u2528\u2529\u252a\u252b\u252c\u252d\u252e\u252f\u2530\u2531\u2532\u2533\u2534\u2535\u2536\u2537\u2538\u2539\u253a\u253b\u253c\u253d\u253e\u253f\u2540\u2541\u2542\u2543\u2544\u2545\u2546\u2547\u2548\u2549\u254a\u254b\u254c\u254d\u254e\u254f\u2550\u2551\u2552\u2553\u2554\u2555\u2556\u2557\u2558\u2559\u255a\u255b\u255c\u255d\u255e\u255f\u2560\u2561\u2562\u2563\u2564\u2565\u2566\u2567\u2568\u2569\u256a\u256b\u256c\u256d\u256e\u256f\u2570\u2571\u2572\u2573\u2574\u2575\u2576\u2577\u2578\u2579\u257a\u257b\u257c\u257d\u257e\u257f\u2580\u2581\u2582\u2583\u2584\u2585\u2586\u2587\u2588\u2589\u258a\u258b\u258c\u258d\u258e\u258f\u2590\u2591\u2592\u2593\u2594\u2595\u2596\u2597\u2598\u2599\u259a\u259b\u259c\u259d\u259e\u259f\u25a0\u25a1\u25a2\u25a3\u25a4\u25a5\u25a6\u25a7\u25a8\u25a9\u25aa\u25ab\u25ac\u25ad\u25ae\u25af\u25b0\u25b1\u25b2\u25b3\u25b4\u25b5\u25b6\u25b7\u25b8\u25b9\u25ba\u25bb\u25bc\u25bd\u25be\u25bf\u25c0\u25c1\u25c2\u25c3\u25c4\u25c5\u25c6\u25c7\u25c8\u25c9\u25ca\u25cb\u25cc\u25cd\u25ce\u25cf\u25d0\u25d1\u25d2\u25d3\u25d4\u25d5\u25d6\u25d7\u25d8\u25d9\u25da\u25db\u25dc\u25dd\u25de\u25df\u25e0\u25e1\u25e2\u25e3\u25e4\u25e5\u25e6\u25e7\u25e8\u25e9\u25ea\u25eb\u25ec\u25ed\u25ee\u25ef\u25f0\u25f1\u25f2\u25f3\u25f4\u25f5\u25f6\u25f7\u25f8\u25f9\u25fa\u25fb\u25fc\u25fd\u25fe\u25ff\u2605\u2606\u2665\u2713\u0020\u00a0\u0180\u0181\u0182\u0183\u0184\u0185\u0186\u0187\u0188\u0189\u018a\u018b\u018c\u018d\u018e\u018f\u0190\u0191\u0192\u0193\u0194\u0195\u0196\u0197\u0198\u0199\u019a\u019b\u019c\u019d\u019e\u019f\u01a0\u01a1\u01a2\u01a3\u01a4\u01a5\u01a6\u01a7\u01a8\u01a9\u01aa\u01ab\u01ac\u01ad\u01ae\u01af\u01b0\u01b1\u01b2\u01b3\u01b4\u01b5\u01b6\u01b7\u01b8\u01b9\u01ba\u01bb\u01bc\u01bd\u01be\u01bf\u01c0\u01c1\u01c2\u01c3\u01c4\u01c5\u01c6\u01c7\u01c8\u01c9\u01ca\u01cb\u01cc\u01cd\u01ce\u01cf\u01d0\u01d1\u01d2\u01d3\u01d4\u01d5\u01d6\u01d7\u01d8\u01d9\u01da\u01db\u01dc\u01dd\u01de\u01df\u01e0\u01e1\u01e2\u01e3\u01e4\u01e5\u01e6\u01e7\u01e8\u01e9\u01ea\u01eb\u01ec\u01ed\u01ee\u01ef\u01f0\u01f1\u01f2\u01f3\u01f4\u01f5\u01f6\u01f7\u01f8\u01f9\u01fa\u01fb\u01fc\u01fd\u01fe\u01ff\u0200\u0201\u0202\u0203\u0204\u0205\u0206\u0207\u0208\u0209\u020a\u020b\u020c\u020d\u020e\u020f\u0210\u0211\u0212\u0213\u0214\u0215\u0216\u0217\u0218\u0219\u021a\u021b\u021c\u021d\u021e\u021f\u0220\u0221\u0222\u0223\u0224\u0225\u0226\u0227\u0228\u0229\u022a\u022b\u022c\u022d\u022e\u022f\u0230\u0231\u0232\u0233\u0234\u0235\u0236\u0237\u0238\u0239\u023a\u023b\u023c\u023d\u023e\u023f\u0240\u0241\u0242\u0243\u0244\u0245\u0246\u0247\u0248\u0249\u024a\u024b\u024c\u024d\u024e\u024f\u0250\u0251\u0252\u0253\u0254\u0255\u0256\u0257\u0258\u0259\u025a\u025b\u025c\u025d\u025e\u025f\u0260\u0261\u0262\u0263\u0264\u0265\u0266\u0267\u0268\u0269\u026a\u026b\u026c\u026d\u026e\u026f\u0270\u0271\u0272\u0273\u0274\u0275\u0276\u0277\u0278\u0279\u027a\u027b\u027c\u027d\u027e\u027f\u0280\u0281\u0282\u0283\u0284\u0285\u0286\u0287\u0288\u0289\u028a\u028b\u028c\u028d\u028e\u028f\u0290\u0291\u0292\u0293\u0294\u0295\u0296\u0297\u0298\u0299\u029a\u029b\u029c\u029d\u029e\u029f\u02a0\u02a1\u02a2\u02a3\u02a4\u02a5\u02a6\u02a7\u02a8\u02a9\u02aa\u02ab\u02ac\u02ad\u02ae\u02af";
 static char Mini(byte[] a,int i,int w){
  int value=0,parity=0,syndrome=0;
  for(int j=0;j<16;j++){
   int p=i+(3+j/4*2)*w+j%4*2;
   int bit=(a[p]+a[p+1]+a[p+w]+a[p+w+1]>=2?1:0)^((0x69a5>>j)&1);
   if(bit==1){value|=1<<j;parity^=1;syndrome^=j;}
  }
  if(parity!=0)value^=1<<syndrome;
  else if(syndrome!=0)return '\0';
  int code=((value>>3)&1)|((value>>4)&14)|((value>>5)&2032);
  return code>0&&code<=Table.Length?Table[code-1]:'\0';
 }
 static char Glyph(byte[] a,int i,int w){
  int[] votes=new int[12];
  int anchor=0;
  for(int j=0;j<36;j++){
   int p=i+(4+j/6*2)*w+2+j%6*2;
   int v=(a[p]+a[p+1]+a[p+w]+a[p+w+1]>=3)?1:0;
   if(j%6==0)anchor+=a[p-2]+a[p-1]+a[p+w-2]+a[p+w-1];
   votes[(j%12+5*(j/12))%12]+=v^((j/12)==1?1:0);
  }
  int code=0,parity=0,bad=0;
  foreach(int v in votes)if(v==1||v==2)bad++;
  for(int j=0;j<12;j++)if(votes[j]>=2){code|=1<<j;parity^=1;}
  code&=2047;
  if(anchor<21||bad>2||parity!=0||code==0||code>Table.Length)return '\0';
  return Table[code-1];
 }
 static bool BlankCell(int[] pixels,int w,int h,int x,int y,int step,Color backdrop){
  int rows=step==10?11:16;
  if(x<0||x+step-2>=w||y+rows>h)return false;
  int changed=0;
  for(int j=0;j<rows;j++)for(int k=0;k<step-2;k++){
   int c=pixels[(y+j)*w+x+k];int r=((c>>16)&255)-backdrop.R,g=((c>>8)&255)-backdrop.G,b=(c&255)-backdrop.B;
   if(r*r+g*g+b*b>22*22&&++changed>2)return false;
  }
  return true;
 }
 static readonly Regex Start=new Regex(@"(?i)^(?:[#！!]|Хотите поддержать сервер|Нажмите F6|\[(?!\s*[-−–—]?\s*\d+\s*/)|>\[|◄|\*Console|\((L?OOC)\)|Колесо Фортуны|[^:]{1,28}:\s)");
 static readonly Regex Channel=new Regex(@"(?i)^(?:[#！!]|Хотите поддержать сервер|Нажмите F6|\[(?!\s*[-−–—]?\s*\d+\s*/)|>\[|◄|\*Console|\((L?OOC)\)|Колесо Фортуны)");
 public static string Read(Bitmap image){return ReadFrame(image).Text;}
 public static GridFrame ReadFrame(Bitmap image,HudChatLayout layout=null,double gameScale=0){
  if(layout==null)layout=new HudChatLayout(100);if(gameScale<=0)gameScale=image.Height/(double)layout.Height;
  var frame=new GridFrame();
  int w=image.Width,h=image.Height;
  var bits=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  bool[] strong=new bool[w*h];byte[] a=new byte[w*h],row=new byte[w*4];int[] pixels=new int[w*h];
  bool purple=false; int bs=0,gs=0,rs=0;
  try{
   int count=0;
   for(int y=h/6;y<9*h/10;y+=9){
    Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
    for(int x=w/8;x<w*7/8;x+=13){
     int i=x*4;
     if(row[i]>226&&Math.Abs(row[i+1]-77)<22&&Math.Abs(row[i+2]-141)<22){
      count++;bs+=row[i];gs+=row[i+1];rs+=row[i+2];
     }
    }
   }
   purple=count>Math.Max(12,w*h/1800);
   if(purple){bs/=count;gs/=count;rs/=count;}
   for(int y=0;y<h;y++){
    Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
    for(int x=0;x<w;x++){
     int p=x*4;pixels[y*w+x]=unchecked((int)0xff000000)|(row[p+2]<<16)|(row[p+1]<<8)|row[p];
     if(purple){
      int blue=row[p]-bs,green=row[p+1]-gs,red=row[p+2]-rs;
      int d=blue*blue+green*green+red*red;
      if(d>22*22)a[y*w+x]=1;
      if(d>34*34)strong[y*w+x]=true;
     }else if(row[p]>3||row[p+1]>3||row[p+2]>3){a[y*w+x]=1;strong[y*w+x]=true;}
    }
   }
  }finally{image.UnlockBits(bits);}
  var lines=new List<string>();var uncertain=new List<bool>();
  int prevY=-999,prevLen=0,prevEnd=0;
  int rightEdge=w-30,leftEdge=0;
  var backdrop=Color.FromArgb(rs,gs,bs);
  if(purple){
   frame.Trackable=true;
   // The capture rectangle and the configured chat panel share the same 480p coordinate system.
   leftEdge=(int)((layout.ChatX+layout.HistoryX)*gameScale);
   rightEdge=Math.Min(w-8,(int)((layout.ChatX+layout.HistoryX+layout.HistoryWidth)*gameScale)-8);
  }
  if(purple){int total=0,clean=0;for(int y=h/3;y<9*h/10;y+=8)for(int x=leftEdge+10;x<rightEdge;x+=8){total++;if(a[y*w+x]==0)clean++;}frame.ClearBackdrop=total>0&&clean*100>=total*88;}
  for(int y=0;y<=h-11;y++){
   int last=-1,first=-1,step=0,bright=0,seenGlyphs=0;
   var line=new StringBuilder();var colors=new List<Color>();bool gap=false;
   for(int x=purple?leftEdge:0;x<=(purple?rightEdge:w-8);x++){
    int i=y*w+x;
    if(a[i]==0||a[i+w]==0||a[i+2*w]!=0||(x>0&&a[i-1]!=0))continue;
    int j=1;while(j<15&&x+j<w&&a[i+j]!=0&&a[i+w+j]!=0)j++;
    bool mini=j==8;
    if(!mini&&(j!=14||y>h-16))continue;
    int pitch=mini?10:16;
    if(step!=0&&step!=pitch)continue;
    if(mini){
     int k=1;while(k<8&&a[i+2*w+k]==0)k++;
     if(k!=8||x+8<w&&a[i+8]!=0)continue;
    }
    char c=mini?Mini(a,i,w):Glyph(a,i,w);
    if(c=='\0')continue;
    step=pitch;
    if(last>=0){
     int dx=x-last;
     if(dx%step!=0||dx>step*16)continue;
     if(dx>step){for(int k=1;k<dx/step;k++)if(!purple||!BlankCell(pixels,w,h,last+k*step,y,step,backdrop))gap=true;line.Append(' ',dx/step-1);for(int k=1;k<dx/step;k++)colors.Add(Color.Empty);}
    }else first=x;
    seenGlyphs++;if(strong[i])bright++;line.Append(c);colors.Add(Color.FromArgb(pixels[i]));last=x;x+=j-1;
   }
   if(last<0||bright*2<seenGlyphs)continue;
   string s=line.ToString();
   if(purple){
    int expected=leftEdge+(int)Math.Round(4*gameScale);
    bool damaged=gap||first>expected+2;
    for(int x=last+step;x<=rightEdge;x+=step)if(!BlankCell(pixels,w,h,x,y,step,backdrop)){damaged=true;break;}
    frame.Physical.Add(new PhysicalChatRow{Y=y,First=first,Last=last,Pitch=step,Right=rightEdge,Text=s,Damaged=damaged,Colors=colors,FirstColor=colors.FirstOrDefault(c=>!c.IsEmpty),LastColor=colors.LastOrDefault(c=>!c.IsEmpty)});
   }
    int n=lines.Count;
   string next=s.TrimStart(),prior=n>0?lines[n-1]:"";
   bool security=prior.StartsWith("[Система безопасности]",StringComparison.OrdinalIgnoreCase);
   bool pager=prior.StartsWith("[ПЕЙДЖЕР",StringComparison.OrdinalIgnoreCase);
   bool header=(pager||Regex.IsMatch(prior,@"(?i)^[>\[\s]*РАЦИЯ"))&&!Regex.IsMatch(prior,@":\s");
   bool reportTail=security&&Regex.IsMatch(next,@"(?i)^(?:КС\b|двер|у двери|прочност|поврежд|ломает|камер|блока|осталось|SCP[- ]?\d|насос|\[?\s*[-−–—]?\s*\d+\s*/)");
   bool adminTail=LocalAction.AdminCanJoin(prior,next);
   bool fresh=!adminTail&&!AeProtocol.CanJoin(prior,next)&&(LocalAction.Starts(next)||Channel.IsMatch(next)||(!security&&Regex.IsMatch(next,@"^SCP-\d+ \[\d+/")));
   int wordLength=next.TakeWhile(c=>!char.IsWhiteSpace(c)).Count();
   bool wrapped=prevEnd+step*(wordLength+1)>rightEdge-step;
   bool continuation=adminTail||AeProtocol.CanJoin(prior,next)||reportTail||header||(Regex.IsMatch(prior,@"^[◄|]")&&Regex.IsMatch(next,@"(?i)^(Присоединился|Вышел|сервер[ау])"))||(!Start.IsMatch(next)&&((wrapped&&!LocalAction.Complete(prior))||((Channel.IsMatch(prior)||SpeechProtocol.IsTagged(prior))&&prevLen>=14)));
   if(n>0&&next.Length>0&&y-prevY<=(step==10?19:25)&&!fresh&&continuation){
    bool splitWord=prevLen>=28&&prevLen*step>=w-100&&
      (prior.EndsWith("-")||Regex.IsMatch(prior,@"\S{27}$"));
    lines[n-1]=prior+(prior.EndsWith(" ")||s.StartsWith(" ")||splitWord?"":" ")+s;uncertain[n-1]|=gap;
   }else {lines.Add(s);uncertain.Add(gap);}
   prevY=y;prevLen=(last-first)/step+1;prevEnd=last+step;y+=step==10?10:15;
  }
  for(int j=0;j<lines.Count;j++)if(uncertain[j])frame.Damaged.Add(lines[j].Trim());
  frame.Text=string.Join("\n",lines);return frame;
 }
}
class MgLog {
 string path;
 long offset;
 readonly List<byte> pending=new List<byte>();
 public void Start(uint id){
  path=null;pending.Clear();
  try{
   using(var p=System.Diagnostics.Process.GetProcessById((int)id))
    Open(Path.Combine(Path.GetDirectoryName(p.MainModule.FileName),"garrysmod","console.log"));
  }catch(Exception){path=null;}
 }
 public void Open(string file){path=file;offset=File.Exists(file)?new FileInfo(file).Length:0;pending.Clear();}
 public string Poll(){
  if(path==null)return "";
  try{
   long end=new FileInfo(path).Length;
   if(end==offset)return "";
   if(end<offset){offset=0;pending.Clear();}
   var result=new StringBuilder();
   using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    f.Position=offset;
    for(int i=0;i<65536&&f.Position<end;i++){
     int b=f.ReadByte();if(b<0)break;
     offset++;
     if(b!=10){if(pending.Count<8192)pending.Add((byte)b);continue;}
     string s=Encoding.UTF8.GetString(pending.ToArray()).TrimStart(' ','\t','\uFEFF').TrimEnd('\r');
     pending.Clear();
     if(s.StartsWith("[DarkRP] ",StringComparison.OrdinalIgnoreCase)||RageTimer.IsRoar(s)||RageTimer.SessionBoundary(s)||OwnRoleTracker.IsControlLine(s)||ChatLogMerge.IsChannel(s))result.AppendLine(s);
    }
   }
   return result.ToString();
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return "";
 }
}

class Entry {
 public string Id,Block;
 public bool Pending;
 public int[] Pumps;
 public int? Dirt;
 public int Hp,Max,Segment; public double Before;
 public DateTime At;
}
class Reader {
 public SortedDictionary<string,Entry> Rows=new SortedDictionary<string,Entry>();
 public int LastSegment106;
 public Entry Latest106(){Entry entry;return LastSegment106>0&&Rows.TryGetValue("SCP-106 #"+LastSegment106,out entry)?entry:null;}
 public IEnumerable<Entry> Latest106Entries(){var entry=Latest106();if(entry!=null)yield return entry;}
 public string Status="Чат · локальное распознавание";
 static Regex alert=new Regex(@"^\s*(?:\[?\d{1,2}:\d\d:\d\d\]?\s*)?\[Система безопасности\]\s*(.*)",RegexOptions.IgnoreCase);
 static Regex number=new Regex(@"\bSCP\s*[-–]?\s*(\d{1,6})\b",RegexOptions.IgnoreCase);
 static Regex health=new Regex(@"\[\s*(-?\d+)\s*/\s*(\d+)\s*\]");
 static readonly Regex pumpValue=new Regex(@"(?i)(?<!\d)([0-6оoзЗsѕб])\s*[/⁄∕]\s*[6б](?!\d)");
 static readonly Regex pumpWord=new Regex(@"(?i)[нh][аa][сc][оo0][сc]");
 static readonly Regex pumpId=new Regex(@"(?i)[SЅ5С][СC][PР]\s*[-–—]?\s*[6б]82\b");
 public static bool PumpFragment(string line){
  return pumpWord.IsMatch(line)||pumpValue.IsMatch(line)||Regex.IsMatch(line,@"(?i)^[~\s]*[СC]истем[аы]\s+безопас|^[~\s]*[SЅ5С][СC][PР]\s*[-–—]?\s*[6б]82\s+[^:]*$");
 }
 public static string Combine(string text){
  return Regex.Replace(text,@"(?i)\r?\n\s*(?=(?:[~\s]*[\[(]?\s*[0-6оoзsѕб]\s*[/⁄∕]|[нh][аa][сc][оo0][сc]|прочност|кислот|[SЅ5С][СC][PР]\s*[-–—]?\s*[6б]82\b))"," ");
 }
 public static int[] Values(string line){
  var values=pumpValue.Matches(line);
  if(values.Count!=3)return null;
  var result=new int[3];
  for(int n=0;n<3;n++){
   string digit=values[n].Groups[1].Value.ToLowerInvariant();
   if(!int.TryParse(digit,out result[n])){
    if("оo".Contains(digit))result[n]=0;
    else if(digit=="з")result[n]=3;
    else if("sѕ".Contains(digit))result[n]=5;
    else return null; // ambiguous OCR: Б can mean either 5 or 6
   }
  }
  return result;
 }
 public static bool PumpReport(string line){
  return pumpId.IsMatch(line)&&(pumpWord.IsMatch(line)||pumpValue.IsMatch(line));
 }
 static Regex block=new Regex(@"Блока\s+([\w-]+)",RegexOptions.IgnoreCase);
 public static string Block939(string text){
  var m=Regex.Match(text,@"(?i)\bблок(?:а|е)?\s*(?:№|[-:])?\s*([ABАБВ])\b");
  if(!m.Success)return "";
  string letter=m.Groups[1].Value.ToUpperInvariant();
  return letter=="A"||letter=="А"?"A":"B";
 }
 public void Parse(string line,bool old){
  Match m=alert.Match(line.TrimStart('\uFEFF'));
  if(!m.Success)return;
  string s=m.Groups[1].Value;
  Match id=number.Match(s), hp=health.Match(s);
  if(id.Success&&id.Groups[1].Value=="999")return;
  if(id.Success&&id.Groups[1].Value=="797"){
   var progress=Regex.Match(s,@"(?<![\d-])(\d{1,2})\s*[/⁄∕]\s*10(?!\d)");
   int points;
   if(progress.Success){
    if(!int.TryParse(progress.Groups[1].Value,out points)||points>10)return;
   }else if(Regex.IsMatch(s,@"(?i)\b(?:сбежал[аи]?|покинул[аи]?|сломана|сломаны)\b"))points=10;
   else return;
   Rows["SCP-797 "]=new Entry{Id="SCP-797",Block="",Hp=10-points,Max=10,At=old?DateTime.MinValue:DateTime.UtcNow};
   return;
  }
  if(id.Success&&id.Groups[1].Value=="106"){
   var segment=Regex.Match(s,@"(?i)сегмент(?:а|у)?\s*(?:№|#)?\s*(\d{1,2})(?!\d)");
   int n,value,max;
   if(segment.Success&&int.TryParse(segment.Groups[1].Value,out n)&&n>=1&&n<=14){
    LastSegment106=n;
    if(hp.Success){
     if(!int.TryParse(hp.Groups[1].Value,out value)||!int.TryParse(hp.Groups[2].Value,out max)||max<=0||value>max)return;
    }else if(Regex.IsMatch(s,@"(?i)\b(?:сломан|разрушен)\b")){value=0;max=1000;}
    else if(Regex.IsMatch(s,@"(?i)\b(?:починен|восстановлен|отремонтирован)\b")&&!Regex.IsMatch(s,@"(?i)\bчастично\b|\bна\s+\d")){value=1000;max=1000;}
    else return;
    Rows["SCP-106 #"+n]=new Entry{Id="SCP-106",Block="",Segment=n,Hp=Math.Max(0,value),Max=max,At=old?DateTime.MinValue:DateTime.UtcNow};
    return;
   }
  }
  if(PumpReport(s)){
   int[] values=Values(s);
   if(values!=null)Rows["SCP-682 насосы"]=new Entry{Id="SCP-682",Block="",Pumps=values,Hp=values.Sum(),Max=18,At=old?DateTime.MinValue:DateTime.UtcNow};
   return;
  }
  int? dirt=null;
  if(id.Success&&id.Groups[1].Value=="173"){
   var dirty=Regex.Match(s,@"(?i)загряз[^\[]*\[\s*(\d+)\s*[/⁄∕]\s*(?:∞|inf)?\s*\]");
   int points;
   if(dirty.Success&&int.TryParse(dirty.Groups[1].Value,out points))dirt=points;
   else if(Regex.IsMatch(s,@"(?i)\b(?:КС|камера)\s+(?:SCP-173\s+)?(?:полностью\s+)?очищена\b"))dirt=0;
  }
  if(s.IndexOf("Загрязняет",StringComparison.OrdinalIgnoreCase)>=0){
   int door=s.IndexOf("У двери осталось",StringComparison.OrdinalIgnoreCase);
   hp=door<0?Match.Empty:health.Match(s,door);
  }
  if(!id.Success||!dirt.HasValue&&!Regex.IsMatch(s,@"\bКС\b|камер|двер|прочност",RegexOptions.IgnoreCase)||Regex.IsMatch(s,"насос",RegexOptions.IgnoreCase))return;
  Entry e=new Entry{Dirt=dirt,Id="SCP-"+id.Groups[1].Value,Block=id.Groups[1].Value=="939"?Block939(s):block.Match(s).Groups[1].Value,At=old?DateTime.MinValue:DateTime.UtcNow};
  if(!Regex.IsMatch(s,@"\b(?:сломан(?:а|ы|о)?|сломал[аи]?)\b",RegexOptions.IgnoreCase)){
   if(!hp.Success&&dirt.HasValue)e.Pending=true;
   else if(!hp.Success || !int.TryParse(hp.Groups[1].Value,out e.Hp)|| !int.TryParse(hp.Groups[2].Value,out e.Max)||e.Max<=0||e.Hp>e.Max)return;
   e.Hp=Math.Max(0,e.Hp);
  }
  string key=e.Id+" "+e.Block;
  Entry oldEntry;
  if(Rows.TryGetValue(key,out oldEntry))MergeDirt(e,oldEntry);
  Rows[key]=e;
 }
 public static void MergeDirt(Entry e,Entry prior){
  if(!e.Pending&&e.Hp==0&&e.Max==0&&prior.Max>0)e.Max=prior.Max;
  if(e.Id!="SCP-173")return;
  if(!e.Dirt.HasValue)e.Dirt=prior.Dirt;
  if(e.Pending&&!prior.Pending){e.Pending=false;e.Hp=prior.Hp;e.Max=prior.Max;}
 }

 public void Accept(string text){
  var frame=new Reader();
  text=string.Join("\n",text.Split('\n').Where(x=>alert.IsMatch(x)||PumpReport(x)));
  string normalized=Regex.Replace(text,@"(?i)[SЅ5С][СC][PР]\s*[-–—]?\s*(\d{3,5})","SCP-$1");
  normalized=Regex.Replace(normalized,@"(?i)КC|KС|KC","КС");
  foreach(var part in normalized.Split('\n')){
   string line=Regex.Replace(part,@"(?<![\d-])([-−–—]?)\s*(\d{1,6})\s*[/⁄∕]\s*(\d{3,6})(?!\d)",m=>" ["+(m.Groups[1].Length>0?"-":"")+m.Groups[2].Value+"/"+m.Groups[3].Value+"] ");
   frame.Parse(line,false);
  }
  foreach(string line in normalized.Split('\n')){
   if(PumpReport(line)&&Values(line)!=null)frame.Parse(line,false);
  }
  if(frame.LastSegment106>0)LastSegment106=frame.LastSegment106;
  foreach(var pair in frame.Rows){
   Entry prev;
   if(Rows.TryGetValue(pair.Key,out prev))MergeDirt(pair.Value,prev);
   if(prev==null||prev.Dirt!=pair.Value.Dirt||prev.Pending!=pair.Value.Pending||prev.Hp!=pair.Value.Hp||prev.Max!=pair.Value.Max||(pair.Value.Pumps!=null&&!Enumerable.SequenceEqual(prev.Pumps,pair.Value.Pumps)))
   {
    pair.Value.Before=prev!=null&&prev.Max>0?(double)prev.Hp/prev.Max:0;
    Rows[pair.Key]=pair.Value;
   }
  }
 }
}
// Passive modules. Only the chamber panel currently draws anything.
interface ILayer { void Paint(Graphics g); }
class ChatLayer:ILayer { public void Paint(Graphics g){} }
class NotificationLayer:ILayer { public void Paint(Graphics g){} }
class Dispatch {
 public DateTime Seen;
 public string Role,Name,Body,Key;
 public Color NameColor;
 public Color[] BodyColors;
 public DateTime At;
}
partial class Hud:Form {
 public List<Dispatch> messages=new List<Dispatch>(),chaosMessages=new List<Dispatch>(),oocFeed=new List<Dispatch>();
 public PlayerFaction Faction=PlayerFaction.Neutral;
 public bool alt;
 public bool AuditRecording;
 public List<Dispatch> mg=new List<Dispatch>(),chat=new List<Dispatch>();
 public DateTime glowUntil{get;private set;}
 public DateTime rpUntil{get;private set;}
 public List<Dispatch> localFeed=new List<Dispatch>();
 public readonly RageTimer Rage=new RageTimer();
 public readonly AeMonitor Ae=new AeMonitor();
 public void DeferGlow(){if(glowUntil>Now)glowUntil=Now.AddSeconds(6);if(rpUntil>Now)rpUntil=Now.AddSeconds(6);}
 bool history;
 readonly List<string>[] snapshots={new List<string>(),new List<string>(),new List<string>()};
 static bool SimilarLine(string a,string b){
  if(a==b)return true;
  int ca=a.LastIndexOf(':'),cb=b.LastIndexOf(':');
  if(ca>=0&&cb>=0)return SameSender(a.Substring(0,ca),b.Substring(0,cb))&&Near(a.Substring(ca+1),b.Substring(cb+1));
  if(a.Length<5||b.Length<5)return false;
  if(Regex.Replace(a,@"\D","")!=Regex.Replace(b,@"\D",""))return false;
  if(Near(a,b)||Fragment(a,b))return true;
  if(Math.Min(a.Length,b.Length)<12)return false;
  int same=0;
  for(int j=0;j<a.Length-2;j++)if(b.Contains(a.Substring(j,3)))same++;
  return same>=.58*(a.Length-2)&&same>=.46*(b.Length-2);
 }
 string Tail(int channel,string raw,bool baseline){
  var previous=snapshots[channel];
  var rows=Enumerable.ToArray(raw.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Where(x=>!Regex.IsMatch(x,@"(?i)^\s*(Фильтры?|Filters|Сказать.*)\s*$")));
  if(rows.Length==0)return "";
  var keys=Enumerable.ToList(rows.Select(x=>string.Join(":",x.Split(':').Select(Clean))));
  int start=0;
  for(int j=keys.Count-1;j>=0;j--){
   if(previous.Any(x=>SimilarLine(keys[j],x))){start=j+1;break;}
  }
  snapshots[channel]=keys;
  if(baseline||(previous.Count>0&&start==0&&rows.Length>2))return "";
  return string.Join("\n",rows.Skip(start));
 }
 public void Frame(bool open,string security,string pager,string social){
  // Decode complete reports independently of unrelated chat rows.
  if(open){
   security=Tail(0,security,!history);
   pager=Tail(1,pager,!history);
   social=Tail(2,social,!history);
  }else if(history){
   foreach(var snapshot in snapshots)snapshot.Clear();
  }
  history=open;
  SecurityPager(security);
  Pager(pager);Social(social);
  var reports=new Reader();reports.Accept(security);
  if(reports.LastSegment106>0&&(!inactive.Contains("SCP-106")||(Now-inactiveSince["SCP-106"]).TotalSeconds>=15)){
   reader.LastSegment106=reports.LastSegment106;
   if(reports.Latest106()==null&&reader.Latest106()==null){
    reader.Rows["SCP-106 #"+reader.LastSegment106]=new Entry{Id="SCP-106",Segment=reader.LastSegment106,Block="",Pending=true,At=Now};
   }
  }
  var visible=new HashSet<string>();
  foreach(var pair in reports.Rows){
   Entry e=pair.Value;
   string key=pair.Key+"|"+e.Dirt+"|"+e.Hp+"|"+e.Max+"|"+(e.Pumps==null?"":string.Join(",",e.Pumps));
   visible.Add(key);
   if(lastReports.Contains(key))continue;
   if(inactive.Contains(e.Id)&&(Now-inactiveSince[e.Id]).TotalSeconds<15)continue;
   inactive.Remove(e.Id);
   reader.Rows.Remove(e.Id+" ?");
   if(e.Id=="SCP-939"&&e.Block.Length>0)reader.Rows.Remove("SCP-939 ");
   Entry prev;
   if(reader.Rows.TryGetValue(pair.Key,out prev)){Reader.MergeDirt(e,prev);if(prev.Max>0)e.Before=(double)prev.Hp/prev.Max;}
   Ae.Report(e,prev,Now);
   reader.Rows[pair.Key]=e;
  }
  if(!open)lastReports=visible;
  else lastReports.UnionWith(visible);
  page=Math.Min(page,Pages-1);
 }
 readonly Dictionary<string,string> roles=new Dictionary<string,string>();
 readonly Dictionary<string,DateTime> roleSeen=new Dictionary<string,DateTime>();
 HashSet<string> lastReports=new HashSet<string>();
 readonly Dictionary<string,DateTime> inactiveSince=new Dictionary<string,DateTime>();
 readonly HashSet<string> inactive=new HashSet<string>();
 static string PlayerKey(string name){return Regex.Replace(name.Trim().ToLowerInvariant(),@"\s+"," ");}
 public void ExpireUnknown(){
  var now=Now;
  bool removed=Ae.Expire(now,roles.Values);
  foreach(var pair in Enumerable.ToArray(reader.Rows)){
   if((now-pair.Value.At).TotalSeconds<120||roles.ContainsValue(pair.Value.Id))continue;
   reader.Rows.Remove(pair.Key);removed=true;
  }
  if(removed){page=Math.Min(page,Pages-1);Invalidate();}
 }
 void Drop(string id){
  if(roles.ContainsValue(id))return;
  if(id=="SCP-682")Rage.Reset();
  if(id=="SCP-106")reader.LastSegment106=0;
  Ae.ClearBreach(id);
  inactive.Add(id);inactiveSince[id]=Now;
  foreach(var key in Enumerable.ToArray(reader.Rows.Keys.Where(k=>reader.Rows[k].Id==id)))reader.Rows.Remove(key);
  page=Math.Min(page,Pages-1);
 }
 void RoleEvent(string who,string role){
  string player=PlayerKey(who);
  if(player.Length==0)return;
  var m=Regex.Match(role,@"(?i)^\s*[SЅ5С][СC][PР]\s*[-–—]?\s*(\d{3,5})(?!\d)");
  string next=m.Success?"SCP-"+m.Groups[1].Value:"";
  string key=player+"|"+Clean(role);
  DateTime seen;bool repeat=roleSeen.TryGetValue(key,out seen)&&(Now-seen).TotalSeconds<15;
  roleSeen[key]=Now;
  if(repeat)return;
  foreach(var k in Enumerable.ToArray(roleSeen.Keys.Where(k=>(Now-roleSeen[k]).TotalMinutes>2)))roleSeen.Remove(k);
  string old;
  if(roles.TryGetValue(player,out old)){
   if(old==next)return;
   roles.Remove(player);Drop(old);
  }
  if(next.Length==0)return;
  roles[player]=next;inactive.Remove(next);
  if(next=="SCP-999")return;
  if(!reader.Rows.Values.Any(e=>e.Id==next))
   reader.Rows[next+" ?"]=new Entry{Id=next,Block="",At=Now,Pending=true};
 }
 public void ResetFeeds(){Rage.Reset();Ae.Reset();reader.Rows.Clear();reader.LastSegment106=0;journal.Clear();previous.Clear();echoes.Clear();uncertainFrames.Clear();chatTracking.Clear();chatLogMerge.Clear();air.Clear();received.Clear();roles.Clear();roleSeen.Clear();lastReports.Clear();inactive.Clear();inactiveSince.Clear();history=false;foreach(var snapshot in snapshots)snapshot.Clear();localFeed.Clear();rpUntil=glowUntil=DateTime.MinValue;messages.Clear();chaosMessages.Clear();oocFeed.Clear();mg.Clear();chat.Clear();}
 static string Clean(string s){return Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}\d]","").Replace('а','a').Replace('о','o').Replace('е','e').Replace('с','c').Replace('р','p');}
 static bool Near(string a,string b){
  if(a==b)return true;
  if(Regex.Replace(a,@"\D","")!=Regex.Replace(b,@"\D",""))return false;
  if(Math.Min(a.Length,b.Length)<5||Math.Abs(a.Length-b.Length)>2)return false;
  int[] d=Enumerable.ToArray(Enumerable.Range(0,b.Length+1));
  for(int i=1;i<=a.Length;i++){
   int prev=d[0];d[0]=i;
   for(int j=1;j<=b.Length;j++){int tmp=d[j];d[j]=Math.Min(Math.Min(d[j]+1,d[j-1]+1),prev+(a[i-1]==b[j-1]?0:1));prev=tmp;}
  }
  return d[b.Length]<=Math.Min(2,a.Length/5);
 }
 static bool Fragment(string a,string b){
  if(a.Length>b.Length)return Fragment(b,a);
  if(a.Length<5||a.Length*2<b.Length||Regex.Replace(a,@"\D","")!=Regex.Replace(b,@"\D",""))return false;
  int i=0;
  foreach(char c in b)if(a[i]==c&&++i==a.Length)return true;
  return false;
 }
 static bool SameSender(string a,string b){
  if(Near(a,b)||Fragment(a,b))return true;
  return Math.Min(a.Length,b.Length)>=4&&Math.Abs(a.Length-b.Length)==1&&(a.StartsWith(b)||b.StartsWith(a));
 }
 static bool SameEvent(string a,string b){
  var x=Regex.Match(a,@"(?i)^(\S+).*?\s+стал[а]?\s+(.+)$");
  var y=Regex.Match(b,@"(?i)^(\S+).*?\s+стал[а]?\s+(.+)$");
  return x.Success&&y.Success&&Clean(x.Groups[1].Value)==Clean(y.Groups[1].Value)&&Near(Clean(x.Groups[2].Value),Clean(y.Groups[2].Value));
 }
 public void Add(List<Dispatch> list,string role,string name,string body,bool notify=true){
  body=body.Trim();name=name.Trim();role=role.Trim();
  if(body.Length==0)return;
  string key=Clean(body);if(key=="")key=body;
  int channel=list==messages?4:list==chaosMessages?12:list==localFeed?(role=="действие"?2:1):list==mg?9:role=="РП"?3:role=="LOOC"?7:6;
  Color nameColor=journal.Source==null?Color.Empty:journal.Source.NameColor(name);
  Color[] bodyColors=journal.Source==null?null:journal.Source.BodyColors(body);
  journal.Push(channel,role,name,body);
  if(!freshGrid)foreach(var old in list){
   if((Now-old.Seen).TotalSeconds>90||!SameSender(Clean(old.Name),Clean(name))||!Near(Clean(old.Role),Clean(role)))continue;
   if((list==messages||list==chaosMessages)&&(old.Name!=name||old.Role!=role||old.Body!=body))continue;
   if((role=="МГ"&&SameEvent(old.Body,body))||Near(old.Key,key)||((Now-old.Seen).TotalSeconds<15&&Fragment(old.Key,key))||((Now-old.At).TotalSeconds<10&&Math.Min(old.Key.Length,key.Length)>=4&&(key.StartsWith(old.Key)||old.Key.StartsWith(key)))){
    old.Seen=Now;
    if(!nameColor.IsEmpty)old.NameColor=nameColor;
    if(name.Length>old.Name.Length)old.Name=name;
    if(key.Length>old.Key.Length){old.Key=key;old.Body=body;old.BodyColors=bodyColors;}
    if(name.Length==old.Name.Length&&name.Length>0&&char.IsUpper(name[0])&&char.IsLower(old.Name[0]))old.Name=name;
    return;
   }
  }
  if(role=="РП"&&notify)rpUntil=Now.AddSeconds(6);
  if(role=="LOOC")glowUntil=Now.AddSeconds(6);
  var dispatch=new Dispatch{Seen=Now,Role=role,Name=name,NameColor=nameColor,BodyColors=bodyColors,Body=body,Key=key,At=Now};list.Insert(0,dispatch);
  if(list==chat&&(role=="OOC"||role=="LOOC")){oocFeed.Insert(0,dispatch);if(oocFeed.Count>24)oocFeed.RemoveAt(24);}
  if(list.Count>24)list.RemoveAt(24);
 }
 public void SecurityPager(string input){
  foreach(string raw in input.Split('\n')){
   var match=Regex.Match(raw.Trim(),@"(?i)^\[Система безопасности\]\s*(.+)$");
   if(!match.Success)continue;
   string body=match.Groups[1].Value.Trim();
   if(body.Length==0)continue;
   // Chamber damage and broken-door alerts are represented in the chamber display. Keep operational alerts in the pager.
   if(Regex.IsMatch(body,@"(?i)(?<!\d)[-−–]?\d+\s*[/⁄∕]\s*(?:\d+|∞|inf)(?!\d)"))continue;
   if(Regex.IsMatch(body,@"(?i)SCP[- ]?\d+.*(?:сломан[а-яё]*|сломал[а-яё]*|разрушен[а-яё]*|срочно\s+почините)|(?:камера|двер[ьи]|КС).*SCP[- ]?\d+.*(?:неисправн|поломк)"))continue;
   string key=Clean(body);
   var duplicate=messages.FirstOrDefault(e=>e.Role=="Система безопасности"&&e.Key==key&&(Now-e.At).TotalSeconds<15);
   if(duplicate!=null){duplicate.Seen=Now;continue;}
   Add(messages,"Система безопасности","",body);
  }
 }
 public void Pager(string input){
  foreach(string line in input.Split('\n')){
   var m=Regex.Match(line.Trim(),@"(?i)^[\[\(ІI|П]?\s*ПЕ[ЙИ]ДЖЕ[РP]\s+ОХРАНЫ\s*[\]\)|ІI!]*\s*(.{2,65}?)\s+[-–—]\s*(.{1,55}?)\s*:\s+(.+)$");
   if(m.Success)Add(messages,m.Groups[1].Value,m.Groups[2].Value,m.Groups[3].Value);
  }
 }
 public void Social(string data){
  foreach(string raw in AeProtocol.JoinRows(data)){
   string line=raw.Trim();
   if(Rage.Observe(line,Now))continue;
   if(LocalAction.Admin(line)){journal.Push(11,"","",line);continue;}
   var ae=AeProtocol.Read(line);
   if(ae!=null){
    if(ae.Kind==AeEventKind.Incomplete)continue;
    Ae.Observe(ae,Now);
    string unit=AeProtocol.DisplayName(line,ae.Unit);
    string key=Clean(ae.Body);
    if(!chat.Any(x=>x.Role=="РП"&&x.Name==unit&&x.Key==key&&(Now-x.At).TotalSeconds<20))Add(chat,"РП",unit,ae.Body,false);
    Invalidate();continue;
   }
   string aeUnit,aeBody;
   if(AeProtocol.TryMessage(line,out aeUnit,out aeBody)){Add(chat,"РП",AeProtocol.DisplayName(line,aeUnit),aeBody);continue;}
   if(Regex.IsMatch(line,@"(?i)^(?:\[?Система безопасности\]?|(?:двери\s+)?КС\s*:\s*\[?\d+\s*/|\[?#|Хотите поддержать сервер)"))continue;
   if(RadioLine(line))continue;
   if(Reader.PumpFragment(line)&&!Regex.IsMatch(line,@"(?i)^[(\[]\s*(?:[LЛ]?[OО0][OО0][CС]|[РP]П[-—– ]ЧАТ|ПЕЙДЖЕР|DarkRP)"))continue;
   if(line.StartsWith("~")&&line.Contains(" ")&&!line.Contains(":")){Add(localFeed,"действие","",Regex.Replace(line.Substring(1).Trim(),@"\s+[IІ]\s+"," | "));continue;}
   var rp=Regex.Match(line,@"(?i)^[\[(]?\s*[РP][ПN]\s*[-–— ]?\s*Ч[АAЦ]Т\s*[\])|]?\s+(.{1,56}?)\s*[:;]\s+(.+)$");
   if(!rp.Success)rp=Regex.Match(line,@"(?i)^[\[(]?\s*[РP][ПN]\s*[-–— ]?\s*Ч[АAЦ]Т\s*[\])|]?\s+(.{1,56}?)\s*[:;]\s*(\S.+)$");
   if(rp.Success){Add(chat,"РП",Regex.Replace(rp.Groups[1].Value,@"\s*:\s*",":"),rp.Groups[2].Value);continue;}
   var eventLine=Regex.Match(line,@"(?i)^[◄►<>\s|┃Ⅰ!]*?(.{1,56}?)\s+(Присоединил[а-яё()]*|Выш[её]л[а-яё()]*)\s+(?:к\s+|с\s+)?сервер[ау]?\b");
   if(eventLine.Success){
    string who=eventLine.Groups[1].Value.Trim(' ','◄','►','<','>','|','┃','!');
    who=Regex.Replace(who,@"^[IІ]\s+","");
    if(who.Length>0&&!who.Contains(":")&&(!who.Contains("]")||line.StartsWith("◄|"))){
     bool join=eventLine.Groups[2].Value.StartsWith("П",StringComparison.OrdinalIgnoreCase);
     if(!join)RoleEvent(who,"");
     Add(mg,join?"Вход":"Выход",who,who+(join?" вошёл на сервер":" вышел с сервера"));
    }
    continue;
   }
   var m=Regex.Match(line,@"(?i)^[\[(]?\s*(L|Л|1|I)?[OО0][OО0][CС]\s*[\])]?\s+(.{1,52}?)\s*[:;]\s*(.+)$");
   if(m.Success){Add(chat,m.Groups[1].Success?"LOOC":"OOC",m.Groups[2].Value,m.Groups[3].Value);continue;}
   m=Regex.Match(line,@"(?i)^[\[(]?\s*[D0О][аa]rk[RР][PР]\s*[\])|]?\s*(.+)$");
   string jobLine=m.Success?m.Groups[1].Value:line;
   var job=Regex.Match(jobLine,@"(?i)^([^:\[\]()]{1,54}?)\s+стал[а]?\s+([^!]{1,64})!\s*$");
   if(job.Success)RoleEvent(job.Groups[1].Value,job.Groups[2].Value);
   if(m.Success)journal.Push(9,"МГ","",m.Groups[1].Value);
   else if(Regex.IsMatch(line,@"(?i)^(Вы (взяли|получили|купили|продали|выбросили|потратили|заплатили)|Зарплата!|У вас недостаточно|.{2,36} стал[а]? .+!$)"))journal.Push(9,"МГ","",line);
   else LocalLine(line);
  }
 }
 void LocalLine(string line){
  var speech=SpeechProtocol.Match(line);
  if(speech.Success){Add(localFeed,SpeechProtocol.Role(speech),speech.Groups["name"].Value,speech.Groups["body"].Value);return;}
  if(line.Length<3||Regex.IsMatch(line,@"(?i)^[\[(<>#►◄*]|ПЕЙДЖЕР|Система безопасности|РАЦИЯ|DarkRP|Сказать:|^Фильтр|^Unknown command|^Sound|^Failed|^SCP-\d+ .*КС|^\d+:\d+"))return;
  if(Regex.IsMatch(line,@"(?i)^Колесо\s+Фортуны\s*[:;]|^.+\s+попробовал[аи]?\s+.+[:;]\s*(не\s*)?удачно[.!]?$|^[^:|]+\s*\|\s*[^:|]{2,44}$")){
   Add(localFeed,"действие","",line);return;
  }
  if(LocalAction.Is(line)||Regex.IsMatch(line,@"(?i)^/(?:me|do|try|roll)\b")){Add(localFeed,"действие","",line);return;}
  var say=Regex.Match(line,@"^([\p{L}\d_][\p{L}\d_ .|\-:]{0,43}?)\s*[:;]\s+(.+)$");
  if(say.Success&& !say.Groups[1].Value.Contains("command")){Add(localFeed,"речь",say.Groups[1].Value,say.Groups[2].Value);return;}
  if(localFeed.Any(x=>x.Name.Length>0&&line.StartsWith(x.Name+" ",StringComparison.OrdinalIgnoreCase)))
    Add(localFeed,"действие","",line);
 }
 void Field(Graphics g,string value,int x,int y,int width,int height,int size,Color c,bool bold,Color[] colors=null){
  using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
  using(var b=new SolidBrush(c))
  using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=height<30?StringFormatFlags.NoWrap:StringFormatFlags.LineLimit})
   {var rect=new RectangleF(x,y,width,height);g.DrawString(value,f,b,rect,fmt);MessageColors.PaintBody(g,value,f,rect,fmt,colors);}
 }
 void Lower(Graphics g,double t,bool neutral=false){
  bool chatMode=neutral||alt;var feed=neutral?oocFeed:alt?chat:Faction==PlayerFaction.Chaos?chaosMessages:messages;
  Color aqua=Faction==PlayerFaction.Chaos?Color.FromArgb(98,174,137):Color.FromArgb(68,146,224),name=Color.FromArgb(141,233,204);
  bool fresh=feed.Count>0&&(Now-feed[0].At).TotalSeconds<5;
  for(int j=0;j<4;j++)Fill(g,fresh?amber:jade,42+j*5,238-3*j,3,5+j*3);
  TextAt(g,neutral?"НРП-ЧАТ  /  OOC  /  LOOC":alt?"ОБЩИЙ ЧАТ  /  ЛОКАЛЬНЫЙ  /  РП":Faction==PlayerFaction.Chaos?"ПЕЙДЖЕР ПХ":"ПЕЙДЖЕР ОХРАНЫ",68,234,16,ice,true);
  TextAt(g,fresh?"НОВОЕ":feed.Count>0?"ПРИНЯТО":"ОЖИДАНИЕ",536,234,14,fresh?amber:gray,true,2,true);
  Fill(g,Steel(49),40,251,496,1);
  if(feed.Count==0)TextAt(g,"Нет сообщений",288,372,19,gray,false,1);
  int y=255;
  foreach(var d in feed){
   int lines=1;
   using(var f=new Font("Segoe UI",16,GraphicsUnit.Pixel))if(g.MeasureString(d.Body,f).Width>480)lines=2;
   int height=46+21*(lines-1);
   if(y+height>493)break;
   bool system=!chatMode&&d.Role=="Система безопасности";
   Color lineColor=system?amber:aqua;
   Fill(g,A(lineColor,y==255&&fresh?(int)(175+75*Math.Sin(t*5)):145),38,y+3,3,height-8);
   Field(g,d.Role,49,y,chatMode?62:231,23,15,system?amber:d.Role=="РП"?Color.Gold:d.Role=="LOOC"?amber:aqua,true);
   if(!system)Field(g,d.Name,chatMode?114:282,y,chatMode?344:183,23,15,d.NameColor.IsEmpty?name:MessageColors.Display(d.NameColor),true);
   TextAt(g,d.At.ToLocalTime().ToString("HH:mm:ss"),537,y+11,14,gray,false,2,true);
   Field(g,d.Body,49,y+19,490,lines*22+2,16,ice,false,d.BodyColors);
   y+=height;
  }
 }
 public Reader reader=new Reader();
 readonly ILayer[] other={new ChatLayer(),new NotificationLayer()};
 public int page,capacity=3;
 public HudChatLayout ChatLayout=new HudChatLayout(100);
 public bool ExpandCameras=true,ScrollCameras;
 int CameraExtra{get{return Math.Max(0,capacity-3)*50;}}
 public bool ScrollActive{get{return Faction==PlayerFaction.Foundation&&!alt&&ScrollCameras&&PanelEntries().Count()>3;}}
 DateTime scrollLast=DateTime.MinValue;
 double scrollPhase;
 readonly List<string> scrollOrder=new List<string>();
 static string CameraKey(Entry e){return e.Id+"|"+e.Block+"|"+e.Segment;}

 public IEnumerable<Entry> PanelEntries(){
  bool known939=reader.Rows.Values.Any(e=>e.Id=="SCP-939"&&(e.Block=="A"||e.Block=="B"));
  var latest=reader.Latest106();
  var normal=reader.Rows.Values.Where(e=>e.Segment==0&&e.Id!="SCP-999"&&(e.Id!="SCP-106"||latest==null)&&!(known939&&e.Id=="SCP-939"&&string.IsNullOrEmpty(e.Block))).Concat(reader.Latest106Entries());
  var entries=Enumerable.ToArray(normal);
  return entries.Concat(Ae.Breaches.Where(id=>!entries.Any(e=>e.Id==id)).Select(id=>new Entry{Id=id,Block="",Pending=true,At=Ae.Since(id)}));
 }
 public int Pages {get{return Faction!=PlayerFaction.Foundation||ScrollCameras?1:Math.Max(1,(PanelEntries().Count()+capacity-1)/capacity);}}
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams{
  get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80000|0x20|0x80;return p;}
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
  if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
  base.WndProc(ref m);
 }
 public Hud(){
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
  AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;TopMost=true;Opacity=.999;
  BackColor=Color.FromArgb(12,21,30);Text="Area 74";InitType();
 }

 public void Fit(Rectangle area){
  double k=area.Height/480.0;
  double baseHeight=ChatLayout.Height*k;
  int count=PanelEntries().Count();int max=Math.Max(3,3+(int)Math.Floor((area.Height/baseHeight-1)*518/50));
  capacity=Faction==PlayerFaction.Foundation&&!alt&&ExpandCameras&&!ScrollCameras?Math.Min(Math.Max(3,count),max):3;
  page=Math.Min(page,Pages-1);
  int height=(int)(baseHeight*(518+CameraExtra)/518.0);
  Bounds=new Rectangle(area.Left,area.Bottom-height,(int)(ChatLayout.Width*k),height);
 }
 static Color ice=Color.FromArgb(224,236,230),gray=Color.FromArgb(152,175,177),jade=Color.FromArgb(104,238,202),red=Color.FromArgb(255,98,76),amber=Color.FromArgb(255,192,87);
 static Color A(Color c,int a){return Color.FromArgb(a,c);}
 static Color Steel(int v){return Color.FromArgb(v,v+7,v+10);}
 static void Fill(Graphics g,Color c,float x,float y,float w,float h){using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,h);}
 static void Line(Graphics g,Color c,float width,params PointF[] pts){using(var p=new Pen(c,width))g.DrawLines(p,pts);}
 static PointF P(double x,double y){return new PointF((float)x,(float)y);}
 static void TextAt(Graphics g,string s,float x,float y,float size,Color c,bool bold=false,int align=0,bool mono=false){
  using(var f=new Font(mono?"Consolas":"Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
  using(var b=new SolidBrush(c))
  using(var fmt=new StringFormat{Alignment=(StringAlignment)align,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
   g.DrawString(s,f,b,new PointF(x,y),fmt);
 }
 static void Ring(Graphics g,Color c,float r,float w,float angle=0,float sweep=360){
  using(var p=new Pen(c,w))g.DrawArc(p,-r,-r,r*2,r*2,angle,sweep);
 }
 public bool motion=true;
 public DateTime? TestTime=null;
 public DateTime Now{get{return TestTime??DateTime.UtcNow;}}
 static double Ratio(Entry e){return e.Pending?2:e.Max==0?0:(double)e.Hp/e.Max;}
 static Color Tone(Entry e){return e.Pending?Color.FromArgb(86,159,201):Ratio(e)<=.30?red:Ratio(e)<.70?amber:Color.FromArgb(13,192,157);}
 readonly System.Drawing.Text.PrivateFontCollection local=new System.Drawing.Text.PrivateFontCollection();
 Font contaminationIcon;
 Font word;
 public string Typeface{get{return word.Name;}}
 void InitType(){
  try{
   string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","Local","Microsoft","Windows","Fonts","zekton rg.ttf");
   if(File.Exists(file)){local.AddFontFile(file);word=new Font(local.Families[0],25,FontStyle.Regular,GraphicsUnit.Pixel);}
  }catch(Exception){}
  if(word==null)word=new Font("Zekton Rg",25,FontStyle.Regular,GraphicsUnit.Pixel);
 }
 protected override void Dispose(bool disposing){
  if(disposing){if(casing!=null)casing.Dispose();if(chaosStaticBadge!=null)chaosStaticBadge.Dispose();if(contaminationIcon!=null)contaminationIcon.Dispose();if(word!=null)word.Dispose();local.Dispose();}
  base.Dispose(disposing);
 }
 static readonly PointF[] Hull={P(0,51),P(29,2),P(112,2),P(131,15),P(156,15),P(166,6),P(393,6),P(404,14),P(577,14),P(577,519),P(0,519),P(0,216),P(9,207),P(0,198)};
 protected override void OnSizeChanged(EventArgs e){
  base.OnSizeChanged(e);
  if(Width<10||Height<10)return;
  using(var p=new GraphicsPath()){
   p.AddPolygon(Array.ConvertAll(Hull,q=>P((576-q.X)*Width/576,q.Y*Height/518)));
   var old=Region;Region=new Region(p);if(old!=null)old.Dispose();
  }
 }
 static PointF[] Hex(float radius){
  return Array.ConvertAll(new[]{0,1,2,3,4,5},j=>P(radius*Math.Cos(j*Math.PI/3),radius*Math.Sin(j*Math.PI/3)));
 }
 static Bitmap LoadBadge(){
  using(var stream=typeof(Hud).Assembly.GetManifestResourceStream("badge.png"))
  using(var img=new Bitmap(stream))return new Bitmap(img);
 }
 static readonly Bitmap badge=LoadBadge();
 public static void Mark(Graphics g,Color ink,Color light,double t){
  var state=g.Save();g.InterpolationMode=InterpolationMode.HighQualityBicubic;
  g.ScaleTransform(104f/128,104f/128);g.TranslateTransform(-64,-64);
  using(var path=new GraphicsPath()){
   path.AddPolygon(new[]{P(32,9.5),P(96,9.5),P(127,64),P(96,118.5),P(32,118.5),P(.5,64)});
   g.SetClip(path,CombineMode.Intersect);g.DrawImage(badge,0,0,128,128);
  }g.Restore(state);
 }
 static Bitmap LoadChaos(){using(var stream=typeof(Hud).Assembly.GetManifestResourceStream("chaos.png"))using(var img=new Bitmap(stream))return new Bitmap(img);}
 static readonly Bitmap chaosBadge=LoadChaos();
 Bitmap chaosStaticBadge;
 // Average source-pixel coverage in premultiplied color. This preserves the
 // thin tips of the eight blades and prevents dark fringes around transparency.
 internal static Bitmap ScaleStaticEmblem(Bitmap source,int size){
  int sw=source.Width,sh=source.Height;
  var sourcePixels=new byte[sw*sh*4];
  var bits=source.LockBits(new Rectangle(0,0,sw,sh),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
  try{for(int y=0;y<sh;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),sourcePixels,y*sw*4,sw*4);}finally{source.UnlockBits(bits);}
  var output=new Bitmap(size,size,PixelFormat.Format32bppPArgb);
  var outputPixels=new byte[size*size*4];double dx=sw/(double)size,dy=sh/(double)size,area=dx*dy;
  for(int y=0;y<size;y++)for(int x=0;x<size;x++){
   double left=x*dx,right=(x+1)*dx,top=y*dy,bottom=(y+1)*dy;
   double alpha=0,blue=0,green=0,red=0;
   for(int sy=(int)top;sy<Math.Min(sh,(int)Math.Ceiling(bottom));sy++)for(int sx=(int)left;sx<Math.Min(sw,(int)Math.Ceiling(right));sx++){
    double weight=(Math.Min(right,sx+1)-Math.Max(left,sx))*(Math.Min(bottom,sy+1)-Math.Max(top,sy));
    int i=(sy*sw+sx)*4;double coverage=sourcePixels[i+3]*weight;
    alpha+=coverage;blue+=sourcePixels[i]*coverage;green+=sourcePixels[i+1]*coverage;red+=sourcePixels[i+2]*coverage;
   }
   int j=(y*size+x)*4;
   outputPixels[j]=(byte)Math.Round(blue/(area*255));outputPixels[j+1]=(byte)Math.Round(green/(area*255));outputPixels[j+2]=(byte)Math.Round(red/(area*255));outputPixels[j+3]=(byte)Math.Round(alpha/area);
  }
  bits=output.LockBits(new Rectangle(0,0,size,size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
  try{for(int y=0;y<size;y++)Marshal.Copy(outputPixels,y*size*4,IntPtr.Add(bits.Scan0,y*bits.Stride),size*4);}finally{output.UnlockBits(bits);}
  return output;
 }
 void PaintStaticChaos(Graphics g){
  var points=new[]{P(0,0),P(52,0),P(-52,0)};
  g.TransformPoints(CoordinateSpace.Device,CoordinateSpace.World,points);
  int size=Math.Max(1,(int)Math.Round(points[1].X-points[2].X));
  if(chaosStaticBadge==null||chaosStaticBadge.Width!=size){
   if(chaosStaticBadge!=null)chaosStaticBadge.Dispose();
   chaosStaticBadge=ScaleStaticEmblem(chaosBadge,size);
  }
  // The cache already has the final device size; draw it once per physical pixel.
  var state=g.Save();g.ResetTransform();
  g.DrawImageUnscaled(chaosStaticBadge,(int)Math.Round(points[0].X-size/2.0),(int)Math.Round(points[0].Y-size/2.0));g.Restore(state);
 }
 static readonly PointF[] UpperPanel={P(153,19),P(544,19),P(565,40),P(565,155),P(551,169),P(551,181),P(541,191),P(154,191),P(132,169),P(132,54)};
 // Metal() mirrors the chassis and PaintPanel translates the content by -120.
 static readonly PointF[] ChaosPanel=Array.ConvertAll(UpperPanel,q=>P(696-q.X,q.Y));
 readonly ChaosBounce chaosBounce=new ChaosBounce(ChaosPanel);
 readonly EmblemMotion emblemMotion=new EmblemMotion();
 void ChaosScreen(Graphics g,double time){
  var state=g.Save();
  using(var clip=new GraphicsPath()){
   clip.AddPolygon(ChaosPanel);g.SetClip(clip,CombineMode.Intersect);
   PointF center=chaosBounce.Step(time);float half=ChaosBounce.ImageSize/2f;
   g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   g.DrawImage(chaosBadge,center.X-half,center.Y-half,ChaosBounce.ImageSize,ChaosBounce.ImageSize);
  }
  g.Restore(state);
 }
 static Bitmap Metal(){
  var img=new Bitmap(1152,1036);
  using(var g=Graphics.FromImage(img)){
   g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(2,2);
   using(var b=new LinearGradientBrush(new Rectangle(0,0,576,518),Steel(48),Steel(11),86f))g.FillPolygon(b,Hull);
   Random rand=new Random(19);
   for(int j=0;j<40000;j++)Fill(g,A(j%2==0?ice:Color.Black,rand.Next(6,24)),rand.Next(1152)/2f,rand.Next(1036)/2f,rand.Next(1,9)*.5f,.5f);
   using(var p=new Pen(Steel(91),2.6f))g.DrawPolygon(p,Hull);
   var panel=UpperPanel;
   using(var b=new SolidBrush(Color.FromArgb(11,19,24)))g.FillPolygon(b,panel);
   using(var p=new Pen(Steel(5),2))g.DrawPolygon(p,panel);
   Line(g,Steel(77),1,P(131,170),P(153,192),P(542,192),P(553,181));
   for(int y=26;y<190;y+=4)Fill(g,A(ice,5),151,y,397,1);

   var lower=new[]{P(19,231),P(40,210),P(538,210),P(557,229),P(557,478),P(539,496),P(35,496),P(19,480)};
   using(var b=new SolidBrush(Color.FromArgb(8,17,22)))g.FillPolygon(b,lower);
   using(var p=new Pen(Steel(5),3))g.DrawPolygon(p,lower);
   Line(g,Steel(77),1,P(18,481),P(34,498),P(540,498),P(559,479));
   for(int y=251;y<487;y+=4)Fill(g,A(ice,4),32,y,510,1);
   foreach(var q in new[]{P(12,58),P(12,157),P(117,185),P(559,48),P(558,152),P(11,486),P(564,486),P(12,226),P(564,226)}){
    var save=g.Save();g.TranslateTransform(q.X,q.Y);Ring(g,Steel(83),3.7f,1);Ring(g,Steel(2),2.3f,2.7f);g.RotateTransform(-40);Fill(g,Steel(65),-2,-.55f,4,1);g.Restore(save);
   }
   for(int j=0;j<6;j++)Line(g,Steel(78),2,P(43+9*j,191),P(48+9*j,184));
  }
  img.RotateFlip(RotateFlipType.RotateNoneFlipX);
  return img;
 }
 Bitmap casing=Metal();
 static void Strip(Graphics g,Color c,double t){
  Fill(g,Steel(4),182,6,197,9);
  for(int i=5;i>0;i--)Fill(g,A(c,12),185,9-i,191,3+2*i);
  Fill(g,A(c,190),186,9,189,3);
  float x=(float)(186+159*(.5-.5*Math.Cos(t*1.8)));
  using(var b=new LinearGradientBrush(new RectangleF(x,8,30,5),A(Color.White,0),A(Color.White,0),0f)){
   b.InterpolationColors=new ColorBlend{Colors=new[]{A(ice,0),Color.White,A(ice,0)},Positions=new[]{0f,.5f,1f}};
   g.FillRectangle(b,x,9,30,3);
  }
 }

 protected override void OnPaint(PaintEventArgs ev){PaintPanel(ev.Graphics);}
 public void PaintPanel(Graphics g){
  var now=Now;
  double t=motion?now.TimeOfDay.TotalSeconds:0;
  g.SmoothingMode=SmoothingMode.AntiAlias;
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  int extra=CameraExtra;
  g.ScaleTransform(Width/576f,Height/(518f+extra));
  var all=Enumerable.ToArray(PanelEntries().OrderBy(e=>e.Id=="SCP-797"?1:0).ThenBy(e=>Ae.IsBreach(e.Id)?0:1).ThenBy(e=>(now-e.At).TotalSeconds>120).ThenBy(Ratio).ThenBy(e=>e.Id));
  var alarm=all.Any(e=>Ae.IsBreach(e.Id)||Ratio(e)<=.3&&(now-e.At).TotalSeconds<=120);
  var color=Faction==PlayerFaction.Chaos?Color.FromArgb(85,170,126):Faction==PlayerFaction.Foundation&&alarm?red:jade;
  if(extra==0)g.DrawImage(casing,0,0,576,518);
  else {
   const int cut=165;
   g.DrawImage(casing,new Rectangle(0,0,576,cut),new Rectangle(0,0,1152,cut*2),GraphicsUnit.Pixel);
   for(int y=0;y<extra;y+=50){int height=Math.Min(50,extra-y);g.DrawImage(casing,new Rectangle(0,cut+y,576,height),new Rectangle(0,80*2,1152,height*2),GraphicsUnit.Pixel);}
   g.DrawImage(casing,new Rectangle(0,cut+extra,576,518-cut),new Rectangle(0,cut*2,1152,(518-cut)*2),GraphicsUnit.Pixel);
  }
  var lowerState=g.Save();g.TranslateTransform(0,extra);Lower(g,t,Faction==PlayerFaction.Neutral);g.Restore(lowerState);
  var decor=g.Save();
  g.TranslateTransform(576,0);g.ScaleTransform(-1,1);
  Strip(g,color,t);
  Fill(g,Steel(61),572,15,4,503+extra);
  g.TranslateTransform(0,extra);
  var slot=new[]{P(576,226),P(566,236),P(566,392),P(576,402)};
  using(var b=new SolidBrush(Steel(5)))g.FillPolygon(b,slot);
  Line(g,Steel(76),1,slot);
  for(int n=0;n<3;n++){
   const int height=51;
   int y=236+n*52;
   Color c=n==0?Color.FromArgb(255,222,38):n==1?Color.FromArgb(235,116,40):Color.FromArgb(29,172,80);
   Color dormant=n==0?Color.FromArgb(86,76,29):n==1?Color.FromArgb(88,53,33):Color.FromArgb(15,53,32);
   Fill(g,dormant,570,y,5,height);
   double left=((n==0&&Faction!=PlayerFaction.Neutral?rpUntil:n==1?glowUntil:n==2&&Faction==PlayerFaction.Foundation?Ae.IntrusionUntil:DateTime.MinValue)-now).TotalSeconds;
   if(left<=0)continue;
   float power=n==2?.82f:motion?(float)(Math.Min(1,left*2)*(.82+.18*Math.Cos(left*3))):.85f;
   using(var glow=new LinearGradientBrush(new Rectangle(551,0,26,1),A(c,0),A(c,(int)(92*power)),0f))
    g.FillRectangle(glow,551,y,25,height);
   Fill(g,A(c,(int)(218*power)),570,y,5,height);
  }
  g.Restore(decor);
  var state=g.Save();
  float sx=Width/576f,sy=Height/(518f+extra);
  float cx=(float)Math.Round(510*sx)/sx,cy=(float)Math.Round(74*sy)/sy;
  g.TranslateTransform(cx,cy);
  g.ScaleTransform(.94f,.94f*sx/sy);
  if(Faction==PlayerFaction.Chaos)PaintStaticChaos(g);else Mark(g,ice,color,t);
  emblemMotion.Paint(g,Faction,color,now,motion);g.Restore(state);
  if(Faction==PlayerFaction.Chaos){BadgeLabel(g,"Chaos",cx+.25f/sx,136,18);BadgeLabel(g,"Insurgency",cx+.25f/sx,155,17);}
  else BadgeLabel(g,"Area 74",cx+.25f/sx,147,word.Size);

  if(AuditRecording){
   using(var ink=new SolidBrush(red))g.FillEllipse(ink,483,166,7,7);
   TextAt(g,"REC",496,170,13,red,true,0,true);
  }
  g.TranslateTransform(-120,0);
  if(alt||Faction==PlayerFaction.Neutral){
   TextAt(g,"МГ",156,36,17,ice,true);
   TextAt(g,"УВЕДОМЛЕНИЯ",543,36,14,jade,true,2,true);
   if(mg.Count==0)TextAt(g,"Нет уведомлений",158,112,19,gray);
   int top=58;
   foreach(var d in mg.Take(5)){
    int height=26;
    using(var f=new Font("Segoe UI",16,GraphicsUnit.Pixel))if(g.MeasureString(d.Body,f).Width>336)height=46;
    if(top+height>191)break;
    TextAt(g,d.At.ToLocalTime().ToString("HH:mm"),157,top+11,14,amber,false,0,true);
    Field(g,d.Body,206,top,343,height,16,ice,false,d.BodyColors);top+=height;
   }
   return;
  }
  if(Faction==PlayerFaction.Chaos){ChaosScreen(g,motion?now.TimeOfDay.TotalSeconds:0);return;}
  if(Pages>1)TextAt(g,(page+1)+" / "+Pages,543,29,14,color,true,2,true);
  if(all.Length==0)TextAt(g,"—",348,115,22,gray,true,1);
  var clip=g.Save();g.SetClip(new RectangleF(146,32,411,150+extra),CombineMode.Intersect);
  if(ScrollActive){
   var keys=all.Select(CameraKey).ToList();scrollOrder.RemoveAll(key=>!keys.Contains(key));
   foreach(string key in keys)if(!scrollOrder.Contains(key))scrollOrder.Add(key);
   // Keep the relative order as durability changes; SCP-797 remains at the end of the sequence.
   var sequence=Enumerable.ToArray(scrollOrder.OrderBy(key=>key.StartsWith("SCP-797|",StringComparison.Ordinal)?1:0).Select(key=>all.First(e=>CameraKey(e)==key)));
   double period=sequence.Length*50;
   if(scrollLast!=DateTime.MinValue)scrollPhase=(scrollPhase+Math.Max(0,Math.Min(.15,(now-scrollLast).TotalSeconds))*15)%period;
   scrollLast=now;
   for(int i=0;i<sequence.Length;i++){double pos=(i*50+scrollPhase)%period;for(double offset=pos-period;offset<150;offset+=period)if(offset>-50)PaintCamera(g,sequence[i],(float)(56+offset),now);}
  }else{scrollLast=DateTime.MinValue;scrollPhase=0;scrollOrder.Clear();int row=0;foreach(var e in all.Skip(page*capacity).Take(capacity))PaintCamera(g,e,56+row++*50,now);}
  g.Restore(clip);
 }
 void BadgeLabel(Graphics g,string value,float x,float y,float size){
  using(var brush=new SolidBrush(ice))using(var label=new GraphicsPath()){
   label.AddString(value,word.FontFamily,(int)word.Style,size,PointF.Empty,StringFormat.GenericTypographic);
   RectangleF box=label.GetBounds();var state=g.Save();g.TranslateTransform(x-box.Left-box.Width/2,y-box.Top-box.Height/2);g.FillPath(brush,label);g.Restore(state);
  }
 }
 void PaintCamera(Graphics g,Entry e,float y,DateTime now){
   double age=Math.Max(0,(now-e.At).TotalSeconds);
   bool breached=Ae.IsBreach(e.Id);
   Color c=breached?red:Tone(e);
   TextAt(g,e.Id,156,y,17,c,true,0,true);
   if(e.Segment>0)TextAt(g,"#"+e.Segment,244,y,14,c,true,0,true);
   if(e.Id=="SCP-939"&&(e.Block=="A"||e.Block=="B"))TextAt(g,e.Block,244,y,16,c,true,0,true);
   int shift=0;
   if(e.Id=="SCP-173"&&e.Dirt.HasValue){
    string count=e.Dirt.Value.ToString();
    shift=Math.Max(0,count.Length-1)*9;
    Color warning=e.Dirt.Value==0?jade:amber;
    if(contaminationIcon==null)contaminationIcon=TerminalFonts.Load("Font Awesome 6 Free Solid",16);
    using(var brush=new SolidBrush(warning))
    using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
     g.DrawString("\uf780",contaminationIcon,brush,new PointF(242,y),fmt);
    TextAt(g,count,254,y,16,warning,true,0,true);
   }
   if(e.Pending){TextAt(g,breached?"НУС":"—",543,y,17,c,true,2,true);return;}
   if(e.Pumps!=null){
    for(int n=0;n<3;n++){
     int x=274+57*n,hp=e.Pumps[n];
     Color pc=breached?red:hp<=1?red:hp<=4?amber:jade;
     for(int k=0;k<6;k++)Fill(g,k<hp?pc:hp==0||breached?Color.FromArgb(62,30,33):Steel(41),x+k*9,y-5,7,10);
    }
    if(breached){
     TextAt(g,"НУС",543,y-6,17,c,true,2,true);
     TextAt(g,e.Hp+" / 18",543,y+11,12,c,false,2,true);
    }else TextAt(g,e.Hp+" / 18",543,y,17,c,true,2,true);
    return;
   }
   double q=Ratio(e),progress=motion?Math.Min(1,age/.6):1;
   double display=q==0?0:q+(e.Before-q)*Math.Pow(1-progress,3);
   int bars=23-(shift+6)/7;
   for(int j=0;j<bars;j++){
    int bx=274+(23-bars+j)*7;
    Fill(g,q==0||breached?Color.FromArgb(62,30,33):Steel(41),bx,y-5,5,10);
    if(q==0){using(var hatch=new Pen(Color.FromArgb(208,93,76),1.2f))g.DrawLine(hatch,bx+0.8f,y+4,bx+4.2f,y-4);}
    if(display*bars>j)Fill(g,c,bx,y-5,(float)(5*Math.Min(1,display*bars-j)),10);
   }
   TextAt(g,breached?"НУС":e.Max==0?"0%":Math.Round(100*q,MidpointRounding.AwayFromZero).ToString("0",System.Globalization.CultureInfo.InvariantCulture)+"%",543,y-6,17,c,true,2,true);
   if(e.Max>0)TextAt(g,e.Hp+" / "+e.Max,543,y+11,12,c,false,2,true);
 }
}
class Transmission{
 public string Who,Text;
 public Color NameColor;
 public Color[] BodyColors;
 public DateTime At;
 public double Seconds{get{return Math.Max(4,Math.Min(8,2.7+Text.Length/15.0));}}
}
partial class Hud{
 public readonly List<Transmission> air=new List<Transmission>();
 readonly Dictionary<int,DateTime> received=new Dictionary<int,DateTime>();
 static readonly Regex radioHeader=new Regex(@"(?i)^[~\s>›»→►|.:=\-]*[\[({ІI|]?\s*[РP]\s*[АA]\s*[ЦUЧ]\s*[ИN]\s*[ЯR]\s*[\])}ІI|]*\s*[<‹«◄]*\s*(.+)$");
 public void PruneAir(){
  DateTime now=Now;
  air.RemoveAll(d=>(now-d.At).TotalSeconds>=d.Seconds);
  if(received.Count>0)foreach(var k in Enumerable.ToArray(received.Keys.Where(k=>(now-received[k]).TotalSeconds>16)))received.Remove(k);
 }
 public void EarlyAir(string social){
  foreach(string line in social.Split('\n'))RadioLine(line.Trim());
 }
 bool RadioLine(string line){
  Match header=radioHeader.Match(line);
  if(!header.Success)return false;
  var m=Regex.Match(header.Groups[1].Value,@"^(.{1,56}?)\s*[:;]\s+(.+)$");
  if(!m.Success)m=Regex.Match(header.Groups[1].Value,@"^(.{1,56}?)[:;](.+)$");
  if(!m.Success)return true;
  string who=m.Groups[1].Value.Trim(),text=m.Groups[2].Value.Trim();
  if(who.Length==0||text.Length==0)return true;
  PruneAir();
  var sender=Clean(who);var body=Clean(text);
  int key=(sender+"|"+(body.Length>0?body:text)).GetHashCode();
  journal.Push(5,"",who,text);
  bool seen=received.ContainsKey(key);received[key]=Now;
  if(seen&&!freshGrid)return true;
  if(!freshGrid)foreach(var old in air){
   if(!SameSender(Clean(old.Who),sender))continue;
   string prior=Clean(old.Text);
   if(body.Length==0||prior.Length==0)continue;
   if(Near(prior,body)||((Now-old.At).TotalSeconds<1.6&&Math.Min(body.Length,prior.Length)>=6&&(body.StartsWith(prior)||prior.StartsWith(body)))){
    if(text.Length>old.Text.Length){old.Text=text;old.BodyColors=journal.Source==null?null:journal.Source.BodyColors(text);}
    return true;
   }
  }
  air.Insert(0,new Transmission{Who=who,NameColor=journal.Source==null?Color.Empty:journal.Source.NameColor(who),BodyColors=journal.Source==null?null:journal.Source.BodyColors(text),Text=text,At=Now});
  if(air.Count>3)air.RemoveAt(3);
  return true;
 }
}
class AirOverlay:Form{
 
 [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr wnd,IntPtr dst,ref Point pos,ref Size size,IntPtr src,ref Point zero,uint color,ref Blend blend,uint flags);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
 [StructLayout(LayoutKind.Sequential)]struct Blend{public byte op,flags,alpha,format;}

 readonly Hud h;
 readonly Font body=new Font("Segoe UI",18,FontStyle.Regular,GraphicsUnit.Pixel);
 readonly Font name=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel);
 readonly Font tag=new Font("Consolas",14,FontStyle.Bold,GraphicsUnit.Pixel);
 static Color gold=Color.FromArgb(255,191,92);
 public AirOverlay(Hud hud){
  h=hud;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
  ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{
  get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80000|0x20|0x80;return p;}
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);
 }
 protected override void Dispose(bool disposing){
  if(disposing){body.Dispose();name.Dispose();tag.Dispose();}
  base.Dispose(disposing);
 }
 static float Smooth(double t){t=Math.Max(0,Math.Min(1,t));return (float)(t*t*(3-2*t));}
 static void Ink(Graphics g,Color c,float x,float y,float w,float height){
  using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,height);
 }
 public void Render(Graphics g){
  h.PruneAir();var now=h.Now;
  g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  float bottom=342,cutoff=342;
  for(int i=0;i<h.air.Count;i++){
   var d=h.air[i];double age=Math.Max(0,(now-d.At).TotalSeconds);
   float enter=h.motion?Smooth(age/.21):1,fade=h.motion?Smooth((d.Seconds-age)/.36):1;
   int alpha=(int)(fade*(.24+.76*enter)*(i==0?255:224));
   if(alpha==0)continue;
   int width=(int)Math.Min(542,Math.Max(328,Math.Max(g.MeasureString(d.Text,body).Width+62,g.MeasureString(d.Who,name).Width+155)));
   float height=Math.Min(106,45+g.MeasureString(d.Text,body,width-57).Height);
   float x=(580-width)*.5f,y=bottom-height+(height+6)*(1-enter)+(height+6)*(1-fade);
   bottom-=(height+9)*enter*fade;
   var st=g.Save();g.SetClip(new RectangleF(0,0,580,Math.Max(0,cutoff)),CombineMode.Intersect);cutoff=Math.Min(cutoff,y-1);g.TranslateTransform(x,y);
   float vhs=h.motion?1-Smooth(Math.Max(0,age-.095)/.24):0;
   var rnd=new Random((int)(age*28)+i*101);
   using(var panel=new GraphicsPath()){
    panel.AddPolygon(new[]{new PointF(10,0),new PointF(width,0),new PointF(width,height-10),new PointF(width-10,height),new PointF(0,height),new PointF(0,10)});
    using(var b=new LinearGradientBrush(new RectangleF(0,0,width,height),Color.FromArgb(alpha*94/100,11,22,28),Color.FromArgb(alpha*79/100,7,13,20),0f))g.FillPath(b,panel);
    using(var pen=new Pen(Color.FromArgb(alpha/4,145,174,183)))g.DrawPath(pen,panel);
    g.SetClip(panel,CombineMode.Intersect);
   }
   for(int row=2;row<height;row+=4)Ink(g,Color.FromArgb(alpha/36,202,223,236),0,row,width,1);
   Ink(g,Color.FromArgb(alpha,gold),0,11,3,height-11);
   for(int j=0;j<5;j++){
    float a=4+(j+1)*2+(h.motion?(float)Math.Sin(age*10-j*1.35)*2:0);
    Ink(g,Color.FromArgb(alpha,gold),17+j*4,25-a,2.5f,a);
   }
   using(var b=new SolidBrush(Color.FromArgb(alpha,gold))){
    g.DrawString("РАЦИЯ",tag,b,44,9);
    using(var nf=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})using(var sender=new SolidBrush(Color.FromArgb(alpha,d.NameColor.IsEmpty?gold:MessageColors.Display(d.NameColor))))g.DrawString(d.Who,name,sender,new RectangleF(108,7,width-123,23),nf);
   }
   Ink(g,Color.FromArgb(alpha/3,gold),97,11,1,14);
   var rect=new RectangleF(43,32,width-57,height-33);
   using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.LineLimit}){
    if(vhs>0){
     var a=rect;a.X+=vhs*5;
     using(var b=new SolidBrush(Color.FromArgb((int)(alpha*vhs*.62),66,234,244)))g.DrawString(d.Text,body,b,a,fmt);
     a.X-=vhs*10;
     using(var b=new SolidBrush(Color.FromArgb((int)(alpha*vhs*.65),255,85,72)))g.DrawString(d.Text,body,b,a,fmt);
    }
    rect.X+=vhs*rnd.Next(-4,5);
    using(var b=new SolidBrush(Color.FromArgb(alpha,247,250,251)))g.DrawString(d.Text,body,b,rect,fmt);
    MessageColors.PaintBody(g,d.Text,body,rect,fmt,d.BodyColors,0,alpha/255f);
   }
   if(vhs>0){
    float stripe=(float)(age/.335)*height;
    Ink(g,Color.FromArgb((int)(alpha*vhs*.45),194,233,238),0,stripe,width,3);
    for(int j=0;j<50;j++)Ink(g,Color.FromArgb((int)(alpha*vhs*rnd.NextDouble()*.65),206,229,234),rnd.Next(width),rnd.Next((int)height),rnd.Next(2,42),1);
   }
   Ink(g,Color.FromArgb(alpha/2,gold),1,height-2,(width-11)*(1-(float)(age/d.Seconds)),1.5f);
   g.Restore(st);
  }
 }
 public void Sync(Rectangle area){
  h.PruneAir();
  if(h.air.Count==0){if(Visible)Hide();return;}
  double scale=Math.Min(area.Width/620.0,Math.Min(1.5,area.Height/1080.0));
  int w=(int)(580*scale),height=(int)(354*scale);
  Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+area.Height/2-height-(int)(64*scale),w,height);
  using(var bitmap=new Bitmap(w,height,PixelFormat.Format32bppPArgb)){
   using(var g=Graphics.FromImage(bitmap)){g.ScaleTransform((float)scale,(float)scale);Render(g);}
   IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bmp=bitmap.GetHbitmap(Color.FromArgb(0)),prev=SelectObject(dc,bmp);
   try{
    Point pos=Location,zero=Point.Empty;Size size=Size;
    var blend=new Blend{alpha=255,format=1};
    UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref zero,0,ref blend,2);
   }finally{SelectObject(dc,prev);DeleteObject(bmp);DeleteDC(dc);}
  }
  if(!Visible)Show();
 }
}

class LocalOverlay:Form{
 readonly Hud hud;
 public LocalOverlay(Hud h){
  hud=h;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
  AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;TopMost=true;
  BackColor=TransparencyKey=Color.FromArgb(1,2,3);
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80000|0x20|0x80;return p;}}
 protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);}
 DateTime next;
 public void Sync(Rectangle area){
  var now=hud.Now;
  if(!hud.localFeed.Any(d=>(now-d.At).TotalSeconds<12)){if(Visible)Hide();return;}
  if(now<next&&Visible)return;
  next=now.AddMilliseconds(120);
  double k=area.Height/480.0;
  int height=(int)(109*k);
  int left=hud.Right+(int)(14*k);
  int width=Math.Min((int)(306*k),Math.Max(1,area.Right-left-22));
  int top=area.Bottom-(int)(hud.ChatLayout.Height*k);
  Bounds=new Rectangle(left,top,width,height);
  if(!Visible)Show();Invalidate();
 }
 protected override void OnPaint(PaintEventArgs e){PaintChat(e.Graphics);}
 public void PaintChat(Graphics g){
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
  using(var f=new Font("Tahoma",Math.Max(12,Height/16f),FontStyle.Bold,GraphicsUnit.Pixel))
  using(var fmt=(StringFormat)StringFormat.GenericTypographic.Clone()){
   int bottom=Height-3;
   foreach(var d in hud.localFeed){
    double age=(hud.Now-d.At).TotalSeconds;if(age>=12)continue;
    string prefix=d.Name.Length>0?SpeechProtocol.Label(d.Role)+d.Name+": ":"";
    string full=prefix+d.Body;
    var lines=new List<string>();string row="";
    foreach(var word in full.Split(' ')){
     string test=row.Length==0?word:row+" "+word;
     if(row.Length>0&&g.MeasureString(test,f,Width*3,fmt).Width>Width-8){lines.Add(row);row=word;}else row=test;
    }
    lines.Add(row);
    int lineHeight=f.Height+3;bottom-=lineHeight*lines.Count;
    int textOffset=0,nameStart=SpeechProtocol.Label(d.Role).Length;
    if(bottom<0)break;
    float strength=(float)Math.Min(1,12-age);
    for(int j=0;j<lines.Count;j++){
     int y=bottom+j*lineHeight;
     string text=lines[j];
     int lineOffset=full.IndexOf(text,textOffset,StringComparison.Ordinal);if(lineOffset<0)lineOffset=textOffset;textOffset=Math.Min(full.Length,lineOffset+text.Length);
     g.DrawString(text,f,Brushes.Black,3,y+1,fmt);
     var result=Regex.Match(text,@"(?i)(не\s*)?удачно[.!]?$");
     int split=text.Length;
     Color tail=Color.White;
     if(SpeechProtocol.IsSpeech(d.Role)){split=j==0?Math.Min(text.Length,prefix.Length):0;if(d.Role=="шёпот")tail=Color.FromArgb(185,202,210);}
     else if(result.Success){split=result.Index;tail=result.Groups[1].Success?Color.IndianRed:Color.LimeGreen;}
     else if(d.Body.StartsWith("Колесо Фортуны",StringComparison.OrdinalIgnoreCase))split=text.IndexOf(':')+1;
     var bounds=g.Save();
     float boundary=split==0?0:split==text.Length?Width:g.MeasureString(text.Substring(0,split).TrimEnd(),f,Width*3,fmt).Width+3;
     if(split>0&&split<text.Length){
      fmt.SetMeasurableCharacterRanges(new[]{new CharacterRange(split,1)});
      using(var part=g.MeasureCharacterRanges(text,f,new RectangleF(2,y,Width*3,lineHeight*2),fmt)[0])boundary=part.GetBounds(g).Left;
     }
     g.SetClip(new RectangleF(0,y,boundary,lineHeight));
     using(var b=new SolidBrush(Shade(Color.FromArgb(110,166,255),strength)))g.DrawString(text,f,b,2,y,fmt);
     g.Restore(bounds);
     if(split<text.Length){
      bounds=g.Save();g.SetClip(new RectangleF(boundary,y,Width-boundary,lineHeight));
      using(var b=new SolidBrush(Shade(tail,strength)))g.DrawString(text,f,b,2,y,fmt);
      g.Restore(bounds);
     }
     var paintRect=new RectangleF(2,y,Width*3,lineHeight*2);
     MessageColors.PaintBody(g,text,f,paintRect,fmt,d.BodyColors,lineOffset-prefix.Length,strength);
     if(d.Name.Length>0){
      int begin=Math.Max(0,nameStart-lineOffset),end=Math.Min(text.Length,nameStart+d.Name.Length-lineOffset);
      Color nameColor=d.NameColor.IsEmpty?Color.FromArgb(110,166,255):d.NameColor;
      if(end>begin)MessageColors.PaintRange(g,text,f,paintRect,fmt,begin,end-begin,nameColor,strength);
     }
    }
   }
  }
 }
 static Color Shade(Color c,float q){return Color.FromArgb((int)(c.R*q),(int)(c.G*q),(int)(c.B*q));}
}
class GameChat {
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint SendInput(uint count,Key[] data,int size);
 [StructLayout(LayoutKind.Explicit,Size=40)]
 struct Key{
  [FieldOffset(0)] public uint type;
  [FieldOffset(10)] public ushort scan;
  [FieldOffset(12)] public uint flags;
 }
 public static async Task<bool> Trigger(IntPtr game,int holdMilliseconds=75){
  if(game==IntPtr.Zero||GetForegroundWindow()!=game)return false;
  Key k=new Key{type=1,scan=0x57,flags=8};
  if(SendInput(1,new[]{k},40)!=1)return false;
  try{await Task.Delay(holdMilliseconds);}finally{k.flags=10;SendInput(1,new[]{k},40);}
  return true;
 }
 public static string Command(string input){
  if(string.IsNullOrWhiteSpace(input)||input.Any(c=>char.IsControl(c)||c=='"'||c==';'||c=='\\')||Encoding.UTF8.GetByteCount(input)>126)return null;
  return "say \""+input.Trim()+"\"\r\n";
 }
 public static bool Seen(string path,string tag){
  try{
   using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    fs.Position=Math.Max(0,fs.Length-32768);
    using(var r=new StreamReader(fs))return r.ReadToEnd().Contains(tag);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return false;
 }
}
class Route {
 public string Name,Prefix,Draft="";
 public PointF P;
 public Route[] Kids;
 public Route(string name,float x,float y,string prefix,params Route[] kids){Name=name;P=new PointF(x,y);Prefix=prefix;Kids=kids;}
 public static Route Tree(){
  return new Route("Area 74",0,0,null,
   new Route("НРП",-174,-100,null,new Route("OOC",-332,-32,"//"),new Route("LOOC",-174,-262,"/l")),
   new Route("Отыгровки",174,-100,null,new Route("Описание",42,-198,"/do"),new Route("Действие",174,-265,"/me"),
    new Route("Мои отыгровки",336,-209,null),new Route("Бросок",325,-27,"/roll"),new Route("Попытка",174,48,"/try")),
   new Route("РП",0,143,null,new Route("Глобальный",-178,143,"/rp"),
    new Route("Пейджер",178,143,null,new Route("Директор",178,-18,"/dzline"),new Route("Фонд",353,143,"/bcscp"),new Route("ПХ",178,303,"/bcci")),
    new Route("Локальный",0,277,null,new Route("Крик",-172,277,"/y"),new Route("Речь",0,382,""),new Route("Шёпот",172,277,"/w"))));
 }
 public string Immediate{get{return Prefix=="/roll"&&string.IsNullOrEmpty(Draft)?"/roll":null;}}
 public string Build(string text){
  text=text.Trim();
  if(text=="/test")return text;
  if(text.Length==0&&Prefix!="/roll")return null;
  return (Prefix+" "+text).Trim();
 }
}
class Gesture:Form{
 [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr wnd,IntPtr dst,ref Point pos,ref Size size,IntPtr src,ref Point zero,uint color,ref Blend blend,uint flags);
 [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
 [StructLayout(LayoutKind.Sequential)]struct Blend{public byte op,flags,alpha,format;}
 readonly Timer timer=new Timer{Interval=15};
 readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
 public List<Route> path=new List<Route>{Route.Tree()};
 public Route choice;
 public Route Current{get{return path[path.Count-1];}}
 Route hover;
 float zoom;
 double started,exit=-1;
 [StructLayout(LayoutKind.Sequential)] struct Device{public ushort page,usage;public uint flags;public IntPtr window;}
 [StructLayout(LayoutKind.Explicit,Size=48)] struct Packet{
  [FieldOffset(0)]public uint type;
  [FieldOffset(24)]public ushort flags;
  [FieldOffset(36)]public int dx;
  [FieldOffset(40)]public int dy;
 }
 [DllImport("user32.dll")]static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
 [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr h,uint command,out Packet packet,ref uint size,uint header);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,IntPtr pid);
 [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")]static extern bool AttachThreadInput(uint caller,uint other,bool join);
 [DllImport("user32.dll")]static extern IntPtr SetCursor(IntPtr cursor);
 readonly IntPtr game;
 bool raw,hidden,done;
 double outsideSince=-1,lastFocusAttempt=-1000;
 string lastFocusState;
 float dx,dy,travel,axisX,axisY,length;
 double quiet,arrived=-1;
 void FocusWheel(){
  IntPtr fg=GetForegroundWindow();
  if(fg==Handle)return;
  if(fg!=game)return;
  lastFocusAttempt=clock.Elapsed.TotalMilliseconds;
  uint mine=GetCurrentThreadId(),other=GetWindowThreadProcessId(game,IntPtr.Zero);
  bool joined=other!=0&&other!=mine&&AttachThreadInput(mine,other,true);
  try{SetForegroundWindow(Handle);BringToFront();Activate();Focus();}
  finally{if(joined)AttachThreadInput(mine,other,false);}
 }
 bool MouseDevice(bool enable){
  var d=new Device{page=1,usage=2,flags=enable?0x100u:1u,window=enable?Handle:IntPtr.Zero};
  return RegisterRawInputDevices(new[]{d},1,(uint)Marshal.SizeOf(typeof(Device)));
 }
 void TraceFocus(string message){
  try{string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74HUD");Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"gesture-status.txt"),DateTime.Now.ToString("HH:mm:ss.fff")+" "+message,Encoding.UTF8);}catch{}
 }
 void BeginInput(){
  clock.Start();CenterNode();timer.Start();
  raw=MouseDevice(true);Cursor.Hide();hidden=true;
  try{FocusWheel();if(GetForegroundWindow()==Handle){Capture=true;Cursor.Position=PointToScreen(new Point(Width/2,Height/2));}}
  catch(Exception e){TraceFocus("Focus initialization: "+e.GetType().Name);}
  Step();
 }
 public static bool FocusOutside(long elapsed,double outsideSince,bool menu,bool game){return !menu&&!game&&outsideSince>=0&&elapsed-outsideSince>=350;}

 void EndInput(){
  if(done)return;
  done=true;timer.Stop();
  if(raw){MouseDevice(false);raw=false;}
  if(hidden){Cursor.Show();hidden=false;}
  if(IsHandleCreated&&Capture)Capture=false;
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x20&&hidden){SetCursor(IntPtr.Zero);m.Result=(IntPtr)1;return;}
  if(m.Msg==0xff&&raw&&!done){
   Packet p;uint size=48;
   if(GetRawInputData(m.LParam,0x10000003,out p,ref size,24)==48&&p.type==0&&(p.flags&1)==0){
    var fg=GetForegroundWindow();
    if(fg==Handle||fg==game)Motion(p.dx,p.dy,clock.Elapsed.TotalMilliseconds);
   }
  }
  base.WndProc(ref m);
 }
 // Integrate in mouse units so sensitivity does not depend on frame rate.
 float stroke;
 bool locked;
 void Aim(Route next){
  hover=next;
  axisX=next.P.X-Current.P.X;axisY=next.P.Y-Current.P.Y;
  length=(float)Math.Sqrt(axisX*axisX+axisY*axisY);
  axisX/=length;axisY/=length;
 }
 public void Motion(float mx,float my,double now){
  if(now<quiet||exit>=0||arrived>=0)return;
  bool returning=locked;
  int parts=Math.Min(128,Math.Max(1,(int)Math.Ceiling(Math.Sqrt(mx*mx+my*my)/3)));
  for(int step=0;step<parts&&arrived<0;step++){
   Advance(mx/parts,my/parts,now);
   if(returning&&hover==null)break;
  }
 }
 void Advance(float x,float y,double now){
  if(!locked){
   dx+=x;dy+=y;
   float r=(float)Math.Sqrt(dx*dx+dy*dy);
   Route candidate=Direction(dx,dy);
   if(hover==null){
    if(candidate!=null){Aim(candidate);stroke=dx*axisX+dy*axisY;}
   }else{
    if(candidate!=null&&candidate!=hover&&(dx*axisX+dy*axisY)>-r*.82){
     float u=candidate.P.X-Current.P.X,v=candidate.P.Y-Current.P.Y;
     double better=(dx*u+dy*v)/Math.Sqrt(u*u+v*v)-(dx*axisX+dy*axisY);
     if(better>r*.065){
      Aim(candidate);
      stroke=Math.Min(stroke,length*.23f);
     }
    }
    stroke+=x*axisX+y*axisY;
   }
   if(r>18){dx*=18/r;dy*=18/r;}
   if(hover==null)return;
  }else stroke+=x*axisX+y*axisY;
  if(stroke<=2){hover=null;locked=false;dx=dy=travel=stroke=0;return;}
  float u01=Math.Min(1,stroke*1.28f/length);
  // Preserve total hand travel. Gain grows from 0.45 to 2.11.
  travel=length*u01*(.35f+.65f*u01);
  if(!locked&&travel>=length*.31f)locked=true;
  else if(locked&&travel<=length*.255f){
   locked=false;dx=axisX*15;dy=axisY*15;
  }
  if(u01>=1)arrived=now;
 }
 public PointF Marker(double now){
  if(hover==null)return Current.P;
  float distance=Math.Min(travel,length*(float)Ease((now-started)/170));
  return new PointF(Current.P.X+axisX*distance,Current.P.Y+axisY*distance);
 }
 readonly Dictionary<Route,float> intensity=new Dictionary<Route,float>();
 static Color mint=Color.FromArgb(106,239,209),chalk=Color.FromArgb(233,242,242),warm=Color.FromArgb(255,172,80);
 public Gesture(Rectangle area,IntPtr owner=default(IntPtr)){
  game=owner;
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
  zoom=Math.Min(1.25f,Math.Min(area.Width/990f,area.Height/900f));
  int w=(int)(976*zoom),h=(int)(890*zoom);
  Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
  Shown+=delegate{BeginInput();};
  FormClosed+=delegate{EndInput();};
  // GMod can regain focus during the initial transition. The raw-input sink
  // continues to receive mouse movement while the game is foreground.
  Deactivate+=delegate{if(Visible&&!done)TraceFocus("Deactivated; waiting for focus transition");};
  timer.Tick+=delegate{Step();};
  MouseDown+=delegate(object src,MouseEventArgs ev){if(ev.Button==MouseButtons.Right)Back();else if(ev.Button==MouseButtons.Left&&hover!=null)SelectRoute(hover);};
 }
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80000|0x80;return p;}}
 protected override void Dispose(bool disposing){if(disposing){EndInput();timer.Dispose();}base.Dispose(disposing);}
 protected override bool ProcessCmdKey(ref Message m,Keys k){
  if(k==Keys.Escape){choice=null;Close();return true;}
  if(k==Keys.Back){Back();return true;}
  if(k==Keys.Enter&&hover!=null){SelectRoute(hover);return true;}
  return base.ProcessCmdKey(ref m,k);
 }
 void CenterNode(){
  started=clock.Elapsed.TotalMilliseconds;hover=null;intensity.Clear();
  quiet=started+(path.Count==1?0:85);locked=false;stroke=dx=dy=travel=length=0;arrived=-1;
 }
 void Back(){if(exit>=0)return;if(path.Count==1){Close();return;}popped=Current;path.RemoveAt(path.Count-1);CenterNode();}
 Route popped;
 Route ParentNode{get{return path.Count>1?path[path.Count-2]:null;}}
 void SelectRoute(Route next){
  if(exit>=0)return;
  if(next==ParentNode){Back();return;}
  if(next.Kids.Length==0){travel=length;choice=next;exit=clock.Elapsed.TotalMilliseconds;return;}
  popped=null;path.Add(next);CenterNode();
 }
 public Route Direction(float x,float y){
  float length=(float)Math.Sqrt(x*x+y*y);
  if(length<9)return null;
  Route best=null;double score=Current.Kids.Length>=5?.74:.81;
  var children=Current.Kids;
  for(int k=0;k<children.Length+(path.Count>1?1:0);k++){
   var n=k<children.Length?children[k]:ParentNode;
   float u=n.P.X-Current.P.X,v=n.P.Y-Current.P.Y;
   double dot=(x*u+y*v)/(length*Math.Sqrt(u*u+v*v));
   if(dot>score){score=dot;best=n;}
  }
  return best;
 }
 void Step(){
  double now=clock.Elapsed.TotalMilliseconds;
  if(exit>=0&&now-exit>=105){timer.Stop();Close();return;}
  if(hidden){
   IntPtr fg=GetForegroundWindow();bool own=fg==Handle,playing=fg==game;
   if(own||playing)outsideSince=-1;else if(outsideSince<0)outsideSince=now;
   string state=(own?"menu":playing?"game":"other")+"; raw="+raw+"; "+Current.Name;
   if(state!=lastFocusState){lastFocusState=state;TraceFocus(state);}
   if(FocusOutside((long)now,outsideSince,own,playing)){choice=null;TraceFocus("Closed after focus left GMod");Close();return;}
   if(playing&&now-lastFocusAttempt>180)FocusWheel();
   if(fg==Handle){
    Point center=PointToScreen(new Point(Width/2,Height/2)),mouse=Cursor.Position;
    if(!Capture){Capture=true;Cursor.Position=center;mouse=center;}
    if(!raw)Motion(mouse.X-center.X,mouse.Y-center.Y,now);
    if(mouse!=center)Cursor.Position=center;
   }
   if(exit<0&&arrived>=0&&now>=Math.Max(arrived+25,started+172))SelectRoute(hover);
  }
  using(var b=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb)){
   using(var g=Graphics.FromImage(b))PaintTree(g,now);
   IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bmp=b.GetHbitmap(Color.FromArgb(0)),prev=SelectObject(dc,bmp);
   try{
    Point pos=Location,zero=Point.Empty;Size size=Size;
    var blend=new Blend{alpha=(byte)(exit<0?255:255*(1-Ease((now-exit)/105))),format=1};
    UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref zero,0,ref blend,2);
   }finally{SelectObject(dc,prev);DeleteObject(bmp);DeleteDC(dc);}
  }
 }
 static double Ease(double q){q=Math.Min(1,Math.Max(0,q));return 1-Math.Pow(1-q,3);}
 static PointF[] Hex(PointF p,float r){
  return Array.ConvertAll(new[]{0,1,2,3,4,5},j=>new PointF(p.X+r*(float)Math.Cos(j*Math.PI/3),p.Y+r*(float)Math.Sin(j*Math.PI/3)));
 }
 static void Node(Graphics g,PointF p,Color c,float r,int a){
  using(var b=new SolidBrush(Color.FromArgb(a,10,23,29)))g.FillPolygon(b,Hex(p,r));
  using(var pen=new Pen(Color.FromArgb(a,c),1.7f))g.DrawPolygon(pen,Hex(p,r));
  using(var b=new SolidBrush(Color.FromArgb(a,c)))g.FillPolygon(b,Hex(p,r*.4f));
 }
 static void Caption(Graphics g,PointF p,string label,Color c,int a,float dy){
  using(var f=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
   float w=g.MeasureString(label,f).Width/2+13,x=p.X,y=p.Y+dy;
   var poly=new[]{new PointF(x-w+7,y-15),new PointF(x+w,y-15),new PointF(x+w,y+8),new PointF(x+w-7,y+15),new PointF(x-w,y+15),new PointF(x-w,y-8)};
   using(var b=new SolidBrush(Color.FromArgb(a,10,20,27)))g.FillPolygon(b,poly);
   using(var pen=new Pen(Color.FromArgb(a/2,c)))g.DrawPolygon(pen,poly);
   using(var b=new SolidBrush(Color.FromArgb(a,c)))g.DrawString(label,f,b,x,y-1,fmt);
  }
 }
 public void PaintTree(Graphics g,double time){
  g.Clear(Color.FromArgb(1,0,0,0));g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  g.TranslateTransform(Width/2,Height/2);g.ScaleTransform(zoom,zoom);
  var anchor=Current.P;
  using(var shape=new GraphicsPath()){
   shape.AddEllipse(anchor.X-355,anchor.Y-318,710,636);
   using(var shade=new PathGradientBrush(shape)){shade.CenterColor=Color.FromArgb(196,3,10,16);shade.SurroundColors=new[]{Color.Transparent};g.FillPath(shade,shape);}
  }
  double dt=time-started;
  for(int j=1;j<path.Count;j++){
   var parent=path[j-1];
   bool nearest=j==path.Count-1;
   bool returning=nearest&&hover==parent;
   int faint=nearest?105:65;
   if(nearest&&popped==null)faint+=(int)((255-faint)*(1-Ease(dt/205)));
   foreach(var sibling in parent.Kids){
    if(sibling==path[j])continue;
    var ink=sibling.Prefix==null?mint:chalk;
    using(var pen=new Pen(Color.FromArgb(faint,ink),1.6f))g.DrawLine(pen,parent.P,sibling.P);
    Node(g,sibling.P,ink,10,faint);
    Caption(g,sibling.P,sibling.Name+(string.IsNullOrEmpty(sibling.Prefix)?"":"   "+sibling.Prefix),ink,faint,sibling.P.Y<parent.P.Y-50?-34:34);
   }
   Color previous=returning?warm:mint;
   int alpha=returning?255:nearest?150:90;
   using(var pen=new Pen(Color.FromArgb(alpha,previous),returning?3f:2f))g.DrawLine(pen,parent.P,path[j].P);
   Node(g,parent.P,previous,returning?13:10,alpha);
   Caption(g,parent.P,parent.Name,previous,alpha,j==1?-41:41);
  }
  foreach(var n in Current.Kids){
   bool active=hover==n;
   float level;intensity.TryGetValue(n,out level);level+=((active?1f:0f)-level)*.32f;intensity[n]=level;
   Color normal=n.Prefix==null?mint:chalk;
   var c=Color.FromArgb((int)(normal.R+(warm.R-normal.R)*level),(int)(normal.G+(warm.G-normal.G)*level),(int)(normal.B+(warm.B-normal.B)*level));
   double q=popped==null?Ease(dt/170):1;
   var p=new PointF(anchor.X+(n.P.X-anchor.X)*(float)q,anchor.Y+(n.P.Y-anchor.Y)*(float)q);
   int a=(int)(q*(hover==null||active?255:150));
   if(popped!=null)a=(int)(a*(.42+.58*Ease(dt/160)));
   using(var pen=new Pen(Color.FromArgb(a/2,4,14,19),6))g.DrawLine(pen,anchor,p);
   using(var pen=new Pen(Color.FromArgb(a,c),1.6f+level*1.4f))g.DrawLine(pen,anchor,p);
   Node(g,p,c,10+level*3,a);
   var label=n.Name+(string.IsNullOrEmpty(n.Prefix)?"":"   "+n.Prefix);
   Caption(g,p,label,c,popped!=null?a:(int)(a*Ease((dt-55)/145)),n.P.Y<anchor.Y-50?-34:34);
  }
  using(var pen=new Pen(Color.FromArgb(155,mint),1.3f))g.DrawPolygon(pen,Hex(anchor,22+(float)Math.Sin(time*.004)));
  Node(g,anchor,mint,15,255);
  Caption(g,anchor,Current.Name,mint,255,path.Count==1?-41:41);
  var marker=Marker(time);
  if(hover!=null){
   using(var pen=new Pen(Color.FromArgb(110,255,164,64),6))g.DrawLine(pen,anchor,marker);
   using(var pen=new Pen(warm,2))g.DrawLine(pen,anchor,marker);
  }
  using(var border=new Pen(Color.FromArgb(7,15,20),3))g.DrawEllipse(border,marker.X-6,marker.Y-6,12,12);
  using(var b=new SolidBrush(hover==null?mint:warm))g.FillEllipse(b,marker.X-6,marker.Y-6,12,12);
  g.FillEllipse(Brushes.White,marker.X-3,marker.Y-3,6,6);
 }
}
class Presets:Form{
 public Route Pick;
 readonly ListBox items=new ListBox();
 readonly TextBox draft=new TextBox();
 readonly ComboBox type=new ComboBox();
 readonly Label title=new Label();
 readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74HUD","actions.txt");
 public Presets(Rectangle area){
  BackColor=Color.FromArgb(13,23,29);ForeColor=Color.White;Font=new Font("Segoe UI",10);
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;TopMost=true;
  Bounds=new Rectangle(area.Left+(area.Width-540)/2,area.Top+(area.Height-328)/2,540,328);
  title.SetBounds(18,16,506,28);title.ForeColor=Color.Turquoise;
  items.SetBounds(18,52,504,155);items.BackColor=Color.FromArgb(22,37,44);items.ForeColor=Color.White;items.BorderStyle=BorderStyle.None;
  type.SetBounds(18,214,78,28);type.DropDownStyle=ComboBoxStyle.DropDownList;type.Items.AddRange(new[]{" /me"," /do"," /try"," /roll"});type.SelectedIndex=0;
  draft.SetBounds(104,214,418,28);draft.MaxLength=120;
  Controls.AddRange(new Control[]{title,items,type,draft});
  if(File.Exists(file))foreach(var line in File.ReadAllLines(file))if(Regex.IsMatch(line,@"^/(me|do|try|roll) .+")&&GameChat.Command(line)!=null)items.Items.Add(line);
  RefreshTitle();
  ButtonAt("Добавить",18,delegate{
   var v=type.Text.Trim()+" "+draft.Text.Trim();
   if(draft.Text.Trim()==""||GameChat.Command(v)==null){title.Text="Проверь текст и длину сообщения";return;}
   if(!items.Items.Contains(v))items.Items.Add(v);
   items.SelectedItem=v;Save();draft.Clear();
  });
  ButtonAt("Удалить",145,delegate{if(items.SelectedIndex>=0){items.Items.RemoveAt(items.SelectedIndex);Save();}});
  ButtonAt("Выбрать",272,delegate{Choose();});ButtonAt("Назад",399,delegate{Close();});
  items.DoubleClick+=delegate{Choose();};
  KeyPreview=true;KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();};
 }
 void RefreshTitle(){title.Text="Мои отыгровки"+(items.Items.Count==0?"    ·    пока пусто":"");}
 void Save(){try{Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllLines(file,items.Items.Cast<string>());RefreshTitle();}catch(Exception){title.Text="Не удалось сохранить список";}}
 void ButtonAt(string label,int x,EventHandler click){
  var b=new Button{Text=label,FlatStyle=FlatStyle.Flat};b.SetBounds(x,265,121,38);b.Click+=click;Controls.Add(b);
 }
 void Choose(){
  if(items.SelectedItem==null)return;
  string line=items.SelectedItem.ToString();int i=line.IndexOf(' ');
  Pick=new Route("Моя отыгровка",0,0,line.Substring(0,i)){Draft=line.Substring(i+1)};Close();
 }
}
class MenuSignal:IDisposable{
 string file,log,historyFile;
 public bool History;
 public bool Ready { get{return historyFile!=null;} }
 long offset;
 const string active="echo AREA74_OPEN_Y";
 public void Start(uint id){
  Dispose();
  try{
   string root;
   using(var p=System.Diagnostics.Process.GetProcessById((int)id))root=Path.Combine(Path.GetDirectoryName(p.MainModule.FileName),"garrysmod");
   string cfg=Path.Combine(root,"cfg","area74_menu.cfg");
   log=Path.Combine(root,"console.log");
   if(!File.Exists(cfg)||!File.Exists(log))return;
   string u=Path.Combine(root,"cfg","area74_history.cfg");
   if(File.Exists(u)&&new[]{"messagemode2","echo AREA74_OPEN_U"}.Contains(File.ReadAllText(u).Trim())){
    File.WriteAllText(u,"echo AREA74_OPEN_U\r\n",Encoding.ASCII);historyFile=u;
   }
   var prior=File.ReadAllText(cfg).Trim();
   if(prior!="messagemode"&&prior!=active)return;
   offset=new FileInfo(log).Length;
   File.WriteAllText(cfg,active+"\r\n",Encoding.ASCII);file=cfg;
  }catch(Exception){file=null;}
 }
 string tail="";
 public bool Poll(){
  History=false;
  if(file==null&&historyFile==null)return false;
  try{
   long end=new FileInfo(log).Length;
   if(end==offset)return false;
   if(end<offset){offset=0;tail="";}
   using(var f=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    f.Position=Math.Max(offset,end-8192);
    using(var r=new StreamReader(f)){
     string text=tail+r.ReadToEnd();offset=f.Position;
     int last=text.LastIndexOf('\n');tail=text.Substring(last+1);if(tail.Length>64)tail="";
     History=Regex.IsMatch(text.Substring(0,last+1),@"(?m)^[ \t]*AREA74_OPEN_U[ \t]*\r?$");
     return Regex.IsMatch(text.Substring(0,last+1),@"(?m)^[ \t]*AREA74_OPEN_Y[ \t]*\r?$");
    }
   }
  }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 public void Dispose(){
  try{if(file!=null&&File.ReadAllText(file).Trim()==active)File.WriteAllText(file,"messagemode\r\n",Encoding.ASCII);}catch(Exception){}
  try{if(historyFile!=null&&File.ReadAllText(historyFile).Trim()=="echo AREA74_OPEN_U")File.WriteAllText(historyFile,"messagemode2\r\n",Encoding.ASCII);}catch(IOException){}catch(UnauthorizedAccessException){}
  historyFile=null;file=null;tail="";
 }
}

class Composer:Form{
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr wp,string lp);
 public readonly TextBox input=new TextBox();
 public string MessageText;
 readonly Route channel;
 readonly Timer anim=new Timer{Interval=15};
 readonly ToolTip tip=new ToolTip();
 readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
 readonly Color accent;
 readonly int targetY;
 readonly float k;
 readonly string label;
 readonly Font tagFont;
 readonly Rectangle send,tag;
 int bytes;
 bool invalid,canSend,over;
 string error="";
 int S(float n){return (int)Math.Round(n*k);}
 static GraphicsPath Rounded(RectangleF r,float radius){
  var p=new GraphicsPath();float d=radius*2;
  p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
  p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 public Composer(Rectangle area,Route chosen=null){
  channel=chosen??new Route("Обычный чат",0,0,"");
  string code=channel.Prefix;
  label=code==""?"Речь":code=="//"?"OOC":code=="/l"?"LOOC":code=="/rp"?"РП":code=="/bcscp"?"Фонд":code=="/bcci"?"ПХ":code=="/dzline"?"Директор":channel.Name;
  accent=code=="/l"?Color.FromArgb(255,172,87):code=="/rp"?Color.FromArgb(255,217,96):code=="//"?Color.FromArgb(141,198,255):Color.FromArgb(118,235,209);
  AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
  BackColor=Color.FromArgb(14,22,28);ForeColor=Color.FromArgb(245,249,250);
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;TopMost=true;
  k=Math.Max(.86f,Math.Min(1.45f,area.Height/1080f));
  int w=Math.Min(area.Width-24,S(526)),h=S(48);
  targetY=area.Top+area.Height/2+S(84);
  Bounds=new Rectangle(area.Left+(area.Width-w)/2,targetY,w,h);
  using(var outline=Rounded(new RectangleF(0,0,w,h),S(18)))Region=new Region(outline);
  tagFont=new Font("Segoe UI",S(13),FontStyle.Bold,GraphicsUnit.Pixel);
  int tw=TextRenderer.MeasureText(label,tagFont,Size.Empty,TextFormatFlags.NoPadding).Width;
  tag=new Rectangle(S(9),S(8),tw+S(40),h-2*S(8));
  send=new Rectangle(w-S(40),(h-S(32))/2,S(32),S(32));
  input.BorderStyle=BorderStyle.None;input.Font=new Font("Segoe UI",S(17),FontStyle.Regular,GraphicsUnit.Pixel);
  input.ForeColor=ForeColor;input.BackColor=BackColor;input.MaxLength=126;
  input.SetBounds(tag.Right+S(12),(h-input.PreferredHeight)/2,send.Left-tag.Right-S(25),input.PreferredHeight);
  input.HandleCreated+=delegate{SendMessage(input.Handle,0x1501,(IntPtr)1,code=="/roll"?"Бросить кубик…":"Сообщение…");};
  input.TextChanged+=delegate{RefreshState();};
  Controls.Add(input);input.Text=channel.Draft;input.SelectionStart=input.TextLength;RefreshState();
  Top=targetY+S(7);Opacity=.22;
  Shown+=delegate{Activate();input.Focus();input.Select(input.TextLength,0);input.ScrollToCaret();clock.Restart();anim.Start();};
  anim.Tick+=delegate{
   double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/165.0),d=Math.Pow(1-t,3);
   Top=targetY+(int)Math.Round(S(7)*d);Opacity=1-.78*d;
   if(t>=1)anim.Stop();
  };
  Deactivate+=delegate{if(Visible&&MessageText==null)Close();};
  MouseMove+=delegate(object src,MouseEventArgs e){
   bool hit=send.Contains(e.Location);
   if(hit!=over){over=hit;Cursor=hit?Cursors.Hand:Cursors.Default;Invalidate();}
  };
  MouseLeave+=delegate{over=false;Cursor=Cursors.Default;Invalidate();};
  MouseClick+=delegate(object src,MouseEventArgs e){if(e.Button==MouseButtons.Left&&send.Contains(e.Location))Submit();else input.Focus();};
 }
 void RefreshState(){
  string body=channel.Build(input.Text);
  bytes=Encoding.UTF8.GetByteCount(body??"");
  canSend=GameChat.Command(body)!=null;
  invalid=body!=null&&!canSend;
  error=bytes>126?"Превышен лимит на "+(bytes-126)+" байт":"Убери кавычки, обратную косую черту, точку с запятой и переносы";
  tip.SetToolTip(this,invalid?error:label+"  "+channel.Prefix+"    ·    "+bytes+" / 126 байт");
  tip.Hide(input);Invalidate();
 }
 void Submit(){
  if(canSend){MessageText=channel.Build(input.Text);Close();}
  else{input.Focus();if(invalid)tip.Show(error,input,0,input.Height+12,2500);}
 }
 protected override void OnPaint(PaintEventArgs ev){
  var g=ev.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  Color tone=invalid?Color.Salmon:accent;
  using(var border=Rounded(new RectangleF(1,1,Width-2,Height-2),S(17)))
  using(var p=new Pen(invalid?Color.Salmon:Color.FromArgb(80,100,107),1.2f*k))g.DrawPath(p,border);
  using(var bg=Rounded(tag,S(11)))using(var b=new SolidBrush(Color.FromArgb(29,accent)))g.FillPath(b,bg);
  float x=tag.X+S(15),y=Height*.5f;
  var pts=new PointF[6];
  for(int j=0;j<6;j++)pts[j]=new PointF(x+6*k*(float)Math.Cos(j*Math.PI/3),y+6*k*(float)Math.Sin(j*Math.PI/3));
  using(var p=new Pen(accent,1.5f*k))g.DrawPolygon(p,pts);
  using(var b=new SolidBrush(accent))g.FillEllipse(b,x-1.6f*k,y-1.6f*k,3.2f*k,3.2f*k);
  TextRenderer.DrawText(g,label,tagFont,new Rectangle(tag.Left+S(27),0,tag.Width-S(27),Height),accent,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
  using(var b=new SolidBrush(canSend?(over?Color.White:tone):invalid?Color.Salmon:Color.FromArgb(46,62,69)))g.FillEllipse(b,send);
  if(bytes>0){
   var ring=send;ring.Inflate(S(3),S(3));
   using(var p=new Pen(bytes>109&&!invalid?Color.Orange:tone,1.5f*k))g.DrawArc(p,ring,-90,Math.Min(360,360f*bytes/126));
  }
  x=send.Left+send.Width*.5f;
  using(var p=new Pen(canSend||invalid?BackColor:Color.FromArgb(168,185,188),2*k)){
   p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
   if(invalid){g.DrawLine(p,x,y-6*k,x,y+1*k);g.DrawLine(p,x,y+5*k,x,y+5.4f*k);}
   else{
    g.DrawLine(p,x,y+6*k,x,y-6*k);
    g.DrawLines(p,new[]{new PointF(x-5*k,y-k),new PointF(x,y-6*k),new PointF(x+5*k,y-k)});
   }
  }
 }
 protected override void Dispose(bool disposing){
  if(disposing){anim.Dispose();tip.Dispose();if(tagFont!=null)tagFont.Dispose();}
  base.Dispose(disposing);
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  if(key==Keys.Escape){Close();return true;}
  if(key==Keys.Enter){Submit();return true;}
  return base.ProcessCmdKey(ref msg,key);
 }
}

partial class Controller:ApplicationContext{
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
 HistoryWindow terminal;
 readonly MenuSignal signal=new MenuSignal();
 bool composing,f9;
 void Warn(string text){if(!closing)tray.ShowBalloonTip(3500,"Area 74",text,ToolTipIcon.Warning);}
 async Task<bool> WaitLog(string log,string token){
  for(int n=0;n<20&&!closing;n++){
   await Task.Delay(60);
   if(GameChat.Seen(log,token))return true;
  }
  return false;
 }
 async void Compose(IntPtr game,uint id,Rectangle area,bool wheel=false){
  composing=true;HideDocks();
  string file=null,expected=null;
  try{
   string body;
   Route channel=null;
   while(wheel){
    using(var menu=new Gesture(area,game)){
     menu.ShowDialog();channel=menu.choice;
    }
    if(channel==null)return;
    if(channel.Prefix!=null)break;
    using(var list=new Presets(area)){list.ShowDialog();channel=list.Pick;}
    if(channel!=null)break;
   }
   if(channel!=null&&channel.Immediate!=null)body=channel.Immediate;
   else using(var editor=new Composer(area,channel)){
    editor.ShowDialog();
    body=editor.MessageText;
   }
   await WaitPosition();
   if(closing||!Known(game,id)||body==null)return;
   string command=GameChat.Command(body);
   if(command==null)return;
   var fg=GetForegroundWindow();
   if(fg!=game&&fg!=IntPtr.Zero){
    uint active;GetWindowThreadProcessId(fg,out active);
    if(active!=System.Diagnostics.Process.GetCurrentProcess().Id){Warn("Игра не активна. Сообщение отменено.");return;}
   }
   SetForegroundWindow(game);
   await Task.Delay(150);
   if(GetForegroundWindow()!=game||!Known(game,id)||closing){Warn("Нет фокуса игры. Сообщение отменено.");return;}
   string root;
   using(var proc=System.Diagnostics.Process.GetProcessById((int)id))
    root=Path.Combine(Path.GetDirectoryName(proc.MainModule.FileName),"garrysmod");
   string log=Path.Combine(root,"console.log");
   file=Path.Combine(root,"cfg","area74_send.cfg");
   if(!File.Exists(file)||!Regex.IsMatch(File.ReadAllText(file),@"\Aecho AREA74_(?:TEST_[0-9]+|IDLE|CHECK_[a-f0-9]+)\s*\z")){
    Warn("Проверь настройку area74_send.cfg. Файл не изменён.");return;
   }
   string token=Guid.NewGuid().ToString("N");
   expected="echo AREA74_CHECK_"+token+"\r\n";
   var utf=new UTF8Encoding(false);
   File.WriteAllText(file,expected,utf);
   if(!await GameChat.Trigger(game)||!await WaitLog(log,"AREA74_CHECK_"+token)){
    Warn("Проверка F11 не прошла. Сообщение не отправлено.");return;
   }
   if(closing||GetForegroundWindow()!=game||!Known(game,id)||File.ReadAllText(file)!=expected)return;
   if(body.Trim()=="/test"){
    tray.ShowBalloonTip(3500,"Area 74","Ввод через F9 работает. В чат ничего не отправлено.",ToolTipIcon.Info);return;
   }
   expected=command+"echo AREA74_DONE_"+token+"\r\n";
   File.WriteAllText(file,expected,utf);
   if(!await GameChat.Trigger(game)||!await WaitLog(log,"AREA74_DONE_"+token))
    Warn("Нет подтверждения от игры. Проверь чат перед повтором.");
  }catch(Exception e){Warn("Ошибка ввода: "+e.Message);}
  finally{
   try{if(expected!=null&&File.ReadAllText(file)==expected)File.WriteAllText(file,"echo AREA74_IDLE\r\n",Encoding.ASCII);}
   catch(Exception){Warn("Не удалось очистить файл. Не нажимай F11 до проверки area74_send.cfg.");}
   if(Known(game,id)){
    var window=GetForegroundWindow();uint owner;GetWindowThreadProcessId(window,out owner);
    if(window==IntPtr.Zero||owner==System.Diagnostics.Process.GetCurrentProcess().Id)SetForegroundWindow(game);
   }
   composing=false;
  }
 }

 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle r);
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CI info);
 [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
 [StructLayout(LayoutKind.Sequential)] struct CI {public int size,flags;public IntPtr cursor;public Point point;}
 Hud hud=new Hud();
 LocalOverlay local;
 AirOverlay radio;
 RageOverlay rageOverlay;
 Timer tick=new Timer{Interval=45};
 NotifyIcon tray=new NotifyIcon();
 readonly MgLog mgLog=new MgLog();
 readonly OwnRoleTracker ownRole=new OwnRoleTracker();
 readonly ToolStripLabel ownRoleLabel=new ToolStripLabel("Игрок: —");
 DateTime nextIdentity,nextNameConfig;bool identityBusy;string identityRoot;
 readonly GameAudioFocus gameAudio=new GameAudioFocus();
 readonly ToolStripMenuItem muteBackground=new ToolStripMenuItem("Отключать звук GMod вне игры"){CheckOnClick=true,Checked=true};
 DateTime nextLog,nextSignal;
 GameCapture capture;
 bool busy,writing,paused,enabled=true,f7,closing,sendBack,attempted;
 IntPtr target;
 uint pid;
 System.Diagnostics.Process sessionGame;
 bool exitingGame;
 DateTime next,discover,frameAt,minimizedAt,retry;
 DateTime restore;
 static bool Press(int k){return GetAsyncKeyState(k)<0;}
 static bool Known(IntPtr h,uint id){
  uint actual;
  return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out actual)!=0&&actual==id;
 }
 static IntPtr FindGame(out uint id){
  id=0;
  foreach(string name in new[]{"gmod_win64","gmod"}){
   foreach(var p in System.Diagnostics.Process.GetProcessesByName(name)){
    using(p)try{
     var h=p.MainWindowHandle;
     if(!p.MainWindowTitle.StartsWith("Garry",StringComparison.OrdinalIgnoreCase))continue;
     if(h!=IntPtr.Zero&&IsWindowVisible(h)){id=(uint)p.Id;return h;}
    }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   }
  }
  return IntPtr.Zero;
 }
 public static void Behind(IntPtr h){
  SetWindowPos(h,new IntPtr(1),0,0,0,0,0x4013);
 }
 void Release(){
  if(capture!=null){capture.Dispose();capture=null;}
  frameAt=DateTime.MinValue;
 }
 void Status(string text){
  if(closing)return;
  hud.reader.Status=text;tray.Text="SCP · "+text.Substring(0,Math.Min(54,text.Length));
  if(hud.Visible)hud.Invalidate();
 }
 int historyEpoch;
 async void Read(IntPtr h){
  int epoch=historyEpoch;
  if(busy||paused||!Known(h,pid)||DateTime.UtcNow<retry)return;
  busy=true;
  try{
   if(capture==null){
    if(GameCapture.IsIconic(h)){Status("Пауза · игра свёрнута");return;}
    capture=new GameCapture(h);capture.Layout=hud.ChatLayout;frameAt=DateTime.UtcNow;
   }
   using(var b=await capture.Next()){
    if(paused||closing||h!=target||!Known(h,pid))return;
    if(b==null){
     if((DateTime.UtcNow-frameAt).TotalSeconds>3)
      Status(GameCapture.IsIconic(h)?"Пауза · нет кадров свёрнутой игры":"Ожидание нового кадра GMod");
     return;
    }
    frameAt=DateTime.UtcNow;
    if(epoch!=historyEpoch)return;
    var layout=capture.Layout;double gameScale=capture.GameScale;
    var grid=await Task.Run(()=>GridReader.ReadFrame(b,layout,gameScale));
    if(paused||closing||h!=target||epoch!=historyEpoch||!Known(h,pid))return;
    if(!writing)hud.IncomingFrame(grid);
    if(!hud.motion)hud.Invalidate();
    Status((GetForegroundWindow()==h?"Код":"Код в фоне")+"  ·  кадр "+frameAt.ToLocalTime().ToString("HH:mm:ss"));
   }
  }catch(Exception e){
   Release();retry=DateTime.UtcNow.AddSeconds(4);
   Status("Код · "+e.GetType().Name+" · повтор через 4 с");
  }finally{busy=false;if(paused||closing||target!=h)Release();}
 }
 async void ExitWithGame(){
  if(exitingGame||closing)return;exitingGame=true;tick.Stop();HideDocks();hud.Hide();radio.Hide();local.Hide();rageOverlay.Hide();
  // The engine normally closes the demo itself. Finish its report if available.
  for(int i=0;i<80&&(auditBusy||layoutBusy||identityBusy);i++)await Task.Delay(100);
  if(recording!=null&&!auditBusy){
   for(int i=0;i<30&&!ReadyDemo();i++)await Task.Delay(100);
   if(ReadyDemo()){string file=recording;var rows=hud.sample;var observed=hud.sampleUnverified;try{await Task.Run(()=>DemoAudit.Check(file,rows,observed));recording=null;}catch(Exception e){Warn("Демо сохранено: "+e.Message);}}
  }
  ExitThread();
 }
 void FollowGame(uint id){
  if(id==0)return;
  if(sessionGame!=null&&sessionGame.Id==(int)id)return;
  if(sessionGame!=null)sessionGame.Dispose();
  try{sessionGame=System.Diagnostics.Process.GetProcessById((int)id);}catch(ArgumentException){sessionGame=null;}
 }
 bool GameExited(){if(sessionGame==null)return false;try{return sessionGame.HasExited;}catch(InvalidOperationException){return true;}}
 void Update(){
  if(exitingGame)return;if(GameExited()){uint replacement;FindGame(out replacement);if(replacement!=0)FollowGame(replacement);else{ExitWithGame();return;}}
  var now=DateTime.UtcNow;
  if(hud.air.Count!=0)hud.PruneAir();
  if(now>=discover&&!busy){
   hud.ExpireUnknown();discover=now.AddSeconds(1);
   uint id;var found=FindGame(out id);if(id!=0)FollowGame(id);
   if(target!=found||pid!=id){
    historyEpoch++;Release();signal.Dispose();if(found!=IntPtr.Zero){signal.Start(id);mgLog.Start(id);}target=found;pid=id;attempted=sendBack=false;writing=false;
    hud.ResetFeeds();hud.reader.Rows.Clear();hud.page=0;
    ReadGameLayout(id);StartOwnRole(id);minimizedAt=DateTime.MinValue;
    Status(found==IntPtr.Zero?"Ожидание GMod":"Подключение к окну GMod");
   }
  }
  var h=target;
  if(!Known(h,pid)){gameAudio.Update(0,false);if(rageOverlay.Visible)rageOverlay.Hide();HideDocks();playerPosition=null;if(terminal!=null)terminal.Close();if(radio.Visible)radio.Hide();if(local.Visible)local.Hide();if(hud.Visible)hud.Hide();return;}
  if(!signal.Ready&&now>=nextSignal){nextSignal=now.AddSeconds(3);signal.Start(pid);}
  if(now>=nextLog){
   nextLog=now.AddMilliseconds(200);
   string updates=mgLog.Poll();
   if(now>=nextNameConfig){nextNameConfig=now.AddSeconds(3);string beforeName=ownRole.Nickname;ownRole.RefreshConfig();if(beforeName!=ownRole.Nickname)nextIdentity=now;}
   if(updates.Length!=0){
    if(updates.Split('\n').Any(line=>line.StartsWith("Connected to ",StringComparison.OrdinalIgnoreCase)||OwnRoleTracker.IsControlLine(line.Trim()))){hud.ResetFeeds();nextIdentity=now;}
    if(ownRole.Observe(updates)&&ownRole.NeedsStatus)nextIdentity=now;
   }ApplyFaction();
   if(!paused){hud.ConsoleChat(updates);if(updates.Length!=0)hud.Invalidate();}
   else if(paused&&updates.Length!=0)foreach(string line in updates.Split('\n'))hud.Rage.Observe(line.Trim(),now);
  }
  bool mini=GameCapture.IsIconic(h);
  var fg=GetForegroundWindow();
  bool game=fg==h&&!mini;
  uint focusOwner=0;
  if(fg!=IntPtr.Zero)GetWindowThreadProcessId(fg,out focusOwner);
  bool menuFocus=focusOwner==(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
  gameAudio.Update(pid,muteBackground.Checked&&GameAudioFocus.WantsMute(mini,game,composing||terminal!=null,menuFocus));
  if(!game||composing||terminal!=null||!enabled||writing){if(rageOverlay.Visible)rageOverlay.Hide();}
  if(!game||composing||terminal!=null||auditBusy)HideDocks();
  if(!paused&&background.Checked&&mini){
   if(minimizedAt==DateTime.MinValue)minimizedAt=now;
   if(!attempted&&(now-minimizedAt).TotalSeconds>1.3&&fg!=h&&fg!=IntPtr.Zero&&fg!=GetShellWindow()){
    attempted=true;sendBack=true;ShowWindowAsync(h,4);
   }
  }else if(!mini){
   minimizedAt=DateTime.MinValue;attempted=false;
   if(sendBack){sendBack=false;if(!game)Behind(h);}
  }
  if(composing){if(radio.Visible)radio.Hide();if(!game&&GetForegroundWindow()!=IntPtr.Zero){uint owner;GetWindowThreadProcessId(GetForegroundWindow(),out owner);if(owner!=System.Diagnostics.Process.GetCurrentProcess().Id){hud.Hide();local.Hide();}}return;}
  bool chord=game&&Press(17)&&Press(16)&&Press(119);
  if(chord&&!auditKey&&terminal==null&&!writing&&!layoutBusy&&!identityBusy)Audit(recording==null);
  auditKey=chord;
  if(auditBusy){HideDocks();if(!paused&&now>=next){next=now.AddMilliseconds(160);Read(h);}return;}
  if(layoutBusy||identityBusy)return;
  if(game&&layoutPending&&!busy&&!positionBusy&&!composing&&!writing&&terminal==null){ApplyChatScale(h,pid);return;}
  if(game&&!positionBusy&&!writing&&!composing&&terminal==null&&now>=nextIdentity){ProbeOwnRole(h,pid);return;}
  bool wheel=signal.Poll()&&game;
  if(terminal!=null){
   if(hud.Visible&&!enabled)hud.Hide();
   if(!paused&&now>=next){next=now.AddMilliseconds(160);Read(h);}
   return;
  }
  if(game&&signal.History){
   Rectangle rect;Point start=new Point();
   if(GetClientRect(h,out rect)&&ClientToScreen(h,ref start)&&rect.Width>=600&&rect.Height>=420){
    rect.Location=start;writing=false;
    HideDocks();terminal=new HistoryWindow(hud.journal,rect,h);
    terminal.FormClosed+=delegate{terminal=null;};
    terminal.Show();
   }
   return;
  }
  bool hot=game&&Press(120);
  if(wheel||(hot&&!f9&&!writing&&!Press(16)&&!Press(17)&&!Press(18))){
   f9=true;
   Rectangle client;Point origin=new Point();
   if(GetClientRect(h,out client)&&ClientToScreen(h,ref origin)){
    client.Location=origin;writing=false;Compose(h,pid,client,wheel);
   }
   return;
  }
  f9=hot;
  if(hud.alt!=(game&&hud.Faction!=PlayerFaction.Neutral&&Press(18))){hud.alt=!hud.alt;hud.Invalidate();}
  bool a=game&&Press(118);
  if(a&&!f7){
   if(Press(16)){hud.page=(hud.page+1)%hud.Pages;hud.Invalidate();}
   else {enabled=!enabled;writing=false;}
  }
  f7=a;
  UpdateDocks(h,pid,now,game&&!writing);
  if(!paused&&now>=next){next=now.AddMilliseconds(160);Read(h);}
  Rectangle r;Point pos=new Point();

  if(writing)hud.DeferGlow();
  if(!game||writing||!enabled||!GetClientRect(h,out r)||!ClientToScreen(h,ref pos)||r.Width<440||r.Height<230){
   if(rageOverlay.Visible)rageOverlay.Hide();
   if(radio.Visible)radio.Hide();if(local.Visible)local.Hide();if(hud.Visible)hud.Hide();return;
  }
  r.Location=pos;hud.Fit(r);local.Sync(r);SyncRegular(r);if(hud.Faction==PlayerFaction.Foundation)rageOverlay.Sync(r,hud.motion);else if(rageOverlay.Visible)rageOverlay.Hide();
  if(!hud.Visible&&GetForegroundWindow()==h){hud.Show();PermissionWindow.State="Visible "+hud.Typeface+(PermissionWindow.Approved?" Borderless":"");PermissionWindow.Report();}
  if(hud.Visible&&now>=restore){SetWindowPos(hud.Handle,new IntPtr(-1),0,0,0,0,0x13);restore=now.AddSeconds(2);}
  
 }
 ToolStripMenuItem background=new ToolStripMenuItem("При сворачивании вернуть игру за другие окна"){CheckOnClick=true,Checked=true};
 public Controller(){
  local=new LocalOverlay(hud);radio=new AirOverlay(hud);rageOverlay=new RageOverlay(hud.Rage);
  normalClock=new FrameClock(hud,RegularFrame);
  hud.motion=frequencies.NormalRender!=0;
  hud.ExpandCameras=appearance.Expand;hud.ScrollCameras=appearance.Scroll;
  hud.VisibleChanged+=delegate{if(!hud.Visible)normalClock.SetRate(0);};
  frequencySave.Tick+=delegate{frequencySave.Stop();frequencies.Save();};
  var menu=new ContextMenuStrip();
  var access=new ToolStripMenuItem("Разрешение без рамки");
  menu.Opening+=delegate{access.Text="Без рамки: "+(PermissionWindow.Approved?"разрешено":"запросить доступ");};
  access.Click+=async delegate{
   tick.Stop();
   try{while(busy)await Task.Delay(60);Release();PermissionWindow.Ask();}
   finally{if(!closing)tick.Start();}
  };

  checkButton.Click+=delegate{Audit(recording==null);};
  menu.Items.Add(ownRoleLabel);
  menu.Items.Add("Подключиться к Etern1tyGaming",null,delegate{try{Area74Steam.Connect();}catch(Exception e){Warn(e.Message);}});
  menu.Items.Add(checkButton);
  dockTest.CheckedChanged+=delegate{if(!dockTest.Checked)HideDocks();};
  menu.Items.Add(dockTest);
  menu.Items.Add("Открыть отчёты",null,delegate{
   Directory.CreateDirectory(DemoAudit.Folder);
   System.Diagnostics.Process.Start("explorer.exe","\""+DemoAudit.Folder+"\"");
  });
  menu.Items.Add(access);
  menu.Items.Add(background);
  muteBackground.CheckedChanged+=delegate{if(!muteBackground.Checked)gameAudio.Update(0,false);};
  menu.Items.Add(muteBackground);
  menu.Items.Add(AppearanceMenu());
  menu.Items.Add(FrequencyMenu());
  var pause=new ToolStripMenuItem("Пауза распознавания"){CheckOnClick=true};
  pause.CheckedChanged+=delegate{paused=pause.Checked;if(paused&&!busy)Release();Status(paused?"Распознавание выключено":"Запуск декодера");};
  menu.Items.Add(pause);
  menu.Items.Add("Сбросить показания",null,delegate{hud.ResetFeeds();hud.reader.Rows.Clear();hud.page=0;hud.Invalidate();});
  menu.Items.Add("Показать панель",null,delegate{writing=false;enabled=true;restore=DateTime.MinValue;});
  menu.Items.Add("Выход",null,delegate{if(auditBusy||layoutBusy||identityBusy)return;if(recording!=null&&MessageBox.Show("Выйти без проверки? Демо останется на диске. Если игра ещё пишет, введи stop в консоли.","Area 74",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;ExitThread();});
  tray.Text="SCP · ожидание GMod";tray.Icon=SystemIcons.Information;
  tray.ContextMenuStrip=menu;tray.Visible=true;
  tick.Tick+=delegate{Update();};tick.Start();
  positionFastTick.Tick+=delegate{UpdateDocks(target,pid,DateTime.UtcNow,target!=IntPtr.Zero&&GetForegroundWindow()==target&&!GameCapture.IsIconic(target)&&!writing);};
  PermissionWindow.State="Running "+hud.Typeface;PermissionWindow.Report();
  try{Area74Steam.Connect();}catch(Exception e){Warn(e.Message);}
 }
 protected override void ExitThreadCore(){
  closing=true;if(sessionGame!=null){sessionGame.Dispose();sessionGame=null;}gameAudio.Dispose();frequencySave.Stop();frequencies.Save();frequencySave.Dispose();appearanceSave.Stop();appearanceSave.Dispose();appearance.Save();normalClock.Dispose();positionFastTick.Stop();positionFastTick.Dispose();RestorePositionConfig();dockOverlay.Dispose();if(terminal!=null)terminal.Close();signal.Dispose();tick.Stop();if(!busy)Release();tray.Visible=false;tray.Dispose();rageOverlay.Dispose();radio.Dispose();local.Dispose();hud.Dispose();base.ExitThreadCore();
 }
 [STAThread] static void Main(){
  bool ok;using(var m=new System.Threading.Mutex(true,"EGCompactOCR",out ok)){
   if(!ok){MessageBox.Show("Закрой старый HUD через значок в трее, затем открой SCP HUD из меню Пуск.");return;}
   SetProcessDPIAware();Application.EnableVisualStyles();
   Application.ThreadException+=delegate(object src,System.Threading.ThreadExceptionEventArgs ev){PermissionWindow.State="Error "+ev.Exception.GetType().Name;PermissionWindow.Report();};
   if(Area74Updates.DelegateIfNew())return;
   PermissionWindow.Ask();Application.Run(new Controller());
  }
 }
}









sealed class SourceName {
 public string Key;public Color Value;public int Start,Length;
}
static class MessageColors {
 // Adapt only the UI rendering. The source RGB values still drive capture and message assembly.
 static double Linear(double c){c/=255.0;return c<=.04045?c/12.92:Math.Pow((c+.055)/1.055,2.4);}
 static double Luminance(Color c){return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
 static readonly double PanelLuminance=Luminance(Color.FromArgb(12,21,30));
 static double Contrast(Color c){return (Luminance(c)+.05)/(PanelLuminance+.05);}
 static int Byte(double v){return Math.Max(0,Math.Min(255,(int)Math.Round(v*255)));}
 static Color Hsl(double h,double s,double l){
  double chroma=(1-Math.Abs(2*l-1))*s,sector=h/60.0,x=chroma*(1-Math.Abs(sector%2-1));
  double r=0,g=0,b=0;
  if(sector<1){r=chroma;g=x;}else if(sector<2){r=x;g=chroma;}else if(sector<3){g=chroma;b=x;}else if(sector<4){g=x;b=chroma;}else if(sector<5){r=x;b=chroma;}else{r=chroma;b=x;}
  double m=l-chroma/2;return Color.FromArgb(Byte(r+m),Byte(g+m),Byte(b+m));
 }
 public static Color Display(Color source){
  if(source.IsEmpty)return source;
  double hue=source.GetHue(),sat=source.GetSaturation(),light=source.GetBrightness();
  if(sat<.08){return Color.FromArgb((int)Math.Round(155+61*light),(int)Math.Round(166+57*light),(int)Math.Round(177+49*light));}
  sat=.25+.34*sat;light=.56+.10*light;
  Color result=Hsl(hue,sat,light);double ratio=Contrast(result);
  if(ratio>=5.2&&ratio<=8.3)return result;
  double target=ratio<5.2?5.25:8.25,low=ratio<5.2?light:0,high=ratio<5.2?1:light;
  for(int i=0;i<12;i++){double mid=(low+high)/2;Color candidate=Hsl(hue,sat,mid);if(Contrast(candidate)<target)low=mid;else high=mid;}
  return Hsl(hue,sat,(low+high)/2);
 }

 static void ReadSpan(Group span,List<Color> glyphs,List<SourceName> output,string name=null){
  if(!span.Success)return;
  var colors=glyphs.Skip(span.Index).Take(span.Length).Where(c=>!c.IsEmpty).ToList();
  if(colors.Count==0)return;
  var dominant=colors.GroupBy(c=>c.ToArgb()).OrderByDescending(c=>c.Count()).First();
  if(dominant.Count()*2>=colors.Count)output.Add(new SourceName{Key=name??span.Value.Trim(),Value=Color.FromArgb(dominant.Key),Start=span.Index,Length=span.Length});
 }
 public static void ReadName(string line,List<Color> glyphs,List<SourceName> output){
  if(Regex.IsMatch(line,@"(?i)^\s*(?:\[Система безопасности\]|\[DarkRP\]|\[#|\[!|\[IGS|◄|\*|ЛС от |Колесо Фортуны|Unknown command|Sound_|Failed)"))return;
  if(LocalAction.Admin(line)){
   var action=Regex.Match(line,@"(?i)^(?<name>.+?)\s+(?:вернул[аи]?\s+на\s+изначальное\s+место|телепортировал[аи]?|воскресил[аи]?|заспавнил[аи]?|заморозил[аи]?|разморозил[аи]?|забанил[аи]?|разбанил[аи]?|кикнул[аи]?|переместил[аи]?)\s+(?<target>[^.!?]+)[.!?]?$|^(?<name>.+?)\s+(?:добавил|установил)[аи]?\s+для\s+(?<target>.+?)\s+роль\b");
   if(action.Success){ReadSpan(action.Groups["name"],glyphs,output);if(!Regex.IsMatch(action.Groups["target"].Value,@"(?i)^(?:себя|его|её|их)$"))ReadSpan(action.Groups["target"],glyphs,output);}return;
  }
  Match m;
  string unit,body;
  if(AeProtocol.TryMessage(line,out unit,out body)){
   m=Regex.Match(line,@"(?i)^\[РП-ЧАТ\]\s*(?<name>[AА][EЕЭ](?:\s*\.\s*CENTURION)?\s*[:;]\s*[AА][RР][CС][AА]\s*\.\s*74\s*[|IІl1]\s*\d{3,5})\s*[:;]");
   ReadSpan(m.Groups["name"],glyphs,output,AeProtocol.DisplayName(line,unit));return;
  }
  if(line.StartsWith("[ПЕЙДЖЕР",StringComparison.OrdinalIgnoreCase)){
   m=Regex.Match(line,@"(?i)^\[ПЕЙДЖЕР[^\]]*\]\s*(?:(?:.+?)\s+[-–—]\s+)?(?<name>.{1,60}?):\s+\S");ReadSpan(m.Groups["name"],glyphs,output);return;
  }
  m=SpeechProtocol.Match(line);
  if(!m.Success)m=Regex.Match(line,@"(?i)^\s*(?:[\[(]?L?OOC[\])]?|\[РП-ЧАТ\]|>\[РАЦИЯ\]<)\s+(?<name>.{1,70}?)\s*[:;]\s*\S");
  if(!m.Success)m=Regex.Match(line,@"(?i)^\s*(?<name>[\p{L}\d_][\p{L}\d_ .|\-:]{0,69}?)\s*[:;]\s+\S");
  if(!m.Success&&LocalAction.Is(line))m=Regex.Match(line,@"(?i)^(?<name>.+?)\s+(?:выполнил|отдал|сделал|взял|поднял|посмотрел|достал|положил|открыл|закрыл|передал|улыбнул|кивнул|надел|снял|осмотрел|показал|нажал|протянул|подош[её]л|сел|встал|вздохнул|попробовал|использовал|забрал|выдал|удалил|подлечил|вылечил)\p{L}*\b");
  ReadSpan(m.Groups["name"],glyphs,output);
 }
 // The optional colors array belongs to this exact message body, never to a player identity.
 public static void PaintBody(Graphics g,string value,Font font,RectangleF rect,StringFormat format,Color[] colors,int offset=0,float opacity=1){
  if(colors==null)return;
  int i=Math.Max(0,-offset),limit=Math.Min(value.Length,colors.Length-offset);
  while(i<limit){Color color=colors[i+offset];int end=i+1;while(end<limit&&colors[end+offset]==color)end++;
   if(!color.IsEmpty)PaintRange(g,value,font,rect,format,i,end-i,color,opacity);i=end;
  }
 }
 public static void PaintRange(Graphics g,string value,Font font,RectangleF rect,StringFormat format,int start,int length,Color color,float opacity){
  using(var fmt=(StringFormat)format.Clone()){
   fmt.SetMeasurableCharacterRanges(new[]{new CharacterRange(start,length)});
   using(var region=g.MeasureCharacterRanges(value,font,rect,fmt)[0]){
    var saved=g.Save();g.SetClip(region,CombineMode.Intersect);
    using(var brush=new SolidBrush(Color.FromArgb(Math.Max(0,Math.Min(255,(int)(255*opacity))),Display(color))))g.DrawString(value,font,brush,rect,fmt);
    g.Restore(saved);
   }
  }
 }
}
class Archive {
 public static readonly string[] Names={"Все сообщения","Локальный","Отыгровки","Глобальный РП","Пейджер","Рация","OOC","LOOC","Безопасность","МГ","Прочее","Администрация","Пейджер ПХ"};
 public class Item {
  public int Id,Channel; public string Role,Who,Body,Index;public DateTime Time;public Color NameColor;public Color[] BodyColors;
 }
 public TrackedChatMessage Source;
 public readonly List<Item> Rows=new List<Item>();
 public readonly int[] Unread=new int[Names.Length];
 public readonly int[] Position=new int[Names.Length];
 public int Version,Selected;
 public void Clear(){Source=null;Rows.Clear();Array.Clear(Unread,0,Unread.Length);Array.Clear(Position,0,Position.Length);Version++;}
 public void Push(int c,string role,string who,string body){
  if(Rows.Count>=10000){
   int c0=Rows[0].Channel;
   if(Unread[c0]>0&&Unread[c0]>=Rows.Count(x=>x.Channel==c0)){Unread[c0]--;Unread[0]=Math.Max(0,Unread[0]-1);}
   Rows.RemoveAt(0);
  }
  Rows.Add(new Item{Id=++Version,Channel=c,Role=role,Who=who,NameColor=Source==null?Color.Empty:Source.NameColor(who),BodyColors=Source==null?null:Source.BodyColors(body),Body=body,Time=DateTime.Now,Index=Names[c]+" "+role+" "+who+" "+body});
  Unread[c]++;Unread[0]++;
 }
 public void Seen(int c){
  if(c==0)Array.Clear(Unread,0,Unread.Length);
  else {Unread[0]=Math.Max(0,Unread[0]-Unread[c]);Unread[c]=0;}
 }
}
partial class Hud{
 public readonly Archive journal=new Archive();
 List<string> previous=new List<string>();
 // Retain distinct occurrences while a fading line disappears and returns.
 readonly Dictionary<string,List<DateTime>> echoes=new Dictionary<string,List<DateTime>>();
 static readonly Regex Guarded=new Regex(@"(?i)^(?:\[ПЕЙДЖЕР|[\[(]L?OOC[\])]|\[РП-ЧАТ\]|[◄|].*?(?:Присоединился|Вышел)\(а(?:сь)?\))");
 static string Compact(string value){return Regex.Replace(value,@"\s+","");}
 static bool LostGlyphs(string observed,string full){
  string a=Compact(observed),b=Compact(full);
  if(a.Length<10||a.Length>=b.Length||b.Length-a.Length>Math.Max(12,b.Length/3))return false;
  bool gapped=Regex.IsMatch(observed,@"\s{2,}");
  bool structured=Guarded.IsMatch(full)||full.StartsWith("[Система безопасности]")||LocalAction.Admin(full)||SpeechProtocol.IsTagged(full);
  if(!gapped&&!structured)return false;
  if(full.StartsWith("[Система безопасности]")&&Regex.Replace(a,@"\D","")!=Regex.Replace(b,@"\D",""))return false;
  if(!gapped&&(!a.StartsWith(b.Substring(0,Math.Min(8,b.Length)),StringComparison.OrdinalIgnoreCase)||b.Length-a.Length<2)&&!full.StartsWith("[Система безопасности]"))return false;
  int p=0;foreach(char c in b)if(p<a.Length&&char.ToUpperInvariant(a[p])==char.ToUpperInvariant(c))p++;
  return p==a.Length;
 }
 bool[] CheckEchoes(List<string> rows,bool[] damaged){
  var now=Now;
  foreach(string key in Enumerable.ToArray(echoes.Keys)){
   echoes[key].RemoveAll(t=>(now-t).TotalSeconds>16);
   if(echoes[key].Count==0)echoes.Remove(key);
  }
  var seen=new Dictionary<string,int>();
  var skip=new bool[rows.Count];
  for(int j=0;j<rows.Count;j++){
   if(damaged[j]||!Guarded.IsMatch(rows[j]))continue;
   string key=Regex.Replace(rows[j],@"\s+"," ");
   List<DateTime> copies;
   if(!echoes.TryGetValue(key,out copies))echoes[key]=copies=new List<DateTime>();
   int n;seen.TryGetValue(key,out n);seen[key]=n+1;
   if(n<copies.Count){skip[j]=true;copies[n]=now;}
   else copies.Add(now);
  }
  return skip;
 }
 DateTime emptyAt;
 bool freshGrid;
 readonly Dictionary<string,int> uncertainFrames=new Dictionary<string,int>();
 readonly ChatTracking chatTracking=new ChatTracking();
 readonly ChatLogMerge chatLogMerge=new ChatLogMerge();
 public void ConsoleChat(string updates){
  var other=new StringBuilder();
  foreach(string raw in updates.Split('\n')){string line=raw.Trim();if(ChatLogMerge.IsChannel(line))chatLogMerge.Log(line,Now);else if(line.Length!=0)other.AppendLine(line);}
  if(other.Length!=0)Social(other.ToString());
  EmitMerged();
 }
 void EmitMerged(){
  freshGrid=true;try{foreach(var message in chatLogMerge.Drain(Now)){journal.Source=message;AcceptGridLine(message.Text,false);}}finally{journal.Source=null;freshGrid=false;}
 }
 public void ResetChatGeometry(){chatTracking.Clear();previous.Clear();uncertainFrames.Clear();}
 public void IncomingFrame(GridFrame frame){
  if(!frame.Trackable){chatTracking.Obscured(Now);return;}
  freshGrid=true;
  try{foreach(var message in chatTracking.Update(frame,Now)){
   if(ChatLogMerge.IsChannel(message.Text)){if(sample!=null&&Comparable(message.Text))sample.Add(message.Text);chatLogMerge.Screen(message,Now);}
   else{journal.Source=message;AcceptGridLine(message.Text);}
  }}finally{journal.Source=null;freshGrid=false;}
  EmitMerged();
 }
 public List<string> sample,sampleUnverified; public void Incoming(string grid,HashSet<string> damaged=null){freshGrid=true;try{HandleGrid(grid,damaged);}finally{freshGrid=false;}}
 void HandleGrid(string grid,HashSet<string> uncertain){
  var rows=AeProtocol.JoinRows(grid);
  if(rows.Count==0){
   if(emptyAt==DateTime.MinValue)emptyAt=DateTime.UtcNow;
   if((DateTime.UtcNow-emptyAt).TotalMilliseconds>2000)previous.Clear();
   return;
  }
  emptyAt=DateTime.MinValue;
  // Keep the accepted sequence across partially visible frames. A repeated
  // occurrence needs its own match. Prefer the earliest complete alignment.
  foreach(string key in Enumerable.ToArray(uncertainFrames.Keys))if(uncertain==null||!uncertain.Contains(key)||!rows.Contains(key))uncertainFrames.Remove(key);
  var damaged=new bool[rows.Count];
  for(int j=0;j<rows.Count;j++){
   string line=rows[j];
   var ae=AeProtocol.Read(line);
   if(ae!=null&&ae.Kind==AeEventKind.Incomplete||LocalAction.AdminIncomplete(line)){damaged[j]=true;continue;}
   string full=previous.AsEnumerable().Reverse().FirstOrDefault(p=>LostGlyphs(line,p));
   if(full!=null){rows[j]=full;damaged[j]=true;continue;}
   if(uncertain!=null&&uncertain.Contains(line)){int count;uncertainFrames.TryGetValue(line,out count);uncertainFrames[line]=++count;if(count<4)damaged[j]=true;}
  }
  var skip=CheckEchoes(rows,damaged);
  for(int j=0;j<skip.Length;j++)skip[j]|=damaged[j];
  if(previous.SequenceEqual(rows))return;
  int from=0;
  if(previous.Count>0){
   int[] scores=new int[rows.Count+1];
   int best=0;
   foreach(string prior in previous){
    int diag=0;
    for(int k=1;k<=rows.Count;k++){
     int old=scores[k];
     bool exact=prior==rows[k-1];
     bool clipped=k==1&&!exact&&rows[0].Length>=5&&prior.EndsWith(rows[0],StringComparison.Ordinal);
     int score=exact?diag+4:clipped?diag+1:0;
     scores[k]=Math.Max(score,Math.Max(old,scores[k-1]));
     if(score>best){best=score;from=k;}
     diag=old;
    }
   }
   if(rows.Count>1&&rows.All(r=>r==rows[0])&&previous.Last()==rows[0]&&!Guarded.IsMatch(rows[0])){
    int trailing=0;
    for(int i=previous.Count-1;i>=0&&previous[i]==rows[0];i--)trailing++;
    from=Math.Min(rows.Count,trailing);
   }
   if(from==0&&rows.Count<=previous.Count&&rows.All(r=>previous.Any(p=>p.Contains(r))))return;
  }
  if(from==rows.Count)return;
  for(int k=from;k<rows.Count;k++)if(!skip[k])previous.Add(rows[k]);
  if(previous.Count>48)previous.RemoveRange(0,previous.Count-48);
  for(int j=from;j<rows.Count;j++){
   if(skip[j])continue;
   AcceptGridLine(rows[j]);
  }
 }
 static bool Comparable(string line){return Regex.IsMatch(line,@"(?i)^(?:\[Система безопасности|\[ПЕЙДЖЕР|\[РП-ЧАТ|[\[(]L?OOC|>?\[РАЦИЯ)");}
 void AcceptGridLine(string line,bool audit=true){
   if(line=="◄|"||line=="|"||line=="▞")return;
   bool comparable=Regex.IsMatch(line,@"(?i)^(?:\[Система безопасности|\[ПЕЙДЖЕР|\[РП-ЧАТ|[\[(]L?OOC|>?\[РАЦИЯ)");
   if(audit&&sample!=null&&comparable)sample.Add(line);
   int before=journal.Version;
   if(Regex.IsMatch(line,@"(?i)^\[Система безопасности\]")){
    journal.Push(8,"","",Regex.Replace(line,@"(?i)^\[Система безопасности\]\s*",""));
    lastReports.Clear();Frame(false,line,"","");
   }else if(Regex.IsMatch(line,@"(?i)^\[ПЕЙДЖЕР")){

    var m=Regex.Match(line,@"(?i)^\[ПЕЙДЖЕР(?:\s+([^\]]+))?\]\s*(?:(.+?)\s+[-–—]\s+)?(.{1,60}?):\s+(.+)$");
    if(m.Success){string role=m.Groups[2].Success?m.Groups[2].Value:m.Groups[1].Value;Add(OwnRoleTracker.ChaosPager(m.Groups[1].Value,role)?chaosMessages:messages,role,m.Groups[3].Value,m.Groups[4].Value);}
    else journal.Push(4,"","",line);
   }else if(!line.StartsWith("[DarkRP]"))Social(line);
   if(before==journal.Version&&AeProtocol.Read(line)==null&&!line.StartsWith("[DarkRP]")&&!Regex.IsMatch(line,@"(?i)^(КС\s*:|\[?\d+\s*/|прочности)"))journal.Push(10,"","",line);
   if(audit&&sampleUnverified!=null&&(!comparable||journal.Version==before||journal.Rows.Last().Channel==10))
    sampleUnverified.Add((journal.Version==before?"Без категории":Archive.Names[journal.Rows.Last().Channel])+" | "+line);
}
}
class TerminalFonts {
 [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]static extern int AddFontResourceExW(string path,uint flags,IntPtr zero);
 static readonly System.Drawing.Text.PrivateFontCollection faces=new System.Drawing.Text.PrivateFontCollection();
 static TerminalFonts(){
  foreach(string n in new[]{"icons","plex","plexbold"}){
   string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Assets",n+".ttf");
   if(!File.Exists(path))continue;
   AddFontResourceExW(path,16,IntPtr.Zero);faces.AddFontFile(path);
  }
 }
 public static Font Load(string name,int size){
  var family=faces.Families.FirstOrDefault(x=>x.Name==name);
  if(family==null)return new Font("Segoe UI",size,GraphicsUnit.Pixel);
  return new Font(family,size,family.IsStyleAvailable(FontStyle.Regular)?FontStyle.Regular:FontStyle.Bold,GraphicsUnit.Pixel);
 }
}
class HistoryWindow:Form {
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]static extern IntPtr Cue(IntPtr h,int id,IntPtr w,string s);
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,IntPtr id);
 [DllImport("kernel32.dll")]static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")]static extern bool AttachThreadInput(uint a,uint b,bool enable);
 readonly Archive db; readonly IntPtr game;
 readonly Timer anim=new Timer{Interval=16};
 readonly TextBox query=new TextBox();
 readonly List<Archive.Item> rows=new List<Archive.Item>();
 readonly List<int> starts=new List<int>();
 readonly Dictionary<int,int> heights=new Dictionary<int,int>();
 readonly ContextMenuStrip popup=new ContextMenuStrip();
 readonly Font regular=new Font("Consolas",15,FontStyle.Regular,GraphicsUnit.Pixel);
 readonly Font bold=TerminalFonts.Load("IBM Plex Sans Condensed SemiBold",15);
 readonly Font small=new Font("Consolas",12,FontStyle.Regular,GraphicsUnit.Pixel);
 readonly Font title=new Font("Consolas",21,FontStyle.Bold,GraphicsUnit.Pixel);
 readonly Font mono=new Font("Consolas",13,FontStyle.Regular,GraphicsUnit.Pixel);
 static readonly Color mint=Color.FromArgb(92,198,255),ink=Color.FromArgb(217,235,252),dim=Color.FromArgb(137,178,211);
 static readonly Color[] tones={mint,ink,Color.Thistle,Color.Khaki,Color.FromArgb(140,193,205),Color.FromArgb(158,201,133),Color.LightSteelBlue,Color.DarkSalmon,Color.FromArgb(255,154,75),mint,dim,Color.FromArgb(241,164,103),Color.FromArgb(118,201,158)};
 int ch,version=-1,total,hover=-1,baseY,latest,downY=-1;double scroll,dest,indicator,slide;bool closing,returnGame=true;
 readonly System.Diagnostics.Stopwatch time=System.Diagnostics.Stopwatch.StartNew();
 long flash,last,closeAt,lastFocusAttempt=-1000;double outsideSince=-1;bool uArmed;
 int Nav {get{return Width<760?208:234;}}
 int Row {get{return Math.Max(24,Math.Min(42,(Height-144)/Archive.Names.Length));}}
 int View {get{return Height-153;}}
 int Limit {get{return Math.Max(0,total-View);}}
 int LeftX {get{return Nav+24;}}
 int WrapWidth {get{return Width-LeftX-40;}}
 const TextFormatFlags flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl;
 public HistoryWindow(Archive db,Rectangle area,IntPtr game){
  this.db=db;this.game=game;ch=db.Selected;
  AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  DoubleBuffered=true;TopMost=true;ShowInTaskbar=false;KeyPreview=true;Opacity=0;
  BackColor=Color.FromArgb(11,19,27);
  int w=Math.Min(950,area.Width-32),h=Math.Min(624,area.Height-24);
  baseY=area.Top+(area.Height-h)/2;
  Bounds=new Rectangle(area.Left+(area.Width-w)/2,baseY+14,w,h);
  using(var path=Cut(0,0,w,h,18))Region=new Region(path);
  query.BorderStyle=BorderStyle.None;query.BackColor=Color.FromArgb(10,33,57);query.ForeColor=ink;query.Font=regular;
  query.SetBounds(LeftX+34,Height-47,Math.Max(40,WrapWidth-70),24);
  query.MaxLength=160;query.TextChanged+=delegate{Rebuild(true);};
  query.GotFocus+=delegate{Invalidate();};query.LostFocus+=delegate{Invalidate();};
  query.TabStop=false;Controls.Add(query);
  query.HandleCreated+=delegate{Cue(query.Handle,0x1501,IntPtr.Zero,"Поиск по тексту, имени, должности или номеру SCP");};
  query.MouseWheel+=delegate(object o,MouseEventArgs e){Wheel(e.Delta);};
  indicator=ch*Row;Rebuild(true);
  anim.Tick+=delegate{Step();};
  Shown+=delegate{time.Restart();FocusHistory();anim.Start();};
 }
 void FocusHistory(){
  if(GetForegroundWindow()!=game)return;lastFocusAttempt=time.ElapsedMilliseconds;
  uint mine=GetCurrentThreadId(),other=GetWindowThreadProcessId(game,IntPtr.Zero);
  bool link=other!=0&&other!=mine&&AttachThreadInput(mine,other,true);
  try{SetForegroundWindow(Handle);BringToFront();Activate();if(!query.Focused){ActiveControl=null;Focus();}}finally{if(link)AttachThreadInput(mine,other,false);}

 }
 static GraphicsPath Round(int x,int y,int w,int h,int r){
  var p=new GraphicsPath();int d=r*2;
  p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
 }
 void Finish(){if(closing)return;closing=true;closeAt=time.ElapsedMilliseconds;query.Enabled=false;}
 protected override void OnFormClosed(FormClosedEventArgs e){
  anim.Stop();if(returnGame&&game!=IntPtr.Zero)SetForegroundWindow(game);base.OnFormClosed(e);
 }
 protected override void Dispose(bool disposing){
  if(disposing){icons.Dispose();measure.Dispose();navText.Dispose();if(chassis!=null)chassis.Dispose();anim.Dispose();popup.Dispose();regular.Dispose();bold.Dispose();small.Dispose();title.Dispose();mono.Dispose();}base.Dispose(disposing);
 }
 void Rebuild(bool reset){
  int oldTotal=total,oldLimit=Limit;bool follow=dest>=oldLimit-2;
  if(heights.Count>12000)heights.Clear();
  rows.Clear();starts.Clear();total=0;
  string q=query.Text.Trim();
  using(var metrics=Graphics.FromImage(measure))foreach(var item in db.Rows){
   if((ch!=0&&item.Channel!=ch)||(q.Length>0&&item.Index.IndexOf(q,StringComparison.OrdinalIgnoreCase)<0))continue;
   rows.Add(item);starts.Add(total);
   int h;
   if(!heights.TryGetValue(item.Id,out h)){
    h=(int)Math.Ceiling(metrics.MeasureString(item.Body,regular,WrapWidth-90,StringFormat.GenericTypographic).Height)+40;
    heights[item.Id]=h;
   }
   total+=h;
  }
  if(reset){
   dest=scroll=Math.Max(0,Limit-(q.Length==0?db.Position[ch]:0));latest=0;
  }else if(follow)dest=Limit;
  else if(total>oldTotal)latest+=rows.Count(x=>x.Id>version);
  dest=Math.Min(dest,Limit);scroll=Math.Min(scroll,Limit);
  if(version>=0&&db.Version!=version&&rows.Any(x=>x.Id>version))flash=time.ElapsedMilliseconds;
  version=db.Version;
  Invalidate();
 }
 void Step(){
  long t=time.ElapsedMilliseconds;
  double dt=Math.Min(64,t-last);last=t;
  if(!closing){
   if(GetAsyncKeyState(85)>=0)uArmed=true;
   var fg=GetForegroundWindow();bool own=fg==Handle||popup.Visible||fg!=IntPtr.Zero&&GetWindowThreadProcessId(fg,IntPtr.Zero)==GetCurrentThreadId(),playing=fg==game;
   if(own||playing)outsideSince=-1;else if(outsideSince<0)outsideSince=t;
   if(Gesture.FocusOutside(t,outsideSince,own,playing)){returnGame=false;Finish();}
   else if(playing&&t-lastFocusAttempt>180)FocusHistory();
  }
  double phase=closing?Math.Max(0,1-(t-closeAt)/145.0):Math.Min(1,t/230.0);
  if(closing&&phase<=0){Close();return;}
  double ease=1-Math.Pow(1-phase,3);
  Opacity=.80*ease;Top=baseY+(int)((1-ease)*14);
  if(version!=db.Version)Rebuild(false);
  double k=1-Math.Exp(-dt/66);
  scroll+=(dest-scroll)*k;indicator+=(ch*Row-indicator)*k;slide*=1-k;
  if(Math.Abs(scroll-dest)<.4)scroll=dest;
  if(query.Text.Length==0&&phase>.8){
   db.Position[ch]=Math.Max(0,Limit-(int)dest);
   if(scroll>=Limit-1){db.Seen(ch);latest=0;}
  }
  if(t<350||closing||t-flash<650||scroll!=dest||slide>.1||Math.Abs(indicator-ch*Row)>.1||t%50<18)Invalidate();
 }
 void Wheel(int delta){dest=Math.Max(0,Math.Min(Limit,dest-delta*1.04));}
 protected override void OnMouseWheel(MouseEventArgs e){Wheel(e.Delta);}
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  if(key==Keys.U&&!uArmed)return true;
  if(key==Keys.U&&(((long)msg.LParam & (1L<<30))!=0)&&!query.Focused)return true;
  if(key==Keys.Escape||key==Keys.U&&!query.Focused){Finish();return true;}
  if(key==(Keys.Control|Keys.F)){query.Focus();query.SelectAll();return true;}
  if(key==Keys.End||key==(Keys.Control|Keys.End)){dest=Limit;return true;}
  if(key==Keys.PageUp||key==Keys.PageDown){Wheel((key==Keys.PageUp?1:-1)*View);return true;}
  if(query.Focused&&key==Keys.Enter){ActiveControl=null;Focus();return true;}
  return base.ProcessCmdKey(ref msg,key);
 }
 int ItemAt(int y){
  int i=starts.BinarySearch(y-93+(int)scroll-Math.Max(0,View-total));return i>=0?i:~i-1;
 }
 protected override void OnMouseMove(MouseEventArgs e){
  hover=e.X<Nav&&e.Y>=78?(e.Y-78)/Row:-1;
  if(downY>=0)dest=scroll=Math.Max(0,Math.Min(Limit,(e.Y-93)*1.0/View*total-View/2));
  Invalidate();
 }
 protected override void OnMouseUp(MouseEventArgs e){downY=-1;Capture=false;}
 protected override void OnMouseDown(MouseEventArgs e){
  ActiveControl=null;Focus();
  if(e.X>=Width-56&&e.Y<60){Finish();return;}
  if(e.X<Nav&&e.Y>=78){
   int i=(e.Y-78)/Row;
   if(i<Archive.Names.Length&&ch!=i){ch=db.Selected=i;slide=10;Rebuild(true);}return;
  }
  if(e.X<Nav)return;
  if(e.Y>Height-60){if(e.X>Width-62)query.Clear();query.Focus();return;}
  if(e.Y<93)return;
  if(e.X>Width-26){Capture=true;downY=e.Y;OnMouseMove(e);return;}
  if(dest<Limit-2&&e.Y>Height-104&&e.X>=Width-242&&e.Button==MouseButtons.Left){dest=Limit;return;}
  int idx=ItemAt(e.Y);
  if(e.Button!=MouseButtons.Right||idx<0||idx>=rows.Count)return;
  var item=rows[idx];popup.Items.Clear();
  popup.Items.Add("Копировать текст",null,delegate{Copy(item.Body);});
  if(item.Who.Length>0)popup.Items.Add("Копировать имя",null,delegate{Copy(item.Who);});
  popup.Show(this,e.Location);
 }
 static void Copy(string s){try{Clipboard.SetText(s);}catch(ExternalException){}}
 void Txt(Graphics g,string s,Font f,Color c,int x,int y,int w,int h,bool right=false){
  if(w<=0)return;
  using(var brush=new SolidBrush(c))using(var fmt=new StringFormat(StringFormat.GenericTypographic)){
   fmt.FormatFlags=StringFormatFlags.NoWrap;
   fmt.Alignment=right?StringAlignment.Far:StringAlignment.Near;fmt.LineAlignment=StringAlignment.Center;fmt.Trimming=StringTrimming.EllipsisCharacter;
   g.DrawString(s,f,brush,new RectangleF(x,y,w,h),fmt);
  }
 }
 void Fill(Graphics g,Color c,int x,int y,int w,int h,int radius=0){
  using(var b=new SolidBrush(c)){
   if(radius==0)g.FillRectangle(b,x,y,w,h);
   else using(var p=Round(x,y,w,h,radius))g.FillPath(b,p);
  }
 }
 static GraphicsPath Cut(int x,int y,int w,int h,int d){
  var p=new GraphicsPath();
  p.AddPolygon(new[]{new Point(x+d,y),new Point(x+w-d,y),new Point(x+w,y+d),new Point(x+w,y+h-d),new Point(x+w-d,y+h),new Point(x+d,y+h),new Point(x,y+h-d),new Point(x,y+d)});
  return p;
 }
 readonly Color edge=Color.FromArgb(35,80,121),deep=Color.FromArgb(10,14,13);
 readonly Bitmap measure=new Bitmap(1,1);
 Bitmap chassis;
 readonly Font icons=TerminalFonts.Load("Font Awesome 6 Free Solid",15);
 readonly Font navText=TerminalFonts.Load("IBM Plex Sans Condensed SemiBold",16);
 static readonly string[] symbols={"\uf086","\uf4ad","\uf630","\uf57d","\uf815","\uf519","\uf0ac","\uf075","\uf3ed","\uf0f3","\uf141","\uf0e3","\uf815"};
 void Symbol(Graphics g,string code,Color color,int x,int y){
  using(var b=new SolidBrush(color))using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
   g.DrawString(code,icons,b,new RectangleF(x-13,y-13,26,26),fmt);
  }
 }
 static void Node(Graphics g,int x,int y,int r,Color color,bool active){
  var pts=new PointF[6];
  for(int i=0;i<6;i++)pts[i]=new PointF(x+r*(float)Math.Cos(i*Math.PI/3),y+r*(float)Math.Sin(i*Math.PI/3));
  using(var b=new SolidBrush(Color.FromArgb(6,23,39)))g.FillPolygon(b,pts);
  using(var p=new Pen(color,active?1.6f:1f))g.DrawPolygon(p,pts);
  if(active)using(var b=new SolidBrush(color))g.FillRectangle(b,x-2,y-2,4,4);
 }
 void Metal(){
  chassis=new Bitmap(Width,Height);
  using(var g=Graphics.FromImage(chassis)){
   g.Clear(Color.FromArgb(5,16,30));
   Fill(g,Color.FromArgb(8,26,45),0,0,Nav,Height);
   Fill(g,Color.FromArgb(10,32,55),Nav,0,Width-Nav,70);
   for(int y=74;y<Height-58;y+=4)Fill(g,Color.FromArgb(10,90,153,211),Nav,y,Width-Nav,1);
   Fill(g,edge,Nav-1,0,1,Height);
   Fill(g,edge,17,70,Nav-17,1);
   Fill(g,edge,17,Height-61,Nav-34,1);
   using(var p=Cut(1,1,Width-3,Height-3,18))using(var pen=new Pen(Color.FromArgb(55,137,202)))g.DrawPath(pen,p);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var pen=new Pen(Color.FromArgb(47,113,166),1.2f)){
    g.DrawLines(pen,new[]{new Point(45,55),new Point(45,64),new Point(22,87),new Point(22,Height-54),new Point(39,Height-37)});
    for(int i=0;i<Archive.Names.Length;i++){
     int y=78+i*Row+Row/2;
     g.DrawLine(pen,22,y,39,y);
     Node(g,22,y,4,Color.FromArgb(67,142,201),false);
    }
   }
   for(int j=0;j<3;j++)Fill(g,Color.FromArgb(72,144,195),Width-96+j*10,1,6,3);
  }
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  long t=time.ElapsedMilliseconds;
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  if(chassis==null)Metal();g.DrawImageUnscaled(chassis,0,0);
  var logo=g.Save();g.TranslateTransform(45,34);g.ScaleTransform(.42f,.42f);Hud.Mark(g,ink,mint,t/1000.0);g.Restore(logo);
  Txt(g,"Area 74",title,ink,79,10,Nav-83,29);Txt(g,"ФОНД SCP",mono,dim,80,39,Nav-86,18);
  int selected=78+(int)indicator,cy=selected+Row/2;
  using(var shape=Cut(39,selected+3,Nav-48,Row-6,7))
  using(var pen=new Pen(Color.FromArgb(68,173,248),1.1f))
  using(var brush=new LinearGradientBrush(new Rectangle(39,selected,Nav-48,Row),Color.FromArgb(22,78,126),Color.FromArgb(10,43,76),0f)){
   g.FillPath(brush,shape);g.DrawPath(pen,shape);
   g.DrawLine(pen,22,cy,39,cy);
  }
  Node(g,22,cy,7,mint,true);
  for(int i=0;i<Archive.Names.Length;i++){
   int y=78+i*Row;
   if(hover==i&&i!=ch)Fill(g,Color.FromArgb(14,46,74),40,y+3,Nav-50,Row-6);
   bool hit=Math.Abs(selected-y)<Row/2;
   Symbol(g,symbols[i],hit?mint:dim,56,y+Row/2);
   Txt(g,Archive.Names[i],navText,hit?Color.White:ink,74,y,Nav-(db.Unread[i]>0?111:88),Row);
   if(db.Unread[i]>0)Txt(g,db.Unread[i]>99?"99+":db.Unread[i].ToString(),mono,mint,Nav-42,y,25,Row,true);
  }
  Node(g,40,Height-36,4,mint,true);
  Txt(g,DateTime.Now.ToString("HH:mm:ss"),mono,dim,55,Height-47,98,22);
  Txt(g,"ЖУРНАЛ СВЯЗИ   /   "+ch.ToString("00"),mono,mint,LeftX,10,Width-LeftX-80,21);
  Txt(g,Archive.Names[ch].ToUpperInvariant(),title,ink,LeftX,30,Width-LeftX-145,31);
  if(Width>725)Txt(g,"ЗАПИСЕЙ  "+rows.Count.ToString("D3"),mono,dim,Width-225,22,145,26,true);
  Symbol(g,"\uf00d",ink,Width-33,35);
  using(var pen=new Pen(Color.FromArgb(54,143,214),1.4f)){
   g.DrawLines(pen,new[]{new Point(Nav-1,70),new Point(LeftX+145,70),new Point(LeftX+157,58),new Point(Width-54,58),new Point(Width-34,38)});
  }
  int beam=(int)((Width-LeftX-216)*((t%5300)/5300.0));
  using(var grad=new LinearGradientBrush(new Rectangle(LeftX+157+beam-76,57,78,3),Color.Transparent,mint,0f))
   g.FillRectangle(grad,LeftX+157+Math.Max(0,beam-76),57,Math.Min(76,beam),2);
  Node(g,Nav-1,70,4,mint,true);
  Node(g,LeftX+157,58,4,mint,false);
  var state=g.Save();
  g.SetClip(new Rectangle(Nav+2,93,Width-Nav-20,View));
  if(rows.Count==0){
   Txt(g,query.Text.Length>0?"Совпадений нет":"Здесь появятся сообщения",title,dim,LeftX+12,Height/2-26,WrapWidth-20,32);
  }
  int top=93+Math.Max(0,View-total)-(int)scroll;
  for(int i=Math.Max(0,ItemAt(93));i<rows.Count;i++){
   int y=top+starts[i];if(y>=93+View)break;
   var item=rows[i];int h=heights[item.Id];
   int x=LeftX+(int)slide;
   if(i==rows.Count-1&&t-flash<600&&flash>0)Fill(g,Color.FromArgb((int)(38*(1-(t-flash)/600.0)),mint),x-7,y,WrapWidth+14,h-3,0);
   var color=tones[item.Channel];
   Txt(g,item.Time.ToString("HH:mm:ss"),mono,dim,x,y+1,69,21);
   Fill(g,edge,x+74,y+12,1,h-19);
   Node(g,x+74,y+12,4,color,true);
   x+=90;
   string channel=Archive.Names[item.Channel].ToUpperInvariant();
   int cw=(int)Math.Ceiling(g.MeasureString(channel,bold,1000,StringFormat.GenericTypographic).Width)+4;
   Txt(g,channel,bold,color,x,y+1,cw,21);
   string meta=(item.Role.Length>0&&item.Role!=Archive.Names[item.Channel]&&item.Role!="речь"&&item.Role!="РП"?item.Role+"  ·  ":"")+item.Who;
   Txt(g,meta,bold,item.NameColor.IsEmpty?ink:MessageColors.Display(item.NameColor),x+cw+9,y+1,WrapWidth-cw-99,21);

   var bodyRect=new RectangleF(x,y+22,WrapWidth-90,h-30);
   using(var pen=new SolidBrush(ink))g.DrawString(item.Body,regular,pen,bodyRect,StringFormat.GenericTypographic);
   MessageColors.PaintBody(g,item.Body,regular,bodyRect,StringFormat.GenericTypographic,item.BodyColors);
   Fill(g,Color.FromArgb(22,49,78),x,y+h-7,WrapWidth-90,1);
  }
  g.Restore(state);
  if(Limit>0){
   int thumb=Math.Max(20,View*View/total);
   Fill(g,Color.FromArgb(32,66,100),Width-19,93,3,View);
   Fill(g,mint,Width-19,93+(int)(scroll*(View-thumb)/Limit),3,thumb);
  }
  if(dest<Limit-2){
   Fill(g,Color.FromArgb(19,65,112),Width-242,Height-101,202,32,0);
   Txt(g,latest==0?"↓  К последним":"↓  Новых сообщений  "+latest,bold,mint,Width-223,Height-101,175,32);
  }
  Fill(g,query.BackColor,LeftX,Height-55,WrapWidth,37,0);
  Fill(g,query.Focused?mint:edge,LeftX,Height-19,WrapWidth,1);
  Symbol(g,"\uf002",dim,LeftX+17,Height-37);
  if(query.Text.Length>0)Symbol(g,"\uf00d",dim,Width-54,Height-36);
 }
}


class DemoAudit {
 public static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Area74","Checks");
 
 static readonly string[] Tags={"[Система безопасности]","[ПЕЙДЖЕР","[РП-ЧАТ]","(OOC)","(LOOC)","[LOOC]",">[РАЦИЯ]<","[РАЦИЯ]"};
 static readonly byte[][] Patterns=Enumerable.ToArray(Tags.Select(t=>Encoding.UTF8.GetBytes(t)));
 static int Byte(byte[] b,int p){return (b[p>>3]|b[(p>>3)+1]<<8)>>(p&7)&255;}
 static string Part(byte[] b,ref int p,int end){
  var data=new List<byte>();
  while(p+8<=end&&data.Count<1500){
   int v=Byte(b,p);p+=8;
   if(v==0){try{return new UTF8Encoding(false,true).GetString(data.ToArray()).Trim();}catch(DecoderFallbackException){return null;}}
   if(v<32)return null;
   data.Add((byte)v);
  }
  return null;
 }
 public static List<string> Extract(FileStream f){
  var lines=new List<string>();
  const int block=1048576;
  byte[] b=new byte[block+4097];
  while(f.Position<f.Length){
   long pos=f.Position;
   int size=(int)Math.Min(block+4096,f.Length-pos);
   
   int n=0;
   while(n<size){int r=f.Read(b,n,size-n);if(r==0)throw new EndOfStreamException();n+=r;}
   b[n]=0;
   for(int i=0;i<Math.Min(block,n-2);i++){
    int word=b[i]|b[i+1]<<8|b[i+2]<<16;
    for(int s=0;s<8;s++,word>>=1){
     int c=word&255;if(c!=91&&c!=40&&c!=62)continue;
     int p=i*8+s;
     if(c==91&&p>=8&&Byte(b,p-8)==62)continue;
     for(int k=0;k<Tags.Length;k++){
      var tag=Patterns[k];
      if(c!=tag[0]||((word>>8)&255)!=tag[1]||p+tag.Length*8>n*8)continue;
      int j=2;while(j<tag.Length&&Byte(b,p+8*j)==tag[j])j++;
      if(j<tag.Length)continue;
      string head=Part(b,ref p,n*8);
      if(string.IsNullOrEmpty(head))break;
      if(k!=0){
       p+=37;
       string body=Part(b,ref p,n*8);
       if(string.IsNullOrEmpty(body))break;
       head=head.TrimEnd(':')+": "+body;
      }
      lines.Add(head);break;
     }
    }
   }
   f.Position=pos+Math.Min(block,n);
  }
  return lines;
 }
 static string Key(string x){return Regex.Replace(x,@"\s+","");}
 public static string Report(List<string> demo,List<string> screen){
  var log=new StringBuilder();
  int match=0;
  var remaining=new List<string>(screen);
  foreach(string line in demo){
   string key=Key(line);
   int i=remaining.FindIndex(t=>Key(t)==key);
   if(i>=0){match++;remaining.RemoveAt(i);continue;}
   log.AppendLine("ДЕМО без точного совпадения | "+line);
  }
  foreach(var x in remaining)log.AppendLine("HUD без подтверждения | "+x);
  return "Демо: "+demo.Count+"   HUD: "+screen.Count+"   Совпало: "+match+"\r\n"+
   "Сверяются только распознаваемые в демо каналы: безопасность, пейджер, глобальный РП, OOC, LOOC и рация. Пробелы игнорируются. Возможны неполные данные демо и расхождения на границах записи.\r\n"+
   (demo.Count==0?"Нет контрольных сообщений. Точность не определена.\r\n":"")+log.ToString();
 }
 public static bool Finished(FileStream f){
  if(f.Length<1076)return false;
  var reader=new BinaryReader(f);f.Position=0;
  if(Encoding.ASCII.GetString(reader.ReadBytes(8))!="GMODEMO\0")return false;
  f.Position=1056;
  return reader.ReadSingle()>0&&reader.ReadInt32()>0;
 }
 public static void Check(string file,List<string> screen,List<string> observed){
  string name=Path.GetFileNameWithoutExtension(file);
  if(!Regex.IsMatch(name,@"^area74check[a-f0-9]{32}$")||Path.GetExtension(file)!=".dem")throw new InvalidDataException();
  Directory.CreateDirectory(Folder);
  var output=Path.Combine(Folder,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+name.Substring(11,6)+".txt");
  using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None)){
   if(!Finished(f))throw new InvalidDataException();
   f.Position=1072;
   var result=Report(Extract(f),screen);
   result+="\r\nДополнительные строки HUD (без автоматической сверки с демо): "+observed.Count+"\r\n"+string.Join("\r\n",observed);
   File.WriteAllText(output,result,Encoding.UTF8);
  }
  File.Delete(file);
 }
}
partial class Controller {
 bool auditBusy,auditKey;
 string recording;
 uint recorder;
 readonly ToolStripMenuItem checkButton=new ToolStripMenuItem("Начать запись проверки   Ctrl+Shift+F8");
 bool ReadyDemo(){
  try{using(var f=new FileStream(recording,FileMode.Open,FileAccess.Read,FileShare.None))return DemoAudit.Finished(f);}
  catch(Exception){return false;}
 }
 async Task CommandDemo(IntPtr h,string root,string cmd){
  string path=Path.Combine(root,"cfg","area74_send.cfg");
  if(!Regex.IsMatch(File.ReadAllText(path),@"\Aecho AREA74_(?:TEST_[0-9]+|IDLE|CHECK_[a-f0-9]+)\s*\z"))throw new IOException("F11 занят");
  string log=Path.Combine(root,"console.log");
  string token="AREA74_CHECK_"+Guid.NewGuid().ToString("N");
  string payload="echo "+token+"\r\n";
  try{
   File.WriteAllText(path,payload,Encoding.ASCII);
   if(!await GameChat.Trigger(h)||!await WaitLog(log,token)||File.ReadAllText(path)!=payload)throw new IOException("Проверь бинд F11");
   payload=cmd+"\r\n";
   File.WriteAllText(path,payload,Encoding.ASCII);
   if(!await GameChat.Trigger(h))throw new IOException("Вернись в игру");
   await Task.Delay(400);
  }finally{if(File.ReadAllText(path)==payload)File.WriteAllText(path,"echo AREA74_IDLE\r\n",Encoding.ASCII);}
 }
 async void Audit(bool start){
  if(auditBusy||composing||closing)return;
  auditBusy=true;checkButton.Enabled=false;
  try{
   await WaitPosition();
   var h=target;uint id=pid;
   if(start){
    if(paused||!Known(h,id))throw new IOException("Нужны активная игра и чтение чата");
    if(GetForegroundWindow()!=h)SetForegroundWindow(h);
    await Task.Delay(350);
    string root;
    using(var proc=System.Diagnostics.Process.GetProcessById((int)id))
     root=Path.Combine(Path.GetDirectoryName(proc.MainModule.FileName),"garrysmod");
    string name="area74check"+Guid.NewGuid().ToString("N");
    string file=Path.Combine(root,name+".dem");
    if(File.Exists(file))throw new IOException();
    hud.sample=new List<string>();hud.sampleUnverified=new List<string>();
    await CommandDemo(h,root,"record "+name);
    for(int i=0;i<60&&!File.Exists(file);i++)await Task.Delay(100);
    if(!File.Exists(file))throw new IOException("Демо не появилось. Проверь консоль и активную запись.");
    recording=file;recorder=id;hud.AuditRecording=true;hud.Invalidate();
    checkButton.Text="Завершить проверку   Ctrl+Shift+F8";
    tray.ShowBalloonTip(2000,"Area 74","Запись проверки началась",ToolTipIcon.Info);
   }else{
    if(!ReadyDemo()){
     if(!Known(h,id)||id!=recorder)throw new IOException("Запись прервана");
     if(GetForegroundWindow()!=h)SetForegroundWindow(h);
     await Task.Delay(300);
     if(!ReadyDemo()){if(!File.Exists(recording))throw new IOException("Файл записи не найден");await CommandDemo(h,Path.GetDirectoryName(recording),"stop");}
     for(int i=0;i<70&&!ReadyDemo();i++)await Task.Delay(100);
     if(!ReadyDemo())throw new IOException("Нет подтверждения остановки. Введи stop в игре и повтори проверку через трей.");
    }
    var rows=hud.sample;var observed=hud.sampleUnverified;hud.sample=null;hud.sampleUnverified=null;
    string file=recording;recording=null;hud.AuditRecording=false;hud.Invalidate();
    checkButton.Text="Сверка…";
    await Task.Run(()=>DemoAudit.Check(file,rows,observed));
    tray.ShowBalloonTip(3500,"Area 74","Отчёт сохранён. Демо удалено.",ToolTipIcon.Info);
   }
  }catch(Exception e){Warn("Проверка: "+e.Message);}
  finally{
   if(recording==null){hud.sample=null;hud.sampleUnverified=null;checkButton.Text="Начать запись проверки   Ctrl+Shift+F8";}
   checkButton.Enabled=true;auditBusy=false;
  }
 }
}




sealed class PositionSample {
 public readonly double X,Y,Z,Pitch,Yaw,Roll;
 public readonly DateTime At;
 public PositionSample(double[] values):this(values,DateTime.UtcNow){}
 public PositionSample(double[] values,DateTime at){
  X=values[0];Y=values[1];Z=values[2];Pitch=values[3];Yaw=values[4];Roll=values[5];At=at;
 }
 static double AngleDifference(double from,double to){return ((to-from+540)%360+360)%360-180;}
 public static PositionSample DisplayPose(PositionSample previous,PositionSample next,DateTime time){
  if(previous==null||next==null)return next;
  double interval=(next.At-previous.At).TotalMilliseconds;
  double dx=next.X-previous.X,dy=next.Y-previous.Y,dz=next.Z-previous.Z;
  if(interval<8||interval>200||dx*dx+dy*dy+dz*dz>512*512)return next;
  double t=Math.Max(0,Math.Min(1+Math.Min(.35,12/interval),(time-previous.At).TotalMilliseconds/interval-10/interval));
  return new PositionSample(new[]{previous.X+dx*t,previous.Y+dy*t,previous.Z+dz*t,
   previous.Pitch+AngleDifference(previous.Pitch,next.Pitch)*t,
   previous.Yaw+AngleDifference(previous.Yaw,next.Yaw)*t,
   previous.Roll+AngleDifference(previous.Roll,next.Roll)*t},time);
 }
 public bool SameView(PositionSample other){
  return other!=null&&Math.Abs(X-other.X)<.02&&Math.Abs(Y-other.Y)<.02&&Math.Abs(Z-other.Z)<.02
   &&Math.Abs(AngleDifference(Pitch,other.Pitch))<.003&&Math.Abs(AngleDifference(Yaw,other.Yaw))<.003&&Math.Abs(AngleDifference(Roll,other.Roll))<.003;
 }
 public static PositionSample Parse(string text){
  const string number=@"(-?\d+(?:\.\d+)?)";
  var match=Regex.Match(text,@"\bsetpos\s+"+number+@"\s+"+number+@"\s+"+number+@";\s*setang\s+"+number+@"\s+"+number+@"\s+"+number);
  if(!match.Success)return null;
  var values=new double[6];
  for(int i=0;i<6;i++)if(!double.TryParse(match.Groups[i+1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out values[i]))return null;
  return new PositionSample(values);
 }
 public bool InChamber{
  get{
   return InBox(-768,10400,-3552,7344,16312,1536)
    ||InBox(760,9912,-2208,5808,10400,1536)
    ||InBox(-768,9632,-1517,-320,10400,420)
    ||InBox(6880,9632,-1517,7344,10400,420)
    ||InBox(-768,9912,-1517,760,10400,420)
    ||InBox(5808,9912,-1517,7344,10400,420);
  }
 }
 public bool NearLift{
  get{
   if(Z< -1517||Z>420)return false;
   double dy=Y-10139;
   double left=X+653,right=X-7219;
   return left*left+dy*dy<=400*400||right*right+dy*dy<=400*400;
  }
 }
 bool InBox(double minX,double minY,double minZ,double maxX,double maxY,double maxZ){
  return X>=minX&&X<=maxX&&Y>=minY&&Y<=maxY&&Z>=minZ&&Z<=maxZ;
 }
 public PointF? Project(double x,double y,double z,Size size,double fov){
  double radians=Math.PI/180;
  double sp=Math.Sin(Pitch*radians),cp=Math.Cos(Pitch*radians);
  double sy=Math.Sin(Yaw*radians),cy=Math.Cos(Yaw*radians);
  double sr=Math.Sin(Roll*radians),cr=Math.Cos(Roll*radians);
  double dx=x-X,dy=y-Y,dz=z-Z;
  double forward=dx*cp*cy+dy*cp*sy-dz*sp;
  if(forward<=1)return null;
  double right=dx*(-sr*sp*cy+cr*sy)+dy*(-sr*sp*sy-cr*cy)-dz*sr*cp;
  double up=dx*(cr*sp*cy+sr*sy)+dy*(cr*sp*sy-sr*cy)+dz*cr*cp;
  double focal=size.Height*(4.0/3)*.5/Math.Tan(fov*radians*.5);
  double sx=size.Width*.5+right*focal/forward,screenY=size.Height*.5-up*focal/forward;
  if(sx<0||sx>=size.Width||screenY<0||screenY>=size.Height)return null;
  return new PointF((float)sx,(float)screenY);
 }
}
sealed class FrameClock:IDisposable {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern IntPtr CreateWaitableTimerEx(IntPtr attributes,string name,uint flags,uint access);
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr callback,IntPtr state,bool resume);
 [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
 readonly System.Threading.AutoResetEvent wake=new System.Threading.AutoResetEvent(false);
 readonly System.Threading.Thread thread;
 readonly Control owner;
 readonly Action frame;
 volatile bool disposed;
 volatile int milliHz;
 int pending;
 public FrameClock(Control owner,Action frame){
  this.owner=owner;this.frame=frame;
  thread=new System.Threading.Thread(Run){IsBackground=true,Name="Area74 marker frame clock"};
  thread.Start();
 }
 public void SetRate(double fps){
  if(disposed)return;
  int value=(int)Math.Round(Math.Min(1000,Math.Max(0,fps))*1000);
  if(milliHz==value)return;
  milliHz=value;wake.Set();
 }
 void Queue(){
  if(disposed||System.Threading.Interlocked.Exchange(ref pending,1)!=0)return;
  try{
   owner.BeginInvoke((MethodInvoker)delegate{
    try{if(!disposed&&milliHz>0&&owner.Visible)frame();}
    finally{System.Threading.Interlocked.Exchange(ref pending,0);}
   });
  }catch(InvalidOperationException){System.Threading.Interlocked.Exchange(ref pending,0);}
 }
 void Run(){
  IntPtr timer=IntPtr.Zero;
  try{timer=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);}catch(EntryPointNotFoundException){}
  try{
   var stopwatch=System.Diagnostics.Stopwatch.StartNew();
   double frequency=System.Diagnostics.Stopwatch.Frequency;
   int lastRate=0;double next=0;
   while(!disposed){
    int rate=milliHz;
    if(rate<=0){lastRate=0;wake.WaitOne();continue;}
    double period=frequency*1000/rate,now=stopwatch.ElapsedTicks;
    if(rate!=lastRate){next=now;lastRate=rate;}
    if(now>=next){
     Queue();next+=period;
     if(next<=now)next=now+period;
     continue;
    }
    double remaining=next-now;
    long due=-Math.Max(1,(long)(remaining*10000000/frequency));
    if(timer!=IntPtr.Zero&&SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false))
     WaitForSingleObject(timer,1000);
    else wake.WaitOne(Math.Max(1,(int)Math.Ceiling(remaining*1000/frequency)));
   }
  }finally{if(timer!=IntPtr.Zero)CloseHandle(timer);}
 }
 public void Dispose(){
  if(disposed)return;disposed=true;wake.Set();
  if(thread.Join(1100))wake.Dispose();
 }
}

sealed class DockOverlay:Form {
 static readonly double[][] docks={
 new double[]{-573.0,14712.0,-1363.0},
 new double[]{-573.0,13848.0,134.0},
 new double[]{-573.0,13847.0,-864.0},
 new double[]{-573.0,12983.0,-1363.0},
 new double[]{-573.0,12118.0,134.0},
 new double[]{-573.0,11254.0,-1363.0},
 new double[]{-573.0,12118.0,-864.0},
 new double[]{7139.0,13847.0,134.0},
 new double[]{7139.0,13848.0,-864.0},
 new double[]{7139.0,12983.0,-1363.0},
 new double[]{7139.0,12118.0,134.0},
 new double[]{7139.0,11254.0,-1363.0},
 new double[]{7139.0,12119.0,-864.0},
 new double[]{7139.0,14712.0,-1363.0}
 };
 PositionSample sample,previous,display;
 Dictionary<int,Entry> damaged=new Dictionary<int,Entry>();
 long spinFrame=-1;
 public static int FloorForSegment(int number){
  if(number<1||number>docks.Length)return 0;
  double z=docks[number-1][2];
  return z<-1100?1:z<0?2:3;
 }
 static Color Condition(Entry e){
  double ratio=(double)e.Hp/e.Max;
  return ratio<=.30?Color.FromArgb(255,83,77):ratio<.70?Color.FromArgb(255,183,74):Color.FromArgb(73,228,198);
 }
 double fov=90,renderFps=60,lastFpsLimit=-1,freshness=800;
 readonly FrameClock frameClock;
 DateTime renderReportAt=DateTime.UtcNow;
 int renderCallbacks,paintFrames;
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern bool EnumDisplaySettings(string device,int mode,ref DisplayMode info);
 [StructLayout(LayoutKind.Explicit,Size=220)]
 struct DisplayMode{
  [FieldOffset(68)]public ushort size;
  [FieldOffset(184)]public uint frequency;
 }
 public static double MonitorRefresh(Rectangle area){
  var mode=new DisplayMode{size=220};
  if(EnumDisplaySettings(Screen.FromRectangle(area).DeviceName,-1,ref mode)&&mode.frequency>=20&&mode.frequency<=1000)return mode.frequency;
  return 60;
 }
 public DockOverlay(){
  AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
  StartPosition=FormStartPosition.Manual;DoubleBuffered=true;TopMost=true;
  BackColor=TransparencyKey=Color.FromArgb(1,2,3);
  frameClock=new FrameClock(this,delegate{RenderFrame(false);});
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{
  get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80000|0x20|0x80;return p;}
 }
 protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);}
 protected override void OnVisibleChanged(EventArgs e){
  base.OnVisibleChanged(e);
  if(!Visible&&frameClock!=null){frameClock.SetRate(0);sample=previous=display=null;}
 }
 protected override void Dispose(bool disposing){
  if(disposing&&frameClock!=null)frameClock.Dispose();
  base.Dispose(disposing);
 }
 void InvalidateMarkers(PositionSample pose){
  if(pose==null)return;
  float radius=Math.Max(16,Math.Min(27,Height/58f))+7;
  foreach(int number in damaged.Keys){
   var dock=docks[number-1];
   var projected=pose.Project(dock[0],dock[1],dock[2],ClientSize,fov);
   if(!projected.HasValue)continue;
   PointF q=projected.Value;
   Invalidate(Rectangle.Ceiling(new RectangleF(q.X-radius,q.Y-radius,2*radius,2*radius)));
  }
 }
 public void Sync(Rectangle area,PositionSample next,double currentFov,double fpsLimit,bool smooth,double maxAge,IEnumerable<Entry> entries){
  DateTime now=DateTime.UtcNow;freshness=maxAge;
  var current=entries.Where(e=>!e.Pending&&e.Segment>=1&&e.Segment<=14&&e.Max>0&&e.Hp<e.Max).ToDictionary(e=>e.Segment);
  bool changedHealth=current.Count!=damaged.Count||current.Any(p=>!damaged.ContainsKey(p.Key)||damaged[p.Key].Hp!=p.Value.Hp||damaged[p.Key].Max!=p.Value.Max);
  if(changedHealth)damaged=current;
  if(damaged.Count==0||next==null||!next.InChamber||(now-next.At).TotalMilliseconds>freshness){
   if(Visible)Hide();
   sample=previous=display=null;frameClock.SetRate(0);return;
  }
  bool full=changedHealth||!Visible||Bounds!=area||fov!=currentFov;
  bool changed=sample!=next;
  if(changed){previous=sample;sample=next;}
  if(full)previous=null;
  double oldRate=renderFps;
  if(!smooth)renderFps=0;
  else if(fpsLimit>0)renderFps=fpsLimit;
  else if(full||lastFpsLimit!=fpsLimit||oldRate==0)renderFps=MonitorRefresh(area);
  lastFpsLimit=fpsLimit;
  fov=currentFov;
  if(Bounds!=area)Bounds=area;
  if(!Visible){renderReportAt=now;renderCallbacks=paintFrames=0;Show();}
  if(full||oldRate!=renderFps)RenderFrame(true);
  else if(!smooth&&changed)RenderFrame(false);
  frameClock.SetRate(renderFps);
 }
 void RenderFrame(bool full){
  if(sample==null||!Visible)return;
  DateTime now=DateTime.UtcNow;
  if((now-sample.At).TotalMilliseconds>freshness){Hide();return;}
  renderCallbacks++;
  if((now-renderReportAt).TotalSeconds>=5){
   double elapsed=(now-renderReportAt).TotalSeconds;
   try{
    string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74HUD");
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir,"dock-render-status.txt"),
     string.Format(System.Globalization.CultureInfo.InvariantCulture,
      "{0:o} Target {1:F2} Hz | UI {2:F2} Hz | actual paints {3:F2} Hz",now,renderFps,renderCallbacks/elapsed,paintFrames/elapsed));
   }catch(IOException){}catch(UnauthorizedAccessException){}
   renderReportAt=now;renderCallbacks=paintFrames=0;
  }
  var pose=renderFps<=0?sample:PositionSample.DisplayPose(previous,sample,now);
  long spin=renderFps>0?now.Ticks/(TimeSpan.TicksPerMillisecond*33):0;
  bool animate=spin!=spinFrame;
  spinFrame=spin;
  if(display!=null&&pose.NearLift!=display.NearLift)full=true;
  if(!full&&!animate&&pose.SameView(display))return;
  if(!full)InvalidateMarkers(display);
  display=pose;
  if(full)Invalidate();else InvalidateMarkers(display);
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);
  if(display==null)return;
  paintFrames++;
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  float radius=Math.Max(16,Math.Min(27,Height/58f));
  double angle=renderFps>0?(DateTime.UtcNow.TimeOfDay.TotalSeconds*54)%360:30;
  using(var fill=new SolidBrush(Color.FromArgb(13,25,32)))
  using(var outer=new Pen(Color.FromArgb(4,10,14),5))
  using(var font=new Font("Segoe UI",radius,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
   foreach(var pair in damaged.OrderByDescending(x=>x.Value.Hp/(double)x.Value.Max)){
    int number=pair.Key;Entry entry=pair.Value;
    var d=docks[number-1];var point=display.Project(d[0],d[1],d[2],ClientSize,fov);
    if(!point.HasValue)continue;
    var q=point.Value;
    var box=new RectangleF(q.X-radius,q.Y-radius,2*radius,2*radius);
    PointF[] inner=Hex(q,radius-3,30),rim=Hex(q,radius+2,angle);
    Color color=Condition(entry);
    using(var pen=new Pen(color,2)){
     g.FillPolygon(fill,inner);g.DrawPolygon(outer,rim);g.DrawPolygon(pen,rim);
     using(var thin=new Pen(Color.FromArgb(90,color),1))g.DrawPolygon(thin,inner);
     g.DrawString(number.ToString(),font,Brushes.White,box,format);
    }
   }
  }
  if(display.NearLift)PaintLiftHint(g);
 }
 static PointF[] Hex(PointF center,float radius,double rotation){
  var points=new PointF[6];
  for(int i=0;i<6;i++){
   double a=(rotation+i*60)*Math.PI/180;
   points[i]=new PointF(center.X+(float)Math.Cos(a)*radius,center.Y+(float)Math.Sin(a)*radius);
  }
  return points;
 }
 void PaintLiftHint(Graphics g){
  var levels=Enumerable.ToArray(damaged.Values.GroupBy(e=>FloorForSegment(e.Segment)).OrderBy(group=>group.Min(e=>(double)e.Hp/e.Max)));
  if(levels.Length==0)return;
  float scale=Math.Max(.75f,Math.Min(1.25f,Height/1080f));
  float width=344*scale,height=(40+36*levels.Length)*scale,x=(Width-width)/2,y=Height*.15f;
  var polygon=new[]{new PointF(x+12*scale,y),new PointF(x+width-12*scale,y),new PointF(x+width,y+12*scale),new PointF(x+width,y+height-12*scale),new PointF(x+width-12*scale,y+height),new PointF(x+12*scale,y+height),new PointF(x,y+height-12*scale),new PointF(x,y+12*scale)};
  using(var background=new SolidBrush(Color.FromArgb(11,24,31)))
  using(var border=new Pen(Color.FromArgb(62,157,173),1.5f*scale))
  using(var title=new Font("Segoe UI",14*scale,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var text=new Font("Segoe UI",13*scale,FontStyle.Regular,GraphicsUnit.Pixel)){
   g.FillPolygon(background,polygon);g.DrawPolygon(border,polygon);
   using(var ink=new SolidBrush(Color.FromArgb(107,224,233)))g.DrawString("ЛИФТ  /  SCP-106",title,ink,x+16*scale,y+10*scale);
   for(int i=0;i<levels.Length;i++){
    var level=levels[i];var worst=level.OrderBy(e=>(double)e.Hp/e.Max).First();
    float top=y+(37+36*i)*scale;
    using(var ink=new SolidBrush(Condition(worst))){
     g.FillRectangle(ink,x+13*scale,top+2*scale,3*scale,27*scale);
     g.DrawString("ЭТАЖ "+level.Key+"  ·  SUBLVL 1",title,ink,x+23*scale,top);
    }
    string numbers=string.Join(", ",level.OrderBy(e=>e.Segment).Select(e=>e.Segment.ToString()));
    g.DrawString("Сегменты "+numbers,text,Brushes.White,x+23*scale,top+17*scale);
   }
  }
 }
}
partial class Controller {
 readonly DockOverlay dockOverlay=new DockOverlay();
 readonly Timer positionFastTick=new Timer{Interval=16};
 int positionTier,positionSuccesses;
 readonly int[] positionPeriods={32,42,65,100};
 readonly int[] positionHolds={16,22,32,55};
 readonly ToolStripMenuItem dockTest=new ToolStripMenuItem("SCP-106 · навигация"){CheckOnClick=true,Checked=true};
 PositionSample playerPosition;
 bool positionBusy;
 DateTime nextPosition,positionMapCheck;
 uint positionPid;
 string positionRoot;
 string positionFile,positionPayload,positionOriginal;
 bool positionMap;
 double positionFov=90,positionFps=60;
 bool positionFpsFromGame;
 static string PositionTail(string path,int bytes){
  using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   stream.Position=Math.Max(0,stream.Length-bytes);
   using(var reader=new StreamReader(stream))return reader.ReadToEnd();
  }
 }
 void RestorePositionConfig(){
  try{
   if(positionFile!=null&&positionPayload!=null&&File.Exists(positionFile)&&File.ReadAllText(positionFile)==positionPayload)
    File.WriteAllText(positionFile,positionOriginal,Encoding.ASCII);
  }catch(IOException){}catch(UnauthorizedAccessException){}
  positionFile=null;positionPayload=null;positionOriginal=null;
 }
 async Task WaitPosition(){
  while((positionBusy||identityBusy)&&!closing)await Task.Delay(20);
 }
 void HideDocks(){positionFastTick.Stop();if(dockOverlay.Visible)dockOverlay.Hide();}
 async void PollPosition(IntPtr window,uint id){
  if(positionBusy||identityBusy||layoutBusy||closing||!dockTest.Checked||composing||auditBusy||terminal!=null||GetForegroundWindow()!=window)return;
  var now=DateTime.UtcNow;
  bool inside=playerPosition!=null&&playerPosition.InChamber&&(now-playerPosition.At).TotalMilliseconds<FreshPositionMilliseconds()&&HasDamagedSegments();
  int rate=frequencies.PositionRate(inside);
  if(rate==0&&!positionOnce)return;
  positionBusy=true;positionOnce=false;
  bool fastRate=rate>4;
  double interval=rate==0?1000:Math.Max(1000.0/rate,positionPeriods[positionTier]);
  nextPosition=now.AddMilliseconds(interval);
  int hold=fastRate?positionHolds[positionTier]:75;
  bool sent=false,gotPosition=false;
  try{
   if(positionPid!=id||positionRoot==null){
    playerPosition=null;positionMap=false;positionMapCheck=DateTime.MinValue;positionFpsFromGame=false;
    using(var proc=System.Diagnostics.Process.GetProcessById((int)id))
     positionRoot=Path.Combine(Path.GetDirectoryName(proc.MainModule.FileName),"garrysmod");
    positionPid=id;
   }
   string log=Path.Combine(positionRoot,"console.log");
   bool readFps=now>=positionMapCheck;
   if(readFps){
    positionMapCheck=now.AddSeconds(5);
    var matches=Regex.Matches(PositionTail(log,2*1024*1024),@"(?im)^Map:\s*([^\s]+)");
    if(matches.Count!=0)positionMap=matches[matches.Count-1].Groups[1].Value.Equals("rp_arcarea74_v4et",StringComparison.OrdinalIgnoreCase);
    string config=Path.Combine(positionRoot,"cfg","config.cfg");
    string settings=File.ReadAllText(config);
    var f=Regex.Match(settings,@"(?im)^fov_desired\s+""?([\d.]+)");
    double parsed;
    var limit=Regex.Match(settings,@"(?im)^fps_max\s+""?([\d.]+)");
    if(!positionFpsFromGame&&limit.Success&&double.TryParse(limit.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out parsed)&&parsed>=0&&parsed<=1000)positionFps=parsed;
    if(f.Success&&double.TryParse(f.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out parsed)&&parsed>=45&&parsed<=130)positionFov=parsed;
   }
   if(!positionMap){playerPosition=null;return;}
   string file=Path.Combine(positionRoot,"cfg","area74_send.cfg");
   string original=File.ReadAllText(file);
   if(!Regex.IsMatch(original,@"\Aecho AREA74_(?:TEST_[0-9]+|IDLE|CHECK_[a-f0-9]+)\s*\z"))return;
   var token="AREA74_POS_"+Guid.NewGuid().ToString("N");
   var payload="echo "+token+"_BEGIN\r\ngetpos\r\n"+(readFps?"fps_max\r\n":"")+"echo "+token+"_END\r\n";
   positionFile=file;positionPayload=payload;positionOriginal=original;
   File.WriteAllText(file,payload,Encoding.ASCII);
   if(!await GameChat.Trigger(window,hold))return;
   sent=true;
   DateTime replyDeadline=DateTime.UtcNow.AddMilliseconds(fastRate?105:240);
   while(DateTime.UtcNow<replyDeadline){
    if(closing||!Known(window,id)||GetForegroundWindow()!=window)break;
    string tail=PositionTail(log,8192);
    int end=tail.LastIndexOf(token+"_END",StringComparison.Ordinal);
    if(end>=0){
     int begin=tail.LastIndexOf(token+"_BEGIN",end,StringComparison.Ordinal);
     if(begin>=0){
      string response=tail.Substring(begin,end-begin);
      var parsed=PositionSample.Parse(response);
      if(readFps){
       var limit=Regex.Match(response,@"(?im)^""?fps_max""?\s*=\s*""?([\d.]+)");
       double fps;
       if(limit.Success&&double.TryParse(limit.Groups[1].Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out fps)&&fps>=0&&fps<=1000){positionFps=fps;positionFpsFromGame=true;}
      }
      if(parsed!=null){
       playerPosition=parsed;gotPosition=true;
       if(fastRate&&++positionSuccesses>=45){
        positionTier=Math.Max(0,positionTier-1);positionSuccesses=0;
       }
       if(!closing)UpdateDocks(window,id,DateTime.UtcNow,GetForegroundWindow()==window&&!writing);
      }
     }
     break;
    }
    await Task.Delay(8);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  finally{
   RestorePositionConfig();positionBusy=false;
   if(sent&&!gotPosition&&fastRate&&!closing&&GetForegroundWindow()==window){
    positionTier=Math.Min(positionPeriods.Length-1,positionTier+1);positionSuccesses=0;
    nextPosition=DateTime.UtcNow.AddMilliseconds(Math.Max(1000.0/rate,positionPeriods[positionTier]));
   }
  }
 }
 void UpdateDocks(IntPtr window,uint id,DateTime now,bool active){
  if(closing||hud.Faction!=PlayerFaction.Foundation||!active||!dockTest.Checked||!enabled||paused||terminal!=null||composing||auditBusy){
   HideDocks();return;
  }
  var cursor=new CI{size=Marshal.SizeOf(typeof(CI))};
  if(GetCursorInfo(ref cursor)&&(cursor.flags&1)!=0){HideDocks();return;}
  if(now>=nextPosition)PollPosition(window,id);
  Rectangle area;Point origin=new Point();
  if(positionPid!=id||!positionMap||!GetClientRect(window,out area)||!ClientToScreen(window,ref origin)){
   HideDocks();return;
  }
  area.Location=origin;
  bool inside=playerPosition!=null&&playerPosition.InChamber&&(now-playerPosition.At).TotalMilliseconds<FreshPositionMilliseconds()&&HasDamagedSegments();
  int navigationRender=frequencies.NavigationRender;
  if(frequencies.PositionRate(inside)==0&&!positionOnce){HideDocks();return;}
  double renderRate=navigationRender==FrequencySettings.Auto?positionFps:navigationRender;
  dockOverlay.Sync(area,playerPosition,positionFov,renderRate,navigationRender!=0,FreshPositionMilliseconds(),hud.reader.Latest106Entries());
  bool fast=frequencies.PositionRate(inside)>12;
  if(fast!=positionFastTick.Enabled)positionFastTick.Enabled=fast;
 }
}


sealed class HudAppearance {
 public int Scale=100;public bool Expand=true,Scroll;
 static string FileName{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74HUD","appearance.txt");}}
 public static HudAppearance Load(){
  var result=new HudAppearance();try{if(File.Exists(FileName)){
   string text=File.ReadAllText(FileName);int value;
   if(Int32.TryParse(Regex.Match(text,@"(?m)^scale=(\d+)\s*$").Groups[1].Value,out value))result.Scale=Math.Max(70,Math.Min(130,(value+2)/5*5));
   result.Expand=!Regex.IsMatch(text,@"(?m)^expand=0\s*$");result.Scroll=Regex.IsMatch(text,@"(?m)^scroll=1\s*$");if(result.Scroll)result.Expand=false;
  }}catch(IOException){}catch(UnauthorizedAccessException){}return result;
 }
 public void Save(){try{Directory.CreateDirectory(Path.GetDirectoryName(FileName));File.WriteAllText(FileName,"scale="+Scale+"\nexpand="+(Expand?1:0)+"\nscroll="+(Scroll?1:0)+"\n",Encoding.ASCII);}catch(IOException){}catch(UnauthorizedAccessException){}}
}
partial class Controller {
 readonly HudAppearance appearance=HudAppearance.Load();
 readonly Timer appearanceSave=new Timer{Interval=350};
 bool layoutPending,layoutBusy;string layoutRoot;
 void ReadGameLayout(uint id){
  layoutRoot=null;layoutPending=false;if(id==0)return;
  try{using(var p=System.Diagnostics.Process.GetProcessById((int)id))layoutRoot=Path.Combine(Path.GetDirectoryName(p.MainModule.FileName),"garrysmod");
   string file=Path.Combine(layoutRoot,"resource","ui","BaseChat.res");int actual=HudChatLayout.Detect(File.ReadAllBytes(file));hud.ChatLayout=new HudChatLayout(actual);layoutPending=appearance.Scale!=actual;
  }catch(Exception e){layoutRoot=null;Warn("Масштаб чата: "+e.Message);}
 }
 async void ApplyChatScale(IntPtr game,uint id){
  layoutPending=false;if(layoutRoot==null||appearance.Scale==hud.ChatLayout.Percent)return;
  layoutBusy=true;string file=Path.Combine(layoutRoot,"resource","ui","BaseChat.res"),cfg=Path.Combine(layoutRoot,"cfg","area74_send.cfg"),log=Path.Combine(layoutRoot,"console.log");
  byte[] previous=null,updated=null;string idle=null,payload=null;bool written=false,success=false,triggered=false,rollbackReload=false;int desired=appearance.Scale;
  try{
   try{
   if(!Known(game,id)||GetForegroundWindow()!=game){layoutPending=true;return;}
   previous=File.ReadAllBytes(file);int current=HudChatLayout.Detect(previous);if(current==desired){hud.ChatLayout=new HudChatLayout(desired);hud.ResetChatGeometry();Release();return;}
   idle=File.ReadAllText(cfg);if(!Regex.IsMatch(idle,@"\Aecho AREA74_(?:IDLE|TEST_\d+|CHECK_[a-f0-9]+)\s*\z")){layoutPending=true;return;}
   var requested=new HudChatLayout(desired);updated=requested.Resize(previous);string token="AREA74_LAYOUT_"+Guid.NewGuid().ToString("N");payload="echo "+token+"_BEGIN\r\nhud_reloadscheme\r\necho "+token+"_END\r\n";
   written=true;File.WriteAllBytes(file,updated);if(!File.ReadAllBytes(file).SequenceEqual(updated))throw new IOException("Файл игрового чата не записан полностью.");
   File.WriteAllText(cfg,payload,Encoding.ASCII);
   triggered=await GameChat.Trigger(game);if(!triggered||!await WaitLog(log,token+"_END"))throw new IOException("GMod не подтвердил перезагрузку раскладки.");
   hud.ChatLayout=requested;hud.ResetChatGeometry();Release();success=true;appearance.Save();
  }catch(Exception e){
   Warn("Не удалось изменить размер игрового чата: "+e.Message+(e is UnauthorizedAccessException?". Для выдачи доступа к раскладке запусти актуальный AREA 74 Setup.":""));
   if(written&&previous!=null)try{File.WriteAllBytes(file,previous);rollbackReload=triggered&&Known(game,id)&&GetForegroundWindow()==game;}catch(Exception recovery){Warn("Восстановление чата: "+recovery.Message);}
   }
   if(rollbackReload)await GameChat.Trigger(game);
  }finally{
   if(payload!=null&&idle!=null)try{if(File.Exists(cfg)&&File.ReadAllText(cfg)==payload)File.WriteAllText(cfg,idle,Encoding.ASCII);}catch(IOException){}catch(UnauthorizedAccessException){}
   layoutBusy=false;if(success&&appearance.Scale!=desired)layoutPending=true;
  }
 }
 ToolStripMenuItem AppearanceMenu(){
  var item=new ToolStripMenuItem("Размер и камеры");
  var panel=new Panel{Size=new Size(300,54),Padding=new Padding(8,3,8,2),BackColor=Color.FromArgb(245,245,245)};
  var label=new Label{AutoSize=false,Location=new Point(8,3),Size=new Size(284,18),ForeColor=Color.FromArgb(25,25,25)};
  var bar=new TrackBar{Location=new Point(8,21),Size=new Size(282,30),AutoSize=false,Minimum=14,Maximum=26,TickStyle=TickStyle.None,Value=appearance.Scale/5};
  Action caption=delegate{label.Text="Размер HUD  ·  "+(bar.Value*5)+"%";};caption();panel.Controls.Add(label);panel.Controls.Add(bar);
  bar.ValueChanged+=delegate{appearance.Scale=bar.Value*5;caption();appearanceSave.Stop();appearanceSave.Start();};
  appearanceSave.Tick+=delegate{appearanceSave.Stop();appearance.Save();layoutPending=appearance.Scale!=hud.ChatLayout.Percent;};
  item.DropDownItems.Add(new ToolStripControlHost(panel){AutoSize=false,Size=panel.Size,Margin=new Padding(0),Padding=new Padding(0)});
  var expand=new ToolStripMenuItem("Расширять панель камер вверх"){CheckOnClick=true,Checked=appearance.Expand};
  var scroll=new ToolStripMenuItem("Прокручивать камеры по кругу"){CheckOnClick=true,Checked=appearance.Scroll};
  bool syncing=false;
  Action saveMode=delegate{appearance.Expand=hud.ExpandCameras=expand.Checked;appearance.Scroll=hud.ScrollCameras=scroll.Checked;appearance.Save();hud.page=0;hud.Invalidate();};
  expand.CheckedChanged+=delegate{if(syncing)return;syncing=true;if(expand.Checked)scroll.Checked=false;syncing=false;saveMode();};
  scroll.CheckedChanged+=delegate{if(syncing)return;syncing=true;if(scroll.Checked)expand.Checked=false;syncing=false;saveMode();};
  item.DropDownItems.Add(expand);item.DropDownItems.Add(scroll);
  return item;
 }
}
sealed class FrequencySettings {
 public const int Auto=301;
 public int NormalPosition=2,NavigationPosition=30,NormalRender=22,NavigationRender=Auto;
 static string FileName{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74HUD","frequencies.txt");}}
 static int Read(string text,string key,int fallback,int max){
  var match=Regex.Match(text,@"(?m)^"+key+@"=(\d+)\s*$");
  int value;
  return match.Success&&int.TryParse(match.Groups[1].Value,out value)?Math.Max(0,Math.Min(max,value)):fallback;
 }
 public static FrequencySettings Load(){
  var s=new FrequencySettings();
  try{
   if(File.Exists(FileName)){
    string text=File.ReadAllText(FileName);
    s.NormalPosition=Read(text,"normal_position",2,30);
    s.NavigationPosition=Read(text,"navigation_position",30,30);
    s.NormalRender=Read(text,"normal_render",22,Auto);
    s.NavigationRender=Read(text,"navigation_render",Auto,Auto);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return s;
 }
 public void Save(){
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(FileName));
   File.WriteAllText(FileName,"normal_position="+NormalPosition+"\n"+"navigation_position="+NavigationPosition+"\n"+
    "normal_render="+NormalRender+"\n"+"navigation_render="+NavigationRender+"\n",Encoding.ASCII);
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 public int PositionRate(bool navigation){return navigation&&NavigationPosition>0?NavigationPosition:NormalPosition;}
}
partial class Controller {
 readonly FrequencySettings frequencies=FrequencySettings.Load();
 readonly Timer frequencySave=new Timer{Interval=300};
 FrameClock normalClock;
 Rectangle normalArea;
 Transmission radioHead;
 int radioCount=-1;
 ToolStripControlHost Slider(string title,int value,int max,string zeroLabel,bool auto,Action<int> changed){
  var panel=new Panel{Size=new Size(300,54),Padding=new Padding(8,3,8,2),BackColor=Color.FromArgb(245,245,245)};
  var label=new Label{AutoSize=false,Location=new Point(8,3),Size=new Size(284,18),ForeColor=Color.FromArgb(25,25,25)};
  var bar=new TrackBar{Location=new Point(8,21),Size=new Size(282,30),AutoSize=false,Minimum=0,Maximum=max,TickStyle=TickStyle.None,
   SmallChange=1,LargeChange=auto?10:5,Value=value};
  Action caption=delegate{
   label.Text=title+"  ·  "+(bar.Value==0?zeroLabel:auto&&bar.Value==FrequencySettings.Auto?"По FPS игры":bar.Value+" Гц");
  };
  caption();panel.Controls.Add(label);panel.Controls.Add(bar);
  bar.ValueChanged+=delegate{caption();changed(bar.Value);frequencySave.Stop();frequencySave.Start();};
  var host=new ToolStripControlHost(panel){AutoSize=false,Size=panel.Size,Margin=new Padding(0),Padding=new Padding(0)};
  return host;
 }
 void FrequencyChanged(){
  hud.motion=frequencies.NormalRender!=0;
  hud.Invalidate();nextPosition=DateTime.MinValue;positionTier=positionSuccesses=0;
  if(frequencies.NormalPosition==0&&frequencies.NavigationPosition==0){playerPosition=null;HideDocks();}
  if(frequencies.NormalRender==0&&normalClock!=null){normalClock.SetRate(0);if(radio.Visible&&!normalArea.IsEmpty)radio.Sync(normalArea);}
 }
 ToolStripMenuItem FrequencyMenu(){
  var menu=new ToolStripMenuItem("Частота обновления");
  var note=new ToolStripLabel("Опрос координат"){ForeColor=Color.DimGray};
  menu.DropDownItems.Add(note);
  menu.DropDownItems.Add(Slider("Обычный режим",frequencies.NormalPosition,30,"Выкл.",false,delegate(int v){frequencies.NormalPosition=v;FrequencyChanged();}));
  menu.DropDownItems.Add(Slider("При навигации",frequencies.NavigationPosition,30,"Обычная частота",false,delegate(int v){frequencies.NavigationPosition=v;FrequencyChanged();}));
  menu.DropDownItems.Add(new ToolStripSeparator());
  menu.DropDownItems.Add(new ToolStripLabel("Отрисовка и сглаживание"){ForeColor=Color.DimGray});
  menu.DropDownItems.Add(Slider("Обычная отрисовка",frequencies.NormalRender,FrequencySettings.Auto,"Выкл.",true,delegate(int v){frequencies.NormalRender=v;FrequencyChanged();}));
  menu.DropDownItems.Add(Slider("Навигация",frequencies.NavigationRender,FrequencySettings.Auto,"Без сглаживания",true,delegate(int v){frequencies.NavigationRender=v;FrequencyChanged();}));
  menu.DropDownItems.Add(new ToolStripSeparator());
  var once=new ToolStripMenuItem("Проверить позицию один раз");
  once.Click+=delegate{positionOnce=true;nextPosition=DateTime.MinValue;};
  menu.DropDownItems.Add(once);
  return menu;
 }
 bool positionOnce;
 double NormalRenderRate(Rectangle area){
  if(frequencies.NormalRender!=FrequencySettings.Auto)return frequencies.NormalRender;
  return positionFps>0?positionFps:DockOverlay.MonitorRefresh(area);
 }
 void RegularFrame(){
  if(closing||!hud.Visible||(!hud.motion&&!hud.ScrollActive)||!enabled||writing||composing||terminal!=null||GetForegroundWindow()!=target)return;
  hud.Invalidate();
  if(rageOverlay.Visible)rageOverlay.Animate();
  if(hud.Faction!=PlayerFaction.Neutral&&hud.air.Count!=0&&!normalArea.IsEmpty)radio.Sync(normalArea);
 }
 void SyncRegular(Rectangle area){
  bool changed=normalArea!=area;normalArea=area;
  if(hud.Faction==PlayerFaction.Neutral){if(radio.Visible)radio.Hide();radioHead=null;radioCount=-1;normalClock.SetRate(NormalRenderRate(area));return;}
  var head=hud.air.Count==0?null:hud.air[0];
  if(changed||head!=radioHead||radioCount!=hud.air.Count||(head!=null&&!radio.Visible)||(head==null&&radio.Visible)){
   radioHead=head;radioCount=hud.air.Count;radio.Sync(area);
  }
  normalClock.SetRate(hud.ScrollActive?Math.Max(20,NormalRenderRate(area)):NormalRenderRate(area));
 }
 bool HasDamagedSegments(){return hud.reader.Latest106Entries().Any(e=>!e.Pending&&e.Max>0&&e.Hp<e.Max);}
 double FreshPositionMilliseconds(){
  int rate=frequencies.PositionRate(playerPosition!=null&&playerPosition.InChamber&&HasDamagedSegments());
  return rate>0?Math.Max(800,2500.0/rate):800;
 }
}



enum RagePhase { Unknown, Active, Cooldown, Ready }
struct RageView {
 public RagePhase Phase;
 public int Seconds;
 public double Fraction,Threat;
}
sealed class RageTimer {
 public const int ActiveSeconds=25,CooldownSeconds=95;
 DateTime? started;
 public static bool IsRoar(string line){
  return string.Equals(line.Trim(),"Sound_PlayNetworked: SCP682_Roar",StringComparison.OrdinalIgnoreCase);
 }
 public static bool SessionBoundary(string line){
  return line.StartsWith("Connected to ",StringComparison.OrdinalIgnoreCase)||line.StartsWith("Map: ",StringComparison.OrdinalIgnoreCase)||line.StartsWith("Disconnect: ",StringComparison.OrdinalIgnoreCase);
 }
 public void Reset(){started=null;}
 public bool Observe(string line,DateTime now){
  if(SessionBoundary(line)){Reset();return true;}
  if(!IsRoar(line))return false;
  if(!started.HasValue||View(now).Phase!=RagePhase.Active)started=now;
  return true;
 }
 public RageView View(DateTime now){
  if(!started.HasValue)return new RageView{Phase=RagePhase.Unknown};
  double elapsed=Math.Max(0,(now-started.Value).TotalSeconds);
  if(elapsed<ActiveSeconds){
   double remaining=ActiveSeconds-elapsed;
   return new RageView{Phase=RagePhase.Active,Seconds=(int)Math.Ceiling(remaining),Fraction=remaining/ActiveSeconds,Threat=1};
  }
  double cd=ActiveSeconds+CooldownSeconds-elapsed;
  if(cd>0){
   double danger=Math.Max(0,Math.Min(1,1-cd/40));
   return new RageView{Phase=RagePhase.Cooldown,Seconds=(int)Math.Ceiling(cd),Fraction=1-cd/CooldownSeconds,Threat=danger*danger*(3-2*danger)};
  }
  return new RageView{Phase=RagePhase.Ready,Seconds=0,Fraction=1,Threat=1};
 }
}
sealed class RageOverlay:Form {
 readonly RageTimer timer;
 RageView last;
 bool animation;
 public RageOverlay(RageTimer value){
  timer=value;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
  ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;DoubleBuffered=true;TopMost=true;
  BackColor=TransparencyKey=Color.FromArgb(1,2,3);
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{
  get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80000|0x20|0x80;return p;}
 }
 protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);}
 public void Sync(Rectangle area,bool motion){
  RageView view=timer.View(DateTime.UtcNow);
  if(view.Phase==RagePhase.Unknown){if(Visible)Hide();return;}
  double scale=Math.Max(.65,Math.Min(1.4,area.Height/1080.0));
  int w=(int)Math.Round(390*scale),height=(int)Math.Round(82*scale);
  var bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(int)Math.Round(17*scale),w,height);
  bool changed=last.Phase!=view.Phase||last.Seconds!=view.Seconds||Bounds!=bounds||animation!=motion;
  last=view;animation=motion;
  if(Bounds!=bounds)Bounds=bounds;
  if(!Visible){Show();changed=true;}
  if(changed)Invalidate();
 }
 public void Animate(){if(Visible&&animation)Invalidate();}
 static Color Mix(Color a,Color b,double t){
  t=Math.Max(0,Math.Min(1,t));
  return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
 }
 static void DrawLabel(Graphics g,string value,RectangleF bounds,float size,Color color,FontStyle style,StringAlignment align){
  using(var f=new Font("Segoe UI",size,style,GraphicsUnit.Pixel))
  using(var b=new SolidBrush(color))
  using(var format=new StringFormat{Alignment=align,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
   g.DrawString(value,f,b,bounds,format);
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);
  var view=timer.View(DateTime.UtcNow);
  if(view.Phase==RagePhase.Unknown)return;
  var g=e.Graphics;
  g.ScaleTransform(Width/390f,Height/82f);
  PaintPlate(g,view,DateTime.UtcNow.TimeOfDay.TotalSeconds,animation);
 }
 public static void PaintPlate(Graphics g,RageView view,double time,bool animate){
  g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
  var calm=Color.FromArgb(86,176,185);
  var amber=Color.FromArgb(245,174,75);
  var hot=Color.FromArgb(255,87,77);
  Color theme=view.Phase==RagePhase.Cooldown?(view.Threat<.62?Mix(calm,amber,view.Threat/.62):Mix(amber,hot,(view.Threat-.62)/.38)):hot;
  double urgency=view.Phase==RagePhase.Cooldown?view.Threat:1;
  double breathe=animate?.88+.12*Math.Cos(time*1.6):1;
  var shape=new[]{new PointF(10,4),new PointF(380,4),new PointF(387,11),new PointF(387,70),new PointF(379,78),new PointF(11,78),new PointF(3,70),new PointF(3,11)};
  using(var b=new SolidBrush(Color.FromArgb(11,23,30)))g.FillPolygon(b,shape);
  using(var edge=new Pen(Mix(Color.FromArgb(51,76,82),theme,.28+.66*urgency),1.3f))g.DrawPolygon(edge,shape);
  float center=29;
  var warning=new[]{new PointF(center,17),new PointF(center+13,42),new PointF(center-13,42)};
  using(var pen=new Pen(theme,1.8f)){pen.LineJoin=LineJoin.Round;g.DrawPolygon(pen,warning);g.DrawLine(pen,center,26,center,33);}
  using(var ink=new SolidBrush(theme))g.FillEllipse(ink,center-1.15f,36,2.3f,2.3f);
  DrawLabel(g,"SCP-682",new RectangleF(52,12,105,19),15,Color.FromArgb(229,238,238),FontStyle.Bold,StringAlignment.Near);
  string status=view.Phase==RagePhase.Active?"ЯРОСТЬ АКТИВНА":view.Phase==RagePhase.Cooldown?"ПЕРЕЗАРЯДКА":"ЯРОСТЬ ГОТОВА";
  DrawLabel(g,status,new RectangleF(52,32,220,17),14,theme,FontStyle.Bold,StringAlignment.Near);
  string timeLabel=string.Format("{0:00}:{1:00}",view.Seconds/60,view.Seconds%60);
  DrawLabel(g,timeLabel,new RectangleF(262,10,106,42),30,theme,FontStyle.Bold,StringAlignment.Far);
  using(var track=new SolidBrush(Color.FromArgb(30,46,52)))
  using(var progress=new SolidBrush(theme)){
   float width=352;
   g.FillRectangle(track,19,60,width,6);
   if(view.Fraction>0)g.FillRectangle(progress,19,60,(float)(width*Math.Max(0,Math.Min(1,view.Fraction))),6);
  }
  if(urgency>.42){
   int stripes=Math.Max(1,(int)Math.Round((urgency-.42)/.58*3));
   using(var b=new SolidBrush(Mix(Color.FromArgb(52,41,38),theme,.4+.6*urgency*breathe))){
    for(int i=0;i<stripes;i++){
     float x=173+i*17;
     g.FillPolygon(b,new[]{new PointF(x,5),new PointF(x+11,5),new PointF(x+6,10),new PointF(x-5,10)});
    }
   }
  }
 }
}



enum AeEventKind { Incomplete, Other, Breach, Intrusion, Deactivate }
sealed class AeEvent {
 public string Unit,Body;
 public AeEventKind Kind;
 public string[] Objects=new string[0];
}
static class AeProtocol {
 static readonly Regex Header=new Regex(@"(?i)^\s*[\[(]?\s*[РP][ПN]\s*[-–— ]?\s*Ч[АAЦ]Т\s*[\])|]?\s*[AА][EЕЭ](?:\s*\.\s*CENTURION)?\s*[:;]\s*[AА][RР][CС][AА]\s*\.\s*74\s*[|IІl1]\s*(\d{3,5})\s*[:;]\s*(.*)$");
 static readonly Regex Intrusion=new Regex(@"(?i)\b[НH][ПP][КK]\b");
 static readonly Regex Breach=new Regex(@"(?i)\b[НH][УY][СCЗ]\b");
 static readonly Regex ObjectId=new Regex(@"(?i)\b[SС][CС][PР]\s*[-–—]?\s*(\d{3,5})(?!\d)");
 static readonly Regex Activation=new Regex(@"(?i)^(?:[АA][ЭE]\s*)?активировал[сc]я\b");
 static readonly Regex Deactivation=new Regex(@"(?i)^(?:[АA][ЭE]\s*)?деактивировал[сc]я\b");
 public static string DisplayName(string line,string unit){return (Regex.IsMatch(line,@"(?i)AE\s*\.\s*CENTURION")?"AE.CENTURION":"AE")+":ARCA.74|"+unit;}
 public static bool TryMessage(string line,out string unit,out string body){
  Match header=Header.Match(line);unit=header.Groups[1].Value;body=header.Groups[2].Value.Trim();return header.Success;
 }
 public static AeEvent Read(string line){
  string unit,body;if(!TryMessage(line,out unit,out body))return null;
  var e=new AeEvent{Unit=unit,Body=body};
  if(Deactivation.IsMatch(body)){e.Kind=AeEventKind.Deactivate;return e;}
  if(Regex.IsMatch(body,@"(?i)^(?:[АA][ЭE])?\s*$")){e.Kind=AeEventKind.Incomplete;return e;}
  if(!Activation.IsMatch(body))return null;
  if(Intrusion.IsMatch(body)){e.Kind=AeEventKind.Intrusion;return e;}
  Match reason=Breach.Match(body);
  if(reason.Success){
   var ids=new List<string>();
   foreach(Match m in ObjectId.Matches(body.Substring(reason.Index+reason.Length)))ids.Add("SCP-"+m.Groups[1].Value);
   if(ids.Count==0){
    var bare=Regex.Match(body.Substring(reason.Index+reason.Length),@"^\s*(?:[:#№-]\s*)?(\d{3,5})(?!\d)");
    if(bare.Success)ids.Add("SCP-"+bare.Groups[1].Value);
   }
   e.Objects=Enumerable.ToArray(ids.Where(x=>x!="SCP-999").Distinct());
   e.Kind=ids.Count>0?AeEventKind.Breach:AeEventKind.Incomplete;
   return e;
  }
  e.Kind=Regex.IsMatch(body,@"(?i)причина\s*[:;]\s*\S+")?AeEventKind.Other:AeEventKind.Incomplete;
  return e;
 }
 public static bool CanJoin(string prior,string next){
  var e=Read(prior);
  if(e==null||e.Kind!=AeEventKind.Incomplete)return false;
  return Regex.IsMatch(next.TrimStart(),@"(?i)^(?:[АA][ЭE]\s*)?(?:(?:де)?активировал[сc]я\b|причина\s*[:;]|[НH][ПP][КK]\b|[НH][УY][СCЗ]\b|[SС][CС][PР]\s*[-–—]?\s*\d|\d{3,5}\b)");
 }
 public static List<string> JoinRows(string text){
  var rows=new List<string>();
  foreach(string raw in text.Split('\n')){
   string line=raw.Trim();if(line.Length==0)continue;
   if(rows.Count>0&&(CanJoin(rows[rows.Count-1],line)||LocalAction.AdminCanJoin(rows[rows.Count-1],line)))rows[rows.Count-1]+=" "+line;
   else rows.Add(line);
  }
  return rows;
 }
}
sealed class AeMonitor {
 public const int IntrusionSeconds=110;
 sealed class Incident{
  public DateTime At;
  public readonly HashSet<string> Units=new HashSet<string>();
 }
 sealed class Mission {
  public AeEventKind Kind;
  public string[] Objects;
 }
 readonly Dictionary<string,Incident> breaches=new Dictionary<string,Incident>();
 readonly Dictionary<string,Mission> missions=new Dictionary<string,Mission>();
 readonly Dictionary<string,DateTime> intrusions=new Dictionary<string,DateTime>();
 public IEnumerable<string> Breaches{get{return breaches.Keys;}}
 public bool IsBreach(string id){return breaches.ContainsKey(id);}
 public DateTime Since(string id){Incident x;return breaches.TryGetValue(id,out x)?x.At:DateTime.MinValue;}
 public DateTime IntrusionUntil{get{return intrusions.Count==0?DateTime.MinValue:intrusions.Values.Max();}}
 public void Reset(){breaches.Clear();missions.Clear();intrusions.Clear();}
 public bool Observe(AeEvent e,DateTime now){
  if(e==null||e.Kind==AeEventKind.Incomplete)return false;
  Mission previous;missions.TryGetValue(e.Unit,out previous);
  if(e.Kind==AeEventKind.Deactivate){
   if(previous!=null){
    foreach(string id in previous.Objects){
     Incident incident;
     if(breaches.TryGetValue(id,out incident)){
      incident.Units.Remove(e.Unit);
      if(incident.Units.Count==0)breaches.Remove(id);
     }
    }
    missions.Remove(e.Unit);
   }
   intrusions.Remove(e.Unit);
   return true;
  }
  if(e.Kind==AeEventKind.Intrusion){
   DateTime end;
   if(intrusions.TryGetValue(e.Unit,out end)&&end>now&&previous!=null&&previous.Kind==AeEventKind.Intrusion)return false;
  }
  if(e.Kind==AeEventKind.Breach&&previous!=null&&previous.Kind==AeEventKind.Breach&&previous.Objects.Length==e.Objects.Length&&previous.Objects.All(id=>e.Objects.Contains(id)&&IsBreach(id)))return false;
  // Reassignment alone is not evidence that the earlier incident has been resolved.
  if(previous!=null)foreach(string id in previous.Objects){
   Incident incident;if(breaches.TryGetValue(id,out incident))incident.Units.Remove(e.Unit);
  }
  intrusions.Remove(e.Unit);
  missions[e.Unit]=new Mission{Kind=e.Kind,Objects=e.Objects};
  if(e.Kind==AeEventKind.Intrusion)intrusions[e.Unit]=now.AddSeconds(IntrusionSeconds);
  if(e.Kind==AeEventKind.Breach)foreach(string id in e.Objects){
   Incident incident;
   if(!breaches.TryGetValue(id,out incident)){incident=new Incident{At=now};breaches[id]=incident;}
   incident.Units.Add(e.Unit);
  }
  return true;
 }
 public bool ClearBreach(string id){return breaches.Remove(id);}
 public void Report(Entry report,Entry previous,DateTime now){
  if(!IsBreach(report.Id)||report.Pending||report.Max<=0||report.Hp<=0)return;
  if((now-Since(report.Id)).TotalSeconds<2)return;
  if(previous==null||previous.Pending||previous.Hp!=report.Hp||previous.Max!=report.Max)ClearBreach(report.Id);
 }
 public bool Expire(DateTime now,IEnumerable<string> knownRoles){
  bool changed=false;
  foreach(string id in Enumerable.ToArray(breaches.Keys))
   if((now-breaches[id].At).TotalSeconds>=120&&!knownRoles.Contains(id)){breaches.Remove(id);changed=true;}
  foreach(string id in Enumerable.ToArray(intrusions.Keys))if(intrusions[id]<=now){intrusions.Remove(id);changed=true;}
  return changed;
 }
}

[ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioDeviceEnumerator{
 [PreserveSig]int EnumAudioEndpoints(int flow,uint state,out AudioDeviceCollection devices);
}
[ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioDeviceCollection{
 [PreserveSig]int GetCount(out uint count);
 [PreserveSig]int Item(uint index,out AudioDevice device);
}
[ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioDevice{
 [PreserveSig]int Activate(ref Guid iid,uint context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)]out object instance);
}
[ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioSessionManager{
 [PreserveSig]int GetAudioSessionControl(ref Guid id,uint flags,out IntPtr control);
 [PreserveSig]int GetSimpleAudioVolume(ref Guid id,uint flags,out IntPtr volume);
 [PreserveSig]int GetSessionEnumerator(out AudioSessionEnumerator sessions);
}
[ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioSessionEnumerator{
 [PreserveSig]int GetCount(out int count);
 [PreserveSig]int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object session);
}
[ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioSessionInfo{
 [PreserveSig]int GetState(out int state);
 [PreserveSig]int GetDisplayName(out IntPtr value);
 [PreserveSig]int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid context);
 [PreserveSig]int GetIconPath(out IntPtr value);
 [PreserveSig]int SetIconPath([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid context);
 [PreserveSig]int GetGroupingParam(out Guid value);
 [PreserveSig]int SetGroupingParam(ref Guid value,ref Guid context);
 [PreserveSig]int RegisterAudioSessionNotification(IntPtr notification);
 [PreserveSig]int UnregisterAudioSessionNotification(IntPtr notification);
 [PreserveSig]int GetSessionIdentifier(out IntPtr value);
 [PreserveSig]int GetSessionInstanceIdentifier(out IntPtr value);
 [PreserveSig]int GetProcessId(out uint pid);
}
[ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface AudioSessionVolume{
 [PreserveSig]int SetMasterVolume(float level,ref Guid context);
 [PreserveSig]int GetMasterVolume(out float level);
 [PreserveSig]int SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,ref Guid context);
 [PreserveSig]int GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
}
sealed class GameAudioFocus:IDisposable{
 readonly Dictionary<string,uint> owned=new Dictionary<string,uint>();
 static readonly Guid Context=new Guid("013124d4-8eeb-4326-987f-920fb9d7e518");
 DateTime next;
 uint lastPid;
 bool lastMute;
 static string RecoveryFile{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Area74HUD","audio-muted-sessions.txt");}}
 public GameAudioFocus(){
  try{
   if(File.Exists(RecoveryFile))foreach(string line in File.ReadAllLines(RecoveryFile)){
    var parts=line.Split(new[]{'\t'},2);
    uint pid;if(parts.Length==2&&uint.TryParse(parts[0],out pid))owned[parts[1]]=pid;
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 static void Release(object value){if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
 public static void Scan(Action<uint,string,AudioSessionVolume> action){
  AudioDeviceEnumerator devices=null;AudioDeviceCollection list=null;
  try{
   devices=(AudioDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
   uint count;
   if(devices.EnumAudioEndpoints(0,1,out list)<0||list.GetCount(out count)<0)return;
   for(uint i=0;i<count;i++){
    AudioDevice device=null;object rawManager=null;AudioSessionEnumerator sessions=null;
    try{
     if(list.Item(i,out device)<0)continue;
     Guid iid=typeof(AudioSessionManager).GUID;
     if(device.Activate(ref iid,23,IntPtr.Zero,out rawManager)<0)continue;
     var manager=(AudioSessionManager)rawManager;
     int total;if(manager.GetSessionEnumerator(out sessions)<0||sessions.GetCount(out total)<0)continue;
     for(int j=0;j<total;j++){
      object session=null;IntPtr instance=IntPtr.Zero;
      try{
       if(sessions.GetSession(j,out session)<0||session==null)continue;
       var info=session as AudioSessionInfo;var volume=session as AudioSessionVolume;
       uint pid;
       if(info==null||volume==null||info.GetProcessId(out pid)!=0||pid==0||info.GetSessionInstanceIdentifier(out instance)<0||instance==IntPtr.Zero)continue;
       string id=Marshal.PtrToStringUni(instance);if(!string.IsNullOrEmpty(id))action(pid,id,volume);
      }catch(COMException){}finally{if(instance!=IntPtr.Zero)Marshal.FreeCoTaskMem(instance);Release(session);}
     }
    }catch(COMException){}finally{Release(sessions);Release(rawManager);Release(device);}
   }
  }catch(COMException){}catch(InvalidCastException){}finally{Release(list);Release(devices);}
 }
 void Save(){
  try{
   Directory.CreateDirectory(Path.GetDirectoryName(RecoveryFile));
   File.WriteAllLines(RecoveryFile,owned.Select(p=>p.Value+"\t"+p.Key));
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
  public static bool BelongsToGame(uint owner,uint game){
  if(owner==game)return true;
  if(owner==0||game==0)return false;
  try{
   using(var child=System.Diagnostics.Process.GetProcessById((int)owner))
   using(var main=System.Diagnostics.Process.GetProcessById((int)game))
    return child.MainWindowHandle==IntPtr.Zero&&child.ProcessName.Equals(main.ProcessName,StringComparison.OrdinalIgnoreCase)
      &&child.MainModule.FileName.Equals(main.MainModule.FileName,StringComparison.OrdinalIgnoreCase);
  }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  return false;
 }
 public void Update(uint pid,bool mute){
  DateTime now=DateTime.UtcNow;
  if(pid==lastPid&&mute==lastMute&&now<next)return;
  lastPid=pid;lastMute=mute;next=now.AddMilliseconds(800);
  if(!mute&&owned.Count==0)return;
  Scan(delegate(uint owner,string id,AudioSessionVolume volume){
   bool state;if(volume.GetMute(out state)<0)return;
   uint saved;
   bool byUs=owned.TryGetValue(id,out saved)&&saved==owner;
   Guid context=Context;
   if(mute&&pid!=0&&BelongsToGame(owner,pid)){
    if(!state){
     if(!byUs){owned[id]=owner;Save();}
     if(volume.SetMute(true,ref context)<0&&!byUs){owned.Remove(id);Save();}
    }
   }else if(byUs){
    if(!state||volume.SetMute(false,ref context)>=0){owned.Remove(id);Save();}
   }
  });
  // Session identifiers are unique to a live instance. Discard records from processes that exited.
  bool removed=false;
  foreach(var pair in Enumerable.ToArray(owned)){
   try{using(var p=System.Diagnostics.Process.GetProcessById((int)pair.Value)){if(p.HasExited){owned.Remove(pair.Key);removed=true;}}}
   catch(ArgumentException){owned.Remove(pair.Key);removed=true;}
  }
  if(removed)Save();
 }
 public void Dispose(){next=DateTime.MinValue;Update(0,false);}
 public static bool WantsMute(bool minimized,bool gameFocused,bool menuActive,bool menuFocused){
  return minimized||(!gameFocused&&!(menuActive&&menuFocused));
 }
}

sealed class TrackedChatMessage {
 public string Text;
 public readonly List<SourceName> Names=new List<SourceName>();
 public List<Color> Colors;
 public Color NameColor(string name){var match=Names.FirstOrDefault(n=>String.Equals(n.Key,name,StringComparison.Ordinal));return match==null?Color.Empty:match.Value;}
 public Color[] BodyColors(string body){
  if(String.IsNullOrEmpty(body)||Colors==null||Colors.Count!=Text.Length)return null;
  int start=Text.LastIndexOf(body,StringComparison.Ordinal);if(start<0)return null;
  var colors=Enumerable.ToArray(Colors.Skip(start).Take(body.Length));
  var dominant=colors.Where(c=>!c.IsEmpty).GroupBy(c=>c.ToArgb()).OrderByDescending(c=>c.Count()).FirstOrDefault();
  if(dominant==null)return null;
  // Render source-colored spans in the body while preserving the UI's usual body text color.
  for(int i=0;i<colors.Length;i++)if(!colors[i].IsEmpty&&colors[i].ToArgb()==dominant.Key&&!Names.Any(n=>start+i>=n.Start&&start+i<n.Start+n.Length))colors[i]=Color.Empty;
  return colors.Any(c=>!c.IsEmpty)?colors:null;
 }
}
sealed class EmblemMotion {
 readonly Random random=new Random();DateTime next=DateTime.MinValue,started=DateTime.MinValue;
 PlayerFaction previous=PlayerFaction.Neutral;int kind=-1;
 static readonly double[] Durations={1.6,1.5,1.85,1.7,1.35};
 void Schedule(DateTime now){next=now.AddSeconds(random.Next(45,101));started=DateTime.MinValue;}
 public void Paint(Graphics g,PlayerFaction faction,Color accent,DateTime now,bool enabled){
  if(!enabled||faction==PlayerFaction.Neutral){next=DateTime.MinValue;started=DateTime.MinValue;previous=faction;return;}
  if(next==DateTime.MinValue||previous!=faction){previous=faction;Schedule(now);}
  if(started==DateTime.MinValue){if(now<next)return;int pick=random.Next(Durations.Length-1);if(pick>=kind)pick++;kind=kind<0?random.Next(Durations.Length):pick;started=now;}
  double elapsed=(now-started).TotalSeconds;if(elapsed<0||elapsed>=Durations[kind]){Schedule(now);return;}
  DrawFrame(g,faction==PlayerFaction.Chaos,accent,kind,elapsed/Durations[kind]);
 }
 static double Ease(double x){x=Math.Max(0,Math.Min(1,x));return x*x*(3-2*x);}
 static double Envelope(double t,double a,double b,double c,double d){return Ease((t-a)/(b-a))*(1-Ease((t-c)/(d-c)));}
 static Color Alpha(Color c,double a){return Color.FromArgb((int)Math.Max(0,Math.Min(255,a)),c);}
 static PointF P(double x,double y){return new PointF((float)x,(float)y);}
 static PointF[] Polygon(int n,double radius,double angle){return Enumerable.ToArray(Enumerable.Range(0,n).Select(i=>P(radius*Math.Cos(angle+i*2*Math.PI/n),radius*Math.Sin(angle+i*2*Math.PI/n))));}
 static PointF Edge(int n,double radius,double angle,double phase){phase=(phase-Math.Floor(phase))*n;int i=(int)phase;double f=phase-i,a=angle+i*2*Math.PI/n,b=a+2*Math.PI/n;return P(radius*((1-f)*Math.Cos(a)+f*Math.Cos(b)),radius*((1-f)*Math.Sin(a)+f*Math.Sin(b)));}
 static void Ring(Graphics g,int n,double radius,double angle,Color color,float width){using(var pen=new Pen(color,width))g.DrawPolygon(pen,Polygon(n,radius,angle));}
 static double Dot(PointF p,PointF n){return (double)p.X*n.X+(double)p.Y*n.Y;}
 static List<PointF> Clip(List<PointF> polygon,PointF n,double distance,bool inside){
  var result=new List<PointF>();if(polygon.Count==0)return result;
  var a=polygon[polygon.Count-1];double da=Dot(a,n)-distance;bool ia=inside?da<=0:da>=0;
  foreach(var b in polygon){double db=Dot(b,n)-distance;bool ib=inside?db<=0:db>=0;
   if(ia!=ib){double ratio=da/(da-db);result.Add(P(a.X+(b.X-a.X)*ratio,a.Y+(b.Y-a.Y)*ratio));}
   if(ib)result.Add(b);a=b;da=db;ia=ib;
  }return result;
 }
 public static void DrawFrame(Graphics g,bool chaos,Color accent,int kind,double t){
  int n=chaos?8:6;double angle=chaos?Math.PI/8:0,r=chaos?47.94:51.2,inner=chaos?41.9:46;
  var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
  try{
   if(kind==0){
    double a=Envelope(t,0,.12,.76,1),p=Ease(t);int runs=chaos?4:3;
    for(int j=0;j<runs;j++)for(int k=0;k<32;k++){
     double q=(p+j)/runs-k*.0035,opacity=a*(1-k/32.0);
     using(var pen=new Pen(Alpha(accent,235*opacity),2.2f))g.DrawLine(pen,Edge(n,r-1,angle,q),Edge(n,r-1,angle,q+.004));
    }
    double flash=Envelope(t,.75,.84,.9,1);if(flash>0)Ring(g,n,r+2,angle,Alpha(accent,115*flash),.8f);
   }else if(kind==1){
    double a=Envelope(t,0,.15,.82,1),engaged=Ease((t-.05)/.33)*(1-Ease((t-.65)/.30)),ready=Envelope(t,.38,.48,.68,.85);
    int count=chaos?4:3;double apothem=r*Math.Cos(Math.PI/n);
    for(int j=0;j<count;j++){
     double theta=angle+Math.PI/n+2*Math.PI*j/count,distance=apothem+7-5*engaged;
     var q=new[]{P(-2,-5),P(3,-5),P(3,5),P(-2,5)};
     var points=Array.ConvertAll(q,v=>P((distance+v.X)*Math.Cos(theta)-v.Y*Math.Sin(theta),(distance+v.X)*Math.Sin(theta)+v.Y*Math.Cos(theta)));
     using(var pen=new Pen(Alpha(Color.FromArgb(8,15,20),255*a),2.7f))g.DrawLines(pen,points);
     Color ink=Color.FromArgb((int)(210+(accent.R-210)*ready),(int)(220+(accent.G-220)*ready),(int)(225+(accent.B-225)*ready));
     using(var pen=new Pen(Alpha(ink,245*a),1.25f))g.DrawLines(pen,points);
    }
   }else if(kind==2){
    double closure=Ease(t/.43)*(1-Ease((t-.52)/.48));if(closure<=.001)return;
    var boundary=new List<PointF>(Polygon(n,inner,angle));double pivot=inner*1.17;
    double beta=Math.Acos(inner/pivot)-.035+closure*(Math.Acos(.3/pivot)-Math.Acos(inner/pivot)+.035),distance=pivot*Math.Cos(beta);
    var normals=Polygon(n,1,angle+Math.PI/n+beta);var aperture=new List<PointF>(boundary);
    for(int j=0;j<n;j++)aperture=Clip(aperture,normals[j],distance,true);
    for(int j=0;j<n;j++){
     int prior=(j+n-1)%n;var region=Clip(Clip(boundary,normals[j],distance,false),normals[prior],distance,true);if(region.Count<3)continue;
     int metal=39+(int)(8*Math.Cos(angle+j*2*Math.PI/n+beta));using(var brush=new SolidBrush(Color.FromArgb(metal,metal+9,metal+15)))g.FillPolygon(brush,region.ToArray());
     using(var pen=new Pen(Color.FromArgb(106,128,139),.65f))for(int k=0;k<region.Count;k++){
      var a=region[k];var b=region[(k+1)%region.Count];if(Math.Abs(Dot(a,normals[prior])-distance)<.02&&Math.Abs(Dot(b,normals[prior])-distance)<.02)g.DrawLine(pen,a,b);
     }
    }
    if(aperture.Count>=3)using(var pen=new Pen(Alpha(accent,70+100*closure),.75f))g.DrawPolygon(pen,aperture.ToArray());
   }else if(kind==3){
    using(var clip=new GraphicsPath()){clip.AddPolygon(Polygon(n,inner,angle));g.SetClip(clip,CombineMode.Intersect);}
    double y=(Ease(t)*2-1)*(inner+5),a=Envelope(t,0,.12,.84,1);
    using(var b=new LinearGradientBrush(new RectangleF((float)-r,(float)y-5,(float)(2*r),10),Alpha(accent,0),Alpha(accent,0),90f)){
     b.InterpolationColors=new ColorBlend{Colors=new[]{Alpha(accent,0),Alpha(accent,75*a),Alpha(accent,0)},Positions=new[]{0f,.5f,1f}};
     g.FillRectangle(b,(float)-r,(float)y-5,(float)(2*r),10);
    }
    using(var pen=new Pen(Alpha(accent,210*a),.9f))g.DrawLine(pen,P(-r,y),P(r,y));
   }else{
    double p=Ease(t/.8),a=Envelope(t,0,.12,.64,.92),radius=5+(r-5)*p;
    if(radius>4){Ring(g,n,radius,angle,Alpha(accent,230*a),1.3f);Ring(g,n,Math.Max(2,radius-4),angle,Alpha(accent,80*a),.6f);}
    double f=Envelope(t,.75,.84,.9,1);if(f>0)Ring(g,n,r-1,angle,Alpha(accent,120*f),1.5f);
   }
  }finally{g.Restore(state);}
 }
}

sealed class ChaosBounce {
 public const float ImageSize=66;
 const float Radius=ImageSize*118f/256f;
 readonly PointF[] shape;
 readonly Wall[] walls;
 PointF center=new PointF(347,105),velocity=new PointF(21,13);
 double lastTime=Double.NaN;
 public PointF Center{get{return center;}}
 public PointF Velocity{get{return velocity;}}
 public PointF[] Vertices{get{return Array.ConvertAll(shape,p=>Add(center,p));}}
 sealed class Axis {
  public PointF Normal;public double Min,Max,ShapeMin,ShapeMax;
 }
 sealed class Wall {public Axis[] Axes;}
 static PointF Add(PointF a,PointF b){return new PointF(a.X+b.X,a.Y+b.Y);}
 static PointF Sub(PointF a,PointF b){return new PointF(a.X-b.X,a.Y-b.Y);}
 static PointF Scale(PointF p,double k){return new PointF((float)(p.X*k),(float)(p.Y*k));}
 static double Dot(PointF a,PointF b){return (double)a.X*b.X+(double)a.Y*b.Y;}
 static PointF Normal(PointF edge){double length=Math.Sqrt(Dot(edge,edge));return new PointF((float)(-edge.Y/length),(float)(edge.X/length));}
 public ChaosBounce(PointF[] panel){
  shape=Enumerable.ToArray(Enumerable.Range(0,8).Select(i=>{double a=(-67.5+45*i)*Math.PI/180;return new PointF((float)(Radius*Math.Cos(a)),(float)(Radius*Math.Sin(a)));}));
  // Match the inside of the panel's two-pixel border, including its recessed corner.
  double orientation=0;for(int i=0;i<panel.Length;i++){var a=panel[i];var b=panel[(i+1)%panel.Length];orientation+=(double)a.X*b.Y-(double)a.Y*b.X;}
  var inset=new PointF[panel.Length];
  for(int i=0;i<panel.Length;i++){
   var p=panel[i];var a=Scale(Normal(Sub(p,panel[(i+panel.Length-1)%panel.Length])),Math.Sign(orientation));
   var b=Scale(Normal(Sub(panel[(i+1)%panel.Length],p)),Math.Sign(orientation));
   inset[i]=Add(p,Scale(Add(a,b),1/(1+Dot(a,b))));
  }
  walls=new Wall[inset.Length];
  for(int i=0;i<inset.Length;i++){
   var a=inset[i];var b=inset[(i+1)%inset.Length];
   var normals=new List<PointF>{Normal(Sub(b,a))};
   for(int j=0;j<shape.Length;j++)normals.Add(Normal(Sub(shape[(j+1)%shape.Length],shape[j])));
   walls[i]=new Wall{Axes=Enumerable.ToArray(normals.Select(n=>new Axis{Normal=n,Min=Math.Min(Dot(a,n),Dot(b,n)),Max=Math.Max(Dot(a,n),Dot(b,n)),ShapeMin=shape.Min(p=>Dot(p,n)),ShapeMax=shape.Max(p=>Dot(p,n))}))};
  }
 }
 // Sweep the visible octagon against each finite wall segment. Testing both sets
 // of axes handles vertex-to-edge contact, including the recess in the screen.
 bool Collision(Wall wall,double duration,out double hit,out PointF normal){
  hit=Double.NegativeInfinity;normal=PointF.Empty;double exit=Double.PositiveInfinity;
  foreach(var axis in wall.Axes){
   double position=Dot(center,axis.Normal),speed=Dot(velocity,axis.Normal);
   double low=axis.Min-position-axis.ShapeMax,high=axis.Max-position-axis.ShapeMin;
   if(Math.Abs(speed)<1e-7){if(low>0||high<0)return false;continue;}
   double a=low/speed,b=high/speed;if(a>b){double swap=a;a=b;b=swap;}
   if(a>hit){hit=a;normal=axis.Normal;}
   exit=Math.Min(exit,b);if(hit>exit)return false;
  }
  return hit>=-1e-6&&hit<=duration&&exit>=0&&!normal.IsEmpty;
 }
 public void Advance(double duration){
  for(int iteration=0;duration>1e-7&&iteration<16;iteration++){
   double earliest=duration;PointF normal=PointF.Empty;
   foreach(var wall in walls){double hit;PointF axis;if(Collision(wall,earliest,out hit,out axis)){earliest=Math.Max(0,hit);normal=axis;}}
   if(normal.IsEmpty){center=Add(center,Scale(velocity,duration));break;}
   // Stay a tiny fraction of a pixel inside the panel to avoid rounding into a wall.
   double travel=Math.Max(0,earliest-0.00002);center=Add(center,Scale(velocity,travel));
   velocity=Sub(velocity,Scale(normal,2*Dot(velocity,normal)));duration-=earliest;
  }
 }
 public PointF Step(double time){
  if(!Double.IsNaN(lastTime)&&time>0&&lastTime>0&&time>=lastTime)Advance(Math.Min(.25,time-lastTime));
  lastTime=time;return center;
 }
}

sealed class ChatLogMerge {
 sealed class Pending {
  public TrackedChatMessage Message;public DateTime At;public bool FromLog,Emitted,Paired;
 }
 readonly List<Pending> items=new List<Pending>();
 static readonly Regex Channels=new Regex(@"(?i)^(?:\[Система безопасности\]|\[ПЕЙДЖЕР[^\]]*\]|\[РП-ЧАТ\]|[\[(]L?OOC[\])]|>?\[РАЦИЯ\]|\((?:Ш[её]пот|Крик)\))");
 public static bool IsChannel(string text){return Channels.IsMatch(text);}
 public void Clear(){items.Clear();}
 static string Key(string value){return Regex.Replace(value,@"\s+","");}
 static bool Matches(string log,string screen){
  string a=Key(log),b=Key(screen);
  return a==b||(b.Length>=12&&a.StartsWith(b,StringComparison.Ordinal)&&Regex.IsMatch(screen,@":\s*\S|^\[Система безопасности\]"));
 }
 static TrackedChatMessage Merge(string text,TrackedChatMessage screen){
  var result=new TrackedChatMessage{Text=text,Colors=Enumerable.Repeat(Color.Empty,text.Length).ToList()};
  if(screen.Colors!=null){
   int j=0;
   for(int i=0;i<text.Length&&j<screen.Text.Length&&j<screen.Colors.Count;i++){
    if(Char.IsWhiteSpace(text[i])){if(Char.IsWhiteSpace(screen.Text[j]))j++;continue;}
    while(j<screen.Text.Length&&Char.IsWhiteSpace(screen.Text[j]))j++;
    if(j==screen.Text.Length||j==screen.Colors.Count||screen.Text[j]!=text[i])break;
    result.Colors[i]=screen.Colors[j++];
   }
  }
  MessageColors.ReadName(text,result.Colors,result.Names);return result;
 }
 public void Log(string text,DateTime now){Add(new TrackedChatMessage{Text=text},true,now);}
 public void Screen(TrackedChatMessage message,DateTime now){Add(message,false,now);}
 void Add(TrackedChatMessage message,bool fromLog,DateTime now){
  items.RemoveAll(x=>(now-x.At).TotalSeconds>18);
  var match=items.Where(x=>!x.Paired&&x.FromLog!=fromLog&&Matches(fromLog?message.Text:x.Message.Text,fromLog?x.Message.Text:message.Text)).OrderByDescending(x=>Key(x.Message.Text)==Key(message.Text)).ThenBy(x=>x.At).FirstOrDefault();
  if(match!=null){
   match.Paired=true;
   if(!match.Emitted){match.Message=fromLog?Merge(message.Text,match.Message):Merge(match.Message.Text,message);match.FromLog=true;}
   return;
  }
  items.Add(new Pending{Message=message,FromLog=fromLog,At=now});
 }
 public List<TrackedChatMessage> Drain(DateTime now){
  var ready=new List<TrackedChatMessage>();
  bool waitingSecurity=false;
  foreach(var item in items){
   if(item.Emitted)continue;
   bool security=item.Message.Text.StartsWith("[Система безопасности]",StringComparison.OrdinalIgnoreCase);
   bool waiting=!item.Paired&&(now-item.At).TotalSeconds<(item.FromLog?1.2:2.5);
   if(security&&(waiting||waitingSecurity)){waitingSecurity=true;continue;}
   if(waiting)continue;
   item.Emitted=true;ready.Add(item.Message);
  }
  items.RemoveAll(x=>(now-x.At).TotalSeconds>18);return ready;
 }
}

sealed class ChatTracking {
 sealed class Track {
  public PhysicalChatRow Best;public int Y,Stable;public DateTime Last;public bool Emitted;
 }
 sealed class Group {
  public readonly List<Track> Rows=new List<Track>();public readonly List<Color> Colors=new List<Color>();public string Text="";
  public Track Last{get{return Rows[Rows.Count-1];}}
  public void Add(Track row){
   string raw=row.Best.Text,value=raw.Trim();int leading=raw.Length-raw.TrimStart().Length;
   if(Text.Length>0){Text+=" ";Colors.Add(Color.Empty);}Text+=value;
   Colors.AddRange(row.Best.Colors.Skip(leading).Take(value.Length));Rows.Add(row);
  }
 }
 readonly List<Track> tracks=new List<Track>(); DateTime blankSince=DateTime.MinValue;
 static readonly Regex Header=new Regex(@"(?i)^(?:\[(?:Система безопасности|ПЕЙДЖЕР[^\]]*|РП-ЧАТ|DarkRP|IGS|[!#])\]|[\[(]L?OOC[\])]|[>\[]+РАЦИЯ|◄\||Колесо\s+Фортуны\b|\((?:Ш[её]пот|Крик)\))");
 static readonly Regex SecurityValue=new Regex(@"\[\s*[-−–—]?\d+\s*/\s*\d+\s*\]");
 static readonly Regex Speech=new Regex(@"^[\p{L}\d_][^\[\]<>]{0,69}?:\s+\S");
 static bool Security(string text){return text.StartsWith("[Система безопасности]",StringComparison.OrdinalIgnoreCase);}
 static bool Pager(string text){return text.StartsWith("[ПЕЙДЖЕР",StringComparison.OrdinalIgnoreCase);}
 static bool JoinLeave(string text){return text.StartsWith("◄|");}
 static bool TaggedSpeech(string text){return Regex.IsMatch(text,@"(?i)^(?:[\[(]L?OOC[\])]|\[РП-ЧАТ\]|[>\[]+РАЦИЯ|\((?:Ш[её]пот|Крик)\))");}
 static bool AdminTail(string text){return Regex.IsMatch(text,@"(?i)\b(?:вернул[аи]?\s+на|телепортировал[аи]?|установил[аи]?\s+для\s+.+?\s+роль\s*[-–—:]|выдал[аи]?\s+(?:наказание|предупреждение|бан))\s*$");}
 static bool Similar(PhysicalChatRow observed,PhysicalChatRow prior){
  if(observed.Text==prior.Text&&observed.First==prior.First)return true;
  if(!observed.Damaged)return false;
  int offset=(observed.First-prior.First)/Math.Max(1,prior.Pitch),matched=0;
  for(int j=0;j<observed.Text.Length;j++){
   char c=observed.Text[j];if(c==' ')continue;int i=j+offset;
   if(i<0||i>=prior.Text.Length||prior.Text[i]!=c)return false;matched++;
  }
  return matched>=2;
 }
 public void Clear(){tracks.Clear();blankSince=DateTime.MinValue;}
 void Expire(DateTime now){tracks.RemoveAll(t=>(now-t.Last).TotalSeconds>14);}
 public void Obscured(DateTime now){blankSince=DateTime.MinValue;Expire(now);}
 int Shift(List<PhysicalChatRow> rows){
  int step=rows[0].Pitch==10?15:21,best=0,score=0;
  int min=tracks.Count==0?int.MaxValue:tracks.Min(t=>t.Y);
  bool grew=rows.Count>tracks.Count;
  for(int shift=0;shift<=step*20;shift+=step){
   int value=0;
   foreach(var row in rows){var match=tracks.FirstOrDefault(t=>t.Y-shift==row.Y&&Similar(row,t.Best));if(match!=null)value+=row.Damaged?1:Math.Min(45,row.Text.Length)+2;}
   if(value>score||value>0&&value==score&&grew&&rows[0].Y<min&&shift>best){score=value;best=shift;}
  }
  return best;
 }
 static bool SameColor(Color x,Color y){int r=x.R-y.R,g=x.G-y.G,b=x.B-y.B;return r*r+g*g+b*b<35*35;}
 // The body of a player message is a single color; the sender and channel may use a different color.
 static bool BodyStarted(string text){
  string unit,body;if(AeProtocol.TryMessage(text,out unit,out body))return body.Length>0;
  return Regex.IsMatch(text,@":\s+\S")||TaggedSpeech(text)&&Regex.IsMatch(text,@":\s*\S");
 }
 static bool BodyContinuation(PhysicalChatRow prior,PhysicalChatRow next){
  return !prior.LastColor.IsEmpty&&!next.FirstColor.IsEmpty&&next.Colors.Where(c=>!c.IsEmpty).All(c=>c.ToArgb()==prior.LastColor.ToArgb());
 }
 static bool Wrap(Group prior,Track next){
  var p=prior.Last.Best;var n=next.Best;string text=prior.Text,s=n.Text.Trim();
  if(prior.Last.Emitted!=next.Emitted||n.Y-p.Y!=(p.Pitch==10?15:21)||Header.IsMatch(s))return false;
  bool player=Pager(text)||TaggedSpeech(text)||Speech.IsMatch(text)&&!LocalAction.Admin(text)&&!LocalAction.Starts(text);
  bool body=player&&BodyStarted(text);
  // Even an apparent word wrap or an AE continuation cannot override a body color boundary.
  if(body&&!BodyContinuation(p,n))return false;
  if(AeProtocol.CanJoin(text,s)||LocalAction.AdminCanJoin(text,s)||LocalAction.AdminMetadata(s)&&LocalAction.Admin(text))return true;
  if(JoinLeave(text))return !text.EndsWith("|►")&&Regex.IsMatch(s,@"(?i)(?:Присоединился|Вышел|сервер[ау]|\|►)");
  if(AdminTail(text))return true;
  if(LocalAction.Starts(s)||SpeechProtocol.IsTagged(s))return false;
  int word=s.TakeWhile(c=>!char.IsWhiteSpace(c)).Count();
  bool wrapped=p.Last+p.Pitch*(word+1)>p.Right-p.Pitch;
  if(Security(text))return SameColor(p.LastColor,n.FirstColor)&&(!Complete(text)||wrapped||Regex.IsMatch(s,@"(?i)^(?:прочности|прочность|\[?[-−]?\d+/|кислотные насосы|SCP-\d+)"));
  if(player&&!body)return SameColor(p.LastColor,n.FirstColor);
  if(player)return !Speech.IsMatch(s)&&(wrapped||p.Text.Length>=14);
  if(LocalAction.Complete(text))return false;
  if(Speech.IsMatch(s))return false;
  return wrapped&&SameColor(p.LastColor,n.FirstColor);
 }
 static bool Complete(string text){
  if(text.Length<3)return false;
  if(Security(text)){
   if(Regex.IsMatch(text,@"(?i)кислотные\s+насосы"))return Regex.Matches(text,@"\[\s*[0-6]\s*/\s*6\s*\]").Count==3;
   if(Regex.IsMatch(text,@"(?i)SCP[- ]?\d+.*(?:двер|загрязняет|прочност|поврежд|коррози|проверялась|сегмент)")){
    if(Regex.IsMatch(text,@"(?i)(?:сломал[аи]?|сломаны|СРОЧНО\s+ПОЧИНИТЕ|сбежал)"))return true;
    if(!SecurityValue.IsMatch(text))return false;
    if(Regex.IsMatch(text,@"(?i)загрязняет")&&!Regex.IsMatch(text,@"\[\d+/∞\]"))return false;
    return true;
   }
   if(Regex.IsMatch(text,@"(?i)SCP[- ]?\d+.*ломает|неизвестное\s+вещество|давно\s+не\s+(?:приводили|проверялась)|подвергается\s+коррозии"))return SecurityValue.IsMatch(text);
   return Regex.IsMatch(text,@"[.!?]$|\]$")||text.Length>45;
  }
  if(Pager(text))return Regex.IsMatch(text,@"^\[ПЕЙДЖЕР[^\]]*\]\s*.+?:\s*\S+");
  if(JoinLeave(text))return text.EndsWith("|►")&&Regex.IsMatch(text,@"(?i)(?:Присоединился|Вышел)\(а(?:сь)?\).+сервер");
  var ae=AeProtocol.Read(text);if(ae!=null)return ae.Kind!=AeEventKind.Incomplete;
  if(LocalAction.AdminIncomplete(text)||AdminTail(text))return false;
  if(TaggedSpeech(text))return Regex.IsMatch(text,@":\s*\S+");
  if(Char.IsPunctuation(text[0])&&!Header.IsMatch(text)&&!LocalAction.Starts(text))return false;
  return true;
 }
 public List<TrackedChatMessage> Update(GridFrame frame,DateTime now){
  var result=new List<TrackedChatMessage>();Expire(now);
  var rows=frame.Physical.OrderBy(r=>r.Y).ToList();if(rows.Count==0){if(frame.ClearBackdrop){if(blankSince==DateTime.MinValue)blankSince=now;if((now-blankSince).TotalSeconds>=2)tracks.Clear();}else blankSince=DateTime.MinValue;return result;}blankSince=DateTime.MinValue;
  int shift=Shift(rows);foreach(var track in tracks)track.Y-=shift;tracks.RemoveAll(t=>t.Y<0);
  var visible=new List<Track>();
  foreach(var row in rows){
   var track=tracks.FirstOrDefault(t=>t.Y==row.Y);
   if(track!=null&&(Similar(row,track.Best)||row.Damaged)){
    track.Last=now;
    if(!row.Damaged){if(track.Best.Text==row.Text)track.Stable++;else track.Stable=1;track.Best=row;}
    visible.Add(track);continue;
   }
   if(row.Damaged)continue;
   if(track!=null)tracks.Remove(track);
   track=new Track{Y=row.Y,Best=row,Last=now,Stable=1};tracks.Add(track);visible.Add(track);
  }
  // Use track positions, even if originally found on an earlier frame.
  foreach(var track in visible)track.Best.Y=track.Y;
  var groups=new List<Group>();
  foreach(var track in visible.OrderBy(t=>t.Y)){
   var group=groups.LastOrDefault();if(group==null||!Wrap(group,track)){group=new Group();groups.Add(group);}group.Add(track);
  }
  foreach(var group in groups){
   if(group.Rows.Any(t=>t.Emitted))continue;
   if(group.Rows.Any(t=>t.Stable<2)||!Complete(group.Text))continue;
   // A continuation that starts at a missing previous row is not a new message.
   if(!Header.IsMatch(group.Text)&&!LocalAction.Starts(group.Text)&&!Speech.IsMatch(group.Text)&&Regex.IsMatch(group.Text,@"(?i)^(?:прочности|изначальное место|кислотные насосы|активировался\.\s+Причина|двери\s+осталось|приводили материал|повреждены\.|сервер[ау]\s*\|)"))continue;
   var message=new TrackedChatMessage{Text=group.Text,Colors=group.Colors};
   foreach(var track in group.Rows)track.Emitted=true;
   MessageColors.ReadName(group.Text,group.Colors,message.Names);result.Add(message);
  }
  return result;
 }
}














enum PlayerFaction {Neutral,Foundation,Chaos}
sealed class OwnRoleTracker {
 public string Nickname{get;private set;}
 public string Role{get;private set;}
 public bool Confirmed{get;private set;}
 public bool NeedsStatus{get;private set;}
 string root,configName;
 bool onServer;
 public PlayerFaction Faction{get{return Confirmed&&onServer?Classify(Role):PlayerFaction.Neutral;}}
 static readonly Regex Job=new Regex(@"^\[DarkRP\]\s+(.+?)\s+стал[а]?\s+(.+)!\s*$",RegexOptions.IgnoreCase);
 static readonly Regex NameSetting=new Regex(@"(?im)^\s*name\s+""([^""\r\n]+)""");
 static readonly Regex NameReply=new Regex(@"(?im)^\s*""?name""?\s*=\s*""([^""\r\n]+)""");
 static readonly Regex Connect=new Regex(@"(?i)^Connected to\s+(\S+)");
 static readonly Regex StatusAddress=new Regex(@"(?im)^udp/ip\s*:\s*(\S+)");
 static readonly Regex StatusName=new Regex(@"(?m)^#\s+\d+\s+""([^""\r\n]+)""\s+\S+");
 static readonly Regex StatusPlayers=new Regex(@"(?im)^players\s*:\s*(\d+)\s+humans?,\s*(\d+)\s+bots?");
 static bool IsServer(string address){return String.Equals(address.TrimEnd('.'),Area74Steam.Server,StringComparison.OrdinalIgnoreCase);}
 public static bool IsControlLine(string line){return line.StartsWith("Connecting to ",StringComparison.OrdinalIgnoreCase)||line.StartsWith("Restoring gamemode to sandbox",StringComparison.OrdinalIgnoreCase)||line.StartsWith("Disconnected from server",StringComparison.OrdinalIgnoreCase);}
 public static PlayerFaction Classify(string role){
  string value=(role??"").Trim();
  if(Regex.IsMatch(value,@"(?i)\bПХ\b|повстан(?:ец|цев|цы)\s+хаоса|Chaos\s+Insurgency"))return PlayerFaction.Chaos;
  if(Regex.IsMatch(value,@"(?i)^(?:SCP\b|Класс\s*[DД]\b|НОН[- ]РП|Наблюдатель|МОК\b)"))return PlayerFaction.Neutral;
  if(Regex.IsMatch(value,@"(?i)^(?:Работник(?:\s+фонда)?|Уборщик|Грузчик|Робот-пылесос|Лаборант|Специалист по содержанию|Техник КС|Автономный Экзоскелет|Офисный клерк|Уч[её]ный\s*\([ABCАВС]\)|Уч[её]ный|Старший научный сотрудник(?:\([ABCАВС]\))?|Сотрудник фонда|Младший научный сотрудник|Научный сотрудник|Медицинский сотрудник|Инженер фонда|Начальник сектора|Директор(?:\s+.*)?|МОГ\b.*|.+\b(?:СБ|ТГ|СВБ)\b.*)$"))return PlayerFaction.Foundation;
  return PlayerFaction.Neutral;
 }
 public static bool ChaosPager(string header,string profession){return Regex.IsMatch(header??"",@"(?i)\bПХ\b|хаос|Chaos|Insurgency")||Classify(profession)==PlayerFaction.Chaos;}
 public OwnRoleTracker(){Reset();}
 public void Reset(){root=null;configName=null;Nickname="";Role="";Confirmed=false;NeedsStatus=true;onServer=false;}
 public void Open(string directory,DateTime gameStarted){
  Reset();root=directory;RefreshConfig();
  if(String.IsNullOrEmpty(root))return;
  try{string log=Path.Combine(root,"console.log");if(File.Exists(log)&&File.GetLastWriteTimeUtc(log)>=gameStarted.AddSeconds(-1))Replay(log);}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 void Replay(string log){
  using(var f=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   f.Position=Math.Max(0,f.Length-8*1024*1024);using(var r=new StreamReader(f,Encoding.UTF8)){if(f.Position>0)r.ReadLine();string line;while((line=r.ReadLine())!=null)ObserveLine(line);}
  }
  Confirmed=false;NeedsStatus=true;
 }
 public void RefreshConfig(){
  if(String.IsNullOrEmpty(root))return;
  try{var match=NameSetting.Match(File.ReadAllText(Path.Combine(root,"cfg","config.cfg"),Encoding.UTF8));if(!match.Success)return;string value=match.Groups[1].Value.Trim();if(value.Length==0||value==configName)return;configName=value;SetName(value);}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 void SetName(string name){
  if(String.IsNullOrWhiteSpace(name)||String.Equals(name,Nickname,StringComparison.Ordinal))return;
  bool previousIdentityConfirmed=Confirmed&&onServer;
  Nickname=name.Trim();Confirmed=false;NeedsStatus=true;if(!previousIdentityConfirmed)Role="";
  // The local player may rename without changing role. When initial identity was unavailable, recover the last event in the current connection.
  if(String.IsNullOrEmpty(Role)&&onServer&&root!=null)try{Replay(Path.Combine(root,"console.log"));}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 public bool Observe(string updates){
  string before=Nickname+"\n"+Role+"\n"+Faction;foreach(string line in updates.Split('\n'))ObserveLine(line.Trim());
  return before!=Nickname+"\n"+Role+"\n"+Faction;
 }
 void ObserveLine(string line){
  var connected=Connect.Match(line);
  if(connected.Success){Role="";onServer=IsServer(connected.Groups[1].Value);Confirmed=false;NeedsStatus=onServer;return;}
  if(IsControlLine(line)||line.StartsWith("Disconnect: ",StringComparison.OrdinalIgnoreCase)){
   Role="";onServer=false;Confirmed=false;NeedsStatus=true;return;
  }
  if(!onServer||Nickname.Length==0)return;
  var role=Job.Match(line);
  if(role.Success&&String.Equals(role.Groups[1].Value.Trim(),Nickname,StringComparison.Ordinal))Role=role.Groups[2].Value.Trim();
 }
 public static bool CompleteStatus(string response){
  var address=StatusAddress.Match(response);if(!address.Success)return false;
  if(!IsServer(address.Groups[1].Value))return true;
  var players=StatusPlayers.Match(response);int humans,bots;
  if(!players.Success||!Int32.TryParse(players.Groups[1].Value,out humans)||!Int32.TryParse(players.Groups[2].Value,out bots))return false;
  return StatusName.Matches(response).Count>=humans+bots;
 }
 public void ProbeResult(string response,bool status){
  var name=NameReply.Match(response);if(name.Success)SetName(name.Groups[1].Value);
  if(!status||!CompleteStatus(response))return;
  var address=StatusAddress.Match(response);
  if(!IsServer(address.Groups[1].Value)){onServer=false;Confirmed=false;Role="";NeedsStatus=true;return;}
  // There is no unique identifier in DarkRP role announcements. Refuse to guess when the nickname is duplicated.
  int count=StatusName.Matches(response).Cast<Match>().Count(x=>String.Equals(x.Groups[1].Value,Nickname,StringComparison.Ordinal));
  onServer=true;Confirmed=Nickname.Length>0&&count==1;NeedsStatus=!Confirmed;
 }
 public string Caption{get{return "Игрок: "+(Nickname.Length==0?"—":Nickname)+" · "+(Role.Length==0?"роль неизвестна":Role)+(Role.Length>0&&!Confirmed?" (не подтверждена)":"");}}
}

partial class Controller {
 void StartOwnRole(uint id){
  ownRole.Reset();identityRoot=null;nextIdentity=DateTime.MinValue;nextNameConfig=DateTime.MinValue;
  if(id!=0)try{using(var game=System.Diagnostics.Process.GetProcessById((int)id)){identityRoot=Path.Combine(Path.GetDirectoryName(game.MainModule.FileName),"garrysmod");ownRole.Open(identityRoot,game.StartTime.ToUniversalTime());}}catch(Exception){}
  ApplyFaction();
 }
 void ApplyFaction(){
  ownRoleLabel.Text=ownRole.Caption;
  if(hud.Faction==ownRole.Faction)return;
  hud.Faction=ownRole.Faction;hud.page=0;hud.alt=false;if(!normalArea.IsEmpty)hud.Fit(normalArea);hud.Invalidate();
  if(hud.Faction!=PlayerFaction.Foundation){HideDocks();if(rageOverlay.Visible)rageOverlay.Hide();}
  if(hud.Faction==PlayerFaction.Neutral&&radio.Visible)radio.Hide();
 }
 async void ProbeOwnRole(IntPtr game,uint id){
  nextIdentity=DateTime.UtcNow.AddSeconds(ownRole.NeedsStatus?12:30);
  if(identityRoot==null||!Known(game,id)||GetForegroundWindow()!=game)return;
  identityBusy=true;string file=Path.Combine(identityRoot,"cfg","area74_send.cfg"),log=Path.Combine(identityRoot,"console.log"),original=null,payload=null;
  try{
   original=File.ReadAllText(file);if(!Regex.IsMatch(original,@"\Aecho AREA74_(?:IDLE|TEST_\d+|CHECK_[a-f0-9]+)\s*\z"))return;
   bool status=ownRole.NeedsStatus;string token="AREA74_SELF_"+Guid.NewGuid().ToString("N");payload="echo "+token+"_BEGIN\r\nname\r\n"+(status?"status\r\n":"")+"echo "+token+"_END\r\n";
   File.WriteAllText(file,payload,Encoding.ASCII);if(!await GameChat.Trigger(game)||!await WaitLog(log,token+"_END"))return;
   if(closing||!Known(game,id))return;
   string tail=PositionTail(log,256*1024);int end=tail.LastIndexOf(token+"_END",StringComparison.Ordinal),begin=end<0?-1:tail.LastIndexOf(token+"_BEGIN",end,StringComparison.Ordinal);
   if(begin<0)return;
   ownRole.ProbeResult(tail.Substring(begin,end-begin),false);
   if(status){
    // The server's status reply commonly follows the END echo. Wait for the complete player list.
    DateTime deadline=DateTime.UtcNow.AddSeconds(3);
    while(!closing&&Known(game,id)&&DateTime.UtcNow<deadline){
     tail=PositionTail(log,256*1024);begin=tail.LastIndexOf(token+"_BEGIN",StringComparison.Ordinal);
     if(begin>=0){string response=tail.Substring(begin);if(OwnRoleTracker.CompleteStatus(response)){ownRole.ProbeResult(response,true);break;}}
     await Task.Delay(60);
    }
   }
   if(!status&&ownRole.NeedsStatus)nextIdentity=DateTime.UtcNow.AddSeconds(1);ApplyFaction();
  }catch(IOException){}catch(UnauthorizedAccessException){}
  finally{if(original!=null&&payload!=null)try{if(File.Exists(file)&&File.ReadAllText(file)==payload)File.WriteAllText(file,original,Encoding.ASCII);}catch(IOException){}catch(UnauthorizedAccessException){}identityBusy=false;}
 }
}
