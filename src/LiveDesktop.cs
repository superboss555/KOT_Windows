using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KOT {
  // Отдельный слой за ярлыками Explorer. Если Windows не даёт подходящего окна, остаётся обычный фон.
  internal sealed class LiveDesktop:IDisposable {
    readonly List<WallpaperSurface> surfaces=new List<WallpaperSurface>();
    readonly Stopwatch elapsed=Stopwatch.StartNew();
    System.Threading.Timer pump;
    DesktopLayer layer;
    string activePath;
    Phase activePhase;
    public bool RendersRing {get;private set;}
    internal string Failure {get;private set;}
    string screensKey;
    int generation;
    long paintedFrames;
    int scenePainted,paintFault;
    internal bool RenderedFrame {get{return Volatile.Read(ref scenePainted)!=0&&Volatile.Read(ref paintFault)==0;}}
    public long PaintedFrames {get{return Interlocked.Read(ref paintedFrames);}}
    volatile bool disposed;
    public bool Active {get{
      if(Volatile.Read(ref paintFault)!=0||surfaces.Count==0||layer==null||!layer.Valid)return false;
      foreach(var surface in surfaces)
        if(!surface.IsHandleCreated||surface.IsDisposed||!layer.Contains(surface.Handle)||
           (pump!=null&&!IsWindowVisible(surface.Handle)))return false;
      return true;
    }}
    public string ActivePath {get{return activePath;}}
    public static bool CheckHost(bool request) {return FindDesktopLayer(request)!=null;}

    internal static IntPtr EnterDisplayDpiContext(){
      try{
        IntPtr previous=SetThreadDpiAwarenessContext(new IntPtr(-4)); // Per-monitor v2
        return previous!=IntPtr.Zero?previous:SetThreadDpiAwarenessContext(new IntPtr(-3));
      }
      catch(EntryPointNotFoundException){return IntPtr.Zero;}
    }
    internal static void LeaveDisplayDpiContext(IntPtr previous){
      if(previous!=IntPtr.Zero)SetThreadDpiAwarenessContext(previous);
    }
    static List<Rectangle> MonitorBounds(){
      var result=new List<Rectangle>();
      EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(IntPtr monitor,IntPtr dc,ref Rect r,IntPtr data)=>{
        if(r.Right>r.Left&&r.Bottom>r.Top)result.Add(Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));
        return true;
      },IntPtr.Zero);
      if(result.Count==0)foreach(Screen s in Screen.AllScreens)result.Add(s.Bounds);
      result.Sort((a,b)=>String.CompareOrdinal(a.ToString(),b.ToString()));
      return result;
    }
    internal static string DisplaySignature(){
      IntPtr dpi=EnterDisplayDpiContext();
      try{return String.Join(";",MonitorBounds());}
      finally{LeaveDisplayDpiContext(dpi);}
    }
    public bool Start(string file,Phase phase,bool show=true,bool drawRing=true){
      if(disposed)throw new ObjectDisposedException("LiveDesktop");
      var monitors=MonitorBounds();
      string display=String.Join(";",monitors);
      if(Active&&activePath==file&&activePhase==phase&&screensKey==display&&RendersRing==drawRing&&(pump!=null)==show)return true;
      Stop();Failure=null;
      Interlocked.Exchange(ref scenePainted,0);Interlocked.Exchange(ref paintFault,0);
      layer=FindDesktopLayer(true);
      if(layer==null){Failure="Проводник Windows не предоставил слой за значками.";Diagnostics.Warning("LIVE_HOST","missing desktop layer");return false;}
      try{
        IntPtr host=layer.Parent;
        Rect bounds;
        if(!GetClientRect(host,out bounds)||bounds.Right<=0||bounds.Bottom<=0)throw new InvalidOperationException("Desktop layer has empty bounds.");
        
        using(var art=WallpaperArt.Open(file,drawRing)){
          foreach(Rectangle b in monitors){
            var tl=new Point(b.Left,b.Top);
            if(!ScreenToClient(host,ref tl))throw new InvalidOperationException("Не найдено окно фона Explorer.");
            if(tl.X<0||tl.Y<0||tl.X+b.Width>bounds.Right+2||tl.Y+b.Height>bounds.Bottom+2)throw new InvalidOperationException("Область монитора выходит за окно фона.");
            var surface=new WallpaperSurface(art,b.Size,host,tl,phase,drawRing,()=>{
              Interlocked.Increment(ref paintedFrames);Interlocked.Exchange(ref scenePainted,1);
            },ex=>{
              Failure="Не удалось отрисовать кадр живых обоев.";
              if(Interlocked.Exchange(ref paintFault,1)==0)Diagnostics.Error("LIVE_PAINT",ex);
            });
            surfaces.Add(surface);
            if(!layer.Attach(surface.Handle)||!layer.Contains(surface.Handle))throw new InvalidOperationException("Не удалось поместить слой за значками.");
          }
        }
        screensKey=display;activePath=file;activePhase=phase;RendersRing=drawRing;
        if(!show)return surfaces.Count>0;
        foreach(var surface in surfaces)ShowWindow(surface.Handle,4);
        Diagnostics.Info("LIVE_LAYER",layer.Raised?"raised desktop":"classic desktop");
        if(surfaces.Count==0)return false;
        var dispatcher=surfaces[0];
        int version=Volatile.Read(ref generation),pending=0;
        // Pending belongs to this scene; callbacks from a closed HWND cannot stall the next one.
        pump=new System.Threading.Timer(_=>{
          if(Volatile.Read(ref generation)!=version||!dispatcher.IsHandleCreated||dispatcher.IsDisposed||
             Interlocked.Exchange(ref pending,1)!=0)return;
          try{dispatcher.BeginInvoke(new Action(()=>{
            Interlocked.Exchange(ref pending,0);
            if(Volatile.Read(ref generation)!=version||Volatile.Read(ref paintFault)!=0||dispatcher.IsDisposed)return;
            double frame=elapsed.Elapsed.TotalSeconds;
            try{foreach(var surface in surfaces)surface.Frame(frame);}
            catch(Exception ex){Diagnostics.Error("LIVE_FRAME",ex);Stop();}
          }));}
          catch(InvalidOperationException){Interlocked.Exchange(ref pending,0);}
        },null,0,16);
        return true;
      }catch(Exception ex){Failure="Не удалось создать слой анимации за значками рабочего стола.";Diagnostics.Error("LIVE_LAYER",ex);Stop();return false;}
    }
    public void Stop(){
      Interlocked.Increment(ref generation);
      if(pump!=null){pump.Dispose();pump=null;}
      foreach(var surface in surfaces)surface.Dispose();
      surfaces.Clear();layer=null;activePath=null;
    }
    public void Dispose(){Stop();disposed=true;}

    sealed class DesktopLayer {
      public IntPtr Parent,Icons,Backdrop;
      public bool Raised {get{return Icons!=IntPtr.Zero;}}
      public bool Valid {
        get{return IsWindowVisible(Parent)&&(!Raised||
          (GetParent(Icons)==Parent&&GetParent(Backdrop)==Parent&&Below(Icons,Backdrop)));}
      }
      // In raised desktop mode Explorer draws its background in a child of Progman.
      // Our own layered window goes between that child and the desktop icons.
      public bool Attach(IntPtr window){
        if(!Raised)return true;
        const int exStyle=-20,layered=0x00080000;
        SetWindowLong(window,exStyle,GetWindowLong(window,exStyle)|layered);
        return (GetWindowLong(window,exStyle)&layered)!=0&&SetLayeredWindowAttributes(window,0,255,2)&&
          SetWindowPos(window,Icons,0,0,0,0,0x13)&&Contains(window);
      }
      public bool Contains(IntPtr window){
        return GetParent(window)==Parent&&(!Raised||(Below(Icons,window)&&Below(window,Backdrop)));
      }
      static bool Below(IntPtr upper,IntPtr lower){
        if(upper==IntPtr.Zero||lower==IntPtr.Zero)return false;
        for(int i=0;i<256;i++){
          upper=GetWindow(upper,2); // GW_HWNDNEXT
          if(upper==lower)return true;
          if(upper==IntPtr.Zero)break;
        }
        return false;
      }
    }
    static DesktopLayer FindDesktopLayer(bool request){
      IntPtr prog=FindWindow("Progman",null);
      var layer=ExistingLayer(prog);
      if(layer!=null||!request||prog==IntPtr.Zero)return layer;
      IntPtr ignored;
      SendMessageTimeout(prog,0x052c,IntPtr.Zero,IntPtr.Zero,2,190,out ignored);
      layer=ExistingLayer(prog);
      if(layer!=null)return layer;
      SendMessageTimeout(prog,0x052c,new IntPtr(13),IntPtr.Zero,2,190,out ignored);
      SendMessageTimeout(prog,0x052c,new IntPtr(13),new IntPtr(1),2,190,out ignored);
      return ExistingLayer(prog);
    }
    static bool SameOwner(IntPtr a,IntPtr b){
      if(a==IntPtr.Zero||b==IntPtr.Zero)return false;
      uint owner,candidate;
      GetWindowThreadProcessId(a,out owner);GetWindowThreadProcessId(b,out candidate);
      return owner!=0&&owner==candidate;
    }
    static DesktopLayer ExistingLayer(IntPtr prog){
      if(prog!=IntPtr.Zero&&prog==GetShellWindow()){
        var icons=FindWindowEx(prog,IntPtr.Zero,"SHELLDLL_DefView",null);
        if(icons!=IntPtr.Zero){
          var backdrop=FindWindowEx(prog,icons,"WorkerW",null);
          if(SameOwner(prog,icons)&&SameOwner(prog,backdrop)){
            var raised=new DesktopLayer{Parent=prog,Icons=icons,Backdrop=backdrop};
            if(raised.Valid)return raised;
          }
        }
      }
      DesktopLayer layer=null;
      EnumWindows((top,lparam)=>{
        if(FindWindowEx(top,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero)return true;
        var next=FindWindowEx(IntPtr.Zero,top,"WorkerW",null);
        if(IsWindowVisible(next)&&SameOwner(top,next)&&FindWindowEx(next,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero){
          layer=new DesktopLayer{Parent=next};return false;
        }
        return true;
      },IntPtr.Zero);
      return layer;
    }

    [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr window,uint command);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")]static extern int SetWindowLong(IntPtr window,int index,int value);
    [DllImport("user32.dll")]static extern bool SetLayeredWindowAttributes(IntPtr window,uint color,byte alpha,uint flags);
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int cx,int cy,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string name);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumWindowsProc callback,IntPtr data);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern UInt32 GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr h);
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")]static extern bool ScreenToClient(IntPtr h,ref Point pt);
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr wp,IntPtr lp,uint flags,uint ms,out IntPtr result);
    [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpi);
    [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorEnumProc callback,IntPtr data);
    delegate bool MonitorEnumProc(IntPtr monitor,IntPtr dc,ref Rect rect,IntPtr data);
    delegate bool EnumWindowsProc(IntPtr h,IntPtr lp);

    sealed class WallpaperSurface:Control {
      readonly WallpaperFrame frame;
      readonly IntPtr desktopParent;
      readonly Point origin;
      readonly Phase phase;
      readonly bool drawRing;
      readonly Action painted;
      readonly Action<Exception> fault;
      double time;

      public WallpaperSurface(WallpaperArt source,Size size,IntPtr parent,Point origin,Phase phase,bool drawRing,Action painted,Action<Exception> fault){
        this.painted=painted;this.fault=fault;
        desktopParent=parent;this.origin=origin;this.phase=phase;this.drawRing=drawRing;
        Bounds=new Rectangle(origin,size);
        SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.Opaque,true);
        SetStyle(ControlStyles.Selectable,false);TabStop=false;
        frame=new WallpaperFrame(source,size,Color.Black);
      }
      public void Frame(double t){time=t;Invalidate();}
      protected override CreateParams CreateParams {
        get{
          var p=base.CreateParams;
          p.Parent=desktopParent;p.X=origin.X;p.Y=origin.Y;p.Style=(p.Style|0x40000000)&~unchecked((int)0x90000000);
          p.ExStyle|=0x08000020;return p;
        }
      }
      protected override void WndProc(ref Message e){
        if(e.Msg==0x84){e.Result=new IntPtr(-1);return;}
        if(e.Msg==0x21){e.Result=new IntPtr(3);return;}
        base.WndProc(ref e);
      }
      protected override void OnPaint(PaintEventArgs e){
        try{frame.Paint(e.Graphics,phase,time,drawRing,true);painted();}
        catch(Exception ex){fault(ex);}
      }
      protected override void Dispose(bool disposing){if(disposing&&frame!=null)frame.Dispose();base.Dispose(disposing);}
    }
    internal static Rectangle Fill(Size art,Size view){
      double scale=Math.Max(view.Width/(double)art.Width,view.Height/(double)art.Height);
      int w=(int)Math.Ceiling(art.Width*scale),h=(int)Math.Ceiling(art.Height*scale);
      return new Rectangle((view.Width-w)/2,(view.Height-h)/2,w,h);
    }
  }
}
