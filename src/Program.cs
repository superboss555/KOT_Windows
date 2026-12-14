using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace KOT {
  static class Program {
    internal const string InstanceName=@"Local\KOT.Windows.Theme";
    [STAThread] static void Main(string[] args) {
      int helperPid;
      if(args.Length==2&&args[0]=="--restart-after"){
        if(!Int32.TryParse(args[1],out helperPid)||helperPid<=0||helperPid==Process.GetCurrentProcess().Id)return;
        try{using(var parent=Process.GetProcessById(helperPid)){
          if(!String.Equals(parent.MainModule.FileName,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase)||
            !parent.WaitForExit(15000))return;
        }}catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){return;}
        args=new string[0];
      }
      if(args.Length==2&&args[0]=="--apply-update"&&Int32.TryParse(args[1],out helperPid)&&helperPid>0){
        Environment.ExitCode=UpdateInstall.RunHelper(helperPid);return;
      }
      if(args.Length==3&&args[0]=="--update-finished"&&Int32.TryParse(args[2],out helperPid)&&helperPid>0)
        UpdateInstall.CleanAfterHelper(AppDomain.CurrentDomain.BaseDirectory,args[1],helperPid);
      if(args.Length==1&&args[0]=="--refresh-art"){
        try{WindowsLook.RefreshArt(AppDomain.CurrentDomain.BaseDirectory);}
        catch(Exception){Environment.ExitCode=1;}
        return;
      }
      try{if(!SetProcessDpiAwarenessContext(new IntPtr(-4)))SetProcessDpiAwarenessContext(new IntPtr(-3));}
      catch(EntryPointNotFoundException){}
      bool tray=args.Length>0&&args[0]=="--tray";
      bool first;
      using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\KOT.Windows.Show"))
      using(var instance=new Mutex(true,InstanceName,out first)){
        if(!first){
          // Ярлык просит уже работающий экземпляр показать окно, не создавая второй процесс обоев.
          if(!tray){GrantForeground();signal.Set();}
          return;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try{
          string folder=AppDomain.CurrentDomain.BaseDirectory;
          string data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows");
          using(var form=new MainForm(new Session(new WindowsLook(),folder,data),folder,tray,updateData:data))
          using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\KOT.Windows.Stop."+Process.GetCurrentProcess().Id))
          using(new ReopenWindowSignal(signal,form))
          using(new WindowSignal(stop,form,form.ExitKOT)){
            Application.Run(form);
          }
        }catch(Exception e){MessageBox.Show(e.Message,"KOT Windows",MessageBoxButtons.OK,MessageBoxIcon.Error);}
      }
    }
    static void GrantForeground(){
      using(var self=Process.GetCurrentProcess())
      foreach(var other in Process.GetProcessesByName(self.ProcessName)){
        using(other){
          if(other.Id==self.Id)continue;
          try{
            if(other.SessionId==self.SessionId&&String.Equals(other.MainModule.FileName,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))
              AllowSetForegroundWindow(other.Id);
          }catch(System.ComponentModel.Win32Exception){}
          catch(InvalidOperationException){}
        }
      }
    }
    [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr awareness);
    [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int processId);
  }

  internal sealed class ReopenWindowSignal:IDisposable {
    readonly WindowSignal listener;
    public ReopenWindowSignal(EventWaitHandle signal,MainForm form){listener=new WindowSignal(signal,form,form.OpenWindow);}
    public void Dispose(){listener.Dispose();}
  }
  internal sealed class WindowSignal:IDisposable {
    readonly RegisteredWaitHandle listener;
    readonly Control dispatcher=new Control();
    public WindowSignal(EventWaitHandle signal,MainForm form,Action onRequest){
      // Свой дескриптор живёт независимо от окна: смена системного стиля может пересоздать форму.
      var handle=dispatcher.Handle;
      listener=ThreadPool.RegisterWaitForSingleObject(signal,(state,timedOut)=>{
        if(dispatcher.IsDisposed||form.IsDisposed)return;
        try{dispatcher.BeginInvoke(onRequest);}
        catch(InvalidOperationException){}
      },null,Timeout.Infinite,false);
    }
    public void Dispose(){listener.Unregister(null);dispatcher.Dispose();}
  }
}
