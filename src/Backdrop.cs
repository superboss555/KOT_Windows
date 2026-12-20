using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;

namespace KOT {
  // The first four entries keep the original picture indices and preset names.
  internal sealed class Backdrop {
    internal readonly Phase Time;
    internal readonly int Place;
    internal readonly string FileName,Name;
    internal readonly int[] Colors;
    internal readonly bool Photo;
    internal bool Original{get{return !Photo&&Place==(int)Time;}}
    const int Afterlife=4;
    static readonly string[] Places={"Центр города","Лагерь Альдекальдо","Набережная","Неоновый квартал","Посмертие",
      "Башня Арасаки","Grand Imperial Mall","Чёрный сапфир","Konpeki Plaza","Мегабашня H10","Бар Лиззи","Джиг-Джиг-стрит","Нефтяные поля","Штаб Деламейна"};
    static readonly string[] Keys={"center","farm","coast","neon","afterlife",
      "arasaka","mall","sapphire","konpeki","h10","lizzie","jig-jig","oilfields","delamain"};
    Backdrop(int place,Phase time,params int[] colors){
      Place=place;Time=time;Colors=colors;
      Name=Places[place]+" · "+Looks.Names[(int)time];
      FileName=(Original?"":Keys[place]+"-")+Path.GetFileNameWithoutExtension(Looks.Files[(int)time])+(Original?".jpg":".png");
    }
    Backdrop(Backdrop art){
      Photo=true;Place=art.Place;Time=art.Time;Colors=art.Colors;
      FileName="photo-"+art.FileName;
      Name=art.Name+" · Фото";
    }
    public override string ToString(){return Photo||All.Length==4?Name:Name+" · Арт";}
    internal bool CenterCrop{get{return Keys[Place]=="delamain"||Keys[Place]=="h10";}}
    internal static LayerPosition DefaultGroup(string file){
      var scene=Array.Find(All,b=>b.FileName==file);
      if(scene!=null)switch(Keys[scene.Place]){
        // Keep the Porsche below the ring and the signs clear of its upper edge.
        case "oilfields":return new LayerPosition{Y=.28,Scale=64};
        case "mall":case "konpeki":return new LayerPosition{Y=.57,Scale=76};
        case "lizzie":return new LayerPosition{X=.40,Scale=82};
      }
      return new LayerPosition();
    }
#if !KOT_PUBLIC_RELEASE
    static Backdrop(){
      var scenes=new List<Backdrop>(All);
      foreach(var art in All)scenes.Add(new Backdrop(art));
      // Each triple is the scene palette for dawn, day, dusk and night respectively.
      AddPhotos(scenes,"afterlife",
        0x64e1cb,0xffbc64,0x65dfff,  0x51ffe5,0x61caff,0xff77bc,  0xffad46,0xff5396,0x36dbff,  0x39ffba,0xba73ff,0x30f6ff);
      AddPhotos(scenes,"arasaka",
        0xff747c,0xffc983,0x7ce8ff,  0xff364e,0x0fdbff,0xffbd43,  0xff593c,0xffe08a,0x64dfff,  0xff405c,0x57efff,0xffc775);
      AddPhotos(scenes,"mall",
        0xffe49b,0x48ffdf,0xff82d1,  0xeb228e,0x006baf,0xffc600,  0xff75d0,0x4fffe4,0xffb14b,  0xffc460,0xff57c1,0x66faff);
      AddPhotos(scenes,"sapphire",
        0xffd381,0x65f9ff,0xa9a6ff,  0x005af5,0xff9f18,0x0cdace,  0xffa04a,0x54e5ff,0xef8aff,  0xffce60,0x46dbff,0xb8afff);
      AddPhotos(scenes,"konpeki",
        0xff91ba,0xffd986,0x73fff1,  0xe83d8f,0x007edd,0xffb82f,  0xffbd63,0x4cfff1,0xff679c,  0xff81b2,0xffc857,0x62ecff);
      AddPhotos(scenes,"h10",
        0xffd142,0x51fcff,0xff9367,  0xffbf00,0x0079ff,0xe42e77,  0xff9140,0x34f4ff,0xff5ec1,  0xffb125,0x34edff,0xff7965);
      AddPhotos(scenes,"lizzie",
        0xff6bc4,0x52fff0,0xffd09a,  0xf70082,0x006ddb,0x00ebcd,  0xff54a9,0x42fff3,0xffc576,  0xff38ab,0x30fff7,0xae91ff);
      AddPhotos(scenes,"jig-jig",
        0xff8173,0x68f5ff,0xffd894,  0xe62d53,0x0870ce,0x00e6bd,  0xff7047,0x51ffdf,0xff91c9,  0xff4a70,0x38ffdc,0xffc04a);
      AddPhotos(scenes,"oilfields",
        0xffc277,0x57eaff,0xff7268,  0xff701d,0x0058c9,0x00ece3,  0xff8246,0x61edff,0xffcb78,  0xffad4b,0x52f2ff,0x95acff);
      AddPhotos(scenes,"delamain",
        0x70efff,0xffc367,0xa3fff2,  0x006bbf,0x00d2af,0xff9022,  0x46e9ff,0xffaa59,0xe991ff,  0x39f3ff,0x9bacff,0xffc05f);
      All=scenes.ToArray();
    }
    static void AddPhotos(List<Backdrop> scenes,string key,params int[] colors){
      int place=Array.IndexOf(Keys,key);
      for(int i=0;i<4;i++){
        int p=i*3;
        scenes.Add(new Backdrop(new Backdrop(place,(Phase)i,colors[p],colors[p+1],colors[p+2])));
      }
    }
#endif
    internal static readonly Backdrop[] All={
      new Backdrop(0,Phase.Dawn,0xffbe80,0xff62bd,0x75faff),
      new Backdrop(1,Phase.Day,0xffde38,0x22dfff,0xca46f5),
      new Backdrop(2,Phase.Dusk,0xffb067,0xff448d,0x9b72ff),
      new Backdrop(3,Phase.Night,0xff48cd,0x37d9ff,0xf2ff75),
#if !KOT_PUBLIC_RELEASE
      new Backdrop(0,Phase.Day,0xffc225,0x0075ef,0xff4a23),
      new Backdrop(0,Phase.Dusk,0xffcb69,0xff5e42,0x43e6e0),
      new Backdrop(0,Phase.Night,0xffae3a,0x57d7ff,0x4783ff),
      new Backdrop(1,Phase.Dawn,0xffb686,0xdc539d,0x45e9ef),
      new Backdrop(1,Phase.Dusk,0xff9a3d,0xff3764,0x9770ff),
      new Backdrop(1,Phase.Night,0x67ffd5,0x49aaff,0xffb454),
      new Backdrop(2,Phase.Dawn,0xffed9e,0x28c6ce,0xff758d),
      new Backdrop(2,Phase.Day,0x00d1aa,0x0050cc,0xff358b),
      new Backdrop(2,Phase.Night,0xff398f,0x9a6cff,0x27f9c6),
      new Backdrop(3,Phase.Dawn,0xffb846,0xaa64fd,0xff6ca9),
      new Backdrop(3,Phase.Day,0x158bff,0xa313de,0x00d9c3),
      new Backdrop(3,Phase.Dusk,0xff6c40,0xff4bc4,0x55b5ff),
#endif
    };
    // Seed the sky once, then animate those same points in NeonPulse.
    internal NeonPulse.StarPoint[] PaintStars(Bitmap image){
      if(Time!=Phase.Night||Place>=Afterlife)return new NeonPulse.StarPoint[0];
      var points=new List<NeonPulse.StarPoint>();
      var random=new Random(724+Place);
      for(int i=0;i<54;i++){
        float x=(float)(.02+.96*random.NextDouble());
        float y=(float)(.02+.22*random.NextDouble());
        if(Place==0&&(x<.4||x>.88||y>.21))continue;
        if(Place==1&&(y>.13||x>.48&&x<.65||x>.73&&x<.79))continue;
        if(Place==2&&(x<.31||x>.39&&x<.61))continue;
        int px=(int)(x*image.Width),py=(int)(y*image.Height);
        if(image.GetPixel(px,py).GetBrightness()>.42f)continue;
        var star=new NeonPulse.StarPoint(x,y,(float)(.00055+.00095*random.NextDouble()));
        points.Add(star);
      }
      using(var g=Graphics.FromImage(image))
      using(var brush=new SolidBrush(Color.FromArgb(138,223,235,255))){
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        foreach(var p in points){
          float r=p.Radius*image.Height;
          g.FillEllipse(brush,p.X*image.Width-r,p.Y*image.Height-r,2*r,2*r);
        }
      }
      return points.ToArray();
    }

    internal static int Index(Phase time,LayerStyle style){
      if(style!=null&&style.Background!=null){
        int index=Array.FindIndex(All,b=>b.FileName==style.Background&&b.Time==time);
        if(index>=0)return index;
      }
      return (int)time;
    }
  }
}
