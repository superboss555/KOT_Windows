using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace KOT {
  internal static class UpdateTests {
    sealed class NoWindowsLook:IWindowsLook {
      public Original Capture(){throw new InvalidOperationException();}
      public void Apply(Phase phase,string path){throw new InvalidOperationException();}
      public void Restore(Original old){throw new InvalidOperationException();}
    }
    static void Write(string folder,string name,byte[] bytes){
      string file=Path.Combine(folder,name);Directory.CreateDirectory(Path.GetDirectoryName(file));File.WriteAllBytes(file,bytes);
    }
    static byte[] Bytes(string text){return Encoding.UTF8.GetBytes(text);}
    static string Hash(byte[] bytes){
      using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    static UpdateFile Entry(string path,byte[] bytes){return new UpdateFile{path=path,size=bytes.LongLength,sha256=Hash(bytes)};}
    static ReleaseAsset Asset(string tag,string name,byte[] bytes){
      return new ReleaseAsset{name=name,size=bytes.LongLength,state="uploaded",digest="sha256:"+Hash(bytes),
        browser_download_url=Updates.ReleasesPage+"/download/"+tag+"/"+name};
    }
    static void Reject(Action action,Action<bool,string> check,string name){
      try{action();}catch(Exception){check(true,name);return;}
      check(false,name);
    }
    internal static void Run(Action<bool,string> check){
      string temp=Path.Combine(Path.GetTempPath(),"kot-update-check-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(temp);
      try{Cases(temp,check);}
      finally{
        if(Directory.Exists(temp)&&Path.GetDirectoryName(Path.GetFullPath(temp))==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)
          &&Path.GetFileName(temp).StartsWith("kot-update-check-",StringComparison.Ordinal))
          CleanFixture(temp);
      }
    }
    internal static void CleanFixture(string folder){
      for(int i=0;i<8&&Directory.Exists(folder);i++){
        try{Directory.Delete(folder,true);return;}
        catch(IOException){Thread.Sleep(100);}
        catch(UnauthorizedAccessException){Thread.Sleep(100);}
      }
      if(Directory.Exists(folder))Console.Error.WriteLine("Temporary fixture is still in use: "+Path.GetFileName(folder));
    }
    static void Cases(string temp,Action<bool,string> check){
      string app=Path.Combine(temp,"installed"),dir=AppDomain.CurrentDomain.BaseDirectory;
      byte[] oldExe=Bytes("old working version"),exe=File.ReadAllBytes(Path.Combine(dir,Updates.ApplicationName)),
        readme=Bytes("unchanged documentation"),asset=Bytes("unchanged wallpaper"),stars=Bytes("updated identical content");
      string day="assets/neon-v9/day.jpg",dawn="assets/neon-v9/stars/dawn.txt",dusk="assets/neon-v9/stars/dusk.txt";
      Write(app,Updates.ApplicationName,oldExe);Write(app,"README.md",readme);Write(app,day,asset);
      Write(app,"not-managed.txt",Bytes("user file"));
      string current="1.0.0",tag="v"+ReleaseInfo.Version;
      var m=new UpdateManifest{schema=1,version=ReleaseInfo.Version,
        files=new[]{Entry(Updates.ApplicationName,exe),Entry("README.md",readme),Entry(day,asset),Entry(dawn,stars),Entry(dusk,stars)}};
      var json=Updates.Json();
      var manifest=Bytes(json.Serialize(m));
      var byFile=new Dictionary<string,byte[]>();
      var assets=new List<ReleaseAsset>{Asset(tag,Updates.ManifestName,manifest)};
      foreach(var f in m.files){
        byte[] bytes=f.path==Updates.ApplicationName?exe:f.path=="README.md"?readme:f.path==day?asset:stars;
        string name=Updates.AssetName(f.sha256);
        if(byFile.ContainsKey(name))continue;
        byFile.Add(name,bytes);assets.Add(Asset(tag,name,bytes));
      }
      var release=new GitHubRelease{tag_name=tag,assets=assets.ToArray()};
      int requests=0;
      Func<string,int,byte[]> read=(url,max)=>{
        requests++;
        return url.EndsWith("/latest",StringComparison.Ordinal)?Bytes(json.Serialize(release)):manifest;
      };
      check(Updates.IsNewer("1.10.0","1.9.9")&&!Updates.IsNewer("1.2.0-rc.1","1.1.0"),"only newer stable numeric versions");
      check(Updates.Check(app,ReleaseInfo.Version,read)==null&&requests==1,"already installed version has no download");
      release.prerelease=true;
      check(Updates.Check(app,current,read)==null,"pre-release ignored");
      release.prerelease=false;release.draft=true;
      check(Updates.Check(app,current,read)==null,"draft ignored");
      release.draft=false;release.assets=new ReleaseAsset[0];
      var manual=Updates.Check(app,current,read);
      check(manual!=null&&manual.Manifest==null&&manual.Notes==Updates.ReleasesPage+"/tag/"+tag,"older releases only offer a GitHub link");
      release.assets=assets.ToArray();
      var offer=Updates.Check(app,current,read);
      check(offer.Changed.Count==3&&offer.Bytes==exe.LongLength+stars.LongLength,"only changed files and deduplicated transfer size");
      var broken=assets[1];string goodLink=broken.browser_download_url;
      broken.browser_download_url="https://example.test/"+broken.name;
      Reject(()=>Updates.Check(app,current,read),check,"unapproved download address rejected");broken.browser_download_url=goodLink;
      Reject(()=>Updates.Check(app,current,(url,max)=>url.EndsWith("/latest")?read(url,max):Bytes("bad")),check,"corrupt manifest rejected");
      UntrustedManifest(m,check);
      int downloads=0;
      Action<string,ReleaseAsset,string> download=(version,a,path)=>{downloads++;File.WriteAllBytes(path,byFile[a.name]);};
      string staged=UpdateInstall.Stage(app,offer,null,download);
      check(downloads==2,"only two assets fetched for three changed files");
      check(File.ReadAllText(Path.Combine(app,Updates.ApplicationName))=="old working version","preparation leaves installation untouched");
      Reject(()=>UpdateInstall.Stage(app,offer,null,(v,a,p)=>File.WriteAllText(p,"invalid")),check,"corrupt payload rejected before install");
      check(Directory.GetDirectories(app,".kot-update-*").Length==1,"corrupt download stage cleaned");
      string payload=Path.Combine(staged,"files"),backup=Path.Combine(staged,"previous");
      Reject(()=>UpdateInstall.Swap(app,payload,backup,m,path=>{if(path==UpdateTestsAppName)throw new IOException("simulated write failure");}),check,"mid-install failure triggers rollback");
      check(File.ReadAllText(Path.Combine(app,Updates.ApplicationName))=="old working version"&&!File.Exists(Path.Combine(app,dawn))&&!File.Exists(Path.Combine(app,dusk)),
        "rollback restores the old executable and removes new files");
      UpdateInstall.TryClean(app,staged);
      staged=UpdateInstall.Stage(app,offer,null,download);
      UpdateInstall.Swap(app,Path.Combine(staged,"files"),Path.Combine(staged,"previous"),m);
      check(Updates.Changes(app,m).Count==0,"updated files match release");
      check(File.ReadAllText(Path.Combine(app,"not-managed.txt"))=="user file","user data not changed");
      check(File.Exists(Path.Combine(staged,"previous",Updates.ApplicationName)),"previous executable retained until restart");
      UpdateInstall.TryClean(app,staged);
      check(!Directory.Exists(staged),"staging cleanup doesn't leave duplicate builds");
      UI(temp,dir,offer,check);
      Lifecycle(temp,dir,check);
    }
    const string UpdateTestsAppName=Updates.ApplicationName;
    static void UntrustedManifest(UpdateManifest m,Action<bool,string> check){
      var bad=new UpdateManifest{schema=1,version=m.version,files=new[]{m.files[0],Entry("../other.exe",Bytes("bad"))}};
      Reject(()=>Updates.Validate(bad,bad.version),check,"path traversal rejected");
      bad.files=new[]{m.files[0],Entry(@"assets\kot.ico",Bytes("bad"))};
      Reject(()=>Updates.Validate(bad,bad.version),check,"non-canonical package path rejected");
      bad.files=new[]{m.files[0],m.files[0]};
      Reject(()=>Updates.Validate(bad,bad.version),check,"duplicate path rejected");
    }
    static async Task WaitUi(Func<bool> ready,string message){
      var watch=Stopwatch.StartNew();
      while(!ready()&&watch.ElapsedMilliseconds<10000)await Task.Delay(20);
      if(!ready())throw new Exception(message);
    }
    static void Lifecycle(string temp,string bin,Action<bool,string> check){
      string root=Path.Combine(temp,"lifecycle"),path=Path.Combine(root,Updates.ApplicationName);
      Directory.CreateDirectory(root);
      string newExe=Path.Combine(temp,"candidate.exe"),source=Path.Combine(temp,"probe.cs");
      string csc=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),@"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
      File.WriteAllText(source,@"using System; using System.IO; using System.Threading; using System.Diagnostics;
      using System.Reflection; using System.Windows.Forms;
      #if NEW
      [assembly:AssemblyFileVersion(""99.0.0.0"")]
      #else
      [assembly:AssemblyFileVersion(""1.1.1.0"")]
      #endif
      class Probe {
        [STAThread] static void Main(string[] args) {
          if(args.Length>0 && args[0]==""--update-finished"") {
            using(var w=new Form{Opacity=0,Text=""KOT Windows v""+new Version(FileVersionInfo.GetVersionInfo(Application.ExecutablePath).FileVersion).ToString(3)}) {
              w.Shown+=(s,e)=>{File.WriteAllText(""restart-proof.txt"",w.Text);w.BeginInvoke(new Action(w.Close));};
              Application.Run(w);
            }
            return;
          }
          for(int i=0;i<900&&!File.Exists(""release.signal"");i++)Thread.Sleep(70);
        }
      }");
      foreach(string exe in new[]{path,newExe}){
        string args="/nologo /r:System.Windows.Forms.dll /target:winexe "+(exe==newExe?"/platform:x64 /define:NEW ":"/platform:x86 ")+
          "/out:\""+exe+"\" \""+source+"\"";
        using(var compiler=QuietProcess(csc,args,root)){
          compiler.WaitForExit();
          check(compiler.ExitCode==0,"isolated installer fixture compiled");
        }
      }
      byte[] wanted=File.ReadAllBytes(newExe);
      string old=Updates.Digest(path),mutex=@"Local\KOT.UpdateTest."+Guid.NewGuid().ToString("N");
      string marker=Path.Combine(root,"restart-proof.txt");
      const string tag="v99.0.0";
      var entry=Entry(Updates.ApplicationName,wanted);
      var man=new UpdateManifest{schema=1,version="99.0.0",files=new[]{entry}};
      string name=Updates.AssetName(entry.sha256);
      var offer=new UpdateOffer{Tag=tag,Manifest=man,Bytes=wanted.Length,
        Assets=new Dictionary<string,ReleaseAsset>{{name,Asset(tag,name,wanted)}}};
      Process updater=null;
      using(var gate=new ManualResetEventSlim(false))
      using(var parent=QuietProcess(path,"",root))
      using(var form=new Form{Opacity=0,ClientSize=new Size(900,650)}){
        check(!UpdateInstall.WaitForProcessExit(parent.Id,newExe,30000),
          "unrelated executable is not accepted as the previous KOT process");
        check(!UpdateInstall.WaitForProcessExit(parent.Id,path,0),"running x86 process is not treated as exited");
        bool handedOff=false;
        var page=new UpdatePage(root,temp,true,_=>{},()=>true,()=>{
          File.WriteAllText(Path.Combine(root,"release.signal"),"go");handedOff=true;
        },()=>{if(!gate.Wait(3000))throw new IOException("Update check fixture timed out.");return offer;},
        (selected,progress)=>{
          try{return UpdateInstall.Stage(root,selected,progress,(version,asset,file)=>File.WriteAllBytes(file,wanted));}
          catch(Exception ex){Console.Error.WriteLine(ex);throw;}
        },
        stage=>{
          string helper=Path.Combine(stage,"installer.exe");
          File.Copy(Path.Combine(bin,"KOT.Tests.exe"),helper);
          updater=QuietProcess(helper,"--updates-worker "+parent.Id+" "+mutex,root);
          Thread.Sleep(250);
          if(updater.HasExited)Console.Error.WriteLine("Installer fixture exited early: "+updater.ExitCode);
          check(!parent.HasExited&&!updater.HasExited&&Updates.Digest(path)==old,"helper waits for previous process before replacing its executable");
        });
        form.Controls.Add(page);
        Exception failed=null;
        form.Shown+=async (sender,eventArgs)=>{
          try{
          var checkButton=(Button)page.Controls.Find("CheckForUpdates",true).Single();
          var install=(Button)page.Controls.Find("InstallUpdate",true).Single();
          checkButton.PerformClick();
          check(!checkButton.Enabled&&!install.Enabled,"install cannot run while update check is pending");
          gate.Set();
          await WaitUi(()=>install.Visible&&install.Enabled,"check did not enable the real Install button");
          install.PerformClick();
          check(page.Installing,"the enabled Install button invokes the update flow");
          await WaitUi(()=>handedOff,"clicking Install did not stage and hand off the update");
          await WaitUi(()=>updater.HasExited&&File.Exists(marker),"isolated updater did not launch the new executable");
          check(UpdateInstall.WaitForProcessExit(parent.Id,path,0),"already exited process is accepted");
          check(updater.ExitCode==0,"helper exited successfully");
          check(Updates.Digest(path)==Hash(wanted)&&File.ReadAllText(marker)=="KOT Windows v99.0.0",
            "clicking Install replaces the executable and opens a window with its new version");
          }catch(Exception ex){Console.Error.WriteLine(page.Controls.Find("UpdateStatus",true).Single().Text);failed=ex;}
          finally{form.Close();}
        };
        try{Application.Run(form);if(failed!=null)throw failed;}
        finally{
          gate.Set();
          if(!parent.HasExited)File.WriteAllText(Path.Combine(root,"release.signal"),"stop");
          if(updater!=null){if(!updater.WaitForExit(3000))updater.Kill();updater.Dispose();}
        }
      }
    }
    static Process QuietProcess(string exe,string args,string cwd){
      return Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});
    }
    static void UI(string temp,string dir,UpdateOffer sample,Action<bool,string> check){
      string preview=Environment.GetEnvironmentVariable("KOT_TEST_UPDATE_PREVIEW");
      if(!String.IsNullOrEmpty(preview))File.WriteAllText(Path.Combine(temp,"ui-theme.txt"),"voltage");
      using(var window=new MainForm(new Session(new NoWindowsLook(),dir,temp),dir,false,true,updateData:temp)){
        window.Opacity=0;window.Show();Application.DoEvents();
        var look=(Button)window.Controls.Find("AppearanceTab",true).Single();
        var updates=(Button)window.Controls.Find("UpdatesTab",true).Single();
        var page=(UpdatePage)window.Controls.Find("UpdatesPage",true).Single();
        check(window.Text=="KOT Windows v"+ReleaseInfo.Version,"application title uses this executable version");
        var previous=window.Controls.Find("SettingsScroll",true).Single();
        int[,] sizes={{520,350,96},{720,600,144},{1280,720,96},{1920,1080,192}};
        check(!page.Visible&&previous.Visible,"appearance is selected initially");
        for(int i=0;i<sizes.GetLength(0);i++){
          window.LayoutForTest(new Size(sizes[i,0],sizes[i,1]),sizes[i,2]);
          updates.PerformClick();Application.DoEvents();
          check(page.Visible&&!previous.Visible&&updates.Visible&&look.Visible,"updates uses the same window and one tab strip");
          var verify=page.Controls.Find("CheckForUpdates",true).Single();
          var container=page.Controls.Find("UpdatesCard",true).Single();
          var badge=page.Controls.Find("ReleaseBadge",true).Single();
          var title=container.Controls.OfType<Label>().Single(c=>c.Text=="Обновления");
          check(!badge.Bounds.IntersectsWith(title.Bounds),"status badge not covered by the card title");
          check(updates.Right<=Math.Round(528*sizes[i,2]/96.0)&&updates.Width<window.ClientSize.Width/2,
            "tab strip stays compact rather than spanning the window");
          check(container.ClientSize.Width>verify.Width&&container.Width<=Math.Round(700*sizes[i,2]/96.0),
            "the update page groups controls in one bounded card");
          updates.Focus();
          if(i==0){
            Message key=Message.Create(updates.Handle,0x100,new IntPtr(9),IntPtr.Zero);
            Application.FilterMessage(ref key);
            check(window.KeyboardFocusVisible&&KotButton.KeyboardCue(updates),"keyboard navigation shows the KOT focus marker");
            using(var keyboard=new Bitmap(updates.Width,updates.Height)){
              updates.DrawToBitmap(keyboard,updates.ClientRectangle);
              check(keyboard.GetPixel(5,5).ToArgb()==UiPalette.Map(MainForm.Acid).ToArgb(),"keyboard marker actually painted");
              check(keyboard.GetPixel(updates.Width-5,updates.Height/2).ToArgb()==updates.BackColor.ToArgb(),
                "keyboard navigation never draws a perimeter around the tab");
            }
            Message mouse=Message.Create(container.Handle,0x201,IntPtr.Zero,IntPtr.Zero);
            Application.FilterMessage(ref mouse);
            check(!window.KeyboardFocusVisible&&updates.Focused&&!KotButton.KeyboardCue(updates),
              "clicking blank space hides the indicator without removing logical focus");
            using(var pointer=new Bitmap(updates.Width,updates.Height)){
              updates.DrawToBitmap(pointer,updates.ClientRectangle);
              check(pointer.GetPixel(5,5).ToArgb()==updates.BackColor.ToArgb(),"no residual focus mark is painted after a click");
            }
          }
          var auto=(CheckBox)page.Controls.Find("AutoCheckUpdates",true).Single();
          check(verify.Visible&&auto.Visible&&!auto.Checked&&auto is KotCheckBox&&verify.Width>110,"manual check visible, automation off by default");
          page.SetTestOffer(new UpdateOffer{Tag="v99.0.0",Manifest=sample.Manifest,Bytes=sample.Bytes});
          var install=page.Controls.Find("InstallUpdate",true).Single();
          page.ScrollControlIntoView(install);Application.DoEvents();
          check(install.Visible&&install.Enabled&&install.Width>85&&!page.HorizontalScroll.Visible,"installation action fits compact/high-DPI layout");
          var box=page.Controls.Find("UpdateOffer",true).Single();
          var offerTitle=page.Controls.Find("OfferTitle",true).Single();
          var details=page.Controls.Find("OfferDetails",true).Single();
          var status=page.Controls.Find("UpdateStatus",true).Single();
          check(!status.Visible&&offerTitle.Bottom<details.Top&&details.Bottom<install.Top&&
            box.ClientRectangle.Contains(offerTitle.Bounds)&&box.ClientRectangle.Contains(install.Bounds),
            "offer title, information and primary action are never overpainted or clipped");
          if(i==2&&!String.IsNullOrEmpty(preview)){
            using(var frame=new Bitmap(window.Width,window.Height)){
              window.DrawToBitmap(frame,window.ClientRectangle);frame.Save(preview,System.Drawing.Imaging.ImageFormat.Png);
            }
          }
          look.PerformClick();check(!page.Visible&&previous.Visible,"return to appearance without opening a second window");
          page.SetTestOffer(null);
        }
        window.Close();
      }
    }
  }
}
