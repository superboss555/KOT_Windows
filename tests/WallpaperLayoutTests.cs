using System;
using System.Drawing;

namespace KOT {
  internal static class WallpaperLayoutTests {
    internal static void Run(Action<bool,string> check){
      var original=new Size(2560,1440);
      var sizes=new[]{new Size(1280,720),new Size(1920,1080),new Size(3840,2160),
        new Size(1536,864),new Size(1280,1024),new Size(2560,1080),new Size(5120,1440),
        new Size(1080,1920),new Size(1440,2560),new Size(2048,2048)};
      foreach(Size screen in sizes){
        Rectangle a=WallpaperLayout.Canvas(original,screen);
        double radius=Math.Min(a.Width,a.Height)*.339,cx=a.Left+a.Width*.5,cy=a.Top+a.Height*.5;
        check(Math.Abs(a.Width/(double)a.Height-16.0/9)<.004
            &&cx-radius>=screen.Width*.065-1&&cx+radius<=screen.Width*.935+1
            &&cy-radius>=screen.Height*.06-1&&cy+radius<=screen.Height*.94+1,"whole unstretched artwork focus at "+screen);
      }
      foreach(Size screen in new[]{new Size(360,640),new Size(1280,360)}){
        using(var source=new Bitmap(480,270))
        using(var target=new Bitmap(screen.Width,screen.Height))
        using(var sg=Graphics.FromImage(source))
        using(var tg=Graphics.FromImage(target)){
          sg.Clear(Color.CadetBlue);
          WallpaperLayout.PaintBase(tg,source,screen,WallpaperLayout.Canvas(source.Size,screen),true);
          check(target.GetPixel(0,0).A==255&&target.GetPixel(screen.Width-1,0).A==255
            &&target.GetPixel(0,screen.Height-1).A==255&&target.GetPixel(screen.Width-1,screen.Height-1).A==255,
            "mirrored fill has no empty edges at "+screen);
        }
      }
    }
  }
}
