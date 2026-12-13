using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KOT {
  // Короткая чёрная заслонка на отдельных окнах. Оболочка и фокус остаются нетронутыми.
  internal sealed class BlackCurtain:IDisposable {
    static readonly object layerLock=new object();
    static readonly Dictionary<IntPtr,Rectangle> screenLayers=new Dictionary<IntPtr,Rectangle>();
    // Оформление готовится под экраном загрузки, а не кадром позже его закрытия.
    internal static IntPtr BoundaryFor(Rectangle rect){
      lock(layerLock){
        IntPtr match=IntPtr.Zero;
        long strongest=0;
        foreach(var item in screenLayers){
          var area=Rectangle.Intersect(item.Value,rect);
          long size=(long)area.Width*area.Height;
          if(size>strongest&&IsWindowVisible(item.Key)){match=item.Key;strongest=size;}
        }
        return match;
      }
    }
    internal static bool IsBehindBoundary(IntPtr layer){
      Rect bounds;
      if(layer==IntPtr.Zero||!GetWindowRect(layer,out bounds))return false;
      var boundary=BoundaryFor(Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom));
      if(boundary==IntPtr.Zero)return false;
      for(int i=0;i<360&&layer!=IntPtr.Zero;i++){
        layer=GetWindow(layer,3);
        if(layer==boundary)return true;
      }
      return false;
    }
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly ManualResetEventSlim ready=new ManualResetEventSlim(false);
    readonly int maximum,settle,minimum;
    long firstPaint;
    int goal=9,complete;
    long revealAt=long.MaxValue;
    int disposed;
    volatile bool painted;
    internal bool IsCovering {get{return painted&&!Expired();}}

    BlackCurtain(int maximumMs,int settleMs,int minimumMs){
      maximum=Math.Max(250,Math.Min(maximumMs,6000));
      settle=Math.Max(0,Math.Min(settleMs,750));
      minimum=Math.Max(0,Math.Min(minimumMs,maximum-200));
    }
    internal static BlackCurtain Begin(int maximumMs=4500,int settleMs=160,int minimumMs=2440){
      var curtain=new BlackCurtain(maximumMs,settleMs,minimumMs);
      try{
        var thread=new Thread(curtain.PaintUntilReady){IsBackground=true,Name="KOT wallpaper curtain"};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if(!curtain.ready.Wait(370))curtain.Cancel();
      }catch(Exception){curtain.Cancel();}
      return curtain;
    }

    public void Report(int milestone){
      int next=Math.Max(0,Math.Min(milestone,99));
      int old;
      do{old=Volatile.Read(ref goal);if(old>=next)return;}
      while(Interlocked.CompareExchange(ref goal,next,old)!=old);
    }
    public void Complete(){
      Interlocked.Exchange(ref goal,100);
      Interlocked.Exchange(ref complete,1);
    }
    internal static long RevealDeadline(long elapsed,long paintedAt,int minimum,int settle,int maximum,bool success){
      return Math.Min(maximum,success?Math.Max(elapsed+settle,paintedAt+minimum):elapsed+settle);
    }
    internal static double ProgressFor(int milestone,long time,int minimum){
      double pace=Math.Max(0,Math.Min(1,time/(double)Math.Max(1,minimum-225)));
      return Math.Min(milestone/100.0,.045+.955*pace);
    }

    void Cancel(){Interlocked.Exchange(ref revealAt,0);}
    public void Dispose(){
      if(Interlocked.Exchange(ref disposed,1)!=0)return;
      long when=RevealDeadline(clock.ElapsedMilliseconds,Interlocked.Read(ref firstPaint),minimum,settle,maximum,Volatile.Read(ref complete)!=0);
      Interlocked.CompareExchange(ref revealAt,when,long.MaxValue);
    }
    bool Expired(){
      long elapsed=clock.ElapsedMilliseconds;
      return elapsed>=maximum||elapsed>=Interlocked.Read(ref revealAt);
    }

    void PaintUntilReady(){
      var sheets=new List<Sheet>();
      var attached=new List<IntPtr>();
      try{
        if(Expired())return;
        foreach(Screen s in Screen.AllScreens){
          var sheet=new Sheet(s.Bounds);
          sheets.Add(sheet);
          if(!SetLayeredWindowAttributes(sheet.Handle,0,255,2))return;
        }
        if(sheets.Count==0||Expired())return;
        foreach(var sheet in sheets){
          if(Expired())return;
          sheet.Show();
          SetWindowPos(sheet.Handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0200);
          sheet.Update();
          var attachedHandle=sheet.Handle;attached.Add(attachedHandle);
          lock(layerLock)screenLayers[attachedHandle]=sheet.Bounds;
        }
        using(var context=new ApplicationContext())
        using(var pulse=new System.Windows.Forms.Timer{Interval=30}){
          pulse.Tick+=(sender,args)=>{
            if(Expired()){pulse.Stop();context.ExitThread();return;}
            if(!ready.IsSet){Interlocked.Exchange(ref firstPaint,clock.ElapsedMilliseconds);painted=true;ready.Set();}
            var p=ProgressFor(Volatile.Read(ref goal),clock.ElapsedMilliseconds-Interlocked.Read(ref firstPaint),minimum);
            foreach(var sheet in sheets)sheet.Advance(p);
          };
          pulse.Start();
          Application.Run(context);
        }
      }catch(Exception){
        // Если создать окна не получилось, смена темы всё равно остаётся доступна.
      }finally{
        painted=false;
        lock(layerLock)foreach(var handle in attached)screenLayers.Remove(handle);
        foreach(var sheet in sheets)try{sheet.Dispose();}catch(Exception){}
        ready.Set();
      }
    }

    sealed class Sheet:Form {
      const int WS_EX_TRANSPARENT=0x00000020,WS_EX_TOOLWINDOW=0x00000080,
        WS_EX_LAYERED=0x00080000,WS_EX_NOACTIVATE=0x08000000;
      readonly LoadingScene scene;
      double progress;
      internal Sheet(Rectangle bounds){
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        ShowInTaskbar=false;
        BackColor=Color.Black;
        Bounds=bounds;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        scene=new LoadingScene(ClientSize);
      }
      internal void Advance(double value){
        if(Math.Abs(value-progress)<.001)return;
        progress=value;Invalidate(scene.BarArea);
      }
      protected override void OnPaintBackground(PaintEventArgs e){}
      protected override void OnPaint(PaintEventArgs e){scene.Paint(e.Graphics,progress);}
      protected override void Dispose(bool disposing){
        if(disposing&&scene!=null)scene.Dispose();
        base.Dispose(disposing);
      }
      protected override bool ShowWithoutActivation {get{return true;}}
      protected override CreateParams CreateParams {
        get{
          var p=base.CreateParams;
          p.ExStyle|=WS_EX_TRANSPARENT|WS_EX_TOOLWINDOW|WS_EX_LAYERED|WS_EX_NOACTIVATE;
          return p;
        }
      }
      protected override void WndProc(ref Message message){
        // Дублируем click-through на этапе hit-test; не забираем фокус ни при каком клике.
        if(message.Msg==0x0084){message.Result=new IntPtr(-1);return;}
        if(message.Msg==0x0021){message.Result=new IntPtr(3);return;}
        base.WndProc(ref message);
      }
    }

    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect bounds);
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr window,uint command);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint colorKey,byte alpha,uint flags);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
  }
}
