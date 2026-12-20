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
      try{Run(args);}
      catch(Exception ex){
        KotErrors.Show(null,"APP_START","Не удалось запустить KOT Windows",
          "KOT не смог открыть рабочее окно или настройки.",
          "Распакуй ZIP целиком в папку с правом записи. Если ошибка повторится, открой лог. Повреждённые настройки не удаляются.",ex);
      }
    }
    static void Run(string[] args) {
      int helperPid;
      if(args.Length==2&&args[0]=="--restart-after"){
        try{
          if(!Int32.TryParse(args[1],out helperPid))throw new ArgumentException("Invalid restart process.");
          WaitForPrevious(helperPid,25000);
          Diagnostics.Info("RESTART_READY","previous process exited");
        }catch(Exception ex){
          KotErrors.Show(null,"RESTART_WAIT","Не удалось перезапустить KOT",
            "Новый экземпляр не дождался закрытия предыдущего.","Закрой KOT через значок рядом с часами, затем запусти приложение ярлыком.",ex);
          return;
        }
        args=new string[0];
      }
      if(args.Length==2&&args[0]=="--apply-update"&&Int32.TryParse(args[1],out helperPid)&&helperPid>0){
        Environment.ExitCode=UpdateInstall.RunHelper(helperPid);return;
      }
      if(args.Length==3&&args[0]=="--update-finished"&&Int32.TryParse(args[2],out helperPid)&&helperPid>0)
        UpdateInstall.CleanAfterHelper(AppDomain.CurrentDomain.BaseDirectory,args[1],helperPid);
      if(args.Length==1&&args[0]=="--refresh-art"){
        try{
          string folder=AppDomain.CurrentDomain.BaseDirectory;
          using(var art=new BuiltInArt(folder))WindowsLook.RefreshArt(folder);
        }
        catch(Exception ex){Diagnostics.Error("ART_REFRESH",ex);Environment.ExitCode=1;}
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
        Diagnostics.Info("APP_START","v"+ReleaseInfo.Version+" os="+WindowsLook.BuildForLog()+" tray="+tray);
        Application.SetCompatibleTextRenderingDefault(false);
#if KOT_UPDATE_BRIDGE
        ShowMigration();
#else
        Application.ThreadException+=(sender,error)=>KotErrors.Show(Form.ActiveForm,"UI_UNEXPECTED",
          "Не удалось выполнить действие","Произошла непредвиденная ошибка в интерфейсе KOT.",
          "Повтори действие. Если ошибка возвращается, перезапусти KOT и приложи лог.",error.Exception);
        AppDomain.CurrentDomain.UnhandledException+=(sender,error)=>Diagnostics.Error("APP_UNHANDLED",error.ExceptionObject as Exception);
        {
          string folder=AppDomain.CurrentDomain.BaseDirectory;
          string data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows");
          using(var art=new BuiltInArt(folder))
          using(var form=new MainForm(new Session(new WindowsLook(),folder,data),folder,tray,updateData:data))
          using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\KOT.Windows.Stop."+Process.GetCurrentProcess().Id))
          using(new ReopenWindowSignal(signal,form))
          using(new WindowSignal(stop,form,form.ExitKOT)){
            Application.Run(form);
          }
        }
#endif
      }
    }
#if KOT_UPDATE_BRIDGE
    static void ShowMigration(){
      string root=AppDomain.CurrentDomain.BaseDirectory;
      bool finish=false;
      using(var window=new Form{
        Text="KOT Windows "+ReleaseInfo.Version+" – завершение обновления",
        StartPosition=FormStartPosition.CenterScreen, ClientSize=new System.Drawing.Size(830,575),
        MinimumSize=new System.Drawing.Size(500,400)
      })
      using(var updater=new UpdatePage(root,root,true,_=>{},()=>true,()=>{finish=true;window.Close();},
        ()=>Updates.Check(root,ReleaseInfo.Version))){
        var manual=new LinkLabel{
          Text="Скачать ZIP с GitHub, если обновление не завершается",
          Dock=DockStyle.Bottom, Height=32, TextAlign=System.Drawing.ContentAlignment.MiddleCenter
        };
        manual.LinkClicked+=(sender,args)=>{
          try{using(Process.Start(new ProcessStartInfo(Updates.ReleasesPage){UseShellExecute=true})){}}
          catch(Exception ex){Diagnostics.Error("UPDATE_NOTES",ex);}
        };
        window.Controls.Add(updater);
        window.Controls.Add(manual);
        window.FormClosing+=(sender,args)=>{if(updater.Installing&&!finish)args.Cancel=true;};
        window.Shown+=async (sender,args)=>await updater.CheckNow(true);
        Application.Run(window);
      }
    }
#endif
    internal static void WaitForPrevious(int pid,int timeout){
      using(var self=Process.GetCurrentProcess()){
        if(pid<=0||pid==self.Id)throw new ArgumentException("Invalid restart process.");
        Process previous;
        try{previous=Process.GetProcessById(pid);}catch(ArgumentException){return;}
        using(previous){
          // Waiting does not modify or stop the parent; MainModule is not needed.
          if(previous.HasExited)return;
          if(previous.SessionId!=self.SessionId||!previous.WaitForExit(timeout))throw new IOException("Parent did not exit.");
        }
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
