using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace KOT {
  internal sealed class WallpaperArt:IDisposable {
    public readonly Bitmap Background, Foreground, Shade, Signature;
    public readonly bool UsesV7Motion;
    internal int Variant=-1;
    public NeonPulse.StarPoint[] PaintedStars {get;private set;}
    public Size Size { get { return Background.Size; } }

    WallpaperArt(Bitmap background,Bitmap foreground,bool v7,string stars,Bitmap shade=null,Bitmap signature=null){
      Shade=shade;Signature=signature;
      Background=background;Foreground=foreground;UsesV7Motion=v7;
      PaintedStars=v7?ReadStars(stars,background.Size):new NeonPulse.StarPoint[0];
    }
    public static WallpaperArt Open(string flat,bool layers=true,Backdrop backdrop=null,LayerStyle style=null){
      string folder=Path.GetDirectoryName(flat);
      string name=Path.GetFileName(flat);
      string pack=Path.GetFileName(WallpaperLayout.PackFolder(flat));
      bool v7=String.Equals(pack,"neon-v7",StringComparison.OrdinalIgnoreCase)||String.Equals(pack,"neon-v8",StringComparison.OrdinalIgnoreCase)||String.Equals(pack,Looks.ArtPack,StringComparison.OrdinalIgnoreCase);
      string stars=Path.Combine(folder,"stars",Path.ChangeExtension(name,".txt"));
      string back=Path.Combine(folder,"underlay",name);
      string front=Path.Combine(folder,"foreground",Characters.Foreground(style,Path.GetFileNameWithoutExtension(name)));
      int time=Array.IndexOf(Looks.Files,name);
      if(backdrop==null&&time>=0)backdrop=Backdrop.All[Backdrop.Index((Phase)time,style)];
      bool alternate=backdrop!=null&&!backdrop.Original;
      bool customSky=backdrop!=null&&backdrop.Place!=(int)backdrop.Time;
      string clean=Path.Combine(folder,"background",alternate?backdrop.FileName:name);
      if(alternate&&!File.Exists(clean))throw new FileNotFoundException("Нет выбранного фона.",clean);
      if(layers&&File.Exists(clean)){
        Bitmap scene=null,cat=null,shade=null,signature=null;
        try{
          scene=Load(clean);cat=Load(front);
          shade=Load(Path.Combine(folder,"shade",Path.ChangeExtension(name,".png")));
          signature=Load(Path.Combine(folder,"signature.png"));
          if(customSky){
            var scaled=new Bitmap(scene,cat.Size);
            scene.Dispose();scene=scaled;
            stars=null;
          }
          if(scene.Size!=cat.Size||scene.Size!=shade.Size)throw new InvalidDataException("Размеры слоёв не совпадают.");
          var result=new WallpaperArt(scene,cat,v7,stars,shade,signature);
          if(customSky){
            result.Variant=Array.IndexOf(Backdrop.All,backdrop);
            result.PaintedStars=backdrop.PaintStars(scene);
          }
          return result;
        }catch{
          foreach(var part in new[]{scene,cat,shade,signature})if(part!=null)part.Dispose();
          throw;
        }
      }
      if(layers&&File.Exists(back)&&File.Exists(front)){
        Bitmap under=null,over=null;
        try{
          under=Load(back);over=Load(front);
          if(under.Size==over.Size)return new WallpaperArt(under,over,v7,stars);
        }catch(IOException){}catch(ArgumentException){}
        if(under!=null)under.Dispose();
        if(over!=null)over.Dispose();
      }
      return new WallpaperArt(Load(flat),null,v7,stars);
    }
    // Координаты совпадают со звёздами исходного фона; анимация их не перемещает.
    static NeonPulse.StarPoint[] ReadStars(string path,Size image){
      var result=new List<NeonPulse.StarPoint>();
      if(path==null)return result.ToArray();
      if(String.Equals(Path.GetFileNameWithoutExtension(path),"day",StringComparison.OrdinalIgnoreCase))return result.ToArray();
      try{
        if(!File.Exists(path))return result.ToArray();
        foreach(string line in File.ReadLines(path)){
          if(result.Count>=512)break;
          string[] f=line.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
          float x,y,r;
          if(f.Length!=3||!Number(f[0],out x)||!Number(f[1],out y)||!Number(f[2],out r))continue;
          if(x<0||x>=image.Width||y<0||y>=image.Height||r<.4f||r>16f)continue;
          result.Add(new NeonPulse.StarPoint(x/image.Width,y/image.Height,r/image.Height));
        }
      }catch(IOException){}catch(UnauthorizedAccessException){}
      return result.ToArray();
    }
    static bool Number(string input,out float value){
      return Single.TryParse(input,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!Single.IsNaN(value)&&!Single.IsInfinity(value);
    }
    static Bitmap Load(string path){
      using(var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
      using(var image=Image.FromStream(stream,true)){
        var bitmap=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(bitmap)){
          g.CompositingMode=CompositingMode.SourceCopy;
          g.DrawImageUnscaled(image,0,0);
        }
        return bitmap;
      }
    }
    public void Dispose(){Background.Dispose();if(Foreground!=null)Foreground.Dispose();if(Shade!=null)Shade.Dispose();if(Signature!=null)Signature.Dispose();}
  }

  internal sealed class WallpaperFrame:IDisposable {
    readonly Bitmap background,foreground,signature;
    readonly Rectangle signatureArea;
    readonly int ringOpacity,shadeOpacity;
    readonly PulseSettings ringEffect;
    readonly LineSettings lines;
    readonly StarSettings starEffect;
    readonly Rectangle canvas,sky,viewport;
    readonly Point foregroundOrigin;
    readonly bool v7,ringVisible;
    readonly int variant;
    readonly NeonPulse.StarPoint[] stars;

    // Масштабируем слои один раз. На каждом кадре смешивается только область силуэта.
    public WallpaperFrame(WallpaperArt art,Size view,Color outside,Size screen=default(Size),LayerStyle style=null,DisplayTarget display=null){
      display=display??new DisplayTarget(screen.IsEmpty?view:screen);
      style=style??new LayerStyle();
      var geometry=new LayerGeometry(display,style,view);
      Rectangle crop=WallpaperLayout.Canvas(art.Size,view,display.Size);
      // These signs are on the left. The legacy right bias for baked-in signatures clips them.
      if(art.Variant>=0&&Backdrop.All[art.Variant].CenterCrop)crop.X=(view.Width-crop.Width)/2;
      canvas=art.Shade!=null?geometry.Canvas:art.Foreground==null?crop:WallpaperLayout.Focus(crop,view);
      variant=art.Variant;
      ringVisible=style.Ring;
      ringEffect=style.RingEffect;lines=style.Lines;starEffect=style.Stars;
      ringOpacity=style.RingOpacity;shadeOpacity=ringVisible?style.ShadeOpacity:0;
      viewport=geometry.Work;v7=art.UsesV7Motion;stars=art.PaintedStars;
      background=new Bitmap(view.Width,view.Height,PixelFormat.Format32bppPArgb);
      try{
        using(var g=Graphics.FromImage(background)){
          g.Clear(outside);
          if(stars.Length>0&&starEffect.Brightness<100){
            using(var dimmed=(Bitmap)art.Background.Clone()){
              NeonPulse.DimPaintedStars(dimmed,stars,starEffect.Brightness);
              sky=WallpaperLayout.PaintBase(g,dimmed,crop);
            }
          }else sky=WallpaperLayout.PaintBase(g,art.Background,crop);
          if(art.Shade!=null&&shadeOpacity>0)DrawLayer(g,art.Shade,canvas,shadeOpacity);
        }
        if(art.Signature!=null&&style.Signature){
          signatureArea=geometry.Signature;
          signature=new Bitmap(signatureArea.Width,signatureArea.Height,PixelFormat.Format32bppPArgb);
          using(var g=Graphics.FromImage(signature))DrawLayer(g,art.Signature,new Rectangle(Point.Empty,signature.Size),100);
        }
        if(art.Foreground==null||!style.Cat||style.CatOpacity==0)return;
        int radius=(int)Math.Ceiling(Math.Min(canvas.Width,canvas.Height)*.32);
        var central=new Rectangle(canvas.Left+canvas.Width/2-radius,canvas.Top+canvas.Height/2-radius,radius*2,radius*2);
        central=Rectangle.Intersect(central,new Rectangle(Point.Empty,view));
        if(central.Width<1||central.Height<1)return;
        foregroundOrigin=central.Location;
        foreground=new Bitmap(central.Width,central.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(foreground)){
          g.CompositingMode=CompositingMode.SourceCopy;
          DrawLayer(g,art.Foreground,new Rectangle(canvas.X-central.X,canvas.Y-central.Y,canvas.Width,canvas.Height),style.CatOpacity);
        }
      }catch{
        Dispose();
        throw;
      }
    }
    static void DrawLayer(Graphics g,Bitmap source,Rectangle target,int opacity){
      g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      g.PixelOffsetMode=PixelOffsetMode.Half;
      using(var attributes=new ImageAttributes()){
        if(opacity!=100)attributes.SetColorMatrix(new ColorMatrix{Matrix33=opacity/100f});
        g.DrawImage(source,target,0,0,source.Width,source.Height,GraphicsUnit.Pixel,attributes);
      }
    }
    public void Paint(Graphics g,Phase? phase,double elapsed,bool drawRing,bool moving,bool ambient=true){
      g.DrawImageUnscaled(background,0,0);
      if(v7&&phase.HasValue&&moving&&ambient)NeonPulse.PaintV7Sky(g,sky,phase.Value,elapsed,stars,starEffect,variant);
      if(phase.HasValue&&moving&&v7&&shadeOpacity>0)NeonPulse.PaintInterior(g,canvas,phase.Value,elapsed,shadeOpacity,ringEffect,variant);
      if(foreground!=null)g.DrawImageUnscaled(foreground,foregroundOrigin);
      drawRing=drawRing&&ringVisible&&ringOpacity>0;
      if(phase.HasValue&&moving){
        if(v7)NeonPulse.PaintV7(g,canvas,phase.Value,elapsed,drawRing,viewport,ringOpacity,ambient,ringEffect,lines,variant);
        else NeonPulse.Paint(g,canvas,phase.Value,elapsed,drawRing,ambient,lines);
      }else if(phase.HasValue&&drawRing){
        if(v7)NeonPulse.PaintV7Ring(g,canvas,phase.Value,ringOpacity,ringEffect,variant);
        else NeonPulse.PaintRing(g,canvas,phase.Value,0);
      }
      if(signature!=null)g.DrawImageUnscaled(signature,signatureArea.Location);
    }
    public void Dispose(){background.Dispose();if(foreground!=null)foreground.Dispose();if(signature!=null)signature.Dispose();}
  }
}
