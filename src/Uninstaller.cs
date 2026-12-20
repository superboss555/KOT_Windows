using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace KOT {
  internal static class Uninstaller {
    internal static string UserData{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows");}}
    static string Full(string path){return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);}
    static string Literal(string value){return "'"+value.Replace("'","''")+"'";}
    static string ArrayOf(IEnumerable<string> paths){return "@("+String.Join(",",paths.Select(Literal))+")";}
    internal static string Prepare(string root,string data,int parent,string mutexName=Program.InstanceName){
      root=Full(root);data=Full(data);
      string exe=Path.Combine(root,Updates.ApplicationName);
      if(Directory.Exists(Path.Combine(root,"src"))&&File.Exists(Path.Combine(root,"build.ps1")))
        throw new IOException("Это папка исходников. Для удаления открой установленный KOT Windows.");
      if(!File.Exists(exe)||root.EndsWith(":"))throw new IOException("Не удалось определить папку установки KOT Windows.");
      var files=new List<string>();
      var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase){root,data};
      foreach(var name in new[]{"README.md","ART-CREDITS.md","LOCATION-DATA-LICENSE.md","Restart-KOT.ps1","assets/kot.ico"})
        Add(root,name,files,dirs);
      string assets=Path.Combine(root,"assets");
      Updates.SafeEntry(assets);
      if(Directory.Exists(assets))foreach(var pack in Directory.GetDirectories(assets,"neon*")){
        string packName=Path.GetFileName(pack);
        if(packName!="neon"&&packName!="neon-public"&&!System.Text.RegularExpressions.Regex.IsMatch(packName,@"\Aneon-v[1-9][0-9]{0,2}\z"))continue;
        Updates.SafeEntry(pack);
        Add(root,"assets/"+packName+"/signature.png",files,dirs);
        if(packName==Looks.ArtPack)foreach(string file in Characters.Files())
          Add(root,"assets/"+packName+"/"+file,files,dirs);
        if(packName==Looks.ArtPack)foreach(var b in Backdrop.All)
          if(!b.Original)Add(root,"assets/"+packName+"/background/"+b.FileName,files,dirs);
        foreach(var entry in new[]{"","underlay","background","shade","foreground","static","lockscreen","lockscreen-ring","stars"}){
          string suffix=entry=="foreground"||entry=="shade"||entry=="static"?".png":entry=="stars"?".txt":".jpg";
          foreach(var phase in new[]{"dawn","day","dusk","night"})
            Add(root,"assets/"+packName+"/"+(entry==""?"":entry+"/")+phase+suffix,files,dirs);
        }
      }
      // Interrupted updates may leave private payload and rollback copies.
      var updateFiles=files.Select(path=>path.Substring(root.Length+1).Replace('\\','/')).Concat(new[]{Updates.ApplicationName}).ToArray();
      foreach(var stage in Directory.GetDirectories(root,".kot-update-*")){
        string name=Path.GetFileName(stage);
        if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"\A\.kot-update-[0-9a-f]{32}\z"))continue;
        Updates.SafeEntry(stage);
        if(!File.Exists(Path.Combine(stage,"plan.json"))&&!File.Exists(Path.Combine(stage,"installer.exe")))continue;
        Add(root,name+"/plan.json",files,dirs);
        Add(root,name+"/installer.exe",files,dirs);
        foreach(var branch in new[]{"files","previous"})
          foreach(var file in updateFiles)
            Add(root,name+"/"+branch+"/"+file,files,dirs);
      }
      foreach(var name in new[]{"settings.json","settings.json.tmp","original.json","original.json.tmp",
        "scene-presets.json","scene-presets.json.tmp","ui-theme.txt","update-preferences.txt",Diagnostics.FileName,LockScreenSync.BackupFile,LockScreenSync.BackupFile+".tmp"})
        Add(data,name,files,dirs);
      string frames=Path.Combine(data,"monitor-frames");
      Updates.SafeEntry(frames);
      if(Directory.Exists(frames)){
        dirs.Add(frames);
        foreach(var pack in Directory.GetDirectories(frames,"neon*")){
          string packName=Path.GetFileName(pack);
          if(packName!="neon"&&packName!="neon-public"&&!System.Text.RegularExpressions.Regex.IsMatch(packName,@"\Aneon-v[1-9][0-9]{0,2}\z"))continue;
          Updates.SafeEntry(pack);
          dirs.Add(pack);
          foreach(var frame in Directory.GetFiles(pack)){
            Phase phase;Guid id;string cachedPack;
            if(WallpaperLayout.TryCachedPhase(frame,frames,out phase,out cachedPack)||
               (Path.GetExtension(frame)==".tmp"&&Guid.TryParseExact(Path.GetFileNameWithoutExtension(frame),"N",out id)))
              Add(data,"monitor-frames/"+packName+"/"+Path.GetFileName(frame),files,dirs);
          }
        }
      }
      return "$exe="+Literal(exe)+"\r\n$mutexName="+Literal(mutexName)+"\r\n$pidToWait="+parent+"\r\n$files="+ArrayOf(files)+
        "\r\n$dirs="+ArrayOf(dirs.OrderByDescending(x=>x.Length))+"\r\n"+Cleanup;
    }
    static void Add(string root,string relative,List<string> files,HashSet<string> dirs){
      string path=root;
      Updates.SafeEntry(path);
      foreach(var part in relative.Split('/')){
        path=Path.Combine(path,part);Updates.SafeEntry(path);
      }
      files.Add(path);
      for(var dir=Path.GetDirectoryName(path);dir!=root;dir=Path.GetDirectoryName(dir))dirs.Add(dir);
    }
    internal static Process Launch(string script){
      string shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe");
      // A complete asset inventory can exceed the Windows process command-line limit.
      const string readScript="$s=[Console]::In.ReadLine(); & ([ScriptBlock]::Create([Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($s))))";
      string encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(readScript));
      var process=Process.Start(new ProcessStartInfo(shell,"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+encoded){
        WorkingDirectory=Path.GetTempPath(),UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,WindowStyle=ProcessWindowStyle.Hidden
      });
      if(process==null)throw new IOException("Не удалось запустить удаление KOT Windows.");
      try{
        using(var input=process.StandardInput)input.WriteLine(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        return process;
      }catch{process.Dispose();throw;}
    }
    const string Cleanup=@"
$ErrorActionPreference='Stop'
try {
  if ($pidToWait -gt 0) {
    $old=Get-Process -Id $pidToWait -ErrorAction SilentlyContinue
    if ($old) {
      if ($old.Path -ine $exe -or !$old.WaitForExit(20000)) {throw 'KOT Windows не завершился. Файлы не удалены.'}
    }
  }
  $mutex=[Threading.Mutex]::new($false,$mutexName)
  $held=$false
  try {
    try {$held=$mutex.WaitOne(5000)} catch [Threading.AbandonedMutexException] {$held=$true}
    if (!$held) {throw 'KOT Windows снова запущен. Закрой приложение перед удалением.'}
    function Assert-Ordinary($path) {
      for ($p=$path; $p; $p=[IO.Path]::GetDirectoryName($p)) {
        $item=Get-Item -Force -LiteralPath $p -ErrorAction SilentlyContinue
        if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw ""Ссылка в пути удаления: $p""}
      }
    }
    foreach ($path in $files+$dirs+@($exe)) {Assert-Ordinary $path}
    $run='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    $startup=Get-ItemProperty -LiteralPath $run -Name 'KOTWindows' -ErrorAction SilentlyContinue
    if ($startup -and $startup.KOTWindows -ieq ('""'+$exe+'"" --tray')) {
      Remove-ItemProperty -LiteralPath $run -Name 'KOTWindows'
    }
    $shell=New-Object -ComObject WScript.Shell
    foreach ($folder in @([Environment]::GetFolderPath('DesktopDirectory'),[Environment]::GetFolderPath('Programs'))) {
      if (!$folder -or !(Test-Path -LiteralPath $folder -PathType Container)) {continue}
      foreach ($link in Get-ChildItem -LiteralPath $folder -Filter '*.lnk' -File) {
        if ($link.Attributes -band [IO.FileAttributes]::ReparsePoint) {continue}
        $target=$shell.CreateShortcut($link.FullName).TargetPath
        if ($target -ieq $exe) {Remove-Item -LiteralPath $link.FullName}
      }
    }
    foreach ($file in $files+@($exe)) {
      if (Test-Path -LiteralPath $file -PathType Leaf) {Remove-Item -LiteralPath $file -Force}
    }
    foreach ($dir in $dirs) {
      if ((Test-Path -LiteralPath $dir -PathType Container) -and !(Get-ChildItem -LiteralPath $dir -Force | Select-Object -First 1)) {
        [IO.Directory]::Delete($dir,$false)
      }
    }
  } finally {
    if ($held) {$mutex.ReleaseMutex()}
    $mutex.Dispose()
  }
} catch {
  if ($pidToWait -gt 0) {
    Add-Type -AssemblyName System.Windows.Forms
    [void][Windows.Forms.MessageBox]::Show($_.Exception.Message,'Удаление KOT Windows не завершилось')
  } else { [Console]::Error.WriteLine($_.Exception.Message) }
  exit 1
}
";
  }
}
