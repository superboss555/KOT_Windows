using System;
using System.Collections.Generic;
using System.Drawing;
using System.Web.Script.Serialization;

namespace KOT {
  public sealed class LayerPosition {
    public double? X,Y;
    public int Scale=100;
    internal LayerPosition Copy(){return (LayerPosition)MemberwiseClone();}
  }

  public class PulseSettings {
    internal static readonly string[] Names={"Сцена","Розовый","Голубой","Лиловый","Жёлтый","Зелёный","Красный","Белый"};
    static readonly int[] Colors={0,0xff62bd,0x37d9ff,0xad73ff,0xffde38,0x50ffab,0xff4343,0xffffff};
    public int Tint,Speed=100,Brightness=100,Thickness=100,Glow=100;
    internal Color Tone(Color original){return Tone(Tint,original);}
    internal static Color Tone(int tint,Color original){return tint==0?original:Color.FromArgb(Colors[tint]|unchecked((int)0xff000000));}
    internal int Alpha(int alpha){return Math.Min(255,alpha*Brightness/100);}
    internal int Halo(int alpha){return Math.Min(255,alpha*Brightness*Glow/10000);}
    internal void Validate(){
      if(Tint<0||Tint>=Colors.Length)Tint=0;
      Speed=LayerGeometry.Clamp(Speed,10,300);
      Brightness=LayerGeometry.Clamp(Brightness,10,200);
      Thickness=LayerGeometry.Clamp(Thickness,25,250);
      Glow=LayerGeometry.Clamp(Glow,0,300);
    }
  }
  public sealed class LineSettings:PulseSettings {
    public int PauseMs,Density=1;
    public bool Contour=true,Track=true;
    public int ContourTint,ContourWidth=100,ContourOpacity=100;
    public int TrackTint,TrackWidth=100,TrackOpacity=100;
  }

  public sealed class StarSettings {
    public int Speed=100,Brightness=100,Size=100;
  }

  // Saved presets use these indices. Zero keeps the original cat in older settings.
  internal static class Characters {
    internal static readonly string[] Names={"Кот",
#if !KOT_PUBLIC_RELEASE
      "Джеки Уэллс","Джонни Сильверхенд","Джуди Альварес","Скиппи",
      "Дэвид · Сандевистан","Дэвид · Экзоскелет Militech","Адам Смэшер · Игра","Адам Смэшер · Аниме",
      "Люси","Ребекка","Значок · Альдекальдо","Значок · Милитех","Значок · Мусорщики",
      "Значок · Арасака","Значок · Samurai","Значок · Мальстрём","Значок · Trauma Team"
#endif
    };
    static readonly string[] Keys={"","jackie","johnny","judy","skippy","david","cyberskeleton","smasher","smasher-anime","lucy","rebecca",
      "aldecaldos","militech","scavengers","arasaka","samurai","maelstrom","trauma-team"};
    internal static bool IsBadge(int id){return Index(id)>=11;}
    internal static int Index(int id){return id>=0&&id<Names.Length?id:0;}
    internal static string Foreground(LayerStyle style,string phase){
      if(style==null)return FileName(0,phase);
      if(style.Pose>0&&style.Pose<=Looks.Files.Length)
        phase=System.IO.Path.GetFileNameWithoutExtension(Looks.Files[style.Pose-1]);
      return FileName(style.Character,phase);
    }
    internal static string FileName(int id,string phase){
      id=Index(id);
      if(IsBadge(id))return Keys[id]+".png";
      return (id==0?"":Keys[id]+"-")+phase+".png";
    }
    internal static IEnumerable<string> Files(){
      for(int id=1;id<Names.Length;id++)foreach(string name in Looks.Files){
        yield return "foreground/"+FileName(id,System.IO.Path.GetFileNameWithoutExtension(name));
        if(IsBadge(id))break;
      }
    }
  }

  public sealed class LayerStyle {
    public string Background;
    public int Character;
    public int Pose; // 0 follows the background, 1..4 select a fixed pose.
    public StarSettings Stars=new StarSettings();
    public PulseSettings RingEffect=new PulseSettings();
    public LineSettings Lines=new LineSettings();
    public bool Cat=true,Ring=true,Signature=true;
    public int CatOpacity=100,RingOpacity=100,ShadeOpacity=100;
    public Dictionary<string,LayerPosition> Group=new Dictionary<string,LayerPosition>();
    public Dictionary<string,LayerPosition> Lettering=new Dictionary<string,LayerPosition>();

    internal LayerPosition Get(bool signature,string id){
      var positions=signature?Lettering:Group;
      LayerPosition p;
      if((positions.TryGetValue(id,out p)||positions.TryGetValue("",out p))&&p!=null&&
         (p.X.HasValue||p.Y.HasValue||p.Scale!=100))return p;
      return signature||Background==null?new LayerPosition():Backdrop.DefaultGroup(Background);
    }
    internal void Set(bool signature,string id,LayerPosition position){
      var positions=signature?Lettering:Group;
      if(id=="")positions.Clear();
      positions[id]=position;
    }
    internal static int Percent(int value){return Math.Max(0,Math.Min(100,value));}
    internal void Validate(){
      CatOpacity=Percent(CatOpacity);RingOpacity=Percent(RingOpacity);ShadeOpacity=Percent(ShadeOpacity);
      if(Pose<0||Pose>Looks.Files.Length)Pose=0;
      if(RingEffect==null)RingEffect=new PulseSettings();
      if(Lines==null)Lines=new LineSettings();
      if(Stars==null)Stars=new StarSettings();
      Stars.Speed=LayerGeometry.Clamp(Stars.Speed,0,300);
      Stars.Brightness=LayerGeometry.Clamp(Stars.Brightness,0,300);
      Stars.Size=LayerGeometry.Clamp(Stars.Size,25,250);
      RingEffect.Validate();Lines.Validate();
      Lines.PauseMs=LayerGeometry.Clamp(Lines.PauseMs,0,10000);
      Lines.Density=LayerGeometry.Clamp(Lines.Density,1,4);
      if(Lines.ContourTint<0||Lines.ContourTint>=PulseSettings.Names.Length)Lines.ContourTint=0;
      Lines.ContourWidth=LayerGeometry.Clamp(Lines.ContourWidth,25,200);
      Lines.ContourOpacity=Percent(Lines.ContourOpacity);
      if(Lines.TrackTint<0||Lines.TrackTint>=PulseSettings.Names.Length)Lines.TrackTint=0;
      Lines.TrackWidth=LayerGeometry.Clamp(Lines.TrackWidth,25,200);
      Lines.TrackOpacity=Percent(Lines.TrackOpacity);
      if(Group==null)Group=new Dictionary<string,LayerPosition>();
      if(Lettering==null)Lettering=new Dictionary<string,LayerPosition>();
    }
  }

  public sealed class WallpaperLayers {
    public LayerStyle Desktop=new LayerStyle(),Lock=new LayerStyle();
    internal WallpaperLayers Copy(){
      var json=new JavaScriptSerializer();
      return json.Deserialize<WallpaperLayers>(json.Serialize(this));
    }
    internal WallpaperLayers WithMissingPositions(WallpaperLayers current){
      var result=Copy();
      KeepPositions(result.Desktop.Group,current.Desktop.Group);
      KeepPositions(result.Desktop.Lettering,current.Desktop.Lettering);
      return result;
    }
    static void KeepPositions(Dictionary<string,LayerPosition> target,Dictionary<string,LayerPosition> current){
      // A shared position is an explicit choice for all monitors, not a missing monitor.
      if(target.ContainsKey(""))return;
      foreach(var pair in current)
        if(!target.ContainsKey(pair.Key)&&pair.Value!=null)target.Add(pair.Key,pair.Value.Copy());
    }
    internal void Validate(){
      if(Desktop==null)Desktop=new LayerStyle();
      if(Lock==null)Lock=new LayerStyle();
      Desktop.Validate();Lock.Validate();
    }
  }

  internal sealed class DisplayTarget {
    internal readonly string Id;
    internal readonly Rectangle Bounds,Work;
    internal Size Size{get{return Bounds.Size;}}
    internal DisplayTarget(Size size):this("",new Rectangle(Point.Empty,size),new Rectangle(Point.Empty,size)){}
    internal DisplayTarget(string id,Rectangle bounds,Rectangle working){
      Id=id;Bounds=bounds;
      working=Rectangle.Intersect(bounds,working);
      if(working.Width<1||working.Height<1)working=bounds;
      working.Offset(-bounds.X,-bounds.Y);Work=working;
    }
    public override string ToString(){return Id+"|"+Bounds+"|"+Work;}
  }

  internal sealed class LayerGeometry {
    internal readonly Rectangle Canvas,Signature,Work,Group;
    internal static int Clamp(int n,int lo,int hi){return Math.Max(lo,Math.Min(hi,n));}
    static int Center(double? value,int length,int fallback,int span){
      int n=value.HasValue&&!Double.IsNaN(value.Value)?(int)Math.Round(Math.Min(1,Math.Max(0,value.Value))*length):fallback;
      return Clamp(n,span/2,length-(span+1)/2);
    }
    internal LayerGeometry(DisplayTarget display,LayerStyle style,Size view){
      Size size=display.Size;
      int w=size.Width,h=size.Height;
      var group=style.Get(false,display.Id);
      var sign=style.Get(true,display.Id);
      int side=Math.Min(w,h);
      int unit=(int)Math.Round(side*Clamp(group.Scale,10,140)/100.0);
      int diameter=(int)Math.Ceiling(unit*.678);
      int x=Center(group.X,w,w/2,diameter),y=Center(group.Y,h,h/2,diameter);
      int width=(int)Math.Round(unit*16.0/9);
      Canvas=Project(new Rectangle(x-width/2,y-unit/2,width,unit),size,view);
      Group=Project(new Rectangle(x-diameter/2,y-diameter/2,diameter,diameter),size,view);
      Work=Project(display.Work,size,view);
      int sw=Math.Max(1,(int)Math.Round(Math.Min(w*.44,h*.409)*Clamp(sign.Scale,10,200)/100));
      int sh=Math.Max(1,(int)Math.Round(sw*115.0/589));
      int right=Math.Min(w-(int)Math.Min(w*.05,side*.096),display.Work.Right-(int)(side*.02));
      int bottom=Math.Min(h-(int)(side*.065),display.Work.Bottom-(int)(side*.02));
      int sx=Center(sign.X,w,right-(sw+1)/2,sw),sy=Center(sign.Y,h,bottom-(sh+1)/2,sh);
      Signature=Project(new Rectangle(sx-sw/2,sy-sh/2,sw,sh),size,view);
    }
    static Rectangle Project(Rectangle rect,Size screen,Size view){
      if(screen==view)return rect;
      double x=view.Width/(double)screen.Width,y=view.Height/(double)screen.Height;
      return new Rectangle((int)Math.Round(rect.X*x),(int)Math.Round(rect.Y*y),
        Math.Max(1,(int)Math.Round(rect.Width*x)),Math.Max(1,(int)Math.Round(rect.Height*y)));
    }
  }
}
