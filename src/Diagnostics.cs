using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace KOT {
  internal static class Diagnostics {
    internal const string FileName="KOT.log";
    internal const int Limit=256*1024;
    static readonly object Gate=new object();
    static readonly Dictionary<string,DateTime> Last=new Dictionary<string,DateTime>();
    static DateTime nextClean;
    static readonly Encoding Utf8=new UTF8Encoding(false);
    internal static string LogPath {get{return Path.Combine(Uninstaller.UserData,FileName);}}
    internal static void Maintain(){lock(Gate){if(DateTime.UtcNow>=nextClean)Info("LOG_CLEAN","daily retention");}}
    internal static void Info(string code,string detail){Write(code,detail,null,0);}
    internal static void Warning(string code,string detail,Exception error=null){Write(code,detail,error,60);}
    internal static void Error(string code,Exception error){Write(code,"error",error,60);}
    static void Write(string code,string detail,Exception error,int suppressSeconds){
      lock(Gate){
        var now=DateTime.UtcNow;
        DateTime last;
        if(suppressSeconds>0&&Last.TryGetValue(code,out last)&&(now-last).TotalSeconds<suppressSeconds)return;
        if(Last.Count>=64)Last.Clear();
        if(suppressSeconds>0)Last[code]=now;
        string record=now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture)+" "+code+" "+detail;
        if(error!=null){
          var leaf=error.GetBaseException();
          record+=" "+leaf.GetType().Name+" 0x"+unchecked((uint)leaf.HResult).ToString("X8",CultureInfo.InvariantCulture);
          var native=leaf as System.ComponentModel.Win32Exception;
          if(native!=null)record+=" native="+native.NativeErrorCode.ToString(CultureInfo.InvariantCulture);
          var frames=new StackTrace(leaf,false).GetFrames();
          if(frames!=null)for(int i=0;i<Math.Min(6,frames.Length);i++){
            var method=frames[i].GetMethod();
            if(method!=null)record+=" "+(method.DeclaringType==null?"":method.DeclaringType.Name+".")+method.Name;
          }
        }
        try{
          using(var gate=new Mutex(false,@"Local\KOT.Windows.Diagnostics")){
            bool entered;
            try{entered=gate.WaitOne(120);}catch(AbandonedMutexException){entered=true;}
            if(!entered)return;
            try{
              var path=LogPath;
              Directory.CreateDirectory(Path.GetDirectoryName(path));Updates.SafeEntry(path);
              bool clean=now>=nextClean;
              Append(path,now,record,clean);
              if(clean)nextClean=now.Date.AddDays(1);
            }finally{gate.ReleaseMutex();}
          }
        }catch(Exception){} // A diagnostic failure must not replace the original failure.
      }
    }
    internal static void Append(string path,DateTime now,string record,bool clean){
      string line=record+Environment.NewLine;
      int bytes=Utf8.GetByteCount(line);
      if(bytes>2048)return;
      using(var file=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read)){
        if(clean||file.Length+bytes>Limit){
          // Only read a bounded tail even if an older or externally modified log is huge.
          long start=Math.Max(0,file.Length-Limit);
          file.Position=start;
          var old=new List<string>();
          using(var reader=new StreamReader(file,Utf8,false,1024,true)){
            if(start!=0)reader.ReadLine();
            string row;
            var cutoff=now.AddDays(-7);
            while((row=reader.ReadLine())!=null){
              DateTime date;
              if(row.Length>=21&&row[20]==' '&&DateTime.TryParseExact(row.Substring(0,20),
                "yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out date)&&date>=cutoff)
                old.Add(row+Environment.NewLine);
            }
          }
          int first=old.Count,total=bytes;
          while(first>0){
            int next=Utf8.GetByteCount(old[first-1]);
            if(total+next>Limit)break;
            total+=next;first--;
          }
          file.SetLength(0);file.Position=0;
          using(var writer=new StreamWriter(file,Utf8,1024,true)){
            for(int i=first;i<old.Count;i++)writer.Write(old[i]);
            writer.Write(line);
          }
        }else{
          file.Seek(0,SeekOrigin.End);
          byte[] data=Utf8.GetBytes(line);
          file.Write(data,0,data.Length);
        }
      }
    }
  }
}
