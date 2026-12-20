using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows.Forms;

namespace KOT {
  static class Tests {
    sealed class Fake:IWindowsLook {
      public int Captures,Applies,Restores;
      public Phase? Last;
      public bool FailNext,FailRestore;
      public Original Capture(){
        Captures++;return new Original{Position=3,Color=42,Enabled=true,Monitors=new List<MonitorState>(),Registry=new List<SavedValue>()};
      }
      public void Apply(Phase p,string image,LayerStyle style){Applies++;if(FailNext){FailNext=false;throw new IOException("Test");}Last=p;}
      public void Restore(Original before){if(FailRestore)throw new IOException("Mock restore failure");Check(before.Color==42 && before.Position==3,"snapshot retained");Restores++;Last=null;}
    }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,int command);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wParam,IntPtr lParam);
    static bool SameLook(Original expected,Original actual){
      if(expected.Color!=actual.Color||expected.Position!=actual.Position||expected.Enabled!=actual.Enabled||
         expected.Monitors.Count!=actual.Monitors.Count||expected.Registry.Count!=actual.Registry.Count)return false;
      foreach(var monitor in expected.Monitors)
        if(!actual.Monitors.Exists(m=>m.Id==monitor.Id&&String.Equals(m.Wallpaper,monitor.Wallpaper,StringComparison.OrdinalIgnoreCase)))return false;
      foreach(var value in expected.Registry)
        if(!actual.Registry.Exists(v=>v.Key==value.Key&&v.Name==value.Name&&v.Kind==value.Kind&&v.Data==value.Data))return false;
      return true;
    }
    static bool SameRegistry(Original a,Original b){
      return a.Registry.Count==b.Registry.Count&&a.Registry.TrueForAll(v=>
        b.Registry.Exists(x=>x.Key==v.Key&&x.Name==v.Name&&x.Kind==v.Kind&&x.Data==v.Data));
    }
    static int checks;
    [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr window,int mode);
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
    static void Reject(Action a,string name) {
      try{a();}catch(Exception){checks++;return;}throw new Exception(name);
    }
    static void CheckUninstall(){
      string fixture=Path.Combine(Path.GetTempPath(),"KOT-uninstall-test-"+Guid.NewGuid().ToString("N"));
      string root=Path.Combine(fixture,"app"),data=Path.Combine(fixture,"data");
      string assets=Path.Combine(root,"assets","neon-v9","lockscreen-ring");
      Directory.CreateDirectory(assets);Directory.CreateDirectory(data);
      string exe=Path.Combine(root,Updates.ApplicationName);
      string img=Path.Combine(assets,"day.jpg");
      string backup=Path.Combine(data,LockScreenSync.BackupFile),stock=Path.Combine(fixture,"default.jpg");
      string unrelated=Path.Combine(root,"keep.txt"),unrelatedData=Path.Combine(data,"keep.txt");
      try{
        foreach(var file in new[]{exe,img,unrelated,unrelatedData,stock})File.WriteAllText(file,"test");
        Check(LockScreenSync.RestoreSource(img,data,stock)==stock,"legacy KOT lock screen falls back to Windows image");
        Check(LockScreenSync.RestoreSource(stock,data,stock)==null,"non-KOT lock screen is left alone");
        try{Console.WriteLine("Current lock screen owned by KOT: "+LockScreenSync.IsKotImage(LockScreenSync.ReadImage()));}
        catch(Exception ex){Console.WriteLine("Lock screen read: "+ex.GetType().Name);}
        File.WriteAllText(backup,"backup");
        Check(LockScreenSync.RestoreSource(img,data,stock)==backup,"saved lock screen is preferred over fallback");
        var mutex=@"Local\KOT.Uninstall.Test."+Guid.NewGuid().ToString("N");
        string stage=Path.Combine(root,".kot-update-"+Guid.NewGuid().ToString("N"));
        string stagedExe=Path.Combine(stage,"files",Updates.ApplicationName);
        Directory.CreateDirectory(Path.GetDirectoryName(stagedExe));
        foreach(var file in new[]{stagedExe,Path.Combine(stage,"plan.json")})File.WriteAllText(file,"test");
        string frames=Path.Combine(data,"monitor-frames",Looks.ArtPack);
        Directory.CreateDirectory(frames);
        string cache=Path.Combine(frames,Looks.ArtPack+"_day_1920x1080_test.jpg");
        string temp=Path.Combine(frames,Guid.NewGuid().ToString("N")+".tmp");
        foreach(var file in new[]{cache,temp})File.WriteAllText(file,"test");
        var script=Uninstaller.Prepare(root,data,0,mutex);
        // Settings and their temporary file may be written after uninstall preparation.
        foreach(var file in new[]{"settings.json","scene-presets.json","scene-presets.json.tmp"})
          File.WriteAllText(Path.Combine(data,file),"base");
        Check(System.Text.Encoding.Unicode.GetByteCount(script)>24576,"asset inventory exceeds a Windows encoded command line");
        using(var process=Uninstaller.Launch(script))
          Check(process.WaitForExit(18000)&&process.ExitCode==0,"real cleanup helper completes on an isolated fixture");
        Check(!File.Exists(exe)&&!File.Exists(img)&&!File.Exists(backup)&&!File.Exists(Path.Combine(data,"settings.json")),
          "cleanup removes app assets and settings");
        Check(!Directory.Exists(stage),"cleanup removes a stale owned update stage");
        Check(!Directory.Exists(Path.Combine(data,"monitor-frames")),"cleanup removes cached wallpaper and orphaned render temporary");
        Check(!File.Exists(Path.Combine(data,"scene-presets.json"))&&!File.Exists(Path.Combine(data,"scene-presets.json.tmp")),
          "cleanup removes scene presets and their temporary file");
        Check(File.Exists(unrelated)&&File.Exists(unrelatedData)&&File.Exists(stock),
          "cleanup leaves unrelated files and recovery source untouched");
      }finally{Directory.Delete(fixture,true);}
    }

    static void CheckRestartWait(){
      using(var self=System.Diagnostics.Process.GetCurrentProcess()){
        Reject(()=>Program.WaitForPrevious(self.Id,1),"restart rejects self wait");
        using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
          self.MainModule.FileName,"--restart-wait-fixture"){
          UseShellExecute=false,CreateNoWindow=true
        })){
          Check(child!=null,"restart fixture started");
          Reject(()=>Program.WaitForPrevious(child.Id,20),"restart timeout is surfaced");
          Program.WaitForPrevious(child.Id,5000);
          Check(child.HasExited&&child.ExitCode==0,"restart waits for cooperative shutdown");
          Program.WaitForPrevious(child.Id,20);
        }
      }
    }
    static void CheckPhotoConfirmation(){
      int writes=0,fallbacks=0,reads=0,waits=0;
      WindowsLook.ApplyVerifiedPhoto(()=>writes++,()=>fallbacks++,()=>++reads==3,ms=>waits++);
      Check(writes==1&&fallbacks==0&&reads==3&&waits==2,"delayed native confirmation does not rewrite wallpaper");
      reads=0;
      WindowsLook.ApplyVerifiedPhoto(()=>{},()=>fallbacks++,()=>fallbacks>0&&++reads==2,ms=>{});
      Check(fallbacks==1&&reads==2,"system API fallback must itself be verified");
      WindowsLook.ApplyVerifiedPhoto(()=>{throw new COMException();},()=>fallbacks++,()=>true,ms=>{});
      Check(fallbacks==1,"COM error with confirmed result does not overwrite it");
      Reject(()=>WindowsLook.ApplyVerifiedPhoto(()=>{},()=>{},()=>false,ms=>{}),"unconfirmed fallback is not reported as a success");
      Reject(()=>WindowsLook.ApplyVerifiedPhoto(()=>{throw new FileNotFoundException();},()=>fallbacks++,()=>true,ms=>{}),
        "missing file is not a wallpaper API failure");
      Check(fallbacks==1,"unrelated errors never trigger an alternate write");
    }
    static void CheckDiagnostics(){
      CheckPhotoConfirmation();
      string file=Path.Combine(Path.GetTempPath(),"KOT-log-"+Guid.NewGuid().ToString("N")+".log");
      var now=new DateTime(2026,12,15,0,0,0,DateTimeKind.Utc);
      try{
        File.WriteAllText(file,"2026-12-01T01:00:00Z EXPIRED old\n2026-12-13T01:00:00Z RECENT keep\nmalformed\n");
        Diagnostics.Append(file,now,"2026-12-15T00:00:00Z TODAY ok",true);
        var clean=File.ReadAllText(file);
        Check(clean.Contains("RECENT")&&clean.Contains("TODAY")&&!clean.Contains("EXPIRED")&&!clean.Contains("malformed"),"log retains seven days");
        for(int i=0;i<290;i++)Diagnostics.Append(file,now,"2026-12-15T00:00:00Z "+i+" "+new string('x',1100),false);
        var lines=File.ReadAllLines(file);
        Check(new FileInfo(file).Length<=Diagnostics.Limit&&lines[lines.Length-1].Contains(" 289 "), "log byte cap retains newest entry");
        Check(lines[0].StartsWith("2026-12-15T00:00:00Z ",StringComparison.Ordinal),"log keeps full records");
      }finally{File.Delete(file);}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ComboInfo {public int Size;public Rectangle Item,Button;public int State;public IntPtr Combo,Edit,List;}
    [DllImport("user32.dll")]static extern bool GetComboBoxInfo(IntPtr hwnd,ref ComboInfo info);
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Rectangle rect);
    static void CheckPopup(ComboBox box){
      box.DroppedDown=true;
      try{
        var info=new ComboInfo{Size=Marshal.SizeOf(typeof(ComboInfo))};
        Rectangle rect;
        if(!GetComboBoxInfo(box.Handle,ref info)||!GetClientRect(info.List,out rect))throw new Exception(box.Name);
        using(var image=new Bitmap(rect.Width,rect.Height)){
          foreach(int message in new[]{0x317,0x318}){
            using(var g=Graphics.FromImage(image)){
              g.Clear(Color.White);
              var dc=g.GetHdc();
              try{SendMessage(info.List,message,dc,(IntPtr)(message==0x317?14:4));}finally{g.ReleaseHdc(dc);}
            }
            Check(image.GetPixel(rect.Width-2,rect.Height-1).ToArgb()!=Color.White.ToArgb(),"popup bottom "+box.Name+" "+message);
          }
        }
      }finally{box.DroppedDown=false;}
    }
    static void CheckSceneSelection(){
      string data=Path.Combine(Path.GetTempPath(),"KOT-scene-"+Guid.NewGuid().ToString("N"));
      try{
        var fake=new Fake();
        string root=AppDomain.CurrentDomain.BaseDirectory;
        var session=new Session(fake,root,data);
        session.Config.Layers.Desktop.Ring=false;
        session.Select(Mode.Base,Phase.Dawn,false,0,0,DateTimeOffset.Now,false);
        session=new Session(fake,root,data);
        using(var form=new MainForm(session,root,false,true,updateData:data)){
          bool paintedHidden=false;
          form.Opacity=.01;
          form.Controls.Find("SettingsLayout",true).Single().Paint+=(s,e)=>{if(form.Opacity==0)paintedHidden=true;};
          form.Show();
          Check(paintedHidden,"finish painting controls before revealing settings");
          Check(form.Opacity==.01,"restore window opacity");
          form.Opacity=0;form.SelectSolarPreview(46.3,48.0);
          foreach(string name in new[]{"SolarPresetDawn","SolarPresetDay","SolarPresetDusk","SolarPresetNight","SinglePreset","TimeZonePicker","CityPicker"})
            CheckPopup((ComboBox)form.Controls.Find(name,true).Single());
          ((Button)form.Controls.Find("SceneLibrary",true).Single()).PerformClick();
          Check(!form.Controls.Find("ManagePreset",true).Single().Visible,"empty library hides preset actions");
          ((Button)form.Controls.Find("CreatePreset",true).Single()).PerformClick();
          var editor=(LayerEditor)form.Controls.Find("LayerEditor",true).Single();
          var picker=(ComboBox)editor.Controls.Find("WallpaperScene",true).Single();
          foreach(string name in new[]{"WallpaperScene","LayerMonitor","LayerScope","LayerSection","LayerObject","LayerCharacter","LayerPose","RingTint","LineTint","LineTrackTint","LineContourTint"})
            CheckPopup((ComboBox)editor.Controls.Find(name,true).Single());
          var ordered=picker.Items.Cast<Backdrop>().ToArray();
          var sort=(ComboBox)editor.Controls.Find("WallpaperSceneSort",true).Single();
          var selection=picker.SelectedItem;
          var originalPhase=editor.FixedScene;
          var language=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("ru-RU"),true);
          sort.SelectedIndex=2;
          Check(picker.Items.Cast<Backdrop>().SequenceEqual(ordered.OrderBy(b=>b.Photo).ThenBy(b=>b.Time).ThenBy(b=>b.Name,language)),
            "combined group, phase, name sort");
          sort.SelectedIndex=3;
          Check(picker.Items.Cast<Backdrop>().SequenceEqual(ordered.OrderBy(b=>b.Name,language)),"name sort across groups");
          Check(ReferenceEquals(picker.SelectedItem,selection)&&editor.FixedScene==originalPhase,"reordering retains selected scene");
          sort.SelectedIndex=0;
          Check(picker.Items.Cast<Backdrop>().SequenceEqual(ordered),"restore default grouped sorting");
          Check(ordered.SequenceEqual(Backdrop.All.OrderBy(b=>b.Photo).ThenBy(b=>b.Place).ThenBy(b=>b.Time)),"background order");
          Check(ordered.Single(b=>b.Original&&b.Time==Phase.Day).Name=="Лагерь Альдекальдо · День","camp label");
          foreach(var b in ordered)Check(((KotDropDown)picker).Thumbnail(b)!=null,"thumbnail "+b.Name);
#if !KOT_PUBLIC_RELEASE
          var cast=(ComboBox)editor.Controls.Find("LayerCharacter",true).Single();
          Check(cast.Items.Count==18&&cast.SelectedIndex==0,"original cat selected");
          cast.DroppedDown=true;
          Check(editor.HasOpenSelector,"escape closes character dropdown before leaving editor");
          cast.DroppedDown=false;
          cast.SelectedIndex=8;
          Check(editor.Draft.Desktop.Character==8&&editor.Draft.Lock.Character==0,"desktop character independent of lock screen");
          var pose=(ComboBox)editor.Controls.Find("LayerPose",true).Single();
          Check(pose.SelectedIndex==0&&pose.Items.Count==5,"automatic pose by default");
          Check(pose.Items.Cast<string>().SequenceEqual(new[]{"По времени суток","Поза 1","Поза 2","Поза 3","Поза 4"}),"numbered manual poses");
          cast.SelectedIndex=11;
          Check(!pose.Enabled&&Characters.FileName(11,"day")==Characters.FileName(11,"night"),"badges have no poses");
          cast.SelectedIndex=8;
          Check(pose.Enabled,"poses available again");
          picker.SelectedItem=Backdrop.All[(int)Phase.Dawn];
          pose.SelectedIndex=3;
          Check(editor.FixedScene==Phase.Dawn&&editor.Draft.Desktop.Pose==3&&editor.Draft.Lock.Pose==0,
            "dusk pose on dawn wallpaper, lock independent");
#endif
          picker.SelectedItem=ordered.FirstOrDefault(b=>b.Photo&&b.Time==Phase.Night&&b.Place==0)??Backdrop.All[(int)Phase.Night];
          editor.Draft.Desktop.CatOpacity=44;editor.Draft.Lock.CatOpacity=31;
          var save=(Button)editor.Controls.Find("SaveScene",true).Single();
          save.PerformClick();Check(!editor.IsDisposed,"empty name rejected");
          editor.PresetName.Text=" Мой город ";save.PerformClick();
          Check(editor.IsDisposed&&fake.Applies==0&&session.Config.Mode==Mode.Base,"save without applying");
          var managed=(ComboBox)form.Controls.Find("ManagePreset",true).Single();
          CheckPopup(managed);
          Check(managed.Visible&&managed.Items.Count==1&&managed.Text=="Мой город","only user presets in library");
          ((Button)form.Controls.Find("CloseLibrary",true).Single()).PerformClick();
          form.SelectPreview(Phase.Day);
          var single=(ComboBox)form.Controls.Find("SinglePreset",true).Single();
          single.SelectedIndex=4;
          Check(single.Text=="Мой город"&&form.PreviewPath==Looks.ImagePath(root,Phase.Night)&&fake.Applies==0,"manual preset preview");
          form.ApplySelectedLook();
          Check(fake.Applies==1&&fake.Last==Phase.Night&&session.Config.Layers.Lock.CatOpacity==31,"apply with lock layers");
          form.SelectPreview(Phase.Dusk);
          form.SelectSolarPreview(46.3,48.0);
          var day=(ComboBox)form.Controls.Find("SolarPresetDay",true).Single();
          day.SelectedIndex=4;
          Check(form.PreviewPath==Looks.ImagePath(root,Phase.Night),"day slot previews its assigned night");
          form.ApplySelectedLook();
          Check(session.Config.Scenes.Solar[0]==Looks.Pictures[0],"display label stays out of settings");
          Check(session.Config.Scenes.Solar[1]=="Мой город"&&session.Config.Scenes.Single=="Мой город","separate solar slots");
        }
        var reload=new Session(fake,root,data);
        Check(reload.Config.Mode==Mode.Dynamic&&reload.Choices().Length==5,"reload assignments");
        var layers=reload.Choices()[4].Layers;
#if !KOT_PUBLIC_RELEASE
        Check(layers.Desktop.Character==8&&layers.Lock.Character==0,"character survives save and restart");
        Check(layers.Desktop.Pose==3&&layers.Lock.Pose==0,"fixed pose survives scene change, save and restart");
#endif
        Check(layers.Desktop.Background==layers.Lock.Background&&
          (Backdrop.All.Length==4||layers.Desktop.Background=="photo-center-night.png"),"background survives save and restart");
        bool rejected=false;
        try{reload.SaveScene("мой город",Phase.Dawn,new WallpaperLayers(),false);}catch(ArgumentException){rejected=true;}
        Check(rejected,"duplicate rejected");
        var noon=new DateTimeOffset(2026,6,21,9,0,0,TimeSpan.Zero);
        reload.Tick(noon);
        Check(reload.Applied==Phase.Night&&reload.Config.Layers.Desktop.CatOpacity==44,"day mapped to custom night");
        int count=fake.Applies;
        reload.Tick(noon.AddHours(12));
        Check(reload.Applied==Phase.Night&&fake.Applies==count+1&&reload.Config.Layers.Desktop.CatOpacity==100,"same picture switches layers");
        using(var form=new MainForm(reload,root,false,true,()=>noon,data)){
          form.Opacity=0;form.Show();
          Func<string,Control> control=n=>form.Controls.Find(n,true).Single();
          Action<string> click=n=>((Button)control(n)).PerformClick();
          click("SceneLibrary");
          Check(control("ManagePreset").Text=="Мой город","library follows preview");
          control("RenameField").Text="Ночной город";click("RenamePreset");
          Check(control("SolarPresetDay").Text=="Ночной город"&&control("SinglePreset").Text=="Ночной город","rename both pickers");
          click("EditPreset");
          var editPicker=(ComboBox)control("WallpaperScene");
          Check(((Backdrop)editPicker.SelectedItem).FileName==(layers.Desktop.Background??"night.jpg"),"reopen by background, not list position");
          editPicker.SelectedItem=Backdrop.All[(int)Phase.Dusk];
          click("SaveScene");
          Check(control("ManagePreset").Text=="Ночной город"&&form.PreviewPath==Looks.ImagePath(root,Phase.Dusk),"edit replaces preset in preview");
          click("CloseLibrary");
          Check(fake.Applies==count+1,"library doesn't apply to Windows");
        }
        reload=new Session(fake,root,data);
        Check(reload.Config.Scenes.Solar[1]=="Ночной город"&&reload.Config.Scenes.Single=="Ночной город"&&
          reload.Choices()[4].Picture==Phase.Dusk&&reload.Choices()[4].Layers.Lock.CatOpacity==31,"library persists with assignments");
        reload.Tick(noon);
        var active=reload.Choices()[4];
        Check(ScenePlan.Key("a|b","c",null)!=ScenePlan.Key("a","b|c",null),"preset names with separators cannot collide");
        reload.Config.Layers.Desktop.Group["monitor-a"]=new LayerPosition{X=.4,Y=.6,Scale=84};
        reload.Config.Layers.Desktop.Group["monitor-b"]=new LayerPosition{X=.3,Y=.7,Scale=93};
        reload.Config.Layers.Desktop.Lettering["monitor-a"]=new LayerPosition{X=.8,Y=.3,Scale=51};
        var specific=active.Layers.Copy();
        specific.Desktop.Group["monitor-b"]=new LayerPosition{X=.2,Y=.8,Scale=91};
        var applied=specific.WithMissingPositions(reload.Config.Layers);
        Check(applied.Desktop.Group["monitor-a"].Scale==84&&applied.Desktop.Lettering["monitor-a"].X==.8,"missing monitor positions kept");
        Check(applied.Desktop.Group["monitor-b"].Scale==91&&!specific.Desktop.Group.ContainsKey("monitor-a"),"explicit monitor positions win without mutating preset");
        specific.Desktop.Set(false,"",new LayerPosition{X=.5,Scale=99});
        Check(specific.WithMissingPositions(reload.Config.Layers).Desktop.Group.Count==1,"explicit all-monitors position wins");
        if(Backdrop.All.Length>4){
          var independentlyStyled=new WallpaperLayers();
          independentlyStyled.Lock.Background=Backdrop.All.First(b=>b.Photo&&b.Time==Phase.Dawn).FileName;
          using(var editor=new LayerEditor(root,Phase.Dawn,true,independentlyStyled,new List<DisplayTarget>{new DisplayTarget(new Size(1920,1080))}))
            Check(editor.Draft.Lock.Background==independentlyStyled.Lock.Background,"opening constructor does not overwrite lock background");
        }
        count=fake.Applies;
        var edited=active.Layers.Copy();
        edited.Desktop.CatOpacity=47;edited.Lock.CatOpacity=35;
        active=reload.SaveScene(active.Name,Phase.Day,edited,false,active);
        Check(reload.NeedsChange(noon),"active edited picture is pending");
        reload.Tick(noon);
        Check(fake.Applies==count+1&&reload.Current(noon)==Phase.Day&&
          reload.Config.Layers.Desktop.CatOpacity==47&&reload.Config.Layers.Lock.CatOpacity==35,
          "active edit applies picture and both layers automatically");
        edited=active.Layers.Copy();edited.Desktop.CatOpacity=55;
        active=reload.SaveScene(active.Name,Phase.Day,edited,true,active);
        reload.Tick(noon);
        Check(fake.Applies==count+2&&reload.Config.Layers.Desktop.CatOpacity==55&&!reload.Config.ReduceMotion,
          "same-picture edit updates effects and layers");
        reload.Tick(noon);Check(fake.Applies==count+2,"unchanged template does not repaint");
        Check(reload.Config.Layers.Desktop.Group["monitor-a"].X==.4&&reload.Config.Layers.Desktop.Group["monitor-a"].Scale==84&&
          reload.Config.Layers.Desktop.Lettering["monitor-a"].Scale==51&&!active.Layers.Desktop.Group.ContainsKey("monitor-a"),
          "reapplying an edited template preserves the previous missing-monitor positions without changing the template");
        using(var form=new MainForm(reload,root,false,true,()=>noon,data)){
          form.Opacity=0;form.Show();
          Func<string,Control> control=n=>form.Controls.Find(n,true).Single();
          ((Button)control("SceneLibrary")).PerformClick();
          ((Button)control("EditPreset")).PerformClick();
          ((LayerEditor)control("LayerEditor")).Draft.Desktop.CatOpacity=63;
          ((Button)control("SaveScene")).PerformClick();
          Check(fake.Applies==count+3&&reload.Config.Layers.Desktop.CatOpacity==63,
            "saving an active template in the library immediately applies it");
        }
        reload.Select(Mode.Static,Phase.Day,true,46.3,48,noon);
        active=reload.Choices()[4];edited=active.Layers.Copy();edited.Lock.CatOpacity=51;
        count=fake.Applies;reload.SaveScene(active.Name,active.Picture,edited,true,active);
        reload.Tick(noon);
        Check(fake.Applies==count+1&&reload.Config.Layers.Lock.CatOpacity==51,
          "static active template also updates automatically");
        reload.Select(Mode.Dynamic,Phase.Night,true,46.3,48,noon);
        Reject(()=>reload.DeleteScene(reload.Choices()[0]),"protect base scene");
        reload.DeleteScene(reload.Choices()[4]);
        reload=new Session(fake,root,data);
        Check(reload.Choices().Length==4&&reload.Config.Scenes.Solar[1]==Looks.Pictures[1]&&
          reload.Config.Scenes.Single==Looks.Pictures[3],"delete reassigns both modes");
        reload.SaveScene("Пропажа",Phase.Night,new WallpaperLayers(),false);
        var lost=new ScenePlan();lost.Solar[1]="Пропажа";
        reload.Select(Mode.Dynamic,Phase.Night,true,46.3,48,noon,scenes:lost);
        File.Delete(Path.Combine(data,"scene-presets.json"));
        reload=new Session(fake,root,data);reload.Tick(noon);
        Check(reload.Applied==Phase.Day&&reload.Choices().Length==4,"lost template falls back to slot");
        var empty=new Session(fake,data,data);
        count=fake.Applies;empty.Tick(noon);
        Check(empty.Choices().Length==0&&fake.Applies==count,"no assets leaves desktop intact");
        string pack=Path.Combine("assets",Looks.ArtPack);
        foreach(string file in new[]{"dusk.jpg","background/dusk.jpg","shade/dusk.png","foreground/dusk.png","signature.png"}){
          var path=Path.Combine(data,pack,file);
          Directory.CreateDirectory(Path.GetDirectoryName(path));
          File.Copy(Path.Combine(root,pack,file),path);
        }
        empty.Tick(noon);
        Check(fake.Last==Phase.Dusk&&empty.Choices().Length==1,"missing art uses remaining intact scene");
        File.WriteAllText(Path.Combine(data,"scene-presets.json"),"{broken");
        var broken=new Session(fake,root,data);
        Reject(()=>broken.SaveScene("Test",Phase.Day,new WallpaperLayers(),false),"protect damaged preset file");
        Check(broken.Choices().Length==4&&File.ReadAllText(Path.Combine(data,"scene-presets.json"))=="{broken","builtins survive malformed file");
      }finally{Directory.Delete(data,true);}
    }
    [STAThread] static int Main(string[] args) {
      try{return Run(args);}
      catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
    static int Run(string[] args) {
      if(args.Length==2&&args[0]=="--characters"){
        WallpaperLayoutTests.CharacterSheet(args[1],Check);
        Console.WriteLine("Characters: "+checks+" checks passed.");return 0;
      }
      if(args.Length==2&&args[0]=="--backgrounds"){
        WallpaperLayoutTests.Backgrounds(args[1],Check);
        Console.WriteLine("Backgrounds: "+checks+" checks passed.");return 0;
      }
      if(args.Length==1&&args[0]=="--wallpaper-layout"){
        WallpaperLayoutTests.Run(Check);
        Console.WriteLine("Wallpaper layout: "+checks+" checks passed.");return 0;
      }
      if(args.Length==1&&args[0]=="--error-window"){
        var old=UiPalette.Current;
        try{
          foreach(var palette in UiPalette.All){
            UiPalette.Current=palette;
            bool checkedDialog=false;
            KotErrors.ShowCore(null,"LOOK_APPLY","Не удалось применить оформление",
              "Windows не переключила фон в режим «Фото». Рабочий стол показывает предыдущую сцену.",
              "Открой параметры фона Windows, выбери «Фото» и повтори применение оформления.",true,false,dialog=>{
                dialog.ShowInTaskbar=false;dialog.Opacity=0;
                dialog.Shown+=(sender,eventArgs)=>dialog.BeginInvoke(new Action(()=>{
                  var controls=dialog.Controls[0];
                  checkedDialog=dialog.ClientSize.Width>=420&&dialog.ClientSize.Height>=155&&
                    controls.Controls.Cast<Control>().Any(c=>c.Text=="Код: LOOK_APPLY")&&
                    controls.Controls.Cast<Control>().OfType<FlowLayoutPanel>().Any(c=>c.Controls.Cast<Control>().Any(b=>b.Text=="Параметры фона"));
                  dialog.Close();
                }));
              });
            Check(checkedDialog,"error dialog layout for "+palette.Key);
          }
        }finally{UiPalette.Current=old;}
        Console.WriteLine("Error dialog checks: "+checks);return 0;
      }
      if(args.Length==1&&args[0]=="--restart-wait-fixture"){System.Threading.Thread.Sleep(850);return 0;}
      if(args.Length==1&&args[0]=="--uninstall-test"){
        CheckUninstall();Console.WriteLine("Uninstall: {0} checks passed.",checks);return 0;
      }
      if(args.Length==3&&args[0]=="--updates-worker")
        return UpdateInstall.RunHelper(Int32.Parse(args[1]),args[2]);
      if(args.Length==1&&args[0]=="--updates"){
        UpdateTests.Run(Check);Console.WriteLine("Updates: {0} checks passed.",checks);return 0;
      }
      if(args.Length==2&&args[0]=="--validate-update-manifest"){
        UpdateTests.ValidatePackageManifest(args[1]);return 0;
      }
      if(args.Length==1&&args[0]=="--updates-live"){
        var result=Updates.Check(AppDomain.CurrentDomain.BaseDirectory,ReleaseInfo.Version);
        Console.WriteLine(result==null?"GitHub check: no newer stable release.":"GitHub check: "+result.Tag);return 0;
      }
      if(args.Length==3&&args[0]=="--window-state"){
        using(var process=System.Diagnostics.Process.GetProcessById(Int32.Parse(args[1]))){
          var handle=process.MainWindowHandle;
          bool expected=args[2]=="minimized";
          Check(handle!=IntPtr.Zero&&IsWindowVisible(handle),"installed app retains a visible top-level shell window");
          Check(GetWindow(handle,4)==IntPtr.Zero&&(GetWindowLong(handle,-20)&0x40000)!=0,"installed shell window has its own taskbar entry");
          Check(IsIconic(handle)==expected,"installed window has expected state "+args[2]);
          Console.WriteLine("Installed PID {0}: hwnd {1}, {2}.",process.Id,handle,args[2]);
        }
        return 0;
      }
      if(args.Length==2&&args[0]=="--lock-solar-cycle"){
        string lockTestRoot=Path.GetFullPath(args[1]);
        string original=LockScreenSync.ReadImage();
        if(String.IsNullOrEmpty(original)||!File.Exists(original))throw new IOException("No restorable current lock image.");
        var noon=new DateTimeOffset(2026,12,12,12,0,0,TimeSpan.FromHours(4));
        try{
          using(var sync=new LockScreenSync()){
            foreach(Phase testPhase in new[]{Phase.Dawn,Phase.Day,Phase.Dusk,Phase.Night}){
              DateTimeOffset sample=noon.AddHours(-12);
              for(int i=0;i<288&&Sun.At(sample,53.1959,50.1002)!=testPhase;i++)sample=sample.AddMinutes(5);
              Phase requested=Sun.At(sample,53.1959,50.1002);
              Check(requested==testPhase,"solar phase found "+testPhase);
              string image=LockScreenSync.ImagePath(lockTestRoot,requested);
              Check(!String.Equals(image,Looks.ApplyImagePath(lockTestRoot,requested),StringComparison.OrdinalIgnoreCase),"lock image is separate from desktop "+requested);
              using(var frame=Image.FromFile(image))Check(frame.Width==2560&&frame.Height==1440,"lock artwork dimensions "+requested);
              var watch=System.Diagnostics.Stopwatch.StartNew();
              do{
                sync.Observe(Mode.Dynamic,requested,lockTestRoot);
                if(String.Equals(LockScreenSync.ReadImage(),image,StringComparison.OrdinalIgnoreCase))break;
                System.Threading.Thread.Sleep(50);
              }while(watch.ElapsedMilliseconds<15000);
              Check(String.Equals(LockScreenSync.ReadImage(),image,StringComparison.OrdinalIgnoreCase),"Windows lock screen "+requested);
              Console.WriteLine("Verified "+requested);
            }
            string duskLockImage=LockScreenSync.ImagePath(lockTestRoot,Phase.Dusk);
            sync.ObserveStaticStartup(lockTestRoot,Looks.ApplyImagePath(lockTestRoot,Phase.Dusk));
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<15000&&!String.Equals(LockScreenSync.ReadImage(),duskLockImage,StringComparison.OrdinalIgnoreCase)){
              System.Threading.Thread.Sleep(50);sync.Poll();
            }
            Check(String.Equals(LockScreenSync.ReadImage(),duskLockImage,StringComparison.OrdinalIgnoreCase),"static wallpaper also uses matching lock artwork");
            sync.Observe(Mode.Base,Phase.Day,lockTestRoot);
            System.Threading.Thread.Sleep(250);sync.Poll();
            Check(String.Equals(LockScreenSync.ReadImage(),duskLockImage,StringComparison.OrdinalIgnoreCase),"base does not change the lock screen");
          }
        }finally{
          using(var timeout=new System.Threading.CancellationTokenSource(12000))
            LockScreenSync.SetImage(original,timeout.Token).GetAwaiter().GetResult();
          Check(String.Equals(LockScreenSync.ReadImage(),original,StringComparison.OrdinalIgnoreCase),"original lock screen restored");
        }
        Console.WriteLine("Native lock-screen solar sync passed: "+checks);
        return 0;
      }
      if(args.Length==2&&args[0]=="--desktop-only-native"){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string folder=Path.GetFullPath(args[1]);
        string root=Path.Combine(Path.GetTempPath(),"KOT-desktop-tests-"+Guid.NewGuid().ToString("N"));
        var native=new WindowsLook();var before=native.Capture();
        try {
          var session=new Session(native,folder,root);
          var now=new DateTimeOffset(2026,12,12,12,0,0,TimeSpan.FromHours(4));
          using(var form=new MainForm(session,folder,true,false,()=>now)) {
            form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
            foreach(Phase phase in Enum.GetValues(typeof(Phase))) {
              form.SelectPreview(phase);form.ApplySelectedLook();
              var until=System.Diagnostics.Stopwatch.StartNew();
              while(until.ElapsedMilliseconds<500&&!form.DesktopFrameActive){Application.DoEvents();System.Threading.Thread.Sleep(15);}
              Check(session.Applied==phase,"form applied "+phase);
              Check(WallpaperLayout.Matches(WindowsLook.ReadDesktop().Path,Looks.ApplyImagePath(folder,phase)),"native wallpaper "+phase);
              Check(SameRegistry(before,native.Capture()),"untouched shell values "+phase);
              Check(!form.ShellStartShown&&!form.ShellTaskbarShown,"no shell decoration overlays "+phase);
              Check(form.TransitionShown,"loading appears for manual wallpaper changes "+phase);
              var loading=System.Diagnostics.Stopwatch.StartNew();
              while(loading.ElapsedMilliseconds<6000&&form.TransitionShown){
                Application.DoEvents();System.Threading.Thread.Sleep(20);
              }
              Check(!form.TransitionShown,"loading clears automatically "+phase);
              var painted=form.DesktopPaintedFrames;
              var liveWait=System.Diagnostics.Stopwatch.StartNew();
              while(liveWait.ElapsedMilliseconds<2500&&form.DesktopPaintedFrames<=painted){
                Application.DoEvents();System.Threading.Thread.Sleep(20);
              }
              Check(form.DesktopFrameActive&&form.DesktopPaintedFrames>painted,"animating desktop "+phase);
            }
            form.ExitKOT();
          }
          session.Select(Mode.Dynamic,Phase.Day,true,53.1959,50.1002,now,true);
          var first=session.Applied;
          session.Tick(now.AddHours(12));
          Check(first!=session.Applied&&session.Applied==Phase.Night,"dynamic mode changes wallpaper only");
          Check(SameRegistry(before,native.Capture()),"dynamic leaves system theme alone");
          session.Select(Mode.Base,Phase.Dawn,true,53.1959,50.1002,now);
          Check(SameLook(before,native.Capture()),"base restores exact wall state without touching theme");
        } finally {
          native.Restore(before);
          Check(SameLook(before,native.Capture()),"user state preserved");
        }
        Console.WriteLine("Desktop-only native: "+checks+" checks passed.");
        return 0;
      }
      if(args.Length==2&&args[0]=="--shell-phase-cycle"){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string folder=Path.GetFullPath(args[1]);
        string root=Path.Combine(Path.GetTempPath(),"KOT-shell-cycle-"+Guid.NewGuid().ToString("N"));
        var native=new WindowsLook();
        var before=native.Capture();
        try{
          var manager=new Session(native,folder,root);
          using(var form=new MainForm(manager,folder,true)){
            form.ShowInTaskbar=false;form.Opacity=0;
            form.Show();Application.DoEvents();
            foreach(Phase phase in new[]{Phase.Dusk,Phase.Day,Phase.Dusk}){
              form.SelectPreview(phase);
              form.ApplySelectedLook();
              Check(form.TransitionShown&&form.ShellReadyUnderCover,"both native decorations beneath loader in "+phase+": "+form.RevealStatus());
              var t=System.Diagnostics.Stopwatch.StartNew();
              while(t.ElapsedMilliseconds<6500){
                Application.DoEvents();
                if(!form.TransitionShown&&form.ShellStartShown&&form.ShellTaskbarShown)break;
                System.Threading.Thread.Sleep(14);
              }
              Check(manager.Applied==phase&&manager.Config.Mode==Mode.Static,"native phase "+phase);
              Check(form.ShellStartShown&&form.ShellTaskbarShown,"native Start button and taskbar still skinned in "+phase);
              Check(WallpaperLayout.Matches(WindowsLook.ReadDesktop().Path,Looks.ApplyImagePath(folder,phase)),"Windows shows the expected phase");
              var stable=System.Diagnostics.Stopwatch.StartNew();
              int frames=0;
              while(stable.ElapsedMilliseconds<700){
                Application.DoEvents();
                Check(form.ShellStartShown&&form.ShellTaskbarShown,"decor stays ready after reveal "+phase);
                frames++;System.Threading.Thread.Sleep(33);
              }
              Console.WriteLine("Native {0}: both layers ready before reveal and held for {1} sampled frames.",phase,frames);
            }
            form.ExitKOT();
          }
        }finally{
          using(var curtain=BlackCurtain.Begin(4500,210,0)){
            native.Restore(before);
            Check(SameLook(before,native.Capture()),"user wallpaper and colors returned exactly");
          }
        }
        Console.WriteLine("Native shell phase cycle: "+checks+" checks; original user settings restored.");
        return 0;
      }
      if(args.Length==1&&args[0]=="--taskbar-probe"){Console.WriteLine(TaskbarSkin.Probe());return 0;}
      if(args.Length==1&&args[0]=="--taskbar-live"){
        using(var panel=new TaskbarSkin(null)){
          panel.SetEnabled(true);
          for(int i=0;i<9;i++){Application.DoEvents();System.Threading.Thread.Sleep(28);}
          Check(panel.Shown,"overlay above real native taskbar");
          Console.WriteLine(TaskbarSkin.Probe()+"; visible skin="+panel.Shown);
          panel.SetEnabled(false);
          Check(!panel.Shown,"disable restores unchanged native taskbar");
        }
        return 0;
      }
      if(args.Length==2&&args[0]=="--taskbar-art"){
        var dims=new Size(840,74);
        using(var image=new Bitmap(dims.Width,dims.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
          using(var g=Graphics.FromImage(image)){
            TaskbarArt.PaintPanel(g,new Rectangle(Point.Empty,dims));
            TaskbarArt.PaintButton(g,new Rectangle(48,4,74,65),true,false,false);
            TaskbarArt.PaintButton(g,new Rectangle(160,4,74,65),false,true,true);
            TaskbarArt.PaintButton(g,new Rectangle(272,4,74,65),false,false,true);
          }
          Check(image.GetPixel(85,37).ToArgb()!=image.GetPixel(197,37).ToArgb(),"active and hover fills differ");
          using(var baseline=new Bitmap(dims.Width,dims.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(baseline))TaskbarArt.PaintPanel(g,new Rectangle(Point.Empty,dims));
            Check(image.GetPixel(309,37).ToArgb()==baseline.GetPixel(309,37).ToArgb(),"running only leaves icon area the same");
          }
          Check(image.GetPixel(420,37).A<100,"native content remains visible");
          using(var result=new Bitmap(dims.Width,dims.Height))
          using(var g=Graphics.FromImage(result)){
            g.Clear(Color.FromArgb(32,20,43));g.DrawImageUnscaled(image,0,0);
            using(var font=new Font("Segoe UI",13,FontStyle.Bold)){
              g.DrawString("Навели",font,Brushes.White,57,26);
              g.DrawString("Активно",font,Brushes.White,166,26);
              g.DrawString("Открыто",font,Brushes.White,276,26);
            }
            result.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
          }
        }
        Console.WriteLine("Chamfered taskbar state artwork: "+checks+" checks passed.");return 0;
      }
      if(args.Length==1&&args[0]=="--shell-decor-probe"){Console.WriteLine(ShellDecor.Probe());return 0;}
      if(args.Length==2&&args[0]=="--shell-decor-art"){
        using(var image=new Bitmap(840,480,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
          using(var g=Graphics.FromImage(image)){
            ShellDecorArt.PaintItem(g,new Rectangle(32,50,337,67),false);
            ShellDecorArt.PaintItem(g,new Rectangle(32,161,337,67),true);
            ShellDecorArt.PaintPopup(g,new Rectangle(430,41,340,381),new Rectangle(436,160,320,39));
          }
          Check(image.GetPixel(200,80).A>0&&image.GetPixel(200,80).A<80,"hover tint preserves native text");
          Check(image.GetPixel(200,190).A>image.GetPixel(200,80).A,"selected style differs from hover");
          Check(image.GetPixel(530,178).A>image.GetPixel(530,90).A,"menu item receives stronger tint");
          Check(image.GetPixel(10,50).A==0&&image.GetPixel(790,150).A==0,"overlay keeps pixels outside native bounds transparent");
          using(var composed=new Bitmap(840,480))
          using(var g=Graphics.FromImage(composed))
          using(var cell=new SolidBrush(Color.FromArgb(31,26,45))){
            g.Clear(Color.FromArgb(12,12,21));
            g.FillRectangle(cell,new Rectangle(32,50,337,67));g.FillRectangle(cell,new Rectangle(32,161,337,67));
            g.FillRectangle(cell,new Rectangle(430,41,340,381));
            g.DrawImageUnscaled(image,0,0);
            using(var font=new Font("Segoe UI",16,FontStyle.Regular)){
              g.DrawString("Наведение на объект",font,Brushes.White,56,68);
              g.DrawString("Выбранный объект",font,Brushes.White,56,179);
              g.DrawString("Штатное меню Windows",font,Brushes.White,451,72);
              g.DrawString("Открыть",font,Brushes.White,454,165);
              g.DrawString("Другие действия",font,Brushes.White,454,236);
            }
            composed.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
          }
        }
        Console.WriteLine("Hover, selection and context appearance: "+checks+" checks passed.");
        return 0;
      }
      if(args.Length==1&&args[0]=="--start-probe"){Console.WriteLine(StartSkin.Probe());return 0;}
      if(args.Length==1&&args[0]=="--start-layer-smoke"){
        using(var anchor=new StartSkin.OwnerAnchor())
        using(var layer=new StartSkin.Layer(anchor.Handle)){
          var r=new Rectangle(-9000,-9000,58,44);
          Check(layer.Update(r,1,g=>StartSkinArt.PaintButton(g,new Rectangle(Point.Empty,r.Size),false,false)),"premultiplied layered icon uploads");
          Check(GetWindow(layer.Handle,4)==anchor.Handle&&!IsWindowVisible(anchor.Handle),"ornament cannot be mistaken for the app main window");
          ShowWindow(layer.Handle,0);
          Check(!layer.Shown,"system can hide a decorative window outside KOT");
          Check(layer.Update(r,1,g=>StartSkinArt.PaintButton(g,new Rectangle(Point.Empty,r.Size),false,false))&&layer.Shown,
            "same geometry and state still restore a system-hidden overlay");
          int ex=GetWindowLong(layer.Handle,-20);
          Check((ex&0x080800a0)==0x080800a0,"layer stays nonactivating, click-through and out of taskbar");
          layer.Hide();
          Check(!layer.Shown,"overlay clears without touching native controls");
        }
        Console.WriteLine("Start skin per-pixel transparency and lifecycle: "+checks+" checks passed.");
        Console.WriteLine(StartSkin.Probe());return 0;
      }
      if(args.Length==1&&args[0]=="--start-live"){
        using(var skin=new StartSkin()){
          skin.SetEnabled(true);
          for(int i=0;i<7;i++){Application.DoEvents();System.Threading.Thread.Sleep(24);}
          Check(skin.ButtonShown,"native button was located and skin displayed");
          Console.WriteLine(StartSkin.Probe()+"; decorated button visible: "+skin.ButtonShown);
          skin.SetEnabled(false);
          Check(!skin.ButtonShown,"stock Start button was restored");
        }
        return 0;
      }
      if(args.Length==2&&args[0]=="--loading-preview"){
        var dims=new Size(1280,720);
        using(var scene=new LoadingScene(dims))
        using(var before=new Bitmap(dims.Width,dims.Height))
        using(var after=new Bitmap(dims.Width,dims.Height)){
          using(var g=Graphics.FromImage(before))scene.Paint(g,.16);
          using(var g=Graphics.FromImage(after))scene.Paint(g,.74);
          int changed=0;
          for(int y=0;y<dims.Height;y+=2)for(int x=0;x<dims.Width;x+=2)
            if(before.GetPixel(x,y)!=after.GetPixel(x,y)){
              Check(scene.BarArea.Contains(x,y),"animated changes stay inside progress track");
              changed++;
            }
          Check(changed>100,"progress draws visibly different stages");
          Check(after.GetPixel(12,12).GetBrightness()<.15f,"screen background stays dark");
          after.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
        }
        Check(BlackCurtain.ProgressFor(74,4000,2450)<1,"unfinished native step never fills progress");
        Check(BlackCurtain.ProgressFor(100,2300,2450)==1,"finished stage can fill progress");
        Check(BlackCurtain.RevealDeadline(200,40,2450,200,4500,true)==2490,"minimum duration uses first painted frame");
        Check(BlackCurtain.RevealDeadline(400,40,2450,200,4500,false)==600,"failed transition is not held artificially");
        Check(BlackCurtain.RevealDeadline(4450,40,2450,200,4500,true)==4500,"curtain still has bounded timeout");
        Console.WriteLine("Loading look, stable background, milestones and duration verified.");return 0;
      }
      if(args.Length==1&&args[0]=="--loading-live"){
        var time=System.Diagnostics.Stopwatch.StartNew();
        var curtain=BlackCurtain.Begin(4500,200,2450);
        using(curtain){
          Check(curtain.IsCovering,"real loading overlay painted");
          curtain.Report(40);curtain.Report(80);curtain.Complete();
        }
        while(curtain.IsCovering&&time.ElapsedMilliseconds<4800)System.Threading.Thread.Sleep(20);
        Check(!curtain.IsCovering&&time.ElapsedMilliseconds>=2350&&time.ElapsedMilliseconds<=3200,"normal screen clears after around 2.5 seconds");
        Console.WriteLine("Visible loading screen completed after "+time.ElapsedMilliseconds+" ms, no theme change.");return 0;
      }
      if(args.Length==1&&args[0]=="--curtain-smoke"){
        BlackCurtain curtain=BlackCurtain.Begin(1500,220);
        using(curtain)Check(curtain.IsCovering,"opaque nonactivating transition shown");
        var time=System.Diagnostics.Stopwatch.StartNew();
        while(curtain.IsCovering&&time.ElapsedMilliseconds<1700)System.Threading.Thread.Sleep(20);
        Check(!curtain.IsCovering,"black transition automatically cleared");
        Console.WriteLine("Live black curtain shown and cleared without changing wallpaper.");return 0;
      }
      if(args.Length==2&&args[0]=="--restore-native-roundtrip"){
        var windows=new WindowsLook();
        var snapshot=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Original>(File.ReadAllText(args[1]));
        var original=windows.Capture();
        bool restored=false;
        using(var curtain=BlackCurtain.Begin(4500,220)){
          Check(curtain.IsCovering,"curtain must be visible before native test");
          try{
            windows.Restore(snapshot);
            Check(SameLook(snapshot,windows.Capture()),"Windows reports original wallpaper and saved native colors");
            restored=true;
          }finally{
            windows.Restore(original);
            Check(SameLook(original,windows.Capture()),"active wallpaper and native colors returned exactly");
          }
        }
        Console.WriteLine("Native base return and round trip verified: "+restored);
        return 0;
      }
      if(args.Length==1&&args[0]=="--scene-selection"){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        CheckSceneSelection();
        Console.WriteLine("Scene selection: "+checks+" checks passed.");
        return 0;
      }
      if(args.Length==1&&(args[0]=="--settings-layout"||args[0]=="--settings-layout-supported")){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        SettingsLayoutTests.Run(Check,args[0]=="--settings-layout");
        CheckSceneSelection();
        Console.WriteLine("Settings layout: "+checks+" checks passed.");
        return 0;
      }
      if(args.Length==1&&args[0]=="--active-art-pack"){
        string artRoot=AppDomain.CurrentDomain.BaseDirectory;
        var path=WindowsLook.ReadDesktop().Path;
        var current=false;
        foreach(Phase phase in Enum.GetValues(typeof(Phase)))
          if(WallpaperLayout.Matches(path,Looks.ApplyImagePath(artRoot,phase))||
             String.Equals(path,Looks.ImagePath(artRoot,phase),StringComparison.OrdinalIgnoreCase)){
            Console.WriteLine("Active KOT wallpaper: "+Looks.ArtPack+" / "+phase);current=true;break;
          }
        if(!current)Console.WriteLine(Looks.RefreshPath(artRoot,path)==null?"Active wallpaper is not managed by this update.":"Active wallpaper is on an older KOT pack.");
        return 0;
      }
      if(args.Length==1&&args[0]=="--refresh-map"){
        string artRoot=AppDomain.CurrentDomain.BaseDirectory;
        foreach(Phase phase in Enum.GetValues(typeof(Phase))){
          string raw=Path.Combine(artRoot,"assets","neon-v8",Looks.Files[(int)phase]);
          string baked=Path.Combine(Path.GetDirectoryName(raw),"static",Path.ChangeExtension(Path.GetFileName(raw),".png"));
          string updated=Looks.ApplyImagePath(artRoot,phase);
          Check(File.Exists(updated),"current asset exists "+updated);
          Check(Looks.RefreshPath(artRoot,raw)==updated,"raw "+raw+" maps to "+Looks.RefreshPath(artRoot,raw)+" rather than "+updated);
          Check(Looks.RefreshPath(artRoot,baked)==updated,"baked "+baked+" maps to "+Looks.RefreshPath(artRoot,baked)+" rather than "+updated);
          Check(Looks.RefreshPath(artRoot,updated)==null,"current art is not touched twice");
          Check(Looks.RefreshPath(artRoot,Path.Combine(artRoot,"personal",Looks.Files[(int)phase]))==null,"personal art left alone");
        }
        Console.WriteLine("Wallpaper refresh mapping: "+checks+" cases passed.");return 0;
      }
      if(args.Length>0 && args[0]=="--probe"){
        try{
          var a=new WindowsLook().Capture();
          Console.WriteLine("Read-only: {0} monitor(s), display enabled={1}, source file(s) available, {2} preferences snapshottable.",a.Monitors.Count,a.Enabled,a.Registry.Count);return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
      }
      if(args.Length>0&&args[0]=="--make-static"){
        string folder=AppDomain.CurrentDomain.BaseDirectory;
        foreach(Phase p in Enum.GetValues(typeof(Phase))){
          string file=Looks.ImagePath(folder,p);
          string target=Path.Combine(Path.GetDirectoryName(file),"static",Path.ChangeExtension(Path.GetFileName(file),".png"));
          Directory.CreateDirectory(Path.GetDirectoryName(target));
          using(var art=WallpaperArt.Open(file))
          using(var frame=new Bitmap(art.Size.Width,art.Size.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
          using(var canvas=new WallpaperFrame(art,frame.Size,Color.Black)){
            if(art.Foreground==null)throw new Exception("Missing layers: "+p);
            using(var g=Graphics.FromImage(frame))canvas.Paint(g,p,0,true,false);
            frame.Save(target,System.Drawing.Imaging.ImageFormat.Png);
          }
          Console.WriteLine("Static ring rendered: "+p);
        }
        return 0;
      }
      if(args.Length==2&&args[0]=="--motion-sheet"){
        string folder=AppDomain.CurrentDomain.BaseDirectory;
        var dims=new Size(680,382);
        using(var grid=new Bitmap(dims.Width*2,dims.Height*2))
        using(var g=Graphics.FromImage(grid)){
          for(int i=0;i<4;i++){
            Phase phase=(Phase)i;
            using(var art=WallpaperArt.Open(Looks.ImagePath(folder,phase)))
            using(var preview=new Bitmap(dims.Width,dims.Height))
            using(var pg=Graphics.FromImage(preview))
            using(var frame=new WallpaperFrame(art,preview.Size,Color.Black)){
              Check(art.Foreground!=null && art.Size==new Size(2560,1440),"layers for "+phase);
              Check(art.UsesV7Motion&&(phase==Phase.Day?art.PaintedStars.Length==0:art.PaintedStars.Length>0),"scene-specific painted stars "+phase);
              frame.Paint(pg,phase,2.6+i*.45,true,true);
              g.DrawImageUnscaled(preview,(i%2)*dims.Width,(i/2)*dims.Height);
            }
          }
          grid.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
        }
        using(var art=WallpaperArt.Open(Looks.ImagePath(folder,Phase.Day)))
        using(var screen=new Bitmap(art.Size.Width,art.Size.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(screen))
        using(var frame=new WallpaperFrame(art,screen.Size,Color.Black)){
          for(int i=0;i<6;i++)frame.Paint(g,Phase.Day,i*.016,true,true);
          var watch=System.Diagnostics.Stopwatch.StartNew();
          for(int i=0;i<90;i++)frame.Paint(g,Phase.Day,i*.016,true,true);
          g.Flush();
          Console.WriteLine("Rendered layered wallpaper: "+(watch.Elapsed.TotalMilliseconds/90).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms/frame at "+screen.Width+"x"+screen.Height);
        }
        return 0;
      }
      if(args.Length>0&&args[0]=="--interior-smoke"){
        var center=new Point(1280,720);
        foreach(Phase phase in Enum.GetValues(typeof(Phase))){
          using(var art=WallpaperArt.Open(Looks.ImagePath(AppDomain.CurrentDomain.BaseDirectory,phase)))
          using(var first=new Bitmap(2560,1440))
          using(var second=new Bitmap(2560,1440))
          using(var frame=new WallpaperFrame(art,first.Size,Color.Black)){
            Check(art.Foreground!=null&&art.Size==first.Size,"layers "+phase);
            using(var g=Graphics.FromImage(first))frame.Paint(g,phase,0,false,true);
            using(var g=Graphics.FromImage(second))frame.Paint(g,phase,4.6,false,true);
            int backgroundChanged=0,opaqueUnchanged=0;
            for(int y=center.Y-330;y<=center.Y+330;y+=7)
              for(int x=center.X-330;x<=center.X+330;x+=7){
                int dx=x-center.X,dy=y-center.Y;
                if(dx*dx+dy*dy>365*365)continue;
                int alpha=art.Foreground.GetPixel(x,y).A;
                bool differs=first.GetPixel(x,y)!=second.GetPixel(x,y);
                if(alpha==0&&differs)backgroundChanged++;
                if(alpha==255&&!differs)opaqueUnchanged++;
                Check(alpha!=255||!differs,"interior lights must not overdraw opaque foreground "+phase);
              }
            Check(backgroundChanged>15&&opaqueUnchanged>400,"animated backing with stationary mascot "+phase);
            Console.WriteLine("{0}: {1} backdrop samples changed, {2} opaque mascot samples unchanged.",phase,backgroundChanged,opaqueUnchanged);
          }
        }
        return 0;
      }
      if(args.Length==2&&args[0]=="--signal-test"){
        using(var ev=System.Threading.EventWaitHandle.OpenExisting(args[1]))ev.Set();
        return 0;
      }
      if(args.Length>0&&args[0]=="--reopen-smoke"){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string root=Path.Combine(Path.GetTempPath(),"KOT-reopen-"+Guid.NewGuid().ToString("N"));
        string eventName=@"Local\KOT.Windows.Test."+Guid.NewGuid().ToString("N");
        try{
          string folder=AppDomain.CurrentDomain.BaseDirectory;
          var reopenFake=new Fake();
          var manager=new Session(reopenFake,folder,root);
          manager.Select(Mode.Static,Phase.Night,false,0,0,DateTimeOffset.Now,false);
          using(var form=new MainForm(manager,folder,true,false))
          using(var ev=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,eventName))
          using(var listen=new ReopenWindowSignal(ev,form)){
            form.Opacity=0;
            form.Show();Application.DoEvents();
            var firstHandle=form.Handle;
            Check(form.Visible&&IsWindowVisible(firstHandle)&&IsIconic(firstHandle),"night background starts minimized, not hidden");
            Check(form.ShowInTaskbar&&GetWindow(firstHandle,4)==IntPtr.Zero,"main form is an independent taskbar window");
            int style=GetWindowLong(firstHandle,-20);
            Check((style&0x40000)!=0&&(style&0x80)==0,"Windows app window eligible for taskbar and Alt+Tab");
            SendMessage(firstHandle,0x112,new IntPtr(0xf120),IntPtr.Zero);Application.DoEvents();
            Check(form.Visible&&!IsIconic(firstHandle),"native Windows restore");
            SendMessage(firstHandle,0x112,new IntPtr(0xf060),IntPtr.Zero);Application.DoEvents();
            Check(!form.Visible&&!IsWindowVisible(firstHandle)&&form.Handle==firstHandle&&!form.IsDisposed,"closing hides the native window without exiting");
            var tray=(NotifyIcon)typeof(MainForm).GetField("tray",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(form);
            Check(tray.Visible,"tray icon remains available after closing");
            tray.ContextMenuStrip.Items[0].PerformClick();Application.DoEvents();
            Check(form.Visible&&IsWindowVisible(firstHandle)&&!IsIconic(firstHandle)&&form.ShowInTaskbar,"tray opens the same taskbar window");
            for(int cycle=0;cycle<3;cycle++){
              SendMessage(form.Handle,0x112,new IntPtr(0xf060),IntPtr.Zero);Application.DoEvents();
              Check(!IsWindowVisible(form.Handle),"close hides the window again before shortcut reopen "+cycle);
              if(cycle==1)form.WindowState=FormWindowState.Minimized;
              if(cycle==2){
                form.WindowState=FormWindowState.Normal;
                form.FormBorderStyle=FormBorderStyle.FixedDialog;
                form.Location=new Point(-20000,-20000);
              }
              using(var secondary=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,"--signal-test "+eventName){CreateNoWindow=true,UseShellExecute=false})){
                if(!secondary.WaitForExit(3000)||secondary.ExitCode!=0)throw new Exception("Second instance did not signal.");
              }
              var sw=System.Diagnostics.Stopwatch.StartNew();
              while((!form.Visible||form.WindowState==FormWindowState.Minimized)&&sw.ElapsedMilliseconds<3000){
                Application.DoEvents();System.Threading.Thread.Sleep(10);
              }
              Check(form.Visible&&form.WindowState!=FormWindowState.Minimized,"reopen night form "+cycle);
              Check(Array.Exists(Screen.AllScreens,screen=>screen.WorkingArea.IntersectsWith(form.Bounds)),"night window on a connected screen "+cycle);
            }
            Check(reopenFake.Applies==1,"show request does not reapply wallpaper");
            form.ExitKOT();
          }
          Console.WriteLine("Single-instance reopen: "+checks+" checks passed without changing Windows.");return 0;
        }finally{Directory.Delete(root,true);}
      }
      if(args.Length>0&&args[0]=="--worker-restore-smoke"){
        Application.EnableVisualStyles();
        string folder=AppDomain.CurrentDomain.BaseDirectory;
        string root=Path.Combine(Path.GetTempPath(),"KOT-worker-restore-"+Guid.NewGuid().ToString("N"));
        using(var worker=new WallpaperWorker())
        using(var form=new MainForm(new Session(new Fake(),folder,root),folder,true,true)){
          form.Opacity=0;
          form.Show();
          Application.DoEvents();
          var handle=form.Handle;
          string art=Looks.ImagePath(folder,Phase.Night);
          worker.Start(art,Phase.Night,false);
          var watch=System.Diagnostics.Stopwatch.StartNew();
          while(!worker.Active&&watch.ElapsedMilliseconds<6500){Application.DoEvents();System.Threading.Thread.Sleep(10);}
          Check(worker.Active&&worker.ActivePath==art,"dedicated thread created hidden night wallpaper");
          for(int i=0;i<5;i++){
            form.WindowState=FormWindowState.Minimized;
            Application.DoEvents();
            Check(IsIconic(handle),"settings window minimized with wallpaper worker");
            var shell=System.Threading.Tasks.Task.Factory.StartNew(()=>SendMessage(handle,0x112,new IntPtr(0xf120),IntPtr.Zero));
            watch.Restart();
            while(!shell.IsCompleted&&watch.ElapsedMilliseconds<2000){Application.DoEvents();System.Threading.Thread.Sleep(4);}
            Check(shell.IsCompleted&&IsWindowVisible(handle)&&!IsIconic(handle),"settings restore with live night layer and separate sender");
            Check(worker.Active&&form.Handle==handle,"desktop overlay and form retain native handles");
          }
          worker.Stop();
          Check(!worker.Active,"worker publishes stop");
          form.ExitKOT();
        }
        Console.WriteLine("Parallel night wallpaper and settings restore: "+checks+" checks passed, wallpaper not applied.");
        return 0;
      }
      if(args.Length>0&&args[0]=="--focus-cues"){
        Application.EnableVisualStyles();
        using(var form=new Form{ShowInTaskbar=false,Opacity=0})
        using(var list=new ListView{Dock=DockStyle.Fill,View=View.Details,HideSelection=false}){
          list.Columns.Add("File",200);
          list.Items.Add(new ListViewItem("demo.txt"));
          form.Controls.Add(list);form.Show();list.Focus();Application.DoEvents();
          var hwnd=list.Handle;
          list.Items[0].Focused=true;
          list.Items[0].Selected=false;
          SendMessage(hwnd,0x128,new IntPtr(0x10002),IntPtr.Zero);
          Check((SendMessage(hwnd,0x129,IntPtr.Zero,IntPtr.Zero).ToInt64()&1)==0,"keyboard focus initially visible");
          using(var shown=new Bitmap(list.Width,list.Height))
          using(var hidden=new Bitmap(list.Width,list.Height)){
          list.DrawToBitmap(shown,list.ClientRectangle);
          Check(ExplorerFocus.SuppressCue(hwnd),"request to remove mouse focus cue");
          Application.DoEvents();
          Check((SendMessage(hwnd,0x129,IntPtr.Zero,IntPtr.Zero).ToInt64()&1)!=0,"native list view received hidden cue");
          list.Invalidate();list.Update();
          list.DrawToBitmap(hidden,list.ClientRectangle);
          int pixels=0;
          for(int y=list.Items[0].Bounds.Top;y<list.Items[0].Bounds.Bottom;y++)
            for(int x=0;x<Math.Min(list.Width,220);x++)if(shown.GetPixel(x,y)!=hidden.GetPixel(x,y))pixels++;
          Check(pixels>0,"native row physically repainted without the cue");
          Console.WriteLine("Repaint changed native row pixels: "+pixels);
          }
          Check(list.Items[0].Focused&&!list.Items[0].Selected,"logical item focus and selection unchanged");
          SendMessage(hwnd,0x128,new IntPtr(0x10002),IntPtr.Zero);
          Check((SendMessage(hwnd,0x129,IntPtr.Zero,IntPtr.Zero).ToInt64()&1)==0,"keyboard cue can become visible again");
          Check(ExplorerFocus.SmallClick(new Point(-120,15),new Point(-119,16),new Size(4,4)),"genuine click on second screen");
          Check(!ExplorerFocus.SmallClick(new Point(-120,15),new Point(-102,16),new Size(4,4)),"drag does not change cues");
          form.Close();
        }
        using(var observer=new ExplorerFocus()){
          observer.SetEnabled(true);Check(observer.Registered,"mouse-only Windows listener registers");
          observer.SetEnabled(false);Check(!observer.Registered,"listener removed in base mode");
        }
        Console.WriteLine("Native focus cue state and click filtering: "+checks+" checks passed.");return 0;
      }
      if(args.Length>0&&args[0]=="--dynamic-ui"){
        Application.EnableVisualStyles();
        string folder=AppDomain.CurrentDomain.BaseDirectory;
        string root=Path.Combine(Path.GetTempPath(),"KOT-dynamic-ui-"+Guid.NewGuid().ToString("N"));
        var windows=new Fake();
        var fixedClock=new DateTimeOffset(2026,3,20,6,35,0,TimeSpan.FromHours(4));
        var manager=new Session(windows,folder,root);
        using(var form=new MainForm(manager,folder,false,true,()=>fixedClock)){
          form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
          var dynamicButton=(Button)form.Controls.Find("ModeDynamic",true)[0];
          var chooseCoords=(Button)form.Controls.Find("LocationCoordinates",true)[0];
          var chooseCity=(Button)form.Controls.Find("LocationCity",true)[0];
          var chooseZone=(Button)form.Controls.Find("LocationTimeZone",true)[0];
          var cities=(ComboBox)form.Controls.Find("CityPicker",true)[0];
          var zones=(ComboBox)form.Controls.Find("TimeZonePicker",true)[0];
          var apply=(Button)form.Controls.Find("ApplyLook",true)[0];
          Check(form.Controls.Find("SolarDemo",true).Length==0&&form.Controls.Find("SolarDemoTime",true).Length==0,"dynamic mode has no demo controls");
          var latitude=(TextBox)form.Controls.Find("Latitude",true)[0];
          var status=(Label)form.Controls.Find("LookStatus",true)[0];
          dynamicButton.PerformClick();
          Check(chooseCoords.Visible&&chooseZone.Visible&&chooseCity.Visible&&apply.Enabled,"all setup choices reachable from dynamic tile");
          apply.PerformClick();
          Check(windows.Applies==0&&status.Text.Length>0&&latitude.Focused,"missing coordinates show setup guidance, no system writes");
          chooseCity.PerformClick();
          Check(cities.Visible&&!zones.Visible&&!latitude.Visible,"city picker hides coordinates and time zones");
          var samara=Array.Find(LocationCatalog.Cities,p=>p.Id=="samara");
          cities.SelectedItem=samara;
          Check(form.PreviewPath==Looks.ImagePath(folder,Sun.At(fixedClock,samara.Latitude,samara.Longitude))&&windows.Applies==0,"city updates preview only");
          Check(latitude.Text=="53.1959"&&((SolarPlace)zones.SelectedItem).Id=="Russia Time Zone 3","city sets coordinates and its Windows time zone");
          string cityPreview=form.PreviewPath;
          chooseZone.PerformClick();
          Check(!cities.Visible&&zones.Visible&&!latitude.Visible,"zone picker hides both other inputs");
          Check(zones is KotDropDown&&cities is KotDropDown,"both location menus use KOT controls");
          using(var image=new Bitmap(zones.Width,zones.Height)){
            zones.DrawToBitmap(image,zones.ClientRectangle);
            Check(image.GetPixel(zones.Width-6,zones.Height/2).ToArgb()==Color.FromArgb(36,27,63).ToArgb(),
              "custom arrow well covers the white operating system button");
          }
          var samaraZone=Array.Find(LocationCatalog.Zones,p=>p.Id=="Russia Time Zone 3");
          Check(samaraZone!=null&&LocationCatalog.Zones.Length>=100&&Array.TrueForAll(LocationCatalog.Zones,p=>Session.ValidLocation(p.Latitude,p.Longitude)),
            "Windows zones have valid offline reference points");
          Console.WriteLine("Location catalog: {0} Windows time zones, {1} Russian cities.",LocationCatalog.Zones.Length,LocationCatalog.Cities.Length);
          Check(form.PreviewPath==cityPreview&&latitude.Text=="53.1959","viewing the zone form does not change the calculation point");
          var kaliningrad=Array.Find(LocationCatalog.Zones,p=>p.Id=="Kaliningrad Standard Time");
          zones.SelectedItem=kaliningrad;
          var zoneNote=(Label)form.Controls.Find("TimeZoneHint",true)[0];
          var kaliningradCity=(SolarPlace)cities.SelectedItem;
          Check(kaliningradCity!=null&&kaliningradCity.Id=="kaliningrad"&&latitude.Text=="54.7104"&&
                zoneNote.Text.Contains("Калининград")&&form.PreviewPath==Looks.ImagePath(folder,Sun.At(fixedClock,kaliningradCity.Latitude,kaliningradCity.Longitude)),
            "time zone fills the known reference city and matching coordinates");
          var london=Array.Find(LocationCatalog.Zones,p=>p.Id=="GMT Standard Time");
          zones.SelectedItem=london;
          Check(cities.SelectedIndex==-1&&latitude.Text=="51.50833","a foreign time zone does not invent a Russian city");
          chooseCoords.PerformClick();
          Check(latitude.Visible&&!cities.Visible&&!zones.Visible,"coordinates hide both lists");
          form.SelectSolarPreview(53.1959,50.1002);
          Check(((SolarPlace)cities.SelectedItem).Id=="samara"&&((SolarPlace)zones.SelectedItem).Id==samaraZone.Id,
            "manual Samara coordinates fill both selectors");
          Check(form.PreviewPath==Looks.ImagePath(folder,Phase.Dawn),"preview uses the current clock");
          latitude.Text=latitude.Text.Replace('.',',');
          string typed=latitude.Text;
          Color fieldBackground=latitude.BackColor;
          Check(latitude.Focus()&&latitude.Focused,"clicking a coordinate field can start editing");
          Check(latitude.BackColor==fieldBackground,"coordinate editor uses the same surface color while typing");
          Message inField=Message.Create(latitude.Parent.Handle,0x201,IntPtr.Zero,IntPtr.Zero);
          Application.FilterMessage(ref inField);
          Check(latitude.Focused,"clicking within the coordinate field keeps focus");
          Message empty=Message.Create(form.Handle,0x201,IntPtr.Zero,IntPtr.Zero);
          Application.FilterMessage(ref empty);
          Check(!latitude.Focused&&latitude.Text==typed&&windows.Applies==0,"blank click removes edit focus without changing or applying inputs");
          using(var view=new Bitmap(latitude.Parent.Width,latitude.Parent.Height)){
            latitude.Parent.DrawToBitmap(view,latitude.Parent.ClientRectangle);
            int y=latitude.Top+latitude.Height/2;
            Check(view.GetPixel(latitude.Right-3,y).ToArgb()==view.GetPixel(latitude.Left-2,y).ToArgb(),
              "blank click leaves no dark strip behind the coordinate text");
          }
          Check(latitude.Focus()&&latitude.SelectionStart<=latitude.Text.Length,"coordinate field can be focused again");
          Application.FilterMessage(ref empty);
          apply.PerformClick();
          Check(manager.Config.Mode==Mode.Dynamic&&manager.Config.HasLocation&&windows.Applies==1,"actual apply button saves dynamic mode");
          Check(windows.Last==Phase.Dawn,"apply uses current clock");
          manager.Tick(fixedClock.AddHours(3));
          Check(windows.Last==Phase.Day&&windows.Applies==2,"running dynamic advances from dawn to day");
          manager.Tick(fixedClock.AddHours(12).AddMinutes(15));
          Check(windows.Last==Phase.Dusk&&windows.Applies==3,"running dynamic advances to dusk");
          manager.Tick(fixedClock.AddHours(16));
          Check(windows.Last==Phase.Night&&windows.Applies==4,"running dynamic advances to night");
          chooseZone.PerformClick();zones.SelectedItem=kaliningrad;zones.SelectedItem=samaraZone;apply.PerformClick();
          var reopened=new Session(windows,folder,root);
          Check(reopened.Config.Location.Source==LocationSource.TimeZone&&reopened.Config.Location.Authority==LocationSource.TimeZone&&
            reopened.Config.Location.TimeZoneId==samaraZone.Id&&reopened.Config.Latitude==samara.Latitude&&reopened.Config.Longitude==samara.Longitude,
            "applied zone and coordinates survive reopening settings");
          manager.Tick(fixedClock.AddHours(5));
          Check(manager.Config.Location.Source==LocationSource.TimeZone,"automatic scene tick preserves the input form selection");
          chooseCity.PerformClick();cities.SelectedItem=kaliningradCity;cities.SelectedItem=samara;apply.PerformClick();
          Check(manager.Config.Location.Source==LocationSource.City&&manager.Config.Location.Authority==LocationSource.City&&manager.Config.Location.CityId==samara.Id&&
            manager.Config.Latitude==samara.Latitude,"city saves one synchronized calculation point");
          using(var reloaded=new MainForm(new Session(windows,folder,root),folder,false,true,()=>fixedClock)){
            reloaded.Opacity=0;reloaded.Show();Application.DoEvents();
            var city=(ComboBox)reloaded.Controls.Find("CityPicker",true)[0];
            var reopenedLatitude=(TextBox)reloaded.Controls.Find("Latitude",true)[0];
            Check(city.Visible&&!reopenedLatitude.Visible&&((SolarPlace)city.SelectedItem).Id=="samara","reopened UI shows only the saved picker");
            ((Button)reloaded.Controls.Find("LocationCoordinates",true)[0]).PerformClick();
            Check(reopenedLatitude.Visible&&reopenedLatitude.Text=="53.1959","switching back restores manual coordinates");
            reloaded.Close();
          }
          form.ExitKOT();
        }
        Console.WriteLine("Dynamic controls, apply and real phase changes: "+checks+" checks passed against a simulated Windows interface.");
        return 0;
      }
      if(args.Length==2&&(args[0]=="--animation-transition-smoke"||args[0]=="--animation-transition-native")){
        Application.EnableVisualStyles();
        string folder=Path.GetFullPath(args[1]);
        string root=Path.Combine(Path.GetTempPath(),"KOT-animation-test-"+Guid.NewGuid().ToString("N"));
        bool real=args[0]=="--animation-transition-native";
        var native=new WindowsLook();
        var before=real?native.Capture():null;
        IWindowsLook windows=real?(IWindowsLook)native:new Fake();
        var now=new DateTimeOffset(2026,3,20,6,35,0,TimeSpan.FromHours(4));
        var session=new Session(windows,folder,root);
        try{
          using(var form=new MainForm(session,folder,false,true,()=>now)){
            form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
            Action<Phase,long> awaitAnimation=(p,frames)=>{
              string expected=Looks.ImagePath(folder,p);
              var wait=System.Diagnostics.Stopwatch.StartNew();
              while(wait.ElapsedMilliseconds<5500&&
                (!form.DesktopFrameActive||form.DesktopFramePath!=expected||form.DesktopPaintedFrames<frames+5)){
                Application.DoEvents();System.Threading.Thread.Sleep(20);
              }
              Check(form.DesktopFrameActive&&form.DesktopFramePath==expected,"live scene follows applied phase "+p);
              Check(form.DesktopPaintedFrames>=frames+5,"live scene paints successive frames "+p);
              if(real)Check(WallpaperLayout.Matches(WindowsLook.ReadDesktop().Path,Looks.ApplyImagePath(folder,p)),"Windows wallpaper matches "+p);
            };
            foreach(var p in new[]{Phase.Night,Phase.Dusk}){
              long frames=form.DesktopPaintedFrames;
              form.SelectPreview(p);form.ApplySelectedLook();awaitAnimation(p,frames);
            }
            long dynamicFrames=form.DesktopPaintedFrames;
            form.SelectSolarPreview(53.1959,50.1002);form.ApplySelectedLook();awaitAnimation(Phase.Dawn,dynamicFrames);
            long solarFrames=form.DesktopPaintedFrames;
            now=now.AddHours(3);form.TickCurrentLook();awaitAnimation(Phase.Day,solarFrames);
            long staticFrames=form.DesktopPaintedFrames;
            form.SelectPreview(Phase.Night);form.ApplySelectedLook();awaitAnimation(Phase.Night,staticFrames);
            ((Button)form.Controls.Find("ModeBase",true)[0]).PerformClick();form.ApplySelectedLook();
            Check(!form.DesktopFrameActive&&session.Config.Mode==Mode.Base,"base mode stops the live layer");
            form.ExitKOT();
          }
        }finally{
          if(real){native.Restore(before);Check(SameLook(before,native.Capture()),"Windows wallpaper/settings restored");}
          if(Directory.Exists(root))Directory.Delete(root,true);
        }
        Console.WriteLine("Mode and phase animation with real desktop frames: "+checks+" checks passed.");
        return 0;
      }
      if(args.Length>0 && args[0]=="--layer-smoke"){
        using(var desktop=new LiveDesktop()){
          bool supported=desktop.Start(Looks.ImagePath(AppDomain.CurrentDomain.BaseDirectory,Phase.Night),Phase.Night,false);
          Console.WriteLine(supported?"Verified hidden layer behind Explorer desktop icons; not shown.":"Explorer desktop layer unavailable; static fallback. Existing host "+LiveDesktop.CheckHost(false)+".");
          return supported?0:2;
        }
      }
      if(args.Length>1 && args[0]=="--ui-smoke"){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string tmp=Path.Combine(Path.GetTempPath(),"KOT-ui-"+Guid.NewGuid().ToString("N"));
        try{
          var folder=AppDomain.CurrentDomain.BaseDirectory;
          using(var form=new MainForm(new Session(new Fake(),folder,tmp),folder,false,true)){
            form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
            var actual=WindowsLook.ReadDesktop();
            Check(form.CurrentPath==actual.Path,"live preview matches native wallpaper (read only)");
            form.SelectSolarPreview(999,50.1002);
            Check(form.CanApply&&String.IsNullOrEmpty(form.PreviewPath),"invalid coordinates show setup action and no preview");
            form.SelectSolarPreview(53.1959,50.1002);
            Check(form.CanApply&&form.PreviewPath==Looks.ImagePath(folder,Sun.At(DateTimeOffset.Now,53.1959,50.1002)),"dynamic preview follows coordinates and clock");
            foreach(Phase phase in Enum.GetValues(typeof(Phase))){
              form.SelectPreview(phase);
              Check(form.PreviewPath==Looks.ImagePath(folder,phase),"selected preview "+phase);
            }
            form.SelectPreview(Phase.Night);form.PerformLayout();
            Check(form.CurrentPath==actual.Path,"preview does not change current wallpaper");
            using(var bitmap=new Bitmap(form.Width,form.Height)){
              form.DrawToBitmap(bitmap,new Rectangle(0,0,bitmap.Width,bitmap.Height));
              bitmap.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
            }
          }
          Console.WriteLine("UI rendered; "+checks+" preview checks passed without applying a system theme.");return 0;
        }finally{Directory.Delete(tmp,true);}
      }
      var rect=WallpaperLayout.Canvas(new Size(2560,1440),new Size(1920,1200));
      Check(rect.Width>=1920&&rect.Height>=1200&&rect.X<=0&&rect.Y==0,"fill geometry");
      using(var frameA=new Bitmap(800,450))
      using(var frameB=new Bitmap(800,450)){
        using(var g=Graphics.FromImage(frameA))NeonPulse.Paint(g,new Rectangle(0,0,800,450),Phase.Night,0);
        using(var g=Graphics.FromImage(frameB))NeonPulse.Paint(g,new Rectangle(0,0,800,450),Phase.Night,1.25);
        int diff=0;for(int y=0;y<450;y+=3)for(int x=0;x<800;x+=3)if(frameA.GetPixel(x,y)!=frameB.GetPixel(x,y))diff++;
        Check(diff>20,"neon frame changes over time");
      }
      using(var ring=new Bitmap(960,540)){
        using(var g=Graphics.FromImage(ring))NeonPulse.PaintRing(g,new Rectangle(0,0,960,540),Phase.Night,2.7);
        Check(ring.GetPixel(480,270).A==0&&ring.GetPixel(480,390).A==0,"clean center of frame");
        int covered=0;
        for(int i=0;i<48;i++){
          double a=i*Math.PI*2/48;
          int x=480+(int)Math.Round(148.5*Math.Cos(a));
          int y=270+(int)Math.Round(148.5*Math.Sin(a));
          bool hit=false;
          for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)if(ring.GetPixel(x+dx,y+dy).A>80)hit=true;
          if(hit)covered++;
        }
        Check(covered==48,"continuous round ring");
      }
      const double lat=53.1959,lon=50.1002;
      var dawn=new DateTimeOffset(2026,3,20,2,35,0,TimeSpan.Zero);
      var day=new DateTimeOffset(2026,3,20,9,0,0,TimeSpan.Zero);
      var dusk=new DateTimeOffset(2026,3,20,14,50,0,TimeSpan.Zero);
      var night=new DateTimeOffset(2026,3,20,22,0,0,TimeSpan.Zero);
      Check(Sun.At(dawn,lat,lon)==Phase.Dawn,"Samara dawn");
      Check(Sun.At(day,lat,lon)==Phase.Day,"Samara day");
      Check(Sun.At(dusk,lat,lon)==Phase.Dusk,"Samara dusk");
      Check(Sun.At(night,lat,lon)==Phase.Night,"Samara night");
      Check(Sun.At(dawn.ToOffset(TimeSpan.FromHours(4)),lat,lon)==Phase.Dawn,"same instant with different timezone");
      Check(Sun.At(new DateTimeOffset(2026,6,21,1,0,0,TimeSpan.Zero),89,0)==Phase.Day,"polar day");
      Check(Sun.At(new DateTimeOffset(2026,12,21,13,0,0,TimeSpan.Zero),89,0)==Phase.Night,"polar night");
      Check(!Session.ValidLocation(double.NaN,10)&&!Session.ValidLocation(88,181)&&Session.ValidLocation(-90,180),"location input");
      var app=AppDomain.CurrentDomain.BaseDirectory;
      foreach(var file in Looks.Files)using(var image=Image.FromFile(Looks.ImagePath(app,(Phase)Array.IndexOf(Looks.Files,file))))Check(image.Width>=1920 && image.Width*9==image.Height*16,file);
      string temp=Path.Combine(Path.GetTempPath(),"KOT-test-"+Guid.NewGuid().ToString("N"));
      var fake=new Fake();
      var s=new Session(fake,app,temp);
      try{
        s.Select(Mode.Base,Phase.Day,false,0,0,day);
        Check(fake.Captures==0&&fake.Applies==0&&fake.Restores==0,"base makes no system writes");
        Reject(()=>s.Select(Mode.Dynamic,Phase.Day,false,0,0,day),"dynamic requires coordinates");
        s.Select(Mode.Static,Phase.Night,false,0,0,day);
        Check(fake.Last==Phase.Night&&fake.Captures==1&&s.HasBackup,"static captures once");
        s.Tick(day);Check(fake.Applies==1,"static ignores clock");
        s.Select(Mode.Dynamic,Phase.Night,true,lat,lon,dawn);
        Check(fake.Last==Phase.Dawn&&fake.Captures==1,"dynamic uses sun without recapturing");
        s.Tick(dawn.AddMinutes(1));Check(fake.Applies==2,"no repaint during same phase");
        s.Tick(day);Check(fake.Last==Phase.Day&&fake.Applies==3,"dynamic changes on phase boundary");
        fake.FailNext=true;
        Reject(()=>s.Select(Mode.Static,Phase.Night,true,lat,lon,day),"rolled back failed switch");
        Check(fake.Last==Phase.Day&&s.Config.Mode==Mode.Dynamic&&s.Applied==Phase.Day,"keep previous mode after failed switch");
        var opened=new Session(fake,app,temp);
        Check(opened.Config.Mode==Mode.Dynamic&&opened.Config.HasLocation,"persisted mode");
        opened.Tick(night);Check(fake.Last==Phase.Night,"dynamic continues after re-open");
        fake.FailRestore=true;
        Reject(()=>opened.Select(Mode.Base,Phase.Day,true,lat,lon,night),"failed base restore reported");
        Check(opened.Config.Mode==Mode.Dynamic&&opened.HasBackup,"failed base restore preserves original backup and active mode");
        fake.FailRestore=false;
        opened.Select(Mode.Base,Phase.Day,true,lat,lon,night);
        Check(fake.Last==null&&fake.Restores==1&&!opened.HasBackup,"base restores original and stops management");
        opened.Tick(day);Check(fake.Last==null,"base remains unchanged");
        fake.FailNext=true;
        Reject(()=>opened.Select(Mode.Static,Phase.Day,false,0,0,day),"first app failure");
        Check(fake.Last==null&&fake.Restores==2&&!opened.HasBackup,"first failure restores original");
      }finally{
        if(Path.GetDirectoryName(Path.GetFullPath(temp))==Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)&&
          Path.GetFileName(temp).StartsWith("KOT-test-",StringComparison.Ordinal))
          UpdateTests.CleanFixture(temp);
      }
      CheckDiagnostics();
      CheckRestartWait();
      WallpaperLayoutTests.Run(Check);
      Console.WriteLine("Passed: "+checks);
      return 0;
    }
  }
}
