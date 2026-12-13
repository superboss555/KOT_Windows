using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System.UserProfile;

namespace KOT {
  internal sealed class LockScreenSync:IDisposable {
    string desired,attempted,confirmed;
    int retryAt;
    CancellationTokenSource operation;
    Task pending;

    internal static string ImagePath(string app,Phase phase){
      return Path.Combine(app,"assets",Looks.ArtPack,"lockscreen-ring",Looks.Files[(int)phase]);
    }

    internal void ObserveStaticStartup(string app,string desktop){
      foreach(Phase phase in Enum.GetValues(typeof(Phase))){
        if(WallpaperLayout.Matches(desktop,Looks.ApplyImagePath(app,phase))||Same(desktop,Looks.ImagePath(app,phase))){
          Observe(Mode.Static,phase,app);return;
        }
      }
    }

    internal void Observe(Mode mode,Phase? applied,string app){
      string next=mode!=Mode.Base&&applied.HasValue?ImagePath(app,applied.Value):null;
      int now=Environment.TickCount;
      if(!Same(next,desired)){
        desired=next;confirmed=null;retryAt=now;
        if(operation!=null)operation.Cancel();
      }
      Poll();
    }
    internal void Poll(){
      int now=Environment.TickCount;
      if(pending!=null){
        if(!pending.IsCompleted)return;
        if(pending.Status==TaskStatus.RanToCompletion&&Same(attempted,desired))confirmed=attempted;
        else if(pending.IsFaulted)Trace.TraceWarning("KOT lock screen: "+pending.Exception.GetBaseException().Message);
        pending=null;operation.Dispose();operation=null;
      }
      if(desired==null||Same(desired,confirmed)||unchecked(now-retryAt)<0)return;
      attempted=desired;retryAt=unchecked(now+60000);
      operation=new CancellationTokenSource(12000);
      string path=attempted;var token=operation.Token;
      pending=Task.Run(()=>SetImage(path,token));
    }

    static bool Same(string left,string right){return String.Equals(left,right,StringComparison.OrdinalIgnoreCase);}
    internal static string ReadImage(){
      var uri=LockScreen.OriginalImageFile;
      return uri!=null&&uri.IsFile?uri.LocalPath:null;
    }
    internal static async Task SetImage(string path,CancellationToken token){
      if(Same(ReadImage(),path))return;
      var file=await StorageFile.GetFileFromPathAsync(path).AsTask(token).ConfigureAwait(false);
      token.ThrowIfCancellationRequested();
      await LockScreen.SetImageFileAsync(file).AsTask(token).ConfigureAwait(false);
      if(!Same(ReadImage(),path))throw new IOException("Windows did not confirm the lock screen image.");
    }
    public void Dispose(){
      if(operation==null)return;
      operation.Cancel();
      var source=operation;
      pending.ContinueWith(t=>{if(t.IsFaulted)Trace.TraceWarning("KOT lock screen: "+t.Exception.GetBaseException().Message);source.Dispose();},TaskScheduler.Default);
      operation=null;pending=null;
    }
  }
}