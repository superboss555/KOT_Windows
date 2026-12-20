using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.System.UserProfile;

namespace KOT {
  internal sealed class LockScreenSync:IDisposable {
    static readonly System.Text.RegularExpressions.Regex KotImage=new System.Text.RegularExpressions.Regex(
      @"/assets/neon(?:-[a-z0-9]+)?/lockscreen(?:-ring)?/(dawn|day|dusk|night)\.(jpg|png)$",
      System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    internal const string BackupFile="original-lockscreen.png";
    string desired,attempted,confirmed;
    LayerStyle currentStyle;
    Phase? currentPhase;
    System.Drawing.Size currentSize;
    int retryAt;
    CancellationTokenSource operation;
    Task pending;
    internal Exception Failure {get;private set;}

    internal static string ImagePath(string app,Phase phase){
      return Path.Combine(app,"assets",Looks.ArtPack,"lockscreen-ring",Looks.Files[(int)phase]);
    }

    internal void ObserveStaticStartup(string app,string desktop,LayerStyle style=null){
      foreach(Phase phase in Enum.GetValues(typeof(Phase))){
        if(WallpaperLayout.Matches(desktop,Looks.ApplyImagePath(app,phase))||Same(desktop,Looks.ImagePath(app,phase))){
          Observe(Mode.Static,phase,app,style);return;
        }
      }
    }

    internal void Observe(Mode mode,Phase? applied,string app,LayerStyle style=null){
      if(mode==Mode.Base)applied=null;
      var size=style==null?System.Drawing.Size.Empty:System.Windows.Forms.Screen.PrimaryScreen.Bounds.Size;
      if(currentPhase==applied&&currentStyle==style&&size==currentSize){Poll();return;}
      string next=null;
      if(applied.HasValue){
        try{
          next=style==null?ImagePath(app,applied.Value):WallpaperLayout.NativeFrame(Looks.ApplyImagePath(app,applied.Value),
            new DisplayTarget(size),style,null,true);
        }catch(Exception ex){Failure=ex;Diagnostics.Error("LOCK_FRAME",ex);return;}
      }
      currentStyle=style;currentPhase=applied;currentSize=size;
      int now=Environment.TickCount;
      if(!Same(next,desired)){
        desired=next;confirmed=null;retryAt=now;Failure=null;
        if(operation!=null)operation.Cancel();
      }
      Poll();
    }
    internal void Poll(){
      int now=Environment.TickCount;
      if(pending!=null){
        if(!pending.IsCompleted)return;
        if(pending.Status==TaskStatus.RanToCompletion&&Same(attempted,desired)){confirmed=attempted;Failure=null;}
        else if(pending.IsFaulted&&Same(attempted,desired)){Failure=pending.Exception.GetBaseException();Diagnostics.Error("LOCK_SCREEN_SYNC",Failure);}
        pending=null;operation.Dispose();operation=null;
      }
      if(desired==null||Same(desired,confirmed)||unchecked(now-retryAt)<0)return;
      attempted=desired;retryAt=unchecked(now+60000);
      operation=new CancellationTokenSource(12000);
      string path=attempted;var token=operation.Token;
      var data=Uninstaller.UserData;
      pending=Task.Run(async ()=>{
        PreserveOriginal(data);
        await SetImage(path,token).ConfigureAwait(false);
      });
    }

    internal static bool IsKotImage(string path){return !String.IsNullOrEmpty(path)&&(KotImage.IsMatch(path.Replace('\\','/'))||WallpaperLayout.IsLockFrame(path));}
    static void PreserveOriginal(string data){
      if(IsKotImage(ReadImage()))return;
      string backup=Path.Combine(data,BackupFile),temp=backup+".tmp";
      Updates.SafeEntry(data);Updates.SafeEntry(backup);Updates.SafeEntry(temp);
      using(var stream=LockScreen.GetImageStream())
      using(var input=stream.AsStreamForRead())
      using(var image=System.Drawing.Image.FromStream(input)){
        image.Save(temp,System.Drawing.Imaging.ImageFormat.Png);
      }
      if(File.Exists(backup))File.Replace(temp,backup,null);else File.Move(temp,backup);
    }
    internal void StopAndWait(){
      desired=null;confirmed=null;
      if(operation!=null)operation.Cancel();
      if(pending!=null){
        try{if(!pending.Wait(15000))throw new IOException("Экран блокировки ещё обновляется. Повтори удаление позже.");}
        catch(AggregateException){}
        Poll();
      }
    }
    internal static string RestoreSource(string current,string data,string systemPicture){
      if(!IsKotImage(current))return null;
      string backup=Path.Combine(data,BackupFile);
      Updates.SafeEntry(backup);
      return File.Exists(backup)?backup:systemPicture;
    }
    internal static void RestoreOriginal(string data){
      string stock=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web","Screen","img100.jpg");
      string source=RestoreSource(ReadImage(),data,stock);
      if(source==null)return;
      using(var timeout=new CancellationTokenSource(15000)){
        if(String.Equals(source,stock,StringComparison.OrdinalIgnoreCase))
          SetImage(stock,timeout.Token).GetAwaiter().GetResult();
        else RestoreStream(source,timeout.Token).GetAwaiter().GetResult();
      }
    }
    static async Task RestoreStream(string source,CancellationToken token){
      var file=await StorageFile.GetFileFromPathAsync(source).AsTask(token).ConfigureAwait(false);
      using(var stream=await file.OpenAsync(FileAccessMode.Read).AsTask(token).ConfigureAwait(false))
        await LockScreen.SetImageStreamAsync(stream).AsTask(token).ConfigureAwait(false);
    }
    static bool Same(string left,string right){return String.Equals(left,right,StringComparison.OrdinalIgnoreCase);}
    internal static string ReadImage(){
      Uri uri;
      try{uri=LockScreen.OriginalImageFile;}
      catch(Exception ex){if(ex.HResult!=unchecked((int)0x80070002))throw;return null;}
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
