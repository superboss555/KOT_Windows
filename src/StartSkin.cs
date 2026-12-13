using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KOT {
  // Визуальная накладка; команды и ввод остаются в нативном Пуске.
  internal sealed class StartSkin:IDisposable {
    const uint GA_ROOT=2, SWP_NOSIZE=1, SWP_NOMOVE=2, SWP_NOZORDER=4, SWP_NOACTIVATE=0x10, SWP_SHOWWINDOW=0x40, SWP_NOOWNERZORDER=0x200;
    readonly Timer timer=new Timer{Interval=95};
    Layer button,menu;
    OwnerAnchor owner;
    bool enabled;
    readonly Func<bool> suspended;
    IntPtr lastStart,lastTray;
    Rectangle lastButtonBounds;
    int lastProbe;
    public StartSkin(Func<bool> paused=null){suspended=paused;timer.Tick+=(s,e)=>Refresh();}
    internal bool ButtonShown {get{return button!=null&&button.Shown;}}
    internal IntPtr OverlayHandle {get{return button==null?IntPtr.Zero:button.Handle;}}
    internal void Prepare(){Refresh(true);}
    internal bool MenuShown {get{return menu!=null&&menu.Shown;}}
    public void SetEnabled(bool value){
      if(value==enabled)return;
      enabled=value;
      if(!enabled){timer.Stop();Clear();return;}
      Refresh();timer.Start();
    }
    void Clear(){
      if(button!=null){button.Dispose();button=null;}
      if(menu!=null){menu.Dispose();menu=null;}
      if(owner!=null){owner.Dispose();owner=null;}
      lastStart=lastTray=IntPtr.Zero;lastButtonBounds=Rectangle.Empty;
    }
    public void Dispose(){enabled=false;timer.Dispose();Clear();}
    void Refresh(bool force=false){
      if(!enabled)return;
      if(!force&&suspended!=null&&suspended())return;
      try{
        var tray=FindWindow("Shell_TrayWnd",null);
        Rectangle trayBounds,buttonBounds=Rectangle.Empty,menuBounds;
        if(!TryVisibleTray(tray,out trayBounds)){if(button!=null)button.Hide();if(menu!=null)menu.Hide();return;}
        if(lastTray!=tray){
          lastTray=tray;lastStart=IntPtr.Zero;lastButtonBounds=Rectangle.Empty;
        }
        int tick=Environment.TickCount;
        if(lastStart==IntPtr.Zero||unchecked(tick-lastProbe)>1200||!IsWindow(lastStart)){
          lastStart=FindStartButton(tray);lastProbe=tick;
        }
        IntPtr menuHost;
        bool open=TryMenu(out menuBounds,out menuHost);
        if(open){
          if(menu==null)menu=new Layer(Anchor());
          if(!menu.Update(menuBounds,1,g=>StartSkinArt.PaintMenu(g,new Rectangle(Point.Empty,menuBounds.Size)),force))menu.Hide();
          else menu.KeepAbove(menuHost);
        }else if(menu!=null)menu.Hide();

        bool valid=lastStart!=IntPtr.Zero&&Bounds(lastStart,out buttonBounds)&&FitsTray(trayBounds,buttonBounds);
        if(valid&&IsWindowVisible(lastStart))lastButtonBounds=buttonBounds;
        bool openHere=open&&Screen.FromRectangle(trayBounds).Bounds.IntersectsWith(menuBounds);
        if(FitsTray(trayBounds,lastButtonBounds)&&(valid&&IsWindowVisible(lastStart)||openHere)){
          Rectangle at=lastButtonBounds;
          bool hot=at.Contains(Cursor.Position);
          if(button==null)button=new Layer(Anchor());
          int state=1+(hot?1:0)+(openHere?2:0);
          if(!button.Update(at,state,g=>StartSkinArt.PaintButton(g,new Rectangle(Point.Empty,at.Size),hot,openHere),force))button.Hide();
          else {button.KeepAbove(tray);if(openHere)button.KeepAbove(menuHost);}
        }else if(button!=null)button.Hide();
      }catch(Exception){Clear();}
    }
    static bool FitsTray(Rectangle tray,Rectangle icon){
      if(icon.Width<12||icon.Height<12||icon.Width>320||icon.Height>320)return false;
      Rectangle overlap=Rectangle.Intersect(icon,tray);
      return overlap.Width>=icon.Width*.8 && overlap.Height>=icon.Height*.8 &&
          Screen.FromRectangle(tray).Bounds.Contains(icon.Left+icon.Width/2,icon.Top+icon.Height/2);
    }
    // Различаем фактическое автоскрытие/полноэкранное перекрытие и поверхностные всплывающие окна.
    internal static bool VisibleTrayGeometry(Rectangle native,Rectangle screen,out Rectangle visible){
      visible=Rectangle.Intersect(native,screen);
      return visible.Width>=12&&visible.Height>=12&&visible.Width>=native.Width*.65&&visible.Height>=native.Height*.65;
    }
    internal static bool TryVisibleTray(IntPtr tray,out Rectangle rect){
      rect=Rectangle.Empty;
      Rectangle native;
      if(tray==IntPtr.Zero||!IsWindowVisible(tray)||!Bounds(tray,out native))return false;
      Rectangle screen=Screen.FromRectangle(native).Bounds;
      if(!VisibleTrayGeometry(native,screen,out rect))return false;
      IntPtr foreground=GetAncestor(GetForegroundWindow(),GA_ROOT);
      if(foreground==IntPtr.Zero||foreground==tray||!IsWindowVisible(foreground)||IsIconic(foreground))return true;
      int cloaked;Rect f;
      if(DwmGetWindowAttribute(foreground,14,out cloaked,4)!=0||cloaked!=0||
         DwmGetWindowAttribute(foreground,9,out f,Marshal.SizeOf(typeof(Rect)))!=0)return true;
      bool fills=f.Left<=screen.Left+2&&f.Top<=screen.Top+2&&f.Right>=screen.Right-2&&f.Bottom>=screen.Bottom-2;
      if(!fills||Above(tray,foreground)||TrustedStartHost(foreground))return true;
      return false;
    }
    static bool Above(IntPtr top,IntPtr bottom){
      if(top==IntPtr.Zero||bottom==IntPtr.Zero)return false;
      IntPtr w=bottom;
      for(int i=0;w!=IntPtr.Zero&&i<512;i++){
        if(w==top)return true;
        w=GetWindow(w,3); // GW_HWNDPREV
      }
      return false;
    }
    static IntPtr FindStartButton(IntPtr tray){
      IntPtr match=IntPtr.Zero;
      EnumChildWindows(tray,(target,data)=>{
        if(WindowClass(target)!="Start")return true;
        match=target;return false;
      },IntPtr.Zero);
      return match;
    }

    // Explorer может забирать фокус на переходе, но окно Пуска остаётся видно.
    static bool TryMenu(out Rectangle box){IntPtr host;return TryMenu(out box,out host);}
    static bool TryMenu(out Rectangle box,out IntPtr host){
      IntPtr foreground=GetAncestor(GetForegroundWindow(),GA_ROOT);
      if(TryMenuWindow(foreground,out box)){host=foreground;return true;}
      Rectangle candidate=Rectangle.Empty;IntPtr h=IntPtr.Zero;
      EnumWindows((window,param)=>{
        if(window==foreground)return true;
        Rectangle bounds;
        if(!TryMenuWindow(window,out bounds))return true;
        candidate=bounds;h=window;return false;
      },IntPtr.Zero);
      box=candidate;host=h;
      return h!=IntPtr.Zero;
    }
    static bool TryMenuWindow(IntPtr window,out Rectangle box){
      box=Rectangle.Empty;
      if(window==IntPtr.Zero||!IsWindowVisible(window))return false;
      string cls=WindowClass(window);
      // Проверяем подлинный системный процесс независимо от класса окна.
      bool trusted=TrustedStartHost(window);
      if(!trusted&&cls!="ApplicationFrameWindow")return false;
      int cloak;
      if(DwmGetWindowAttribute(window,14,out cloak,4)!=0||cloak!=0)return false;
      Rect native;
      if(DwmGetWindowAttribute(window,9,out native,Marshal.SizeOf(typeof(Rect)))==0)
        box=Rectangle.FromLTRB(native.Left,native.Top,native.Right,native.Bottom);
      else if(!Bounds(window,out box))return false;
      box=Rectangle.Intersect(Screen.FromRectangle(box).Bounds,box);
      if(box.Width<220||box.Height<230){box=Rectangle.Empty;return false;}
      if(trusted)return true;
      // Иногда оболочка Пуска находится в рамке процесса ApplicationFrameHost.
      if(cls=="ApplicationFrameWindow"){
        bool trustedChild=false;
        EnumChildWindows(window,(child,param)=>{
          if(WindowClass(child)!="Windows.UI.Core.CoreWindow"||!IsWindowVisible(child)||!TrustedStartHost(child))return true;
          trustedChild=true;return false;
        },IntPtr.Zero);
        if(trustedChild)return true;
      }
      box=Rectangle.Empty;return false;
    }
    static bool TrustedStartHost(IntPtr w){
      uint pid;
      GetWindowThreadProcessId(w,out pid);
      return TrustedStartProcess(pid);
    }
    static bool TrustedStartProcess(uint pid){
      if(pid==0)return false;
      IntPtr proc=OpenProcess(0x1000,false,pid);
      if(proc==IntPtr.Zero)return false;
      try{
        var exe=new StringBuilder(768);
        uint cap=(uint)exe.Capacity;
        if(!QueryFullProcessImageName(proc,0,exe,ref cap))return false;
        string path=exe.ToString();
        string apps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"SystemApps")+Path.DirectorySeparatorChar;
        if(!path.StartsWith(apps,StringComparison.OrdinalIgnoreCase)||
            !String.Equals(Path.GetFileName(path),"StartMenuExperienceHost.exe",StringComparison.OrdinalIgnoreCase))return false;
        string package=Path.GetFileName(Path.GetDirectoryName(path));
        return package!=null&&package.StartsWith("Microsoft.Windows.StartMenuExperienceHost_",StringComparison.OrdinalIgnoreCase);
      }finally{CloseHandle(proc);}
    }
    static string WindowClass(IntPtr w){
      var s=new StringBuilder(96);
      return w!=IntPtr.Zero&&GetClassName(w,s,s.Capacity)!=0?s.ToString():"";
    }
    static bool Bounds(IntPtr window,out Rectangle rectangle){
      Rect r;
      if(window==IntPtr.Zero||!GetWindowRect(window,out r)){rectangle=Rectangle.Empty;return false;}
      rectangle=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
      return rectangle.Width>0&&rectangle.Height>0;
    }
    internal static string Probe(){
      IntPtr tray=FindWindow("Shell_TrayWnd",null);
      IntPtr start=tray==IntPtr.Zero?IntPtr.Zero:FindStartButton(tray);
      Rectangle button,menu;
      bool valid=Bounds(start,out button);
      return "Native Start button: "+(valid?button.ToString():"not found")+"; menu visible: "+(TryMenu(out menu)?menu.ToString():"not detected");
    }

    IntPtr Anchor(){
      if(owner==null)owner=new OwnerAnchor();
      return owner.Handle;
    }
    internal sealed class OwnerAnchor:NativeWindow,IDisposable {
      public OwnerAnchor(){
        CreateHandle(new CreateParams{Style=unchecked((int)0x80000000),ExStyle=0x08000080});
      }
      public void Dispose(){if(Handle!=IntPtr.Zero)DestroyHandle();}
    }
    internal sealed class Layer:NativeWindow,IDisposable {
      Rectangle lastBounds;
      int lastState;
      bool visible;
      internal bool Shown {get{return visible&&IsWindowVisible(Handle);}}
      public Layer(IntPtr owner){
        CreateHandle(new CreateParams{Style=unchecked((int)0x80000000),
          ExStyle=0x080800a8,Caption="KOT Start decoration",Parent=owner});
      }
      public bool Update(Rectangle rect,int state,Action<Graphics> paint,bool raise=false){
        if(rect.Width<=0||rect.Height<=0)return false;
        if(visible&&!IsWindowVisible(Handle))visible=false;
        if(lastState==state&&lastBounds==rect&&visible){
          return !raise||Place(rect,false);
        }
        if(lastState!=state||lastBounds.Size!=rect.Size||!visible){
          using(var pixels=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(pixels)){g.Clear(Color.Transparent);paint(g);}
            if(!Render(rect,pixels))return false;
          }
        }else if(lastBounds.Location!=rect.Location)
          SetWindowPos(Handle,IntPtr.Zero,rect.X,rect.Y,0,0,SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOOWNERZORDER);
        if((!visible||raise)&&!Place(rect,!visible))return false;
        lastState=state;lastBounds=rect;visible=true;return true;
      }
      public void KeepAbove(IntPtr native){
        if(Shown&&IsWindow(native)&&!Above(Handle,native))Place(lastBounds,false);
      }
      bool Place(Rectangle rect,bool show){
        IntPtr cover=BlackCurtain.BoundaryFor(rect);
        uint flags=SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE|SWP_NOOWNERZORDER|(show?SWP_SHOWWINDOW:0);
        return SetWindowPos(Handle,cover==IntPtr.Zero?new IntPtr(-1):cover,0,0,0,0,flags);
      }
      bool Render(Rectangle rect,Bitmap pixels){
        var dc=CreateCompatibleDC(IntPtr.Zero);
        if(dc==IntPtr.Zero)return false;
        IntPtr dib=IntPtr.Zero,old=IntPtr.Zero,bits;
        try{
          var info=new BitmapInfo{Size=40,Width=rect.Width,Height=-rect.Height,Planes=1,BitCount=32};
          dib=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
          if(dib==IntPtr.Zero||bits==IntPtr.Zero)return false;
          old=SelectObject(dc,dib);
          if(old==IntPtr.Zero||old==new IntPtr(-1))return false;
          var data=pixels.LockBits(new Rectangle(Point.Empty,rect.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
          try{
            var row=new byte[rect.Width*4];
            for(int y=0;y<rect.Height;y++){
              Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
              Marshal.Copy(row,0,IntPtr.Add(bits,y*row.Length),row.Length);
            }
          }finally{pixels.UnlockBits(data);}
          var origin=new Point(rect.X,rect.Y);
          var size=new Size(rect.Width,rect.Height);
          var zero=Point.Empty;
          var blend=new Blend{Opacity=255,Format=1};
          return UpdateLayeredWindow(Handle,IntPtr.Zero,ref origin,ref size,dc,ref zero,0,ref blend,2);
        }finally{
          if(old!=IntPtr.Zero&&old!=new IntPtr(-1))SelectObject(dc,old);
          if(dib!=IntPtr.Zero)DeleteObject(dib);
          DeleteDC(dc);
        }
      }
      public void Hide(){if(visible){ShowWindow(Handle,0);visible=false;}}
      protected override void WndProc(ref Message e){
        if(e.Msg==0x84){e.Result=new IntPtr(-1);return;}
        if(e.Msg==0x21){e.Result=new IntPtr(3);return;}
        base.WndProc(ref e);
      }
      public void Dispose(){Hide();if(Handle!=IntPtr.Zero)DestroyHandle();}
    }

    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend{public byte Operation,Flags,Opacity,Format;}
    [StructLayout(LayoutKind.Sequential)]struct BitmapInfo{
      public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,ImageSize;public int X,Y;public uint Used,Important;
    }
    delegate bool EnumChild(IntPtr window,IntPtr param);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string name,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder name,int cap);
    [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder path,ref uint size);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumChild callback,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,EnumChild callback,IntPtr data);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect bounds);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr window,uint command);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr window,int attr,out Rect value,int size);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr window,int attr,out int value,int size);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr window,int mode);
    [DllImport("user32.dll")]static extern bool UpdateLayeredWindow(IntPtr window,IntPtr target,ref Point at,ref Size size,IntPtr source,ref Point origin,uint color,ref Blend blend,uint flags);
    [DllImport("gdi32.dll")]static extern IntPtr CreateCompatibleDC(IntPtr d);
    [DllImport("gdi32.dll")]static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")]static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(IntPtr dc);
  }
}
