using System;
using System.Diagnostics;
using System.Threading;
class Fixture {
  static void Main(string[] args){
    using(var stop=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\KOT.Windows.Stop."+Process.GetCurrentProcess().Id)){
      if(args.Length>0&&args[0]=="--hang")Thread.Sleep(90000);
      else stop.WaitOne(TimeSpan.FromSeconds(90));
    }
  }
}
