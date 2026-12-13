using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace KOT {
  internal sealed class WallpaperArt:IDisposable {
    public readonly Bitmap Background, Foreground;
    public readonly bool UsesV7Motion;
    public readonly NeonPulse.StarPoint[] PaintedStars;
    public Size Size { get { return Background.Size; } }

    WallpaperArt(Bitmap background,Bitmap foreground,bool v7,string stars){
      Background=background;Foreground=foreground;UsesV7Motion=v7;
      PaintedStars=v7?ReadStars(stars,background.Size):new NeonPulse.StarPoint[0];
    }
    public static WallpaperArt Open(string flat,bool layers=true){
      string folder=Path.GetDirectoryName(flat);
      string name=Path.GetFileName(flat);
      string pack=Path.GetFileName(folder);
      bool v7=String.Equals(pack,"neon-v7",StringComparison.OrdinalIgnoreCase)||String.Equals(pack,"neon-v8",StringComparison.OrdinalIgnoreCase)||String.Equals(pack,Looks.ArtPack,StringComparison.OrdinalIgnoreCase);
      string stars=Path.Combine(folder,"stars",Path.ChangeExtension(name,".txt"));
      string back=Path.Combine(folder,"underlay",name);
      string front=Path.Combine(folder,"foreground",Path.ChangeExtension(name,".png"));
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
    public void Dispose(){Background.Dispose();if(Foreground!=null)Foreground.Dispose();}
  }

  internal sealed class WallpaperFrame:IDisposable {
    readonly Bitmap background,foreground;
    readonly Rectangle canvas,viewport;
    readonly Point foregroundOrigin;
    readonly bool v7;
    readonly NeonPulse.StarPoint[] stars;

    // Масштабируем слои один раз. На каждом кадре смешивается только область силуэта.
    public WallpaperFrame(WallpaperArt art,Size view,Color outside)
      :this(art,view,WallpaperLayout.Canvas(art.Size,view),outside,true){}
    public WallpaperFrame(WallpaperArt art,Size view,Rectangle canvas,Color outside)
      :this(art,view,canvas,outside,false){}
    private WallpaperFrame(WallpaperArt art,Size view,Rectangle canvas,Color outside,bool adaptive){
      this.canvas=canvas;viewport=adaptive?new Rectangle(Point.Empty,view):canvas;v7=art.UsesV7Motion;stars=art.PaintedStars;
      background=new Bitmap(view.Width,view.Height,PixelFormat.Format32bppPArgb);
      try{
        using(var g=Graphics.FromImage(background)){
          g.Clear(outside);WallpaperLayout.PaintBase(g,art.Background,view,canvas,adaptive);
        }
        if(art.Foreground==null)return;
        int radius=(int)Math.Ceiling(Math.Min(canvas.Width,canvas.Height)*.32);
        var central=new Rectangle(canvas.Left+canvas.Width/2-radius,canvas.Top+canvas.Height/2-radius,radius*2,radius*2);
        central=Rectangle.Intersect(central,new Rectangle(Point.Empty,view));
        if(central.Width<1||central.Height<1)return;
        foregroundOrigin=central.Location;
        foreground=new Bitmap(central.Width,central.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(foreground)){
          g.CompositingMode=CompositingMode.SourceCopy;
          g.InterpolationMode=InterpolationMode.HighQualityBicubic;
          g.DrawImage(art.Foreground, new Rectangle(canvas.X-central.X,canvas.Y-central.Y,canvas.Width,canvas.Height));
        }
      }catch{
        background.Dispose();
        if(foreground!=null)foreground.Dispose();
        throw;
      }
    }
    public void Paint(Graphics g,Phase? phase,double elapsed,bool drawRing,bool moving){
      g.DrawImageUnscaled(background,0,0);
      if(v7&&phase.HasValue&&moving)NeonPulse.PaintV7Sky(g,canvas,phase.Value,elapsed,stars);
      if(foreground!=null){
        if(phase.HasValue&&moving)NeonPulse.PaintInterior(g,canvas,phase.Value,elapsed);
        g.DrawImageUnscaled(foreground,foregroundOrigin);
      }
      if(!phase.HasValue)return;
      if(moving){
        if(v7)NeonPulse.PaintV7(g,canvas,phase.Value,elapsed,drawRing,viewport);
        else NeonPulse.Paint(g,canvas,phase.Value,elapsed,drawRing);
      }
      else if(drawRing){
        if(v7)NeonPulse.PaintV7Ring(g,canvas,phase.Value);
        else NeonPulse.PaintRing(g,canvas,phase.Value,0);
      }
    }
    public void Dispose(){background.Dispose();if(foreground!=null)foreground.Dispose();}
  }
}
