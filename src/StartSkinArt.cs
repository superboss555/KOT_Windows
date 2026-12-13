using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KOT {
  // Только рисунок подложки: кнопки, подписи и события остаются у Windows.
  internal static class StartSkinArt {
    static readonly Color Violet=Color.FromArgb(171,105,255);
    static readonly Color Cyan=Color.FromArgb(66,235,255);
    static readonly Color Pink=Color.FromArgb(255,70,190);
    static readonly Color Acid=Color.FromArgb(235,255,126);

    internal static void PaintButton(Graphics g,Rectangle bounds,bool hot,bool open) {
      if(bounds.Width<10||bounds.Height<10)return;
      var state=g.Save();
      try{
        Prepare(g,bounds);
        float side=Math.Min(bounds.Width, bounds.Height)*.79f;
        g.TranslateTransform(bounds.X+(bounds.Width-side)*.5f,bounds.Y+(bounds.Height-side)*.5f);
        g.ScaleTransform(side/48f,side/48f);
        using(var brush=new SolidBrush(Color.FromArgb(18,13,36)))
        using(var p=new Pen(Violet,1.1f)){
          p.LineJoin=LineJoin.Bevel;
          p.StartCap=p.EndCap=LineCap.Flat;
          PointF[] plate={new PointF(8,1),new PointF(46,1),new PointF(47,39),new PointF(40,47),
            new PointF(1,47),new PointF(1,9)};
          brush.Color=open?Color.FromArgb(42,23,69):hot?Color.FromArgb(29,19,52):Color.FromArgb(18,13,36);
          g.FillPolygon(brush,plate);
          p.Color=open?Acid:hot?Cyan:Color.FromArgb(139,83,203);
          g.DrawPolygon(p,plate);
          var head=new[]{new PointF(10,26),new PointF(9,8),new PointF(19,15),new PointF(29,15),
            new PointF(39,8),new PointF(38,26),new PointF(36,33),new PointF(29,39),
            new PointF(19,39),new PointF(12,33)};
          brush.Color=open?Color.FromArgb(67,38,108):Color.FromArgb(42,25,74);
          g.FillPolygon(brush,head);
          p.Color=Color.FromArgb(78,Violet);p.Width=5f;
          g.DrawPolygon(p,head);
          p.Color=Violet;p.Width=2f;
          g.DrawPolygon(p,head);
          p.Color=Cyan;p.Width=1.8f;
          g.DrawLines(p,new[]{new PointF(10,15),new PointF(10,9),new PointF(18,15)});
          g.DrawLines(p,new[]{new PointF(30,15),new PointF(39,8),new PointF(38.5f,15)});
          brush.Color=Acid;
          g.FillPolygon(brush,new[]{new PointF(14.5f,22),new PointF(21.4f,24.2f),new PointF(19.5f,28.2f),new PointF(15.7f,27.2f)});
          g.FillPolygon(brush,new[]{new PointF(26.6f,24.2f),new PointF(33.5f,22),new PointF(32.3f,27.2f),new PointF(28.5f,28.2f)});
          brush.Color=Pink;
          g.FillPolygon(brush,new[]{new PointF(21.8f,31),new PointF(26.2f,31),new PointF(24,33.6f)});
          p.Color=Color.FromArgb(200,Cyan);p.Width=1.3f;
          g.DrawLine(p,8,42,15,42);
          if(open){p.Color=Acid;g.DrawLine(p,34,42,40,42);}
        }
      }finally{g.Restore(state);}
    }

    internal static void PaintMenu(Graphics g,Rectangle bounds){
      if(bounds.Width<28||bounds.Height<28)return;
      var state=g.Save();
      try{
        Prepare(g,bounds);
        using(var veil=new SolidBrush(Color.FromArgb(24,90,31,128)))g.FillRectangle(veil,bounds);
        RectangleF r=RectangleF.Inflate(bounds,-2.1f,-2.1f);
        float corner=Math.Min(13f,Math.Min(r.Width,r.Height)*.11f);
        using(var edge=new GraphicsPath())
        using(var hue=new LinearGradientBrush(r,Color.FromArgb(196,Cyan),Color.FromArgb(190,Pink),35f)){
          edge.AddPolygon(new[]{new PointF(r.Left+corner,r.Top),new PointF(r.Right-corner,r.Top),
            new PointF(r.Right,r.Top+corner),new PointF(r.Right,r.Bottom-corner),
            new PointF(r.Right-corner,r.Bottom),new PointF(r.Left+corner,r.Bottom),
            new PointF(r.Left,r.Bottom-corner),new PointF(r.Left,r.Top+corner)});
          using(var halo=new Pen(Color.FromArgb(27,Violet),4f)){
            halo.LineJoin=LineJoin.Bevel;g.DrawPath(halo,edge);
          }
          using(var line=new Pen(hue,1.2f)){
            line.LineJoin=LineJoin.Bevel;g.DrawPath(line,edge);
          }
        }
      }finally{g.Restore(state);}
    }

    static void Prepare(Graphics g,Rectangle bounds){
      g.SetClip(bounds,CombineMode.Intersect);
      g.CompositingMode=CompositingMode.SourceOver;
      g.SmoothingMode=SmoothingMode.AntiAlias;
      g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    }
  }
}
