using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace KOT {
  internal static class UpdateInstall {
    const string FolderPrefix=".kot-update-", Helper="installer.exe", Plan="plan.json", Payload="files", Backup="previous";
    static readonly Regex StageName=new Regex(@"\A\.kot-update-[0-9a-f]{32}\z",RegexOptions.CultureInvariant);
    static string RootPath(string path){return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}
    static string StagePath(string root,string stage){
      string full=RootPath(stage);
      if(!StageName.IsMatch(Path.GetFileName(full))||!String.Equals(Path.GetDirectoryName(full),RootPath(root),StringComparison.OrdinalIgnoreCase))
        throw new IOException("Недопустимая временная папка обновления.");
      Updates.SafeEntry(RootPath(root));Updates.SafeEntry(full);return full;
    }
    internal static string Stage(string root,UpdateOffer offer,Action<long> report){
      return Stage(root,offer,report,Updates.Download);
    }
    internal static string Stage(string root,UpdateOffer offer,Action<long> report,Action<string,ReleaseAsset,string> download){
      if(offer==null||offer.Manifest==null)throw new InvalidOperationException("Нет готового обновления.");
      string stage=StagePath(root,Path.Combine(root,FolderPrefix+Guid.NewGuid().ToString("N")));
      Directory.CreateDirectory(stage);
      try{
        string payload=Path.Combine(stage,Payload);Directory.CreateDirectory(payload);
        var fetched=new Dictionary<string,string>(StringComparer.Ordinal);
        long bytes=0;
        foreach(var f in Updates.Changes(root,offer.Manifest)){
          string target=Updates.Destination(payload,f.path),previous;
          Directory.CreateDirectory(Path.GetDirectoryName(target));
          if(fetched.TryGetValue(f.sha256,out previous))File.Copy(previous,target);
          else{
            download(offer.Tag,offer.Assets[Updates.AssetName(f.sha256)],target);
            if(!Updates.Matches(target,f))throw new IOException("Контрольная сумма не совпала: "+f.path);
            bytes+=f.size;fetched.Add(f.sha256,target);if(report!=null)report(bytes);
          }
        }
        string candidate=Path.Combine(payload,Updates.ApplicationName);
        if(Updates.IsBridge&&!File.Exists(candidate))
          throw new IOException("Программа перехода не может установить саму себя.");
        if(!File.Exists(candidate))candidate=Updates.Destination(root,Updates.ApplicationName);
        if(FileVersionInfo.GetVersionInfo(candidate).FileVersion!=offer.Manifest.version+".0")
          throw new IOException("Версия файла KOT Windows.exe не совпадает с версией релиза.");
        File.WriteAllText(Path.Combine(stage,Plan),Updates.Json().Serialize(offer.Manifest),new UTF8Encoding(false));
        return stage;
      }catch{TryClean(root,stage);throw;}
    }
    internal static void Launch(string root,string stage){
      stage=StagePath(root,stage);
      string helper=Path.Combine(stage,Helper);
      File.Copy(Updates.Destination(root,Updates.ApplicationName),helper);
      using(var old=Process.GetCurrentProcess())
      using(var installer=Process.Start(new ProcessStartInfo(helper,"--apply-update "+old.Id){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})){
        if(installer==null)throw new IOException("Не удалось запустить установщик KOT Windows.");
      }
    }
    // Only the app's fixed package paths can be replaced. All input is verified before the first write.
    internal static void Swap(string root,string payload,string backup,UpdateManifest m,Action<string> afterWrite=null){
      Updates.Validate(m,m.version);
      var targets=new List<UpdateFile>();
      foreach(var f in m.files){
        string current=Updates.Destination(root,f.path);
        if(Updates.Matches(current,f))continue;
        string staged=Updates.Destination(payload,f.path);
        if(!Updates.Matches(staged,f))throw new IOException("Неполная загрузка: "+f.path);
        targets.Add(f);
      }
      targets.Sort((a,b)=>(a.path==Updates.ApplicationName?1:0).CompareTo(b.path==Updates.ApplicationName?1:0));
      var applied=new List<Tuple<string,string,bool>>();
      try{
        foreach(var f in targets){
          string target=Updates.Destination(root,f.path),staged=Updates.Destination(payload,f.path),saved=Updates.Destination(backup,f.path);
          Directory.CreateDirectory(Path.GetDirectoryName(target));
          bool existed=File.Exists(target);
          if(existed){
            Directory.CreateDirectory(Path.GetDirectoryName(saved));
            File.Replace(staged,target,saved,true);
          }else File.Move(staged,target);
          applied.Add(Tuple.Create(target,saved,existed));
          if(afterWrite!=null)afterWrite(f.path);
        }
        foreach(var f in m.files)if(!Updates.Matches(Updates.Destination(root,f.path),f))
          throw new IOException("Проверка установленного файла не прошла: "+f.path);
      }catch(Exception installError){
        var rollback=new List<Exception>();
        for(int i=applied.Count-1;i>=0;i--){
          var change=applied[i];
          try{
            Updates.SafeEntry(change.Item1);Updates.SafeEntry(change.Item2);
            if(change.Item3)File.Replace(change.Item2,change.Item1,null,true);
            else File.Delete(change.Item1);
          }catch(Exception ex){rollback.Add(ex);}
        }
        if(rollback.Count!=0)throw new AggregateException("Не все файлы удалось вернуть. Резервная копия сохранена в "+backup,rollback);
        throw new IOException("Обновление не установлено; прежние файлы сохранены.",installError);
      }
    }
    internal static int RunHelper(int previous,string instanceName=Program.InstanceName){
      string stage=RootPath(AppDomain.CurrentDomain.BaseDirectory);
      string root=Path.GetDirectoryName(stage);
      bool departed=false,completed=false;
      string error=null;
      try{
        StagePath(root,stage);
        if(!String.Equals(Path.GetFileName(Application.ExecutablePath),Helper,StringComparison.OrdinalIgnoreCase))
          throw new IOException("Этот режим доступен только помощнику обновления.");
        var expected=Updates.Destination(root,Updates.ApplicationName);
        if(!WaitForProcessExit(previous,expected,30000))
          throw new IOException("Не удалось дождаться закрытия KOT Windows.");
        departed=true;
        using(var mutex=new Mutex(false,instanceName)){
          bool locked;
          try{locked=mutex.WaitOne(10000);}catch(AbandonedMutexException){locked=true;}
          if(!locked)throw new IOException("KOT Windows уже открыт. Закрой и повтори обновление.");
          try{
            string plan=Path.Combine(stage,Plan);Updates.SafeEntry(plan);
            if(new FileInfo(plan).Length>1024*1024)throw new IOException("Список обновления слишком большой.");
            var manifest=Updates.Json().Deserialize<UpdateManifest>(File.ReadAllText(plan));
            if(manifest==null||!Updates.CanInstall(manifest.version,ReleaseInfo.Version,Updates.IsBridge))
              throw new IOException("Версия обновления больше не подходит.");
            Swap(root,Path.Combine(stage,Payload),Path.Combine(stage,Backup),manifest);
            completed=true;
          }finally{mutex.ReleaseMutex();}
        }
      }catch(Exception ex){Diagnostics.Error("UPDATE_SWAP",ex);error=ex.Message;}
      if(departed){
        try{
          string exe=Updates.Destination(root,Updates.ApplicationName);
          string args=completed?"--update-finished \""+stage+"\" "+Process.GetCurrentProcess().Id:"";
          using(var next=Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=root,UseShellExecute=false})){
            if(next==null)throw new IOException("Не удалось открыть установленную версию KOT Windows.");
          }
        }catch(Exception ex){Diagnostics.Error("UPDATE_RESTART",ex);error=(error==null?"":error+"\n")+ex.Message;}
      }
      if(error!=null){
        if(instanceName==Program.InstanceName)KotErrors.Show(null,"UPDATE_HELPER","Обновление KOT Windows остановлено",error,
          "Запусти KOT с ярлыка. Если ошибка повторится, проверь права записи и приложи лог.");
        else Console.Error.WriteLine(error);
      }
      return error==null?0:1;
    }
    internal static void CleanAfterHelper(string root,string stage,int helperPid){
      ThreadPool.QueueUserWorkItem(_=>{
        try{
          string full=StagePath(root,stage);
          if(!WaitForProcessExit(helperPid,Path.Combine(full,Helper),15000))return;
          TryClean(root,full);
        }catch(Exception){}
      });
    }
    internal static bool WaitForProcessExit(int pid,string expected,uint milliseconds){
      if(pid<=0)throw new ArgumentOutOfRangeException("pid");
      // Query only the image path. Enumerating modules races with the old process shutting down.
      const uint QueryLimitedInformation=0x1000,Synchronize=0x100000;
      using(var process=OpenProcess(QueryLimitedInformation|Synchronize,false,pid)){
        if(process.IsInvalid){
          int error=Marshal.GetLastWin32Error();
          if(error==87)return true; // The process no longer exists.
          throw new Win32Exception(error);
        }
        if(ProcessExited(process,0))return true;
        var actual=new StringBuilder(32768);
        int length=actual.Capacity;
        if(!QueryFullProcessImageName(process,0,actual,ref length)){
          int error=Marshal.GetLastWin32Error();
          if(ProcessExited(process,0))return true;
          throw new Win32Exception(error);
        }
        return String.Equals(actual.ToString(),expected,StringComparison.OrdinalIgnoreCase)&&ProcessExited(process,milliseconds);
      }
    }
    static bool ProcessExited(SafeWaitHandle process,uint milliseconds){
      uint result=WaitForSingleObject(process,milliseconds);
      if(result==0)return true;
      if(result==258)return false;
      throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern SafeWaitHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool QueryFullProcessImageName(SafeWaitHandle process,int flags,StringBuilder path,ref int length);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern uint WaitForSingleObject(SafeWaitHandle process,uint milliseconds);
    internal static void TryClean(string root,string stage){
      try{DeleteStage(StagePath(root,stage));}catch(Exception ex){Diagnostics.Error("UPDATE_CLEAN",ex);}
    }
    static void DeleteStage(string dir){
      if(!Directory.Exists(dir))return;
      Updates.SafeEntry(dir);
      foreach(string entry in Directory.GetFileSystemEntries(dir)){
        Updates.SafeEntry(entry);
        if(Directory.Exists(entry))DeleteStage(entry);else File.Delete(entry);
      }
      Directory.Delete(dir);
    }
  }
}
