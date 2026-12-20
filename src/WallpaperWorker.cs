using System;
using System.Threading;
using System.IO;
using System.Windows.Forms;

namespace KOT {
  // Слой Explorer и окно настроек обслуживаются разными потоками Windows.
  internal sealed class WallpaperWorker:IDisposable {
    sealed class Job {
      public string File,Folder;
      public LayerStyle Style;
      public Phase Phase;
      public bool Show,Ring,Ambient,Exit;
      public long Order;
    }
    readonly object gate=new object();
    Thread thread;
    Control dispatcher;
    LiveDesktop desktop;
    Job desired,active,lastService;
    bool queued,disposed;
    long nextOrder,doneOrder;
    int retryAt;
    public bool Active {get{lock(gate)return Ready();}}
    bool Ready(){return active!=null&&desktop!=null&&(!active.Show||desktop.RenderedFrame);}
    public string Failure {get{lock(gate)return failure;}}
    string failure;
    public long PaintedFrames {get{lock(gate)return desktop==null?0:desktop.PaintedFrames;}}
    public string ActivePath {get{lock(gate)return active==null?null:active.File;}}
    public bool RendersRing {get{lock(gate)return active!=null&&active.Ring;}}
    public bool Start(string file,Phase phase,bool show=true,bool drawRing=true,LayerStyle style=null,bool ambient=true){
      return Start(new Job{File=file,Phase=phase,Show=show,Ring=drawRing,Style=style,Ambient=ambient});
    }
    public bool StartConfigured(string folder,Phase phase,LayerStyle style,bool ambient=true){
      return Start(new Job{Folder=folder,Phase=phase,Show=true,Ring=true,Style=style,Ambient=ambient});
    }
    static bool Same(Job a,Job b){
      return a!=null&&b!=null&&a.Phase==b.Phase&&a.Style==b.Style&&a.Show==b.Show&&a.Ambient==b.Ambient&&
        (a.Folder!=null||b.Folder!=null?a.Folder==b.Folder:a.File==b.File&&a.Ring==b.Ring);
    }
    bool Start(Job request){
      lock(gate){
        if(disposed)return false;
        bool ready=Same(active,request);
        request.Order=++nextOrder;desired=request;
        if(!ready){if(!Same(lastService,request))failure=null;active=null;}
        if(thread==null){
          thread=new Thread(Run){Name="KOT Wallpaper",IsBackground=true};
          thread.SetApartmentState(ApartmentState.STA);
          thread.Start();
        }
        Schedule();
        return ready&&Ready();
      }
    }
    static void Resolve(Job job){
      string app=job.Folder;
      Phase phase=job.Phase;
      string path=WindowsLook.ReadDesktop().Path;
      if(String.IsNullOrEmpty(path))return;
      string now=Looks.ImagePath(app,phase);
      if(PathMatches(path,now)||WallpaperLayout.Matches(path,Looks.ApplyImagePath(app,phase))){
        job.File=now;
        return;
      }
      foreach(string pack in new[]{"neon-v8","neon-v7","neon-v6","neon-v5","neon-v4","neon-v3","neon-v2","neon"}){
        string name=Looks.Files[(int)phase];
        string raw=Path.Combine(app,"assets",pack,name);
        string baked=Path.Combine(app,"assets",pack,"static",Path.ChangeExtension(name,".png"));
        if(!PathMatches(path,raw)&&!PathMatches(path,baked))continue;
        job.Ring=(pack=="neon-v8"||pack=="neon-v7"||pack=="neon-v6"||pack=="neon-v5")&&File.Exists(raw);
        job.File=job.Ring?raw:path;
        return;
      }
    }
    static bool PathMatches(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    public void Stop(){lock(gate)RequestStop();}
    long RequestStop(){
      active=null;failure=null;
      if(disposed||thread==null)return 0;
      long order=++nextOrder;
      desired=new Job{Order=order};
      Schedule();
      return order;
    }
    public bool StopAndWait(int timeoutMs){
      lock(gate)return WaitForOrder(RequestStop(),timeoutMs);
    }
    public void WaitForLatest(int timeoutMs){
      lock(gate)WaitForOrder(nextOrder,timeoutMs);
    }
    bool WaitForOrder(long order,int timeoutMs){
      var time=System.Diagnostics.Stopwatch.StartNew();
      while(thread!=null&&doneOrder<order){
        int remaining=timeoutMs-(int)time.ElapsedMilliseconds;
        if(remaining<=0||!Monitor.Wait(gate,remaining))return doneOrder>=order||thread==null;
      }
      return true;
    }
    void Schedule(){
      if(queued||dispatcher==null||desired==null)return;
      queued=true;
      try{dispatcher.BeginInvoke((Action)Drain);}
      catch(InvalidOperationException){queued=false;}
    }
    void Run(){
      IntPtr dpi=LiveDesktop.EnterDisplayDpiContext();
      try{
        using(var window=new Control())
        using(var renderer=new LiveDesktop())
        using(var loop=new ApplicationContext()){
          var handle=window.Handle;
          lock(gate){dispatcher=window;desktop=renderer;Schedule();}
          // Explorer can rebuild its desktop window after SetWallpaper returns.
          // Recover the requested scene on this STA without waiting for another user action.
          using(var recovery=new System.Windows.Forms.Timer{Interval=600}){
            recovery.Tick+=(sender,args)=>Recover();
            recovery.Start();
            Application.Run(loop);
          }
        }
      }catch(Exception ex){Diagnostics.Error("LIVE_THREAD",ex);lock(gate)failure="Не удалось запустить поток анимации.";}finally{
        LiveDesktop.LeaveDisplayDpiContext(dpi);
        lock(gate){dispatcher=null;desktop=null;thread=null;active=null;lastService=null;queued=false;Monitor.PulseAll(gate);}
      }
    }
    void Drain(){
      Job job;
      lock(gate){job=desired;desired=null;queued=false;}
      if(job==null)return;
      lastService=job.Exit||job.Folder==null&&job.File==null?null:job;
      retryAt=unchecked(Environment.TickCount+3000);
      if(job.Exit){desktop.Stop();Application.ExitThread();return;}
      bool ok=false;
      string problem=null;
      try{
        if(job.Folder!=null){job.File=null;Resolve(job);}
        if(job.File==null){desktop.Stop();if(job.Folder!=null)problem="Windows не вернула ожидаемую сцену для живых обоев.";}
        else{
          ok=desktop.Start(job.File,job.Phase,job.Show,job.Ring,job.Style,job.Ambient);
          if(!ok)problem=desktop.Failure??"Не удалось показать живой слой рабочего стола.";
        }
      }catch(Exception ex){desktop.Stop();Diagnostics.Error("LIVE_WORKER",ex);problem="Не удалось запустить анимацию.";}
      if(problem!=null)Diagnostics.Warning("LIVE_START","static fallback");
      lock(gate){
        if(!disposed&&(desired==null||Same(desired,job)))
          {active=ok?job:null;failure=problem;}
        doneOrder=Math.Max(doneOrder,job.Order);Monitor.PulseAll(gate);
        Schedule();
      }
    }
    void Recover(){
      Job job=lastService;
      if(job==null||unchecked(Environment.TickCount-retryAt)<0||
         (desktop.Active&&(!job.Show||desktop.RenderedFrame)))return;
      lock(gate){
        if(disposed||desired!=null||queued)return;
        active=null;
        if(desktop.Failure!=null)failure=desktop.Failure;
        desired=new Job{File=job.Folder==null?job.File:null,Folder=job.Folder,Phase=job.Phase,
          Ring=job.Ring,Show=job.Show,Style=job.Style,Ambient=job.Ambient,Order=++nextOrder};
        Schedule();
      }
    }
    public void Dispose(){
      Thread running;
      lock(gate){
        if(disposed)return;
        disposed=true;active=null;desired=new Job{Exit=true};running=thread;
        Schedule();
      }
      if(running!=null&&running!=Thread.CurrentThread)running.Join(1100);
    }
  }
}
