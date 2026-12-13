using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace KOT {
  // Неподвижный фон рисуется один раз. На каждом кадре обновляется только полоса.
  internal sealed class LoadingScene:IDisposable {
    static readonly Color Ink=Color.FromArgb(241,232,91), Cyan=Color.FromArgb(68,218,234),
      Magenta=Color.FromArgb(231,92,205), Muted=Color.FromArgb(146,154,186),
      Violet=Color.FromArgb(56,38,94), Night=Color.FromArgb(9,8,17);
    readonly Bitmap backdrop;
    readonly float zoom,left,top;
    public Rectangle BarArea {get;private set;}
    public LoadingScene(Size size){
      zoom=Math.Min(size.Width/960f,size.Height/540f);
      left=(size.Width-960*zoom)/2;top=(size.Height-540*zoom)/2;
      BarArea=Rectangle.Ceiling(new RectangleF(left+289*zoom,top+327*zoom,382*zoom,41*zoom));
      backdrop=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppPArgb);
      using(var g=Graphics.FromImage(backdrop)){
        var bounds=new Rectangle(Point.Empty,size);
        using(var wash=new LinearGradientBrush(bounds,Color.FromArgb(21,12,34),Night,31f))
          g.FillRectangle(wash,bounds);
        g.TranslateTransform(left,top);g.ScaleTransform(zoom,zoom);g.SmoothingMode=SmoothingMode.AntiAlias;
        Static(g);
      }
    }
    static PointF[] Points(params float[] xy){
      var p=new PointF[xy.Length/2];for(int i=0;i<p.Length;i++)p[i]=new PointF(xy[i*2],xy[i*2+1]);return p;
    }
    static void Line(Graphics g,Color color,float width,params float[] coords){
      using(var pen=new Pen(color,width))g.DrawLines(pen,Points(coords));
    }
    static void Shape(Graphics g,Color solid,Color border,float width,params float[] coords){
      var shape=Points(coords);
      using(var b=new SolidBrush(solid))g.FillPolygon(b,shape);
      using(var p=new Pen(border,width))g.DrawPolygon(p,shape);
    }
    static void Label(Graphics g,string text,Rectangle bounds,string family,float size,FontStyle style,Color color,TextFormatFlags align){
      using(var font=new Font(family,size,style,GraphicsUnit.Pixel)){
        // GDI+ сохраняет масштаб логических координат на разных экранах.
        using(var fmt=new StringFormat{Alignment=(align&TextFormatFlags.HorizontalCenter)!=0?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
        using(var b=new SolidBrush(color))g.DrawString(text,font,b,bounds,fmt);
      }
    }
    static void Mascot(Graphics g){
      var state=g.Save();
      try{
        g.TranslateTransform(480,168);
        var box=new RectangleF(-41,-28,82,57);
        var contour=Points(-39,-23,-35,-25,-18,-13,18,-13,35,-25,39,-23,
          39,1,33,14,19,24,7,28,-7,28,-19,24,-33,14,-39,1);
        using(var face=new SolidBrush(Color.FromArgb(19,17,32)))
        using(var edge=new LinearGradientBrush(box,Color.FromArgb(79,213,233),Color.FromArgb(221,99,205),0f))
        using(var halo=new Pen(Color.FromArgb(44,139,95,214),4f))
        using(var rim=new Pen(edge,1.55f)){
          halo.LineJoin=rim.LineJoin=LineJoin.Bevel;
          g.DrawPolygon(halo,contour);
          g.FillPolygon(face,contour);
          g.DrawPolygon(rim,contour);
        }
        Line(g,Color.FromArgb(90,Cyan),1.05f,-33,-12,-33,-17,-24,-11);
        Line(g,Color.FromArgb(90,Magenta),1.05f,33,-12,33,-17,24,-11);
        for(int side=-1;side<=1;side+=2){
          var eye=Points(side*27,-1,side*23,-2,side*10,3,side*13,8,side*23,7);
          using(var light=new LinearGradientBrush(new RectangleF(-29,-3,58,13),
            Color.FromArgb(174,251,255),Color.FromArgb(41,191,221),90f))
          using(var glow=new Pen(Color.FromArgb(52,Cyan),3f)){
            glow.LineJoin=LineJoin.Bevel;g.DrawPolygon(glow,eye);
            g.FillPolygon(light,eye);
          }
        }
        using(var pink=new SolidBrush(Magenta))
          g.FillPolygon(pink,Points(-4.5f,13,4.5f,13,5.6f,14.5f,0,19,-5.6f,14.5f));
      }finally{g.Restore(state);}
    }
    static void Static(Graphics g){
      var center=TextFormatFlags.HorizontalCenter;
      var left=TextFormatFlags.Left;
      for(int i=0;i<15;i++){
        var dim=Color.FromArgb(31,25,51);
        Line(g,dim,1,54,87+i*27,126,87+i*27);
        Line(g,dim,1,830,70+i*27,905,70+i*27);
      }
      Line(g,Violet,1,35,119,35,63,66,32,203,32);
      Line(g,Violet,1,926,418,926,477,895,508,760,508);
      Line(g,Color.FromArgb(75,43,112),2,48,116,48,68,68,48,109,48);
      Line(g,Color.FromArgb(38,74,88),2,913,430,913,472,891,494,850,494);
      Line(g,Color.FromArgb(49,46,81),1,36,442,168,442,208,403,253,403);
      Line(g,Color.FromArgb(49,46,81),1,710,154,761,154,807,107,924,107);
      Line(g,Color.FromArgb(32,111,134),2,91,442,151,442);
      Line(g,Color.FromArgb(127,50,105),2,834,107,890,107);
      Label(g,"KOT / WINDOWS",new Rectangle(75,52,140,30),"Consolas",12,FontStyle.Regular,Muted,left);
      Shape(g,Color.FromArgb(23,17,38),Violet,1,271,142,297,116,662,116,689,143,689,373,663,397,298,397,271,370);
      Line(g,Color.FromArgb(137,61,122),2,272,177,272,142,298,116,348,116);
      Line(g,Color.FromArgb(39,136,151),2,688,344,688,373,662,397,618,397);
      Mascot(g);
      Label(g,"KOT",new Rectangle(299,198,368,66),"Segoe UI",59,FontStyle.Bold|FontStyle.Italic,Color.FromArgb(39,100,117),center);
      Label(g,"KOT",new Rectangle(296,195,368,66),"Segoe UI",59,FontStyle.Bold|FontStyle.Italic,Ink,center);
      Label(g,"ПРИМЕНЯЕМ ОФОРМЛЕНИЕ",new Rectangle(302,273,356,41),"Segoe UI",18,FontStyle.Bold,Color.FromArgb(190,188,218),center);
      Shape(g,Color.FromArgb(12,10,23),Color.FromArgb(87,60,121),1,
        302,334,661,334,661,346,656,352,300,352,300,337);
      Line(g,Color.FromArgb(45,105,120),1,309,357,409,357);
      Line(g,Color.FromArgb(99,47,107),1,551,357,651,357);
      Label(g,"// KOT  OVERLAY",new Rectangle(760,477,130,20),"Consolas",11,FontStyle.Regular,Muted,left);
    }
    public void Paint(Graphics g,double progress){
      g.DrawImageUnscaled(backdrop,0,0);
      var state=g.Save();
      try{
        g.TranslateTransform(left,top);g.ScaleTransform(zoom,zoom);
        const int segments=24;const float gap=2.2f, total=348;
        float step=total/segments;
        double value=Math.Min(1,Math.Max(0,progress))*segments;
        using(var empty=new SolidBrush(Color.FromArgb(38,31,59)))
        using(var fill=new LinearGradientBrush(new RectangleF(306,338,total,10),Color.FromArgb(95,200,217),Ink,0f)){
          for(int i=0;i<segments;i++){
            float x=306+i*step;
            g.FillRectangle(empty,x,339,step-gap,8);
            float covered=(float)Math.Min(1,Math.Max(0,value-i));
            if(covered>0)g.FillRectangle(fill,x,339,(step-gap)*covered,8);
          }
        }
      }finally{g.Restore(state);}
    }
    public void Dispose(){backdrop.Dispose();}
  }
}
