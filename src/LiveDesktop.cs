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
    int pending;
    volatile bool disposed;
    public bool Active {get{return surfaces.Count>0&&IsWindow(host)&&surfaces[0].IsHandleCreated&&!surfaces[0].IsDisposed;}}
    public string ActivePath {get{return activePath;}}
    public static bool CheckHost(bool request) {return FindDesktopLayer(request)!=IntPtr.Zero;}

    static string ScreenSignature(){
      string result="";
      foreach(Screen s in Screen.AllScreens)result+=s.DeviceName+":"+s.Bounds+";";
      return result;
    }
    public bool Start(string file,Phase phase,bool show=true,bool drawRing=true){
      if(disposed)throw new ObjectDisposedException("LiveDesktop");
      string display=ScreenSignature();
      if(Active&&activePath==file&&activePhase==phase&&screensKey==display&&RendersRing==drawRing)return true;
      Stop();
      host=FindDesktopLayer(true);
      if(host==IntPtr.Zero) return false;
      try{
        Rect bounds;
        if(!GetClientRect(host,out bounds)||bounds.Right<=0||bounds.Bottom<=0)return false;
        
        using(var art=WallpaperArt.Open(file,drawRing)){
          foreach(Screen screen in Screen.AllScreens){
            Rectangle b=screen.Bounds;
            var tl=new Point(b.Left,b.Top);
            if(!ScreenToClient(host,ref tl))throw new InvalidOperationException("Не найдено окно фона Explorer.");
            if(tl.X<0||tl.Y<0||tl.X+b.Width>bounds.Right+2||tl.Y+b.Height>bounds.Bottom+2)throw new InvalidOperationException("Область монитора выходит за окно фона.");
            var surface=new WallpaperSurface(art,b.Size,host,tl,phase,drawRing);
            surfaces.Add(surface);
            if(GetParent(surface.Handle)!=host)throw new InvalidOperationException("Не удалось поместить слой за значками.");
          }
        }
        screensKey=display;activePath=file;activePhase=phase;RendersRing=drawRing;
        if(!show)return surfaces.Count>0;
        foreach(var surface in surfaces)ShowWindow(surface.Handle,4);
        if(surfaces.Count==0)return false;
        var dispatcher=surfaces[0];
        pump=new System.Threading.Timer(_=>{
          if(!dispatcher.IsHandleCreated||dispatcher.IsDisposed||Interlocked.Exchange(ref pending,1)!=0)return;
          try{dispatcher.BeginInvoke(new Action(()=>{
            Interlocked.Exchange(ref pending,0);
            if(dispatcher.IsDisposed)return;
            double frame=elapsed.Elapsed.TotalSeconds;
            foreach(var surface in surfaces)surface.Frame(frame);
          }));}
          catch(InvalidOperationException){Interlocked.Exchange(ref pending,0);}
        },null,0,16);
        return true;
      }catch(Exception){Stop();return false;}
    }
    public void Stop(){
      if(pump!=null){pump.Dispose();pump=null;}
      foreach(var surface in surfaces)surface.Dispose();
      surfaces.Clear();host=IntPtr.Zero;activePath=null;Interlocked.Exchange(ref pending,0);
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
    delegate bool EnumWindowsProc(IntPtr h,IntPtr lp);

    sealed class WallpaperSurface:Control {
      readonly WallpaperFrame frame;
      readonly IntPtr desktopParent;
      readonly Point origin;
      readonly Phase phase;
      readonly bool drawRing;
      double time;

      public WallpaperSurface(WallpaperArt source,Size size,IntPtr parent,Point origin,Phase phase,bool drawRing){
        desktopParent=parent;this.origin=origin;this.phase=phase;this.drawRing=drawRing;
        Bounds=new Rectangle(origin,size);
        SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.Opaque,true);
        SetStyle(ControlStyles.Selectable,false);TabStop=false;
        frame=new WallpaperFrame(source,size,Fill(source.Size,size),Color.Black);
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
