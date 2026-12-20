using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace KOT {
  public enum Phase { Dawn, Day, Dusk, Night }
  public enum Mode { Base, Static, Dynamic }

  public static class Sun {
    // NOAA: уравнение времени и склонение Солнца; долгота положительна к востоку.
    public static double Altitude(DateTimeOffset instant, double latitude, double longitude) {
      var utc = instant.UtcDateTime;
      double g = 2*Math.PI/(DateTime.IsLeapYear(utc.Year)?366:365) * (utc.DayOfYear-1+(utc.TimeOfDay.TotalHours-12)/24);
      double eq = 229.18*(0.000075+0.001868*Math.Cos(g)-0.032077*Math.Sin(g)-0.014615*Math.Cos(2*g)-0.040849*Math.Sin(2*g));
      double dec = 0.006918-0.399912*Math.Cos(g)+0.070257*Math.Sin(g)-0.006758*Math.Cos(2*g)+0.000907*Math.Sin(2*g)-0.002697*Math.Cos(3*g)+0.00148*Math.Sin(3*g);
      double hour = (utc.TimeOfDay.TotalMinutes+eq+4*longitude)/4 -180;
      double lat = latitude*Math.PI/180, ha=hour*Math.PI/180;
      double s = Math.Sin(lat)*Math.Sin(dec)+Math.Cos(lat)*Math.Cos(dec)*Math.Cos(ha);
      return Math.Asin(Math.Min(1,Math.Max(-1,s)))*180/Math.PI;
    }
    public static Phase At(DateTimeOffset instant,double latitude,double longitude) {
      double alt = Altitude(instant,latitude,longitude);
      if(alt>=6) return Phase.Day;
      if(alt < -6) return Phase.Night;
      return Altitude(instant.AddMinutes(1),latitude,longitude)>=Altitude(instant.AddMinutes(-1),latitude,longitude)?Phase.Dawn:Phase.Dusk;
    }
  }

  public static class Looks {
#if KOT_PUBLIC_RELEASE
    public const string ArtPack = "neon-public";
#else
    public const string ArtPack = "neon-v9";
#endif
    public static string[] Files = {"dawn.jpg","day.jpg","dusk.jpg","night.jpg"};
    // Preset assignments in existing settings use these original names as keys.
    internal static string PictureLabel(string key){
      int index=Array.IndexOf(Pictures,key);
      return index<0?key:Backdrop.All[index].Name;
    }
    public static readonly string[] Pictures={"Центр города · Рассвет","Ветряная ферма · День","Набережная · Закат","Неоновый квартал · Ночь"};
    public static string[] Names = {"Рассвет","День","Закат","Ночь"};
    public static Color[] Accents = {Color.FromArgb(228,78,148),Color.FromArgb(205,225,25),Color.FromArgb(222,75,104),Color.FromArgb(163,75,247)};
    public static string RefreshPath(string app,string path){
      if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path))return null;
      string absolutePath=Path.GetFullPath(path);
      string root=Path.GetFullPath(app);
      foreach(string pack in new[]{"neon-v8","neon-v7","neon-v6","neon-v5","neon-v4","neon-v3","neon-v2","neon","neon-public"}){
        if(pack==ArtPack)continue;
        string folder=Path.Combine(root,"assets",pack);
        for(int i=0;i<Files.Length;i++){
          string oldRaw=Path.Combine(folder,Files[i]);
          string oldStill=Path.Combine(folder,"static",Path.ChangeExtension(Files[i],".png"));
          if(!String.Equals(absolutePath,oldRaw,StringComparison.OrdinalIgnoreCase)&&
             !String.Equals(absolutePath,oldStill,StringComparison.OrdinalIgnoreCase))continue;
          string replacement=ApplyImagePath(app,(Phase)i);
          return File.Exists(replacement)?replacement:null;
        }
      }
      return null;
    }
    public static bool Light(Phase p) { return p==Phase.Dawn||p==Phase.Day; }
    public static string ImagePath(string app,Phase p) { return Path.Combine(app,"assets",ArtPack,Files[(int)p]); }
    public static string ApplyImagePath(string app,Phase p) {
      string frame=Path.Combine(app,"assets",ArtPack,"static",Path.ChangeExtension(Files[(int)p],".png"));
      return File.Exists(frame)?frame:ImagePath(app,p);
    }
  }

  public class Preferences {
    public ScenePlan Scenes;
    public WallpaperLayers Layers=new WallpaperLayers();
    public Mode Mode {get;set;}
    public Phase Fixed {get;set;}
    public bool HasLocation {get;set;}
    public LocationInput Location {get;set;}
    public bool ReduceMotion {get;set;}
    public double Latitude {get;set;}
    public double Longitude {get;set;}
  }
  public class WallpaperView {
    public string Path;
    public Color Background;
    public bool? Light;
    public string Note;
  }
  public class MonitorState {
    public string Id {get;set;}
    public string Wallpaper {get;set;}
  }
  public class SavedValue {
    public string Key {get;set;}
    public string Name {get;set;}
    public int Kind {get;set;}
    public string Data {get;set;}
  }
  public class Original {
    public int Position {get;set;}
    public uint Color {get;set;}
    public bool Enabled {get;set;}
    public bool Spotlight {get;set;}
    public List<string> Slideshow {get;set;}
    public uint SlideshowOptions {get;set;}
    public uint SlideshowInterval {get;set;}
    public List<MonitorState> Monitors {get;set;}
    public List<SavedValue> Registry {get;set;}
  }
  interface IWindowsLook {
    Original Capture();
    void Apply(Phase p,string image,LayerStyle style);
    void Restore(Original previous);
  }
  sealed partial class Session {
    private readonly IWindowsLook windows;
    private readonly string app,settings,backup;
    private readonly JavaScriptSerializer json=new JavaScriptSerializer();
    public Preferences Config {get;private set;}
    public Phase? Applied {get;private set;}
    public bool HasBackup {get{return File.Exists(backup);}}
    public bool OriginalWasSpotlight(){return HasBackup&&ReadBackup().Spotlight;}
    public Session(IWindowsLook windows,string app,string data) {
      this.windows=windows;this.app=app;Directory.CreateDirectory(data);
      settings=Path.Combine(data,"settings.json");backup=Path.Combine(data,"original.json");
      Config=File.Exists(settings)?json.Deserialize<Preferences>(File.ReadAllText(settings)):new Preferences();
      if(Config==null || !Enum.IsDefined(typeof(Mode),Config.Mode) || !Enum.IsDefined(typeof(Phase),Config.Fixed)) throw new IOException("Повреждён файл настроек KOT.");
      if(Config.Layers==null)Config.Layers=new WallpaperLayers();
      Config.Layers.Validate();
      presetFile=Path.Combine(data,"scene-presets.json");LoadScenes();
    }
    public Phase Current(DateTimeOffset now) {
      Phase slot=Config.Mode==Mode.Dynamic?Sun.At(now,Config.Latitude,Config.Longitude):Config.Fixed;
      var scene=Selected(Config.Mode,slot,Config.Scenes);
      // Editing the active preset must not swap its picture under the applied layers.
      var plan=Config.Scenes;
      if(scene!=null&&plan!=null&&scene.Name==plan.Active&&plan.ActivePicture.HasValue&&
         Enum.IsDefined(typeof(Phase),plan.ActivePicture.Value)&&Available(plan.ActivePicture.Value,Config.Layers.Desktop))return plan.ActivePicture.Value;
      return scene==null?slot:scene.Picture;
    }
    public static bool ValidLocation(double lat,double lon) {
      return !double.IsNaN(lat)&&!double.IsNaN(lon)&&lat>=-90&&lat<=90&&lon>=-180&&lon<=180;
    }
    // Сначала сохраняем исходный вид; при ошибке применения откатываем изменения.
    public void Select(Mode mode,Phase p,bool known,double lat,double lon,DateTimeOffset now,bool? animate=null,LocationInput location=null,WallpaperLayers layers=null,ScenePlan scenes=null) {
      if(mode==Mode.Dynamic && (!known||!ValidLocation(lat,lon))) throw new ArgumentException("Укажите широту и долготу для расчёта рассвета и заката.");
      var old=Config;
      var oldPhase=Applied;
      var next=new Preferences {Layers=layers??old.Layers,Mode=mode,Fixed=p,HasLocation=known,Latitude=lat,Longitude=lon,Location=location??old.Location,ReduceMotion=animate.HasValue?!animate.Value:Config.ReduceMotion};
      next.Scenes=old.Scenes;
      if(mode==Mode.Base) {
        if(HasBackup)windows.Restore(ReadBackup());
        Save(settings,next);Config=next;Applied=null;
        if(HasBackup)File.Delete(backup);
        return;
      }
      Phase look=mode==Mode.Dynamic?Sun.At(now,lat,lon):p;
      var plan=scenes??old.Scenes;
      if(plan==null&&!Available(look))plan=new ScenePlan();
      if(plan!=null){
        var scene=Selected(mode,look,plan);
        if(scene==null)throw new IOException("Нет доступных картинок. Восстановите папку assets.");
        next.Scenes=new ScenePlan{Single=plan.Single,Solar=(string[])plan.Solar.Clone(),Active=scene.Name,ActivePicture=scene.Picture,
          BaseLayers=presets[0].Layers,ReduceMotion=presets[0].ReduceMotion};
        look=scene.Picture;
        if(mode==Mode.Static){
          if(next.Scenes.Single==null)next.Scenes.Single=Looks.Pictures[(int)p];
          next.Fixed=look;
        }
        next.Layers=scene.Layers.WithMissingPositions(old.Layers);next.ReduceMotion=scene.ReduceMotion;
      }
      string image=Looks.ImagePath(app,look);
      if(!File.Exists(image)) throw new FileNotFoundException("Не найдены обои для выбранного вида.",image);
      bool fresh=!HasBackup;
      if(fresh) Save(backup,windows.Capture());
      try {
        windows.Apply(look,Looks.ApplyImagePath(app,look),next.Layers.Desktop);Save(settings,next);Config=next;Applied=look;
      } catch (Exception applyError) {
        Applied=null;
        try {
          if(fresh || old.Mode==Mode.Base) {windows.Restore(ReadBackup());File.Delete(backup);}
          else {var previous=oldPhase??Current(now);windows.Apply(previous,Looks.ApplyImagePath(app,previous),old.Layers.Desktop);Applied=previous;}
        } catch (Exception restoreError) {
          throw new IOException("Не удалось применить или восстановить тему. Снимок исходного вида сохранён; попробуйте режим «Базовая».",new AggregateException(applyError,restoreError));
        }
        throw;
      }
      if(windows is WindowsLook)WindowsLook.TrimFrames(OriginalMonitorPaths());
    }
    public void ObserveCurrentWallpaper(string path,DateTimeOffset now){
      if(Config.Mode!=Mode.Dynamic||!HasBackup||String.IsNullOrEmpty(path))return;
      var phase=Current(now);
      if(String.Equals(path,Looks.ImagePath(app,phase),StringComparison.OrdinalIgnoreCase)||
         WallpaperLayout.Matches(path,Looks.ApplyImagePath(app,phase)))Applied=phase;
    }
    public void Tick(DateTimeOffset now) {
      if(Config.Mode==Mode.Base)return;
      bool changing=NeedsChange(now);
      if(Config.Mode==Mode.Static&&!changing)return;
      if(!HasBackup) throw new IOException("Снимок исходного вида отсутствует. Выберите режим заново.");
      if(changing) Select(Config.Mode,Config.Fixed,Config.HasLocation,Config.Latitude,Config.Longitude,now);
    }
    internal void RememberMonitor(MonitorState monitor){
      var original=ReadBackup();
      if(original.Monitors.Exists(m=>String.Equals(m.Id,monitor.Id,StringComparison.OrdinalIgnoreCase)))return;
      original.Monitors.Add(monitor);
      Save(backup,original);
    }
    internal IEnumerable<string> OriginalMonitorPaths(){
      return HasBackup?ReadBackup().Monitors.ConvertAll(m=>m.Wallpaper):new List<string>();
    }
    public WallpaperView OriginalPreview() {
      if(!HasBackup) return null;
      var previous=ReadBackup();
      SavedValue tone=previous.Registry.Find(v=>v.Name=="AppsUseLightTheme");
      return new WallpaperView {
        Path=previous.Enabled && previous.Monitors.Count>0?previous.Monitors[0].Wallpaper:null,
        Background=ColorTranslator.FromWin32(unchecked((int)previous.Color)),
        Light=(tone==null||tone.Kind==0)?(bool?)null:tone.Data!="0",
        Note="Исходное оформление до первого применения KOT."
      };
    }
    private Original ReadBackup() {
      var snap=json.Deserialize<Original>(File.ReadAllText(backup));
      if(snap==null||snap.Monitors==null||snap.Registry==null) throw new IOException("Снимок исходного вида повреждён.");
      return snap;
    }
    private void Save<T>(string path,T value) {
      string temp=path+".tmp";
      File.WriteAllText(temp,json.Serialize(value),new UTF8Encoding(false));
      if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    }
  }
}
