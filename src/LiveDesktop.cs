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
    IntPtr host;
    string activePath;
    Phase activePhase;
    public bool RendersRing {get;private set;}
    string screensKey;
    int generation;
    long paintedFrames;
    public long PaintedFrames {get{return Interlocked.Read(ref paintedFrames);}}
    volatile bool disposed;
    public bool Active {get{
      if(surfaces.Count==0||!IsWindowVisible(host))return false;
      foreach(var surface in surfaces)
        if(!surface.IsHandleCreated||surface.IsDisposed||GetParent(surface.Handle)!=host||
           (pump!=null&&!IsWindowVisible(surface.Handle)))return false;
      return true;
    }}
    public string ActivePath {get{return activePath;}}
    public static bool CheckHost(bool request) {return FindDesktopLayer(request)!=IntPtr.Zero;}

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
      Stop();
      host=FindDesktopLayer(true);
      if(host==IntPtr.Zero) return false;
      try{
        Rect bounds;
        if(!GetClientRect(host,out bounds)||bounds.Right<=0||bounds.Bottom<=0)return false;
        
        using(var art=WallpaperArt.Open(file,drawRing)){
          foreach(Rectangle b in monitors){
            var tl=new Point(b.Left,b.Top);
            if(!ScreenToClient(host,ref tl))throw new InvalidOperationException("Не найдено окно фона Explorer.");
            if(tl.X<0||tl.Y<0||tl.X+b.Width>bounds.Right+2||tl.Y+b.Height>bounds.Bottom+2)throw new InvalidOperationException("Область монитора выходит за окно фона.");
            var surface=new WallpaperSurface(art,b.Size,host,tl,phase,drawRing,()=>Interlocked.Increment(ref paintedFrames));
            surfaces.Add(surface);
            if(GetParent(surface.Handle)!=host)throw new InvalidOperationException("Не удалось поместить слой за значками.");
          }
        }
        screensKey=display;activePath=file;activePhase=phase;RendersRing=drawRing;
        if(!show)return surfaces.Count>0;
        foreach(var surface in surfaces)ShowWindow(surface.Handle,4);
        if(surfaces.Count==0)return false;
        var dispatcher=surfaces[0];
        int version=Volatile.Read(ref generation),pending=0;
        // Pending belongs to this scene; callbacks from a closed HWND cannot stall the next one.
        pump=new System.Threading.Timer(_=>{
          if(Volatile.Read(ref generation)!=version||!dispatcher.IsHandleCreated||dispatcher.IsDisposed||
             Interlocked.Exchange(ref pending,1)!=0)return;
          try{dispatcher.BeginInvoke(new Action(()=>{
            Interlocked.Exchange(ref pending,0);
            if(Volatile.Read(ref generation)!=version||dispatcher.IsDisposed)return;
            double frame=elapsed.Elapsed.TotalSeconds;
            foreach(var surface in surfaces)surface.Frame(frame);
          }));}
          catch(InvalidOperationException){Interlocked.Exchange(ref pending,0);}
        },null,0,16);
        return true;
      }catch(Exception){Stop();return false;}
    }
    public void Stop(){
      Interlocked.Increment(ref generation);
      if(pump!=null){pump.Dispose();pump=null;}
      foreach(var surface in surfaces)surface.Dispose();
      surfaces.Clear();host=IntPtr.Zero;activePath=null;
    }
    public void Dispose(){Stop();disposed=true;}

    static IntPtr FindDesktopLayer(bool request){
      IntPtr layer=ExistingLayer();
      if(layer!=IntPtr.Zero||!request)return layer;
      IntPtr prog=FindWindow("Progman",null);
      if(prog==IntPtr.Zero)return IntPtr.Zero;
      IntPtr ignored;
      SendMessageTimeout(prog,0x052c,IntPtr.Zero,IntPtr.Zero,2,190,out ignored);
      layer=ExistingLayer();
      if(layer!=IntPtr.Zero)return layer;
      SendMessageTimeout(prog,0x052c,new IntPtr(13),IntPtr.Zero,2,190,out ignored);
      SendMessageTimeout(prog,0x052c,new IntPtr(13),new IntPtr(1),2,190,out ignored);
      return ExistingLayer();
    }

    static IntPtr ExistingLayer(){
      IntPtr layer=IntPtr.Zero;
      EnumWindows((top,lparam)=>{
        if(FindWindowEx(top,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero)return true;
        var next=FindWindowEx(IntPtr.Zero,top,"WorkerW",null);
        if(next!=IntPtr.Zero&&IsWindowVisible(next)&&FindWindowEx(next,IntPtr.Zero,"SHELLDLL_DefView",null)==IntPtr.Zero){
          uint owner,candidate;
          GetWindowThreadProcessId(top,out owner);
          GetWindowThreadProcessId(next,out candidate);
          if(owner!=0&&owner==candidate){layer=next;return false;}
        }
        return true;
      },IntPtr.Zero);
      return layer;
    }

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
      double time;

      public WallpaperSurface(WallpaperArt source,Size size,IntPtr parent,Point origin,Phase phase,bool drawRing,Action painted){
        this.painted=painted;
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
        frame.Paint(e.Graphics,phase,time,drawRing,true);
        painted();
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
