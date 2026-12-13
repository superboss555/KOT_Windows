using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace KOT {
  internal static class WallpaperLayout {
    const float OuterRadius=.339f;
    static readonly Regex CachedName=new Regex(@"^(?<pack>neon(?:-[a-z0-9]+)?)_(?<phase>dawn|day|dusk|night)_[0-9]+x[0-9]+_[a-z0-9]+\.jpg$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static string CacheRoot{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows","monitor-frames");}}

    // Масштаб не растягивает круг и оставляет запас для внешних дуг на узких/широких экранах.
    internal static Rectangle Canvas(Size art,Size view){
      double aw=Math.Max(1,art.Width),ah=Math.Max(1,art.Height);
      double cover=Math.Max(view.Width/aw,view.Height/ah);
      double safe=Math.Min(view.Width*.86,view.Height*.87)/(Math.Min(aw,ah)*OuterRadius*2);
      double scale=Math.Min(cover,safe);
      double displayAspect=view.Width/(double)Math.Max(1,view.Height), artAspect=aw/ah;
      // Сам рисунок и нижняя подпись помещаются целиком на широких/почти квадратных экранах.
      if(displayAspect>artAspect*1.13)scale=Math.Min(scale,view.Height/ah);
      else if(displayAspect>=1&&displayAspect<artAspect*.87)scale=Math.Min(scale,view.Width/aw);
      int w=Math.Max(1,(int)Math.Ceiling(aw*scale)),h=Math.Max(1,(int)Math.Ceiling(ah*scale));
      return new Rectangle((view.Width-w)/2,(view.Height-h)/2,w,h);
    }

    static bool Fits(Size view,Rectangle canvas){
      return canvas.Left<=0&&canvas.Top<=0&&canvas.Right>=view.Width&&canvas.Bottom>=view.Height;
    }

    internal static void PaintBase(Graphics g,Image art,Size view,Rectangle canvas,bool extend){
      g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      using(var sampling=new ImageAttributes()){
        sampling.SetWrapMode(WrapMode.TileFlipXY);
        if(extend&&!Fits(view,canvas)){
          int sw=art.Width,sh=art.Height,sx=Math.Max(2,sw/32),sy=Math.Max(2,sh/12);
          int top=Math.Max(0,canvas.Top),bottom=Math.Min(view.Height,canvas.Bottom);
          float by=(top-canvas.Top)*sh/(float)canvas.Height,bh=(bottom-top)*sh/(float)canvas.Height;
          if(canvas.Left>0)g.DrawImage(art,new[]{new PointF(canvas.Left,top),new PointF(0,top),new PointF(canvas.Left,bottom)},
            new RectangleF(0,by,sx,bh),GraphicsUnit.Pixel,sampling);
          if(canvas.Right<view.Width)g.DrawImage(art,new[]{new PointF(view.Width,top),new PointF(canvas.Right,top),new PointF(view.Width,bottom)},
            new RectangleF(sw-sx,by,sx,bh),GraphicsUnit.Pixel,sampling);
          float from=Math.Max(0,-canvas.Left)*sw/(float)canvas.Width;
          float width=Math.Min(sw-from,view.Width*sw/(float)canvas.Width);
          if(canvas.Top>0)g.DrawImage(art,new[]{new PointF(0,canvas.Top),new PointF(view.Width,canvas.Top),new PointF(0,0)},
            new RectangleF(from,0,width,sy),GraphicsUnit.Pixel,sampling);
          if(canvas.Bottom<view.Height)g.DrawImage(art,new[]{new PointF(0,view.Height),new PointF(view.Width,view.Height),new PointF(0,canvas.Bottom)},
            new RectangleF(from,sh-sy,width,sy),GraphicsUnit.Pixel,sampling);
          if(canvas.Left>0)Shade(g,new Rectangle(0,top,canvas.Left,bottom-top),0,true);
          if(canvas.Right<view.Width)Shade(g,new Rectangle(canvas.Right,top,view.Width-canvas.Right,bottom-top),0,false);
          if(canvas.Top>0)Shade(g,new Rectangle(0,0,view.Width,canvas.Top),90,true);
          if(canvas.Bottom<view.Height)Shade(g,new Rectangle(0,canvas.Bottom,view.Width,view.Height-canvas.Bottom),90,false);
        }
        g.DrawImage(art,canvas,0,0,art.Width,art.Height,GraphicsUnit.Pixel,sampling);
      }
    }

    static void Shade(Graphics g,Rectangle bounds,float angle,bool reverse){
      if(bounds.Width<1||bounds.Height<1)return;
      Color outside=Color.FromArgb(67,13,13,32),inside=Color.FromArgb(0,13,13,32);
      using(var shade=new LinearGradientBrush(bounds,reverse?outside:inside,reverse?inside:outside,angle))
        g.FillRectangle(shade,bounds);
    }

    // Формат 16:9 и другие пропорции, где круг цел, используют исходный файл без копий.
    internal static string NativeFrame(string source,Size screen){
      return NativeFrame(source,screen,CacheRoot);
    }
    internal static string NativeFrame(string source,Size screen,string cacheFolder){
      if(screen.Width<64||screen.Height<64)return source;
      using(var image=Image.FromFile(source)){
        if(Fits(screen,Canvas(image.Size,screen)))return source;
        double scale=Math.Min(1,Math.Min(3840.0/screen.Width,2160.0/screen.Height));
        var view=new Size(Math.Max(1,(int)Math.Round(screen.Width*scale)),Math.Max(1,(int)Math.Round(screen.Height*scale)));
        string pack=PackForSource(source),phase=Path.GetFileNameWithoutExtension(source).ToLowerInvariant();
        string token=File.GetLastWriteTimeUtc(source).Ticks.ToString("x",CultureInfo.InvariantCulture)+"v3";
        string folder=Path.Combine(cacheFolder,pack);
        Directory.CreateDirectory(folder);
        string target=Path.Combine(folder,pack+"_"+phase+"_"+view.Width+"x"+view.Height+"_"+token+".jpg");
        if(File.Exists(target))return target;
        string temporary=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try{
          using(var bitmap=new Bitmap(view.Width,view.Height,PixelFormat.Format24bppRgb))
          using(var graphics=Graphics.FromImage(bitmap)){
            PaintBase(graphics,image,view,Canvas(image.Size,view),true);
            var codec=Array.Find(ImageCodecInfo.GetImageEncoders(),c=>c.FormatID==ImageFormat.Jpeg.Guid);
            using(var quality=new EncoderParameters(1)){
              quality.Param[0]=new EncoderParameter(Encoder.Quality,92L);
              bitmap.Save(temporary,codec,quality);
            }
          }
          try{File.Move(temporary,target);}catch(IOException){if(!File.Exists(target))throw;}
          return target;
        }finally{if(File.Exists(temporary))File.Delete(temporary);}
      }
    }
    static string PackForSource(string path){
      string folder=Path.GetDirectoryName(path);
      if(String.Equals(Path.GetFileName(folder),"static",StringComparison.OrdinalIgnoreCase))folder=Path.GetDirectoryName(folder);
      return Path.GetFileName(folder);
    }
    internal static bool TryCachedPhase(string path,out Phase phase){
      string pack;
      return TryCachedPhase(path,CacheRoot,out phase,out pack);
    }
    internal static bool Matches(string actual,string expected){
      if(String.IsNullOrEmpty(actual)||String.IsNullOrEmpty(expected))return false;
      try{
        if(String.Equals(Path.GetFullPath(actual),Path.GetFullPath(expected),StringComparison.OrdinalIgnoreCase))return true;
        Phase phase;
        string pack;
        return TryCachedPhase(actual,CacheRoot,out phase,out pack)&&
          String.Equals(PackForSource(expected),pack,StringComparison.OrdinalIgnoreCase)&&
          String.Equals(Path.GetFileNameWithoutExtension(expected),phase.ToString(),StringComparison.OrdinalIgnoreCase);
      }catch(ArgumentException){return false;}
    }
    internal static bool TryCachedPhase(string path,string cacheFolder,out Phase phase,out string pack){
      phase=default(Phase);pack=null;
      if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path))return false;
      try{
        string file=Path.GetFullPath(path);
        string directory=Path.GetDirectoryName(file);
        string parent=Path.GetDirectoryName(directory);
        if(!String.Equals(parent,Path.GetFullPath(cacheFolder).TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase))return false;
        var m=CachedName.Match(Path.GetFileName(file));
        if(!m.Success)return false;
        pack=m.Groups["pack"].Value;
        return String.Equals(Path.GetFileName(directory),pack,StringComparison.OrdinalIgnoreCase)&&
          Enum.TryParse(m.Groups["phase"].Value,true,out phase);
      }catch(ArgumentException){return false;}
    }
  }
}
