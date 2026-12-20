using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace KOT {
  internal static class WallpaperLayout {
    const string CacheVersion="v6";
    static readonly Regex CachedName=new Regex(@"^(?<pack>neon(?:-[a-z0-9]+)?)_(?<phase>dawn|day|dusk|night)_[0-9]+x[0-9]+_[a-z0-9]+\.jpg$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static string CacheRoot{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows","monitor-frames");}}

    internal static string PackFolder(string path){
      string folder=Path.GetDirectoryName(path);
      if(String.Equals(Path.GetFileName(folder),"static",StringComparison.OrdinalIgnoreCase))folder=Path.GetDirectoryName(folder);
      string family=Path.GetFileName(folder);
      return family=="narrow"||family=="wide"?Path.GetDirectoryName(folder):folder;
    }

    // Обычная композиция лежит в корне набора. Сравниваем только ту же фазу той же сцены.
    internal static string SourceFor(string flat,Size screen){
      string folder=Path.GetDirectoryName(flat),name=Path.GetFileName(flat);
      string narrow=Path.Combine(folder,"narrow",name),wide=Path.Combine(folder,"wide",name);
      if(!File.Exists(narrow)&&!File.Exists(wide))return flat;
      string best=flat;
      double scale=Double.MaxValue,crop=Double.MaxValue;
      foreach(string path in new[]{flat,narrow,wide}){
        if(!File.Exists(path))continue;
        using(var file=File.OpenRead(path))
        using(var image=Image.FromStream(file,false,false)){
          double x=screen.Width/(double)image.Width,y=screen.Height/(double)image.Height;
          double upscale=Math.Max(1,Math.Max(x,y)),loss=Math.Max(x,y)/Math.Min(x,y);
          if(upscale<scale||upscale==scale&&loss<crop){best=path;scale=upscale;crop=loss;}
        }
      }
      return best;
    }

    internal static Rectangle Canvas(Size art,Size view,Size screen=default(Size)){
      if(!screen.IsEmpty&&screen!=view){
        Rectangle full=Canvas(art,screen);
        double sx=view.Width/(double)screen.Width,sy=view.Height/(double)screen.Height;
        return Rectangle.FromLTRB((int)Math.Round(full.Left*sx),(int)Math.Round(full.Top*sy),
          (int)Math.Round(full.Right*sx),(int)Math.Round(full.Bottom*sy));
      }
      double scale=Math.Max(view.Width/(double)art.Width,view.Height/(double)art.Height);
      int w=(int)Math.Round(art.Width*scale),h=(int)Math.Round(art.Height*scale);
      int x=(view.Width-w)/2,y=(view.Height-h)/2;
      // В исходниках 16:9 подпись занимает x=71–94%, y=86–93%. Не режем слово пополам.
      if(art.Width*9==art.Height*16){
        if(view.Width-x>.705*w&&view.Width-x<.96*w)
          x=view.Width-(int)Math.Round(w*(view.Width>=w*.69?.96:.705));
        if(view.Height-y>.85*h&&view.Height-y<.95*h)
          y=view.Height-(int)Math.Round(h*(view.Height>=h*.8?.95:.85));
      }
      return new Rectangle(x,y,w,h);
    }

    // Только отделяемые кот и кольцо могут быть меньше фона на крайних пропорциях.
    internal static Rectangle Focus(Rectangle canvas,Size view){
      int cx=canvas.X+canvas.Width/2,cy=canvas.Y+canvas.Height/2;
      int margin=Math.Min(Math.Min(cx,view.Width-cx),Math.Min(cy,view.Height-cy));
      double scale=Math.Min(margin,Math.Min(view.Width*.43,view.Height*.435))/(Math.Min(canvas.Width,canvas.Height)*.339);
      if(scale>=1)return canvas;
      int w=(int)Math.Round(canvas.Width*scale),h=(int)Math.Round(canvas.Height*scale);
      return new Rectangle(cx-w/2,cy-h/2,w,h);
    }

    internal static Rectangle PaintBase(Graphics g,Image art,Rectangle canvas){
      g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      g.PixelOffsetMode=PixelOffsetMode.Half;
      // Ядро GDI+ у границы иначе захватывает прозрачные пиксели за пределами исходника.
      RectangleF bounds=canvas;
      if(canvas.Size!=art.Size){
        float pad=1.75f/Math.Min(Math.Min(art.Width,art.Height),Math.Min(canvas.Width,canvas.Height));
        bounds.Inflate(bounds.Width*pad,bounds.Height*pad);
      }
      g.DrawImage(art,bounds);
      return Rectangle.Round(bounds);
    }

    internal static string NativeFrame(string source,Size screen,string cacheFolder){
      return NativeFrame(source,new DisplayTarget(screen),new LayerStyle(),cacheFolder);
    }
    internal static string NativeFrame(string source,DisplayTarget display,LayerStyle style,string cacheFolder=null,bool locked=false){
      Size screen=display.Size;
      if(screen.Width<64||screen.Height<64)return source;
      string root=PackFolder(source),pack=Path.GetFileName(root);
      string phase=Path.GetFileNameWithoutExtension(source).ToLowerInvariant();
      string selected=SourceFor(Path.Combine(root,phase+".jpg"),screen);
      string family=Path.GetDirectoryName(selected);
      string stamp=selected+"|"+display.Work+"|"+new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new object[]{
        style.Cat,style.Ring,style.Signature,style.CatOpacity,style.RingOpacity,style.ShadeOpacity,style.RingEffect,Math.Min(style.Stars.Brightness,100),
        style.Get(false,display.Id),style.Get(true,display.Id)});
      string foreground=Characters.Foreground(style,phase);
      stamp+="|"+foreground;
      foreach(string part in new[]{phase+".jpg","background/"+phase+".jpg","stars/"+phase+".txt","shade/"+phase+".png","foreground/"+foreground,"signature.png"})
        stamp+="|"+File.GetLastWriteTimeUtc(Path.Combine(family,part)).Ticks.ToString("x",CultureInfo.InvariantCulture);
      var backdrop=Backdrop.All[Backdrop.Index((Phase)Enum.Parse(typeof(Phase),phase,true),style)];
      if(!backdrop.Original)stamp+="|"+backdrop.FileName+"|"+File.GetLastWriteTimeUtc(Path.Combine(family,"background",backdrop.FileName)).Ticks;
      string token;
      using(var hash=System.Security.Cryptography.SHA256.Create())
        token=BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(stamp)),0,12).Replace("-","");
      string folder=Path.Combine(cacheFolder??CacheRoot,pack);
      Directory.CreateDirectory(folder);
      string target=Path.Combine(folder,pack+"_"+phase+"_"+screen.Width+"x"+screen.Height+"_"+(locked?"lock":"")+token+CacheVersion+".jpg");
      if(File.Exists(target))return target;
      double scale=Math.Min(1,Math.Sqrt(3840.0*2160/screen.Width/screen.Height));
      var view=new Size(Math.Max(1,(int)Math.Round(screen.Width*scale)),Math.Max(1,(int)Math.Round(screen.Height*scale)));
      string temporary=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
      try{
        using(var bitmap=new Bitmap(view.Width,view.Height,PixelFormat.Format24bppRgb))
        using(var graphics=Graphics.FromImage(bitmap)){
          using(var art=WallpaperArt.Open(selected,style:style))
          using(var frame=new WallpaperFrame(art,view,Color.Black,screen,style,display))
            frame.Paint(graphics,(Phase)Enum.Parse(typeof(Phase),phase,true),0,true,false);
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
    internal static void TrimFrames(System.Collections.Generic.IEnumerable<string> protectedPaths,string cacheFolder=null){
      string root=cacheFolder??CacheRoot;
      if(!Directory.Exists(root))return;
      Updates.SafeEntry(root);
      var keep=new System.Collections.Generic.HashSet<string>(protectedPaths,StringComparer.OrdinalIgnoreCase);
      var frames=new System.Collections.Generic.List<FileInfo>();
      foreach(var folder in new DirectoryInfo(root).EnumerateDirectories()){
        if((folder.Attributes&FileAttributes.ReparsePoint)!=0)continue;
        foreach(var file in folder.EnumerateFiles("*.jpg",SearchOption.TopDirectoryOnly)){
          Phase phase;string pack;
          if((file.Attributes&FileAttributes.ReparsePoint)==0&&TryCachedPhase(file.FullName,root,out phase,out pack))frames.Add(file);
        }
      }
      frames.Sort((a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
      long bytes=0;int count=0;
      foreach(var frame in frames){
        bytes+=frame.Length;
        if(++count<=64&&bytes<=256L*1024*1024||keep.Contains(frame.FullName)||
           frame.LastWriteTimeUtc>DateTime.UtcNow.AddMinutes(-10))continue;
        try{frame.Delete();}
        catch(IOException){}
        catch(UnauthorizedAccessException){}
      }
    }
    internal static bool IsLockFrame(string path){
      Phase phase;
      return TryCachedPhase(path,out phase)&&Path.GetFileName(path).IndexOf("_lock",StringComparison.OrdinalIgnoreCase)>=0;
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
        return !IsLockFrame(actual)&&actual.EndsWith(CacheVersion+".jpg",StringComparison.OrdinalIgnoreCase)&&
          TryCachedPhase(actual,CacheRoot,out phase,out pack)&&
          String.Equals(Path.GetFileName(PackFolder(expected)),pack,StringComparison.OrdinalIgnoreCase)&&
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
