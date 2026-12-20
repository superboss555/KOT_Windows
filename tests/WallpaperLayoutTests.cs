using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace KOT {
  internal static class WallpaperLayoutTests {
    internal static void CharacterSheet(string output,Action<bool,string> check){
      string root=AppDomain.CurrentDomain.BaseDirectory;
      var size=new Size(800,450);
      var frames=new System.Collections.Generic.HashSet<string>();
      var cache=Path.Combine(Path.GetTempPath(),"KOT-cast-"+Guid.NewGuid().ToString("N"));
      try{
        using(var sheet=new Bitmap(1280,320*Characters.Names.Length))
        using(var canvas=Graphics.FromImage(sheet)){
          for(int id=0;id<Characters.Names.Length;id++)
          foreach(Phase time in Enum.GetValues(typeof(Phase))){
            var style=new LayerStyle{Character=id};
            var path=Looks.ImagePath(root,time);
            string title=Characters.Names[id]+" "+time;
            using(var art=WallpaperArt.Open(path,style:style))
            using(var frame=new WallpaperFrame(art,size,Color.Black,size,style))
            using(var view=new Bitmap(size.Width,size.Height)){
              var fg=art.Foreground;
              var data=fg.LockBits(new Rectangle(Point.Empty,fg.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
              var row=new int[fg.Width];
              int pixels=0;
              try{
                for(int y=0;y<fg.Height;y++){
                  System.Runtime.InteropServices.Marshal.Copy(data.Scan0+y*data.Stride,row,0,row.Length);
                  for(int x=0;x<row.Length;x++)if((row[x]>>24)!=0){
                    int dx=x-fg.Width/2,dy=y-fg.Height/2;
                    if(dx*dx+dy*dy>Math.Pow(fg.Height*.275,2))throw new Exception("outside ring "+title);
                    pixels++;
                  }
                }
              }finally{fg.UnlockBits(data);}
              check(pixels>10000,title+" visible");
              using(var g=Graphics.FromImage(view))frame.Paint(g,time,.6,true,true);
              canvas.DrawImage(view,new Rectangle((int)time*320,id*320,320,320),new Rectangle(240,65,320,320),GraphicsUnit.Pixel);
            }
            check(frames.Add(WallpaperLayout.NativeFrame(path,new DisplayTarget(size),style,cache)),title+" cache");
          }
          sheet.Save(output,ImageFormat.Png);
          for(int id=0;id<Characters.Names.Length;id++){
            var style=new LayerStyle{Character=id,Pose=3};
            var dawn=Looks.ImagePath(root,Phase.Dawn);
            using(var mixed=WallpaperArt.Open(dawn,style:style))
            using(var morning=WallpaperArt.Open(dawn))
            using(var evening=WallpaperArt.Open(Looks.ImagePath(root,Phase.Dusk),style:new LayerStyle{Character=id})){
              for(int y=0;y<mixed.Size.Height;y+=17)for(int x=0;x<mixed.Size.Width;x+=17)
                if(mixed.Background.GetPixel(x,y)!=morning.Background.GetPixel(x,y)||
                   mixed.Foreground.GetPixel(x,y)!=evening.Foreground.GetPixel(x,y))
                  throw new Exception("wrong layer in dawn/dusk combination "+id);
            }
            bool distinct=frames.Add(WallpaperLayout.NativeFrame(dawn,new DisplayTarget(size),style,cache));
            check(distinct!=Characters.IsBadge(id),"fixed pose cache "+id);
          }
        }
      }finally{UpdateTests.CleanFixture(cache);}
    }
    internal static void Backgrounds(string output,Action<bool,string> check){
      var app=AppDomain.CurrentDomain.BaseDirectory;
      var size=new Size(480,270);
      var display=new DisplayTarget(size);
      var cache=Path.Combine(Path.GetTempPath(),"KOT-backgrounds-"+Guid.NewGuid().ToString("N"));
      var keys=new System.Collections.Generic.HashSet<string>();
      check(Backdrop.All.Length==72&&Backdrop.All.Select(b=>b.Name).Distinct().Count()==72,"72 distinct backgrounds");
      check(Backdrop.All.Where(b=>b.Photo).GroupBy(b=>b.Place).Count(g=>g.Select(b=>b.Time).Distinct().Count()==4)==14,"four phases per photo location");
      var rows=Backdrop.All.Select(b=>new{b.Place,b.Photo}).Distinct().OrderBy(b=>b.Place).ToList();
      try{
        using(var sheet=new Bitmap(size.Width*4,size.Height*rows.Count))
        using(var canvas=Graphics.FromImage(sheet)){
          foreach(var b in Backdrop.All){
            var style=new LayerStyle{Background=b.Original?null:b.FileName};
            check(Backdrop.All[Backdrop.Index(b.Time,style)]==b,b.Name+" selected background");
            if(b.FileName.StartsWith("photo-oilfields-")){
              foreach(var screen in new[]{new Size(1920,1080),new Size(1280,1024)}){
                var layout=new LayerGeometry(new DisplayTarget(screen),style,screen);
                check(layout.Group.Bottom<screen.Height*.54,b.Name+" car clear "+screen);
              }
              var manual=new LayerPosition{X=.6,Y=.45,Scale=90};
              style.Set(false,"custom",manual);
              check(style.Get(false,"custom")==manual,b.Name+" manual position wins");
            }
            var path=Looks.ImagePath(app,b.Time);
            using(var art=WallpaperArt.Open(path,style:style))
            using(var frame=new WallpaperFrame(art,size,Color.Black,size,style,display))
            using(var first=new Bitmap(size.Width,size.Height))
            using(var second=new Bitmap(size.Width,size.Height)){
              check(art.Shade!=null&&art.Foreground!=null&&art.Signature!=null,b.Name+" layers");
              check((art.PaintedStars.Length>0)==(b.Place<4&&(b.Time==Phase.Night||b.Place==(int)b.Time&&b.Time!=Phase.Day)),b.Name+" sky");
              using(var g=Graphics.FromImage(first))frame.Paint(g,b.Time,.6,true,true);
              using(var g=Graphics.FromImage(second))frame.Paint(g,b.Time,2.2,true,true);
              int ring=0,lines=0;
              for(int y=0;y<size.Height;y++)for(int x=0;x<size.Width;x++){
                int delta=Diff(first.GetPixel(x,y),second.GetPixel(x,y));
                if(x>165&&x<315)ring+=delta;
                else if(x<142||x>338)lines+=delta;
              }
              check(ring>1000&&lines>1000,b.Name+" ring and lines");
              canvas.DrawImageUnscaled(first,(int)b.Time*size.Width,rows.IndexOf(new{b.Place,b.Photo})*size.Height);
            }
            foreach(bool locked in new[]{false,true}){
              var file=WallpaperLayout.NativeFrame(path,display,style,cache,locked);
              check(File.Exists(file)&&keys.Add(file),b.Name+" cache "+locked);
            }
          }
          sheet.Save(output,System.Drawing.Imaging.ImageFormat.Png);
        }
      }finally{if(Directory.Exists(cache))Directory.Delete(cache,true);}
    }

    internal static void Run(Action<bool,string> check){
      var original=new Size(2560,1440);
      var sizes=new[]{new Size(1280,720),new Size(1920,1080),new Size(3840,2160),
        new Size(1536,864),new Size(1280,1024),new Size(1600,1200),new Size(1920,1200),
        new Size(2520,1080),new Size(2560,1080),new Size(5120,1440),new Size(1080,1920),
        new Size(1440,2560),new Size(2048,2048),new Size(1733,997)};
      foreach(Size screen in sizes){
        Rectangle sky=WallpaperLayout.Canvas(original,screen),a=WallpaperLayout.Focus(sky,screen);
        double radius=Math.Min(a.Width,a.Height)*.339,cx=a.Left+a.Width*.5,cy=a.Top+a.Height*.5;
        check(sky.Contains(new Rectangle(Point.Empty,screen))&&Math.Abs(sky.Width-sky.Height*16.0/9)<1,
          "uniform cover at "+screen);
        check(Math.Abs(a.Width/(double)a.Height-16.0/9)<.004&&cx-radius>=-1&&cx+radius<=screen.Width+1
          &&cy-radius>=-1&&cy+radius<=screen.Height+1,"whole unstretched focus at "+screen);
        check(sky.X+sky.Width*.71>=screen.Width||sky.Y+sky.Height*.86>=screen.Height||
          sky.X+sky.Width*.94<=screen.Width&&sky.Y+sky.Height*.93<=screen.Height,"no partial signature at "+screen);
        var geometry=new LayerGeometry(new DisplayTarget(screen),new LayerStyle(),screen);
        var group=geometry.Canvas;
        check(group.Left+group.Width/2==screen.Width/2&&group.Top+group.Height/2==screen.Height/2,"independent center "+screen);
        check(new Rectangle(Point.Empty,screen).Contains(geometry.Signature)&&geometry.Signature.Left>screen.Width/2&&
          geometry.Signature.Top>screen.Height/2,"signature inside bottom right "+screen);
      }
      // Red and green encode source coordinates. A reflected strip reverses one of them.
      using(var source=new Bitmap(480,270)){
        for(int y=0;y<source.Height;y++)for(int x=0;x<source.Width;x++)
          source.SetPixel(x,y,Color.FromArgb(x/2,y*9/10,80));
        foreach(Size screen in new[]{new Size(360,640),new Size(1280,360),new Size(400,320),new Size(160,128)}){
          using(var target=new Bitmap(screen.Width,screen.Height))
          using(var g=Graphics.FromImage(target)){
            var sky=WallpaperLayout.PaintBase(g,source,WallpaperLayout.Canvas(source.Size,screen));
            for(int i=0;i<=8;i++)for(int j=0;j<=8;j++){
              int x=(screen.Width-1)*i/8,y=(screen.Height-1)*j/8;
              var pixel=target.GetPixel(x,y);
              check(pixel.A==255&&Math.Abs(pixel.R-(x-sky.Left)*240.0/sky.Width)<4&&
                Math.Abs(pixel.G-(y-sky.Top)*243.0/sky.Height)<4,"single source at "+screen+" "+x+","+y+" "+pixel);
            }
          }
        }
      }
      string temp=Path.Combine(Path.GetTempPath(),"KOT-frames-"+Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(temp);
      try{
        string normal=Sample(temp,480,270),narrow=Sample(Path.Combine(temp,"narrow"),320,256),
          wide=Sample(Path.Combine(temp,"wide"),800,250);
        check(WallpaperLayout.SourceFor(normal,new Size(300,220))==narrow,"nearest sufficient narrow source");
        check(WallpaperLayout.SourceFor(normal,new Size(323,250))==normal,"reject insufficient width");
        check(WallpaperLayout.SourceFor(normal,new Size(310,260))==normal,"reject insufficient height");
        check(WallpaperLayout.SourceFor(normal,new Size(456,185))==wide,"nearest sufficient wide source");
        check(WallpaperLayout.SourceFor(normal,new Size(1280,360))==wide,"least enlargement when none fit");
        check(WallpaperLayout.SourceFor(Path.Combine(temp,"day.jpg"),new Size(300,220))==Path.Combine(temp,"day.jpg"),"stay in phase");
        CheckLayers(temp,check);
        CheckRenders(temp,check);
      }finally{UpdateTests.CleanFixture(temp);}
    }

    static void CheckLayers(string temp,Action<bool,string> check){
      string app=AppDomain.CurrentDomain.BaseDirectory;
      var right=new DisplayTarget("right",new Rectangle(1920,0,1280,1024),new Rectangle(1920,0,1280,984));
      var left=new DisplayTarget(new Size(1920,1080));
      var layers=new WallpaperLayers();
      var draft=layers.Copy();
      draft.Desktop.Set(false,right.Id,new LayerPosition{X=.6,Y=.55,Scale=82});
      draft.Desktop.Set(true,"",new LayerPosition{X=.7,Y=.85,Scale=73});
      draft.Desktop.CatOpacity=46;draft.Desktop.Signature=false;
      var saved=draft.Copy();
      var settings=Path.Combine(temp,"settings.json");
      File.WriteAllText(settings,"{\"Mode\":2,\"Fixed\":1}");
      var session=new Session(null,app,temp);
      check(session.Config.Layers.Desktop.Signature&&session.Config.Layers.Lock.Ring,"legacy defaults");
      var legacy=session.Config.Layers.Desktop;
      check(legacy.RingEffect.Speed==100&&legacy.RingEffect.Tint==0&&legacy.Lines.Density==1&&legacy.Lines.PauseMs==0,"legacy effects");
      saved.Desktop.RingEffect=new PulseSettings{Tint=2,Speed=155,Brightness=75,Thickness=130,Glow=50};
      saved.Desktop.Lines=new LineSettings{Tint=3,Speed=175,Brightness=200,Thickness=250,Glow=300,PauseMs=450,Density=4};
      check(legacy.Stars.Size==100&&legacy.Stars.Speed==100&&legacy.Stars.Brightness==100,"legacy star settings");
      saved.Desktop.Stars=new StarSettings{Size=170,Speed=0,Brightness=285};
      session.Select(Mode.Base,Phase.Dawn,false,0,0,DateTimeOffset.Now,layers:saved);
      var reopened=new Session(null,app,temp).Config.Layers.Desktop;
      var json=new System.Web.Script.Serialization.JavaScriptSerializer();
      check(json.Serialize(reopened.Stars)==json.Serialize(saved.Desktop.Stars),"star settings survive restart");
      check(json.Serialize(reopened.RingEffect)==json.Serialize(saved.Desktop.RingEffect)&&
        json.Serialize(reopened.Lines)==json.Serialize(saved.Desktop.Lines),"effect settings survive session restart");
      File.WriteAllText(settings,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new Preferences{Layers=saved}));
      saved=new Session(null,app,temp).Config.Layers;
        layers.Desktop.RingOpacity=65;layers.Desktop.ShadeOpacity=32;
        using(var editor=new LayerEditor(app,Phase.Dawn,true,layers,new System.Collections.Generic.List<DisplayTarget>{left,right})){
        var combo=(System.Windows.Forms.ComboBox)editor.Controls.Find("LayerMonitor",true)[0];
        ((System.Windows.Forms.ComboBox)editor.Controls.Find("RingTint",true)[0]).SelectedIndex=2;
        check(editor.Draft.Desktop.RingEffect.Tint==2&&editor.Draft.Desktop.Lines.Tint==0&&
          layers.Desktop.RingEffect.Tint==0&&editor.Draft.Lock.RingEffect.Tint==0,"effect draft isolation");
        combo.SelectedIndex=1;
        var scope=(System.Windows.Forms.ComboBox)editor.Controls.Find("LayerScope",true)[0];
        scope.SelectedIndex=1;
        check(editor.Draft.Desktop!=layers.Desktop&&editor.Draft.Lock!=layers.Lock,"editor only owns draft");
          var ring=(System.Windows.Forms.CheckBox)editor.Controls.Find("RingVisible",true)[0];
          ring.Checked=false;
          check(!editor.Draft.Desktop.Ring&&editor.Draft.Desktop.Cat&&editor.Draft.Lock.Ring&&layers.Desktop.Ring,
            "ring switch leaves cat, lock and saved settings alone");
        using(var bitmap=new Bitmap(editor.Width,editor.Height)){
          editor.DrawToBitmap(bitmap,editor.ClientRectangle);
          check(editor.Controls.Find("LayerPreview",true)[0].Width>400,"usable monitor preview");
        }
          var motion=(System.Windows.Forms.CheckBox)editor.Controls.Find("WallpaperAnimation",true)[0];
          check(editor.Ambient&&!ring.Checked,"hiding ring does not change animation setting");
          motion.Checked=false;
          ring.Checked=true;
          check(!editor.Ambient&&editor.Draft.Desktop.Ring,"disabling lines and stars leaves the ring visible");
          check(editor.Draft.Desktop.RingOpacity==65&&editor.Draft.Desktop.ShadeOpacity==32,"restore ring opacities");
      }
      var p=new LayerGeometry(right,saved.Desktop,right.Size);
      check(p.Group.Left+p.Group.Width/2==768&&p.Group.Top+p.Group.Height/2==563,"manual monitor coordinates");
      check(saved.Desktop.Get(false,left.Id).Scale==100&&saved.Desktop.Get(true,"another").Scale==73&&
        saved.Lock.Signature&&saved.Lock.CatOpacity==100&&layers.Desktop.Signature,"independent layouts and draft");
      var rotated=new DisplayTarget(right.Id,new Rectangle(-1024,0,1024,1280),new Rectangle(-1024,0,1024,1220));
      saved.Desktop.Set(false,right.Id,new LayerPosition{X=1.4,Y=-1,Scale=500});
      var clipped=new LayerGeometry(rotated,saved.Desktop,rotated.Size);
      check(new Rectangle(Point.Empty,rotated.Size).Contains(clipped.Group),"clamp after reconnect");
      var center=new LayerGeometry(right,layers.Desktop,right.Size);
      using(var original=new Bitmap(1280,1024))
      using(var arcs=new Bitmap(1280,1024))
      using(var pulses=new Bitmap(1280,1024)){
        using(var g=Graphics.FromImage(original))NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,1.5,true,right.Work);
        using(var g=Graphics.FromImage(arcs))NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,1.5,true,right.Work,ring:reopened.RingEffect);
        using(var g=Graphics.FromImage(pulses))NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,1.5,true,right.Work,lines:reopened.Lines);
        int changedRing=0,changedLines=0;
        for(int y=0;y<1024;y+=3)for(int x=0;x<1280;x+=3){
          Color before=original.GetPixel(x,y);
          if(before!=arcs.GetPixel(x,y)){
            if(y<150||y>875)throw new Exception("ring affects lines");
            changedRing++;
          }
          if(before!=pulses.GetPixel(x,y)){
            if(y>210&&y<765)throw new Exception("lines affect ring");
            changedLines++;
          }
        }
        check(changedRing>100&&changedLines>100,"both effects change independently");
      }
      using(var noContour=new Bitmap(1280,1024))
      using(var noTrack=new Bitmap(1280,1024))
      using(var g=Graphics.FromImage(noContour))
      using(var h=Graphics.FromImage(noTrack)){
        NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,0,false,right.Work,lines:new LineSettings{Contour=false,TrackTint=6});
        NeonPulse.PaintV7(h,center.Canvas,Phase.Dawn,0,false,right.Work,lines:new LineSettings{Track=false,ContourTint=2,ContourWidth=175});
        Color track=noContour.GetPixel(60,128),outline=noTrack.GetPixel(60,128);
        check(track.A>130&&track.R>track.G&&outline.A>130&&outline.B>outline.R,
          "disabling the outline preserves the track and disabling the track preserves the outline");
        g.Clear(Color.Transparent);
        var pulseOnly=new LineSettings{Contour=false,Track=false};
        NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,0,false,right.Work,lines:pulseOnly);
        check(noContour.GetPixel(60,128).A==0,"both stationary strokes can be hidden");
        NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,1.5,false,right.Work,lines:pulseOnly);
        bool pulse=false;
        for(int y=90;y<220&&!pulse;y++)for(int x=0;x<410&&!pulse;x++)pulse=noContour.GetPixel(x,y).A>50;
        check(pulse,"moving impulse is still drawn without stationary strokes");
      }
      using(var lines=new Bitmap(1280,1024))
      using(var g=Graphics.FromImage(lines)){
        NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,1.5,false,right.Work);
        foreach(int x in new[]{60,1220}){
          check(lines.GetPixel(x,128).A>130&&lines.GetPixel(x,856).A>130,"top and bottom strokes "+x);
        }
        g.Clear(Color.Transparent);
        for(int i=0;i<12;i++)NeonPulse.PaintV7(g,center.Canvas,Phase.Dawn,i*.4,false,right.Work,lines:reopened.Lines);
        check(lines.GetPixel(60,856).A>130&&lines.GetPixel(1220,856).A>130,"max glow visible above taskbar");
        for(int y=984;y<1024;y++)for(int x=0;x<1280;x++)
          if(lines.GetPixel(x,y).A!=0)throw new Exception("glow overlaps taskbar");
      }
      string still=Looks.ApplyImagePath(app,Phase.Dawn);
      string edited=WallpaperLayout.NativeFrame(still,right,draft.Desktop,temp);
      check(edited!=WallpaperLayout.NativeFrame(still,right,layers.Desktop,temp),"layout-specific cache");
      check(edited!=WallpaperLayout.NativeFrame(still,right,draft.Desktop,temp,true),"separate lock frame");
        var off=new LayerStyle{Ring=false};
        var clear=new LayerStyle{RingOpacity=0,ShadeOpacity=0};
        byte[] catOnly=File.ReadAllBytes(WallpaperLayout.NativeFrame(still,right,clear,temp));
        foreach(bool locked in new[]{false,true}){
          var path=WallpaperLayout.NativeFrame(still,right,off,temp,locked);
          check(catOnly.SequenceEqual(File.ReadAllBytes(path)),"no ring or shade in "+(locked?"lock":"desktop")+" frame");
        }
        check(!catOnly.SequenceEqual(File.ReadAllBytes(WallpaperLayout.NativeFrame(still,right,
          new LayerStyle{Ring=false,Cat=false},temp))),"cat remains visible without ring");
        // Day has no animated stars; compare a ring-free live frame to the still plus the independent traces.
        using(var art=WallpaperArt.Open(Looks.ImagePath(app,Phase.Day)))
        foreach(var size in new[]{right.Size,new Size(480,384)}){
          using(var live=new WallpaperFrame(art,size,Color.Black,right.Size,off,right))
          using(var reference=new WallpaperFrame(art,size,Color.Black,right.Size,clear,right))
          using(var actual=new Bitmap(size.Width,size.Height))
          using(var expected=new Bitmap(size.Width,size.Height)){
            using(var g=Graphics.FromImage(actual))live.Paint(g,Phase.Day,2.5,true,true);
            using(var g=Graphics.FromImage(expected)){
              reference.Paint(g,Phase.Day,0,true,false);
              var geometry=new LayerGeometry(right,clear,size);
              NeonPulse.PaintV7(g,geometry.Canvas,Phase.Day,2.5,false,geometry.Work);
            }
            for(int y=0;y<size.Height;y+=5)for(int x=0;x<size.Width;x+=5)
              if(actual.GetPixel(x,y)!=expected.GetPixel(x,y))throw new Exception("live traces missing or ring residue in frame "+size);
          }
        }
      using(var art=WallpaperArt.Open(Looks.ImagePath(app,Phase.Night)))
      using(var frame=new WallpaperFrame(art,right.Size,Color.Black,right.Size,layers.Desktop,right))
      using(var enabled=new Bitmap(1280,1024))
      using(var disabled=new Bitmap(1280,1024))
      using(var later=new Bitmap(1280,1024)){
        using(var g=Graphics.FromImage(enabled))frame.Paint(g,Phase.Night,1.5,true,true,true);
        using(var g=Graphics.FromImage(disabled))frame.Paint(g,Phase.Night,1.5,true,true,false);
        using(var g=Graphics.FromImage(later))frame.Paint(g,Phase.Night,2.7,true,true,false);
        check(enabled.GetPixel(60,128)!=disabled.GetPixel(60,128)&&disabled.GetPixel(60,128)==later.GetPixel(60,128),"side traces only with ambient enabled");
        bool ringMoves=false;
        for(int y=255;y<770&&!ringMoves;y+=4)for(int x=390;x<890&&!ringMoves;x+=4)
          ringMoves=disabled.GetPixel(x,y)!=later.GetPixel(x,y);
        check(ringMoves,"central motion is preserved with lines and stars off");
        int skyChanges=0;
        for(int y=5;y<96;y++)for(int x=0;x<1280;x++){
          if(enabled.GetPixel(x,y)!=disabled.GetPixel(x,y))skyChanges++;
          if(disabled.GetPixel(x,y)!=later.GetPixel(x,y))throw new Exception("stars still twinkle when disabled");
        }
        check(skyChanges>0,"night stars twinkle only with ambient enabled");
        layers.Desktop.Stars.Speed=0;
        using(var g=Graphics.FromImage(later))frame.Paint(g,Phase.Night,1.5,true,true,true);
        for(int y=5;y<96;y++)for(int x=0;x<1280;x++)
          if(later.GetPixel(x,y)!=disabled.GetPixel(x,y))throw new Exception("speed zero should keep only the painted stars");
        layers.Desktop.Stars.Brightness=0;
        using(var hiddenStars=new WallpaperFrame(art,right.Size,Color.Black,right.Size,layers.Desktop,right))
        using(var g=Graphics.FromImage(later))hiddenStars.Paint(g,Phase.Night,1.5,true,true,true);
        int removed=0;
        for(int y=5;y<96;y++)for(int x=0;x<1280;x++)
          if(later.GetPixel(x,y).GetBrightness()<disabled.GetPixel(x,y).GetBrightness()-.05f)removed++;
        check(removed>0,"zero brightness removes stars from the baked sky");
        check(enabled.GetPixel(60,128)==later.GetPixel(60,128),"star brightness does not disable lines");
        layers.Desktop.Stars.Brightness=100;layers.Desktop.Stars.Speed=50;
        using(var g=Graphics.FromImage(later))frame.Paint(g,Phase.Night,3,true,true,true);
        for(int y=5;y<96;y++)for(int x=0;x<1280;x++)
          if(later.GetPixel(x,y)!=enabled.GetPixel(x,y))throw new Exception("half speed stars at double time");
        layers.Desktop.Stars.Size=250;
        using(var g=Graphics.FromImage(later))frame.Paint(g,Phase.Night,3,true,true,true);
        int enlarged=0;
        for(int y=5;y<96;y++)for(int x=0;x<1280;x++)if(later.GetPixel(x,y)!=disabled.GetPixel(x,y))enlarged++;
        check(enlarged>skyChanges,"larger star highlights cover more pixels");
      }
      foreach(Phase phase in Enum.GetValues(typeof(Phase))){
        using(var art=WallpaperArt.Open(Looks.ImagePath(app,phase)))
        using(var frame=new WallpaperFrame(art,right.Size,Color.Black,right.Size,
          new LayerStyle{Cat=false,Ring=false,Signature=false},right))
        using(var hidden=new Bitmap(1280,1024))
        using(var expected=new Bitmap(1280,1024)){
          check(art.Shade!=null&&art.Signature!=null&&art.Foreground!=null,"original layers "+phase);
          using(var g=Graphics.FromImage(hidden))frame.Paint(g,phase,0,true,false);
          using(var g=Graphics.FromImage(expected))WallpaperLayout.PaintBase(g,art.Background,WallpaperLayout.Canvas(art.Size,right.Size));
          for(int y=0;y<1024;y+=11)for(int x=0;x<1280;x+=11)
            if(hidden.GetPixel(x,y)!=expected.GetPixel(x,y))throw new Exception("layer remains on "+phase);
        }
      }
    }

    static string Sample(string folder,int w,int h){
      Directory.CreateDirectory(folder);
      string path=Path.Combine(folder,"dawn.jpg");
      using(var bitmap=new Bitmap(w,h))bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Jpeg);
      return path;
    }

    static void CheckRenders(string temp,Action<bool,string> check){
      string app=AppDomain.CurrentDomain.BaseDirectory,flat=Looks.ImagePath(app,Phase.Dawn),still=Looks.ApplyImagePath(app,Phase.Dawn);
      string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows","monitor-frames",Looks.ArtPack);
      string old=Path.Combine(cache,Looks.ArtPack+"_dawn_1280x1024_123v3.jpg");
      Phase phase;
        check(!WallpaperLayout.Matches(old.Replace("v3.jpg","v4.jpg"),still),"v4 excluded");
        check(!WallpaperLayout.Matches(old.Replace("v3.jpg","v5.jpg"),still),"v5 ring cache excluded");
      check(WallpaperLayout.TryCachedPhase(old,out phase)&&phase==Phase.Dawn&&!WallpaperLayout.Matches(old,still),"v3 only for migration");
      string oldCache=Path.Combine(temp,"cache-prune"),oldPack=Path.Combine(oldCache,Looks.ArtPack);
      Directory.CreateDirectory(oldPack);
      string keep=null,remove=null;
      for(int i=0;i<67;i++){
        string file=Path.Combine(oldPack,Looks.ArtPack+"_dawn_1920x1080_"+i+"v6.jpg");
        File.WriteAllText(file,"frame");
        File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddHours(-i-1));
        if(i==65)keep=file;
        if(i==66)remove=file;
      }
      string foreign=Path.Combine(oldPack,"foreign.jpg");
      File.WriteAllText(foreign,"original");
      WallpaperLayout.TrimFrames(new[]{keep},oldCache);
      check(File.Exists(keep)&&!File.Exists(remove)&&File.Exists(foreign),"cache trim retains protected and unmanaged files");
      using(var card=new ViewCard("KOT",Color.White)){
        var picture=card.Controls.Find("WallpaperPreview",true)[0];
        card.Size=new Size(498,380);
        foreach(Size screen in new[]{new Size(1280,1024),new Size(1920,1080),new Size(5120,1440),new Size(1080,1920),new Size(1733,997)}){
          string path=WallpaperLayout.NativeFrame(still,screen,temp);
          check(path!=still&&WallpaperLayout.Matches(Path.Combine(cache,Path.GetFileName(path)),still),"current static frame "+screen);
          check(path==WallpaperLayout.NativeFrame(still,screen,temp),"cache hit "+screen);
          card.Present(new WallpaperView{Path=flat},"",screen);
          using(var art=WallpaperArt.Open(WallpaperLayout.SourceFor(flat,screen)))
          using(var frame=new WallpaperFrame(art,screen,Color.Magenta))
          using(var live=new Bitmap(screen.Width,screen.Height))
          using(var native=new Bitmap(path))
          using(var animated=new Bitmap(picture.Width,picture.Height))
          using(var preview=new Bitmap(picture.Width,picture.Height)){
            check((long)native.Width*screen.Height==(long)native.Height*screen.Width,"static aspect "+screen);
            using(var g=Graphics.FromImage(live))frame.Paint(g,Phase.Dawn,2.5,true,true);
            card.Animate(Phase.Dawn,true);
            picture.DrawToBitmap(animated,picture.ClientRectangle);
            card.Animate(null,true,Phase.Dawn);
            picture.DrawToBitmap(preview,picture.ClientRectangle);
            double zoom=Math.Min(preview.Width/(double)screen.Width,preview.Height/(double)screen.Height);
            int w=(int)Math.Round(screen.Width*zoom),h=(int)Math.Round(screen.Height*zoom);
            using(var a=new Bitmap(native,w,h))
            using(var b=new Bitmap(live,w,h)){
              long motion=0,cardDiff=0,movingDiff=0;
              for(int y=0;y<h;y+=3)for(int x=0;x<w;x+=3){
                motion+=Diff(a.GetPixel(x,y),b.GetPixel(x,y));
                int px=(preview.Width-w)/2+x,py=(preview.Height-h)/2+y;
                // Compare the average of each sampled cell so thin ink lines don't alias.
                int dx=Math.Min(3,w-x),dy=Math.Min(3,h-y);
                cardDiff+=Diff(Mean(a,x,y,dx,dy),Mean(preview,px,py,dx,dy));
                movingDiff+=Diff(Mean(b,x,y,dx,dy),Mean(animated,px,py,dx,dy));
              }
              check(motion*3.0/(w*h)<9,"live crop "+screen+" "+motion*3.0/(w*h));
              check(cardDiff*3.0/(w*h)<12,"preview crop "+screen+" "+cardDiff*3.0/(w*h));
              check(movingDiff*3.0/(w*h)<12,"animated preview crop "+screen+" "+movingDiff*3.0/(w*h));
            }
          }
        }
      }
    }
    static Color Mean(Bitmap image,int x,int y,int w,int h){
      int r=0,g=0,b=0,n=w*h;
      for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++){
        Color c=image.GetPixel(i,j);
        r+=c.R;g+=c.G;b+=c.B;
      }
      return Color.FromArgb(r/n,g/n,b/n);
    }
    static int Diff(Color a,Color b){return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);}
  }
}
