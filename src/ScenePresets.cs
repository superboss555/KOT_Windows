using System;
using System.Collections.Generic;
using System.IO;

namespace KOT {
  public sealed class ScenePlan {
    public string Single,Active;
    public Phase? ActivePicture;
    public string[] Solar=new string[4];
    public WallpaperLayers BaseLayers;
    public bool ReduceMotion;

    // Names can contain any separator. Length prefixes make each slot unambiguous.
    internal static string Key(params string[] values){
      var key=new System.Text.StringBuilder();
      foreach(string value in values)
        if(value==null)key.Append("-1:");else key.Append(value.Length).Append(':').Append(value);
      return key.ToString();
    }

    internal void Reassign(string oldName,string name,Phase fallback){
      if(Single==oldName)Single=name??Looks.Pictures[(int)fallback];
      for(int i=0;i<Solar.Length;i++)
        if(Solar[i]==oldName)Solar[i]=name??Looks.Pictures[i];
      if(Active==oldName)Active=name;
    }
  }

  internal sealed class ScenePreset {
    public string Name;
    public Phase Picture;
    public WallpaperLayers Layers;
    public bool ReduceMotion;
    internal bool BuiltIn;
    public override string ToString(){return BuiltIn?"Базовый · "+Looks.PictureLabel(Name):Name;}
  }

  sealed partial class Session {
    readonly string presetFile;
    readonly List<ScenePreset> presets=new List<ScenePreset>();
    bool unreadable;

    void LoadScenes(){
      var plan=Config.Scenes;
      if(plan!=null){
        if(plan.Solar==null||plan.Solar.Length!=4)plan.Solar=new string[4];
        if(plan.BaseLayers!=null)plan.BaseLayers.Validate();
      }
      var layers=plan!=null&&plan.BaseLayers!=null?plan.BaseLayers:Config.Layers;
      for(int i=0;i<4;i++)presets.Add(new ScenePreset{BuiltIn=true,Name=Looks.Pictures[i],Picture=(Phase)i,
        Layers=layers,ReduceMotion=plan==null?Config.ReduceMotion:plan.ReduceMotion});
      if(!File.Exists(presetFile))return;
      try{
        var list=json.Deserialize<List<ScenePreset>>(File.ReadAllText(presetFile));
        if(list==null)throw new InvalidDataException();
        foreach(var item in list){
          if(item==null||String.IsNullOrWhiteSpace(item.Name)||item.Layers==null||
             !Enum.IsDefined(typeof(Phase),item.Picture)||Taken(item.Name)){unreadable=true;continue;}
          item.Layers.Validate();presets.Add(item);
        }
      }catch(Exception ex){unreadable=true;Diagnostics.Error("SCENE_READ",ex);}
    }
    bool Taken(string name){
      return presets.Exists(s=>String.Equals(s.Name,name,StringComparison.OrdinalIgnoreCase));
    }
    internal bool Custom(ScenePreset item){return presets.IndexOf(item)>=4;}
    internal ScenePreset SaveScene(string name,Phase picture,WallpaperLayers layers,bool ambient,ScenePreset original=null){
      if(String.IsNullOrWhiteSpace(name))throw new ArgumentException("Введите имя шаблона.");
      name=name.Trim();
      if(presets.Exists(s=>s!=original&&String.Equals(s.Name,name,StringComparison.OrdinalIgnoreCase)))
        throw new ArgumentException("Это имя уже занято.");
      if(!Available(picture,layers.Desktop))throw new IOException("Картинка недоступна.");
      var scene=new ScenePreset{Name=name,Picture=picture,Layers=layers.Copy(),ReduceMotion=!ambient};
      ChangeScene(original,scene);
      return scene;
    }
    internal void DeleteScene(ScenePreset item){
      if(!Custom(item))throw new ArgumentException("Базовый шаблон защищён.");
      ChangeScene(item,null);
    }
    void ChangeScene(ScenePreset original,ScenePreset replacement){
      if(unreadable)throw new IOException("Файл шаблонов повреждён.");
      if(original!=null&&!Custom(original))throw new ArgumentException("Базовый шаблон защищён.");
      var list=presets.GetRange(4,presets.Count-4);
      if(original==null)list.Add(replacement);
      else if(replacement==null)list.Remove(original);
      else list[list.IndexOf(original)]=replacement;
      Save(presetFile,list);
      // Keep both modes pointing at the renamed preset, even after a restart.
      if(original!=null&&Config.Scenes!=null){
        var before=Config.Scenes;
        try{
          Config.Scenes=json.Deserialize<ScenePlan>(json.Serialize(before));
          if(before.Active==original.Name&&!before.ActivePicture.HasValue)
            Config.Scenes.ActivePicture=original.Picture;
          Config.Scenes.Reassign(original.Name,replacement==null?null:replacement.Name,Config.Fixed);
          Save(settings,Config);
        }catch{
          Config.Scenes=before;
          Save(presetFile,presets.GetRange(4,presets.Count-4));
          throw;
        }
      }
      presets.RemoveRange(4,presets.Count-4);presets.AddRange(list);
    }
    internal bool Available(Phase picture,LayerStyle style=null){
      string flat=Looks.ImagePath(app,picture),dir=Path.GetDirectoryName(flat);
      string file=Path.GetFileName(flat),png=Path.ChangeExtension(file,".png");
      var backdrop=Backdrop.All[Backdrop.Index(picture,style)];
      return File.Exists(flat)&&File.Exists(Path.Combine(dir,"background",backdrop.FileName))&&
        File.Exists(Path.Combine(dir,"foreground",Characters.Foreground(style,Path.GetFileNameWithoutExtension(file))))&&File.Exists(Path.Combine(dir,"shade",png))&&
        File.Exists(Path.Combine(dir,"signature.png"));
    }
    internal ScenePreset[] Choices(){
      return presets.FindAll(s=>Available(s.Picture,s.Layers.Desktop)).ToArray();
    }
    internal ScenePreset Resolve(string name,Phase slot){
      var scene=presets.Find(s=>s.Name==name);
      if(scene!=null&&Available(scene.Picture,scene.Layers.Desktop))return scene;
      if(Available(slot))return presets[(int)slot];
      return presets.Find(s=>Available(s.Picture));
    }
    internal ScenePreset Selected(Mode mode,Phase slot,ScenePlan plan){
      return Resolve(plan==null?null:mode==Mode.Dynamic?plan.Solar[(int)slot]:plan.Single,slot);
    }
    internal bool NeedsChange(DateTimeOffset now){
      var cfg=Config;
      if(cfg.Mode==Mode.Base)return false;
      var slot=cfg.Mode==Mode.Dynamic?Sun.At(now,cfg.Latitude,cfg.Longitude):cfg.Fixed;
      var scene=Selected(cfg.Mode,slot,cfg.Scenes);
      if(cfg.Scenes==null)return scene!=null&&(slot!=scene.Picture||cfg.Mode==Mode.Dynamic&&Applied!=slot);
      return scene!=null&&(scene.Name!=cfg.Scenes.Active||
        Custom(scene)&&(scene.Picture!=cfg.Scenes.ActivePicture||scene.ReduceMotion!=cfg.ReduceMotion||
          json.Serialize(scene.Layers.WithMissingPositions(cfg.Layers))!=json.Serialize(cfg.Layers))||
        cfg.Mode==Mode.Dynamic&&Applied!=Current(now));
    }
  }
}
