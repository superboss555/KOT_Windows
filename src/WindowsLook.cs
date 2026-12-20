using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace KOT {
  [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IDesktopWallpaper {
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)]string monitor,[MarshalAs(UnmanagedType.LPWStr)]string wallpaper);
    [return:MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)]string monitor);
    [return:MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
    uint GetMonitorDevicePathCount();
    void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)]string monitor,out Rect rect);
    void SetBackgroundColor(uint color);
    uint GetBackgroundColor();
    void SetPosition(int position);
    int GetPosition();
    void SetSlideshow(IntPtr items);
    IShellItemArray GetSlideshow();
    void SetSlideshowOptions(uint options,uint interval);
    void GetSlideshowOptions(out uint options,out uint interval);
    void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)]string monitor,int direction);
    uint GetStatus();
    void Enable([MarshalAs(UnmanagedType.Bool)]bool enabled);
  }
  [ComImport,Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IShellItemArray {
    void BindToHandler();void GetPropertyStore();void GetPropertyDescriptionList();void GetAttributes();
    uint GetCount();
    IShellItem GetItemAt(uint index);
  }
  [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IShellItem {
    void BindToHandler();void GetParent();
    [return:MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint format);
  }
  [StructLayout(LayoutKind.Sequential)]
  struct Rect {public int Left,Top,Right,Bottom;}

  sealed class WindowsLook:IWindowsLook {
    const string Personalize=@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    const string WallpaperKey=@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
    const string Accent=@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    const string Dwm=@"Software\Microsoft\Windows\DWM";
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName="KOTWindows";
    static readonly string[][] Values={
      new[]{"AppsUseLightTheme","SystemUsesLightTheme","ColorPrevalence"},
      new[]{"AccentPalette","AccentColorMenu","StartColorMenu"},
      new[]{"AccentColor","ColorizationColor","ColorPrevalence","AutomaticColorization"}
    };
    static readonly string[] Keys={Personalize,Accent,Dwm};

    static IDesktopWallpaper Open() {
      return (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"),true));
    }
    static object Get(string key,string name) {
      using(var k=Registry.CurrentUser.OpenSubKey(key))return k==null?null:k.GetValue(name);
    }
    // Только чтение: для предпросмотра не сохраняем снимок и не меняем оформление.
    public static WallpaperView ReadDesktop() {
      var d=Open();
      try{
        uint flags=d.GetStatus();
        string id=PrimaryMonitor(d);
        var background=Get(WallpaperKey,"BackgroundType");
        var tone=Get(Personalize,"AppsUseLightTheme");
        bool enabled=(flags&1)!=0;
        return new WallpaperView {
          Path=enabled?d.GetWallpaper(id):null,
          Background=ColorTranslator.FromWin32(unchecked((int)d.GetBackgroundColor())),
          Light=!(tone is int)||(int)tone!=0,
          Note=(flags&2)!=0?"Текущий кадр слайд-шоу":background is int && (int)background==3?"Windows Spotlight":null
        };
      }finally{Marshal.ReleaseComObject(d);}
    }
    public static void RefreshArt(string app,LayerStyle style=null,Phase? active=null,ISet<string> added=null,Action<MonitorState> remember=null) {
      if(style==null)style=new Session(new WindowsLook(),app,Uninstaller.UserData).Config.Layers.Desktop;
      var d=Open();
      try{
        uint flags=d.GetStatus();
        if((flags&1)==0||(flags&2)!=0)return;
        uint count=d.GetMonitorDevicePathCount();
        for(uint i=0;i<count;i++){
          string id=d.GetMonitorDevicePathAt(i);
          string current=d.GetWallpaper(id);
          string replacement=Looks.RefreshPath(app,current);
          Phase oldPhase;
          if(active.HasValue&&added!=null&&added.Contains(id)){
            if(replacement==null&&!WallpaperLayout.TryCachedPhase(current,out oldPhase)&&
                !Array.Exists(Looks.Files,file=>PathsEqual(current,Path.Combine(app,"assets",Looks.ArtPack,file))||
                  PathsEqual(current,Path.Combine(app,"assets",Looks.ArtPack,"static",Path.ChangeExtension(file,".png")))))
              remember(new MonitorState{Id=id,Wallpaper=current});
            replacement=Looks.ApplyImagePath(app,active.Value);
          }
          if(replacement==null&&WallpaperLayout.TryCachedPhase(current,out oldPhase))
            replacement=Looks.ApplyImagePath(app,oldPhase);
          if(replacement==null&&!String.IsNullOrEmpty(current))
            foreach(Phase phase in Enum.GetValues(typeof(Phase))){
              string standard=Looks.ApplyImagePath(app,phase);
              if(PathsEqual(current,standard)||PathsEqual(current,Looks.ImagePath(app,phase))){
                replacement=standard;break;
              }
            }
          if(replacement!=null&&File.Exists(replacement)){
            replacement=WallpaperLayout.NativeFrame(replacement,Display(d,id),style);
            if(!PathsEqual(current,replacement))d.SetWallpaper(id,replacement);
            if(!PathsEqual(d.GetWallpaper(id),replacement))
              throw new IOException("Wallpaper update did not persist.");
          }
        }
      }finally{Marshal.ReleaseComObject(d);}
    }
    internal static void TrimFrames(IEnumerable<string> original){
      try{
        var paths=new List<string>(original);
        paths.Add(LockScreenSync.ReadImage());
        var d=Open();
        try{
          for(uint i=0;i<d.GetMonitorDevicePathCount();i++)paths.Add(d.GetWallpaper(d.GetMonitorDevicePathAt(i)));
        }finally{Marshal.ReleaseComObject(d);}
        WallpaperLayout.TrimFrames(paths);
      }catch(Exception ex){Diagnostics.Warning("FRAME_CACHE","cleanup skipped",ex);}
    }
    static DisplayTarget Display(IDesktopWallpaper d,string id){
      Rect rect;d.GetMonitorRECT(id,out rect);
      var bounds=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
      return new DisplayTarget(id,bounds,System.Windows.Forms.Screen.FromRectangle(bounds).WorkingArea);
    }
    internal static List<DisplayTarget> Displays(){
      var d=Open();
      try{
        var list=new List<DisplayTarget>();
        uint count=d.GetMonitorDevicePathCount();
        for(uint i=0;i<count;i++){
          var target=Display(d,d.GetMonitorDevicePathAt(i));
          if(target.Size.Width>0&&target.Size.Height>0)list.Add(target);
        }
        list.Sort((a,b)=>a.Bounds.Location==Point.Empty?-1:b.Bounds.Location==Point.Empty?1:String.CompareOrdinal(a.Id,b.Id));
        if(list.Count==0)throw new IOException("Нет подключённых мониторов.");
        return list;
      }finally{Marshal.ReleaseComObject(d);}
    }
    static string PrimaryMonitor(IDesktopWallpaper d) {
      uint count=d.GetMonitorDevicePathCount();
      if(count==0) throw new InvalidOperationException("Windows не вернула список мониторов.");
      var main=System.Windows.Forms.Screen.PrimaryScreen;
      for(uint i=0;i<count;i++){
        string id=d.GetMonitorDevicePathAt(i);
        Rect rect;d.GetMonitorRECT(id,out rect);
        if(main!=null&&rect.Left==main.Bounds.Left&&rect.Top==main.Bounds.Top)return id;
      }
      return d.GetMonitorDevicePathAt(0);
    }
    public Original Capture() {
      var d=Open();
      try{
        uint status=d.GetStatus();
        var background=Get(WallpaperKey,"BackgroundType");
        var o=new Original {Enabled=(status&1)!=0,Position=d.GetPosition(),Color=d.GetBackgroundColor(), Monitors=new List<MonitorState>(), Registry=new List<SavedValue>()};
        o.Spotlight=background is int&&(int)background==3;
        if((status&2)!=0){
          o.Slideshow=CaptureSlideshow(d);
          uint options,interval;
          d.GetSlideshowOptions(out options,out interval);
          o.SlideshowOptions=options;o.SlideshowInterval=interval;
        }
        uint count=d.GetMonitorDevicePathCount();
        if(count==0)throw new InvalidOperationException("Не удалось найти монитор.");
        for(uint i=0;i<count;i++){
          string id=d.GetMonitorDevicePathAt(i);
          string image=d.GetWallpaper(id);
          if(!String.IsNullOrEmpty(image)&&!File.Exists(image)){
            if(o.Spotlight||o.Slideshow!=null)image=null;
            else throw new IOException("Исходные обои недоступны. Выберите доступный файл в Windows.");
          }
          o.Monitors.Add(new MonitorState{Id=id,Wallpaper=image??""});
        }
        string primary=PrimaryMonitor(d);
        int main=o.Monitors.FindIndex(x=>x.Id==primary);
        if(main>0){MonitorState first=o.Monitors[main];o.Monitors.RemoveAt(main);o.Monitors.Insert(0,first);}
        for(int i=0;i<Keys.Length;i++)
          foreach(string n in Values[i]) {
            object value=Get(Keys[i],n);
            if(value==null)o.Registry.Add(new SavedValue{Key=Keys[i],Name=n,Kind=0});
            else if(value is int)o.Registry.Add(new SavedValue{Key=Keys[i],Name=n,Kind=4,Data=((int)value).ToString(System.Globalization.CultureInfo.InvariantCulture)});
            else if(value is byte[])o.Registry.Add(new SavedValue{Key=Keys[i],Name=n,Kind=3,Data=Convert.ToBase64String((byte[])value)});
            else throw new IOException("Windows вернула неизвестный формат настройки: "+n);
          }
        return o;
      }finally{Marshal.ReleaseComObject(d);}
    }
    internal static string BuildForLog(){
      const string key=@"Software\Microsoft\Windows NT\CurrentVersion";
      try{using(var k=Registry.LocalMachine.OpenSubKey(key)){
        if(k!=null)return Convert.ToString(k.GetValue("CurrentBuildNumber"))+"."+Convert.ToString(k.GetValue("UBR"));
      }}catch(Exception){}
      return Environment.OSVersion.Version.ToString();
    }
    internal static bool IsSpotlight {
      get{var kind=Get(WallpaperKey,"BackgroundType");return kind is int&&(int)kind==3;}
    }
    static List<string> CaptureSlideshow(IDesktopWallpaper desktop){
      var items=desktop.GetSlideshow();
      if(items==null)throw new IOException("Не удалось сохранить источники слайд-шоу Windows.");
      try{
        var result=new List<string>();
        uint count=items.GetCount();
        if(count==0||count>4096)throw new IOException("Не удалось сохранить список изображений слайд-шоу.");
        for(uint i=0;i<count;i++){
          var item=items.GetItemAt(i);
          try{
            string path=item.GetDisplayName(0x80058000); // SIGDN_FILESYSPATH
            if(!Path.IsPathRooted(path)||!File.Exists(path)&&!Directory.Exists(path))
              throw new IOException("Один из источников слайд-шоу недоступен.");
            result.Add(path);
          }finally{Marshal.ReleaseComObject(item);}
        }
        return result;
      }finally{Marshal.ReleaseComObject(items);}
    }
    static void RestoreSlideshow(IDesktopWallpaper desktop,Original original){
      var paths=original.Slideshow;
      if(paths.Count==0||paths.Count>4096)throw new IOException("Список источников слайд-шоу повреждён.");
      var pidls=new IntPtr[paths.Count];IntPtr array=IntPtr.Zero;
      try{
        for(int i=0;i<paths.Count;i++){
          if(!Path.IsPathRooted(paths[i])||!File.Exists(paths[i])&&!Directory.Exists(paths[i]))
            throw new IOException("Не найден исходный файл или папка слайд-шоу.");
          uint attributes;
          Marshal.ThrowExceptionForHR(SHParseDisplayName(paths[i],IntPtr.Zero,out pidls[i],0,out attributes));
        }
        Marshal.ThrowExceptionForHR(SHCreateShellItemArrayFromIDLists((uint)pidls.Length,pidls,out array));
        desktop.SetPosition(original.Position);
        desktop.SetSlideshow(array);
        desktop.SetSlideshowOptions(original.SlideshowOptions,original.SlideshowInterval);
        if((desktop.GetStatus()&2)==0)throw new IOException("Windows не подтвердила восстановление слайд-шоу.");
        Diagnostics.Info("PHOTO_RESTORE","slideshow");
      }finally{
        if(array!=IntPtr.Zero)Marshal.Release(array);
        foreach(var pidl in pidls)if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);
      }
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern int SHParseDisplayName(string name,IntPtr binding,out IntPtr id,uint mask,out uint attributes);
    [DllImport("shell32.dll")]
    static extern int SHCreateShellItemArrayFromIDLists(uint count,[In]IntPtr[] ids,out IntPtr items);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool SystemParametersInfo(uint action,uint parameter,string value,uint flags);

    static void Dword(string key,string name,int n) {
      using(var k=Registry.CurrentUser.CreateSubKey(key))k.SetValue(name,n,RegistryValueKind.DWord);
    }
    static Color Blend(Color a,Color b,double t) {
      return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
    }
    static int Abgr(Color c) {return unchecked((int)0xff000000)|(c.B<<16)|(c.G<<8)|c.R;}

    // Никаких замен системных файлов, перезапуска Explorer или повышения прав.
    public void Apply(Phase p,string image,LayerStyle style) {
      var d=Open();
      try{
        uint count=d.GetMonitorDevicePathCount();
        if(count==0)throw new IOException("Windows не вернула список мониторов.");
        uint before=d.GetStatus();
        bool changedMode=(before&1)==0||(before&2)!=0||IsSpotlight;
        var targets=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        bool mixed=false;
        for(uint i=0;i<count;i++){
          string id=d.GetMonitorDevicePathAt(i);
          string fitted=WallpaperLayout.NativeFrame(image,Display(d,id),style);
          targets.Add(id,fitted);
          mixed|=!PathsEqual(image,fitted);
        }
        Action fit=()=>{
          if(mixed)foreach(var pair in targets)d.SetWallpaper(pair.Key,pair.Value);
          if(d.GetPosition()!=4)d.SetPosition(4); // Fill
        };
        // Explorer may report the previous background immediately after an accepted write.
        // Neither write depends on the Personalization page being available.
        ApplyVerifiedPhoto(
          ()=>{if(changedMode||!mixed)d.SetWallpaper(null,image);fit();},
          ()=>{
            string common=image;
            if(targets.Count==1)foreach(var pair in targets)common=pair.Value;
            if(!SystemParametersInfo(20,0,common,3))
              throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if(targets.Count>1)fit();
            else if(d.GetPosition()!=4)d.SetPosition(4);
          },
          ()=>{
            if((d.GetStatus()&3)!=1||IsSpotlight)return false;
            foreach(var target in targets)
              if(!PathsEqual(d.GetWallpaper(target.Key),target.Value))return false;
            return true;
          },System.Threading.Thread.Sleep);
        if(changedMode)Diagnostics.Info("PHOTO_SWITCH","photo verified");
      }finally{Marshal.ReleaseComObject(d);}
#if KOT_SHELL_STYLE
      bool light=Looks.Light(p);
      var color=Looks.Accents[(int)p];
      Dword(Personalize,"AppsUseLightTheme",light?1:0);
      Dword(Personalize,"SystemUsesLightTheme",light?1:0);
      Dword(Personalize,"ColorPrevalence",light?0:1);
      var palette=new byte[32];
      var variants=new[]{Blend(color,Color.White,.64),Blend(color,Color.White,.40),Blend(color,Color.White,.20),color,
          Blend(color,Color.Black,.22),Blend(color,Color.Black,.41),Blend(color,Color.Black,.60),Color.Transparent};
      for(int i=0;i<variants.Length;i++){palette[4*i]=variants[i].R;palette[4*i+1]=variants[i].G;palette[4*i+2]=variants[i].B;}
      using(var k=Registry.CurrentUser.CreateSubKey(Accent))k.SetValue("AccentPalette",palette,RegistryValueKind.Binary);
      Dword(Accent,"AccentColorMenu",Abgr(color));
      Dword(Accent,"StartColorMenu",Abgr(variants[4]));
      Dword(Dwm,"AccentColor",Abgr(color));
      Dword(Dwm,"ColorizationColor",color.ToArgb());
      Dword(Dwm,"ColorPrevalence",1);
      Dword(Dwm,"AutomaticColorization",0);
      Broadcast();
#endif
    }
    internal static void ApplyVerifiedPhoto(Action set,Action fallback,Func<bool> confirmed,Action<int> wait){
      try{set();}
      catch(COMException ex){Diagnostics.Warning("PHOTO_COM","checking before using system wallpaper API",ex);}
      if(WaitForPhoto(confirmed,wait))return;
      Diagnostics.Warning("PHOTO_RETRY","trying system wallpaper API after missing confirmation");
      fallback();
      if(!WaitForPhoto(confirmed,wait))
        throw new IOException("Windows не подтвердила применение фона. Настройки оформления не сохранены.");
    }
    static bool WaitForPhoto(Func<bool> confirmed,Action<int> wait){
      for(int i=0;i<7;i++){
        try{if(confirmed())return true;}
        catch(COMException){ } // Explorer can briefly rebuild the desktop.
        if(i<6)wait(100);
      }
      return false;
    }
    public void Restore(Original o) {
      var d=Open();
      try{
        if(o.Slideshow!=null){RestoreSlideshow(d,o);return;}
        if(o.Spotlight&&IsSpotlight)return;
        var before=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var mon in o.Monitors) before[mon.Id]=mon.Wallpaper;
        var common=o.Monitors.Count>0?o.Monitors[0].Wallpaper:"";
        for(uint i=0;i<d.GetMonitorDevicePathCount();i++) {
          string id=d.GetMonitorDevicePathAt(i),path;
          if(!before.TryGetValue(id,out path))path=common;
          if(!String.IsNullOrEmpty(path)&&!File.Exists(path))throw new IOException("Файл исходных обоев больше недоступен: "+path);
        }
        var targets=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        uint count=d.GetMonitorDevicePathCount();
        if(count==0)throw new IOException("Windows не нашла экран для восстановления обоев.");
        bool hasImage=false;
        for(uint i=0;i<count;i++){
          string id=d.GetMonitorDevicePathAt(i),path;
          if(!before.TryGetValue(id,out path))path=common;
          if(!String.IsNullOrEmpty(path)&&!File.Exists(path))throw new IOException("Исходный файл обоев недоступен. Снимок сохранён.");
          targets.Add(id,path);
          hasImage|=!String.IsNullOrEmpty(path);
        }
        bool enable=o.Enabled&&hasImage;
        foreach(var target in targets)
          if((enable||!String.IsNullOrEmpty(target.Value))&&!PathsEqual(target.Value,d.GetWallpaper(target.Key)))
            d.SetWallpaper(target.Key,target.Value??String.Empty);
        if(d.GetBackgroundColor()!=o.Color)d.SetBackgroundColor(o.Color);
        if(d.GetPosition()!=o.Position)d.SetPosition(o.Position);
        if(((d.GetStatus()&1)!=0)!=enable)d.Enable(enable);
        if(((d.GetStatus()&1)!=0)!=enable)
          throw new IOException("Windows не подтвердила состояние рабочего стола. Снимок сохранён.");
        if(enable)foreach(var target in targets)
          if(!PathsEqual(target.Value,d.GetWallpaper(target.Key)))
            throw new IOException("Windows не подтвердила прежние обои. Снимок сохранён.");
      }finally{Marshal.ReleaseComObject(d);}
#if KOT_SHELL_STYLE
      foreach(var v in o.Registry) {
        int keyIndex=Array.IndexOf(Keys,v.Key);
        if(keyIndex<0 || Array.IndexOf(Values[keyIndex],v.Name)<0)throw new IOException("Неизвестная настройка в снимке.");
        using(var k=Registry.CurrentUser.CreateSubKey(v.Key)){
          if(v.Kind==0)k.DeleteValue(v.Name,false);
          else if(v.Kind==4)k.SetValue(v.Name,Int32.Parse(v.Data,System.Globalization.CultureInfo.InvariantCulture),RegistryValueKind.DWord);
          else if(v.Kind==3)k.SetValue(v.Name,Convert.FromBase64String(v.Data),RegistryValueKind.Binary);
          else throw new IOException("Неподдерживаемое значение в снимке.");
        }
      }
      Broadcast();
#endif
    }
    static bool PathsEqual(string first,string second){
      if(String.IsNullOrEmpty(first)||String.IsNullOrEmpty(second))
        return String.IsNullOrEmpty(first)&&String.IsNullOrEmpty(second);
      return String.Equals(Path.GetFullPath(first),Path.GetFullPath(second),StringComparison.OrdinalIgnoreCase);
    }
    public static bool StartsWithWindows {get{return Get(Run,RunName)!=null;}}
    public static void SetStartup(bool on,string exe) {
      using(var k=Registry.CurrentUser.CreateSubKey(Run)){
        if(on)k.SetValue(RunName,"\""+exe+"\" --tray",RegistryValueKind.String);
        else k.DeleteValue(RunName,false);
      }
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,IntPtr wParam,string lParam,uint flags,uint timeout,out UIntPtr result);
    static void Broadcast(){
      // HWND_BROADCAST даёт таймаут каждому окну. Ограничиваем общий срок и уведомляем оболочку первой.
      uint self=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
      var tray=FindWindow("Shell_TrayWnd",null);
      var recipients=new List<IntPtr>();
      EnumWindows((hwnd,data)=>{
        uint owner;GetWindowThreadProcessId(hwnd,out owner);
        if(owner!=0&&owner!=self&&hwnd!=tray&&IsWindowVisible(hwnd))recipients.Add(hwnd);
        return true;
      },IntPtr.Zero);
      var elapsed=System.Diagnostics.Stopwatch.StartNew();
      UIntPtr unused;
      if(tray!=IntPtr.Zero)SendMessageTimeout(tray,0x001a,IntPtr.Zero,"ImmersiveColorSet",0x23,85,out unused);
      System.Threading.Tasks.Parallel.ForEach(recipients,
        new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=8},hwnd=>{
          if(elapsed.ElapsedMilliseconds>=460)return;
          UIntPtr ignored;
          SendMessageTimeout(hwnd,0x001a,IntPtr.Zero,"ImmersiveColorSet",0x23,45,out ignored);
        });
    }
    delegate bool EnumTop(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumTop callback,IntPtr data);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);

  }
}
