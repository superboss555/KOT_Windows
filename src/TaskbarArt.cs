using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KOT {
  internal static class TaskbarArt {
    static readonly Color Cyan=Color.FromArgb(45,242,255);
    static readonly Color Violet=Color.FromArgb(171,108,255);
    static readonly Color Pink=Color.FromArgb(255,70,195);
    static readonly Color Yellow=Color.FromArgb(236,255,126);

    // Только подложка и контур; надписи, значки и индикаторы Windows не перерисовываются.
    internal static void PaintPanel(Graphics g,Rectangle bounds){
      if(bounds.Width<14||bounds.Height<14)return;
      var state=g.Save();
      try{
        Setup(g,bounds);
        RectangleF r=RectangleF.Inflate(bounds,-1.3f,-1.3f);
        bool horizontal=r.Width>=r.Height;
        float c=Math.Min(13f,Math.Min(r.Width,r.Height)*.24f);
        using(var shape=Plate(r,c))
        using(var wash=new LinearGradientBrush(r,Color.FromArgb(45,17,24,66),Color.FromArgb(61,65,13,61),horizontal?0f:90f))
        using(var edge=new LinearGradientBrush(r,Color.FromArgb(190,Cyan),Color.FromArgb(185,Pink),horizontal?0f:90f)){
          edge.InterpolationColors=new ColorBlend{
            Positions=new[]{0f,.48f,1f},Colors=new[]{Color.FromArgb(187,Cyan),Color.FromArgb(148,Violet),Color.FromArgb(185,Pink)}
          };
          g.FillPath(wash,shape);
          using(var halo=new Pen(Color.FromArgb(32,Violet),3.1f)){halo.LineJoin=LineJoin.Bevel;g.DrawPath(halo,shape);}
          using(var core=new Pen(edge,1.05f)){core.LineJoin=LineJoin.Bevel;g.DrawPath(core,shape);}
        }
      }finally{g.Restore(state);}
    }

    internal static void PaintButton(Graphics g,Rectangle bounds,bool hovered,bool active,bool running){
      if(bounds.Width<14||bounds.Height<12||(!hovered&&!active&&!running))return;
      var state=g.Save();
      try{
        Setup(g,bounds);
        RectangleF r=RectangleF.Inflate(bounds,-1.3f,-1.3f);
        float cut=Math.Min(8.8f,Math.Min(r.Width,r.Height)*.23f);
        if(hovered||active){
          // Маскируем только маленькие углы штатной квадратной подсветки.
          using(var corner=new SolidBrush(Color.FromArgb(active?156:117,19,13,33))){
            g.FillPolygon(corner,new[]{new PointF(r.Left,r.Top),new PointF(r.Left+cut,r.Top),new PointF(r.Left,r.Top+cut)});
            g.FillPolygon(corner,new[]{new PointF(r.Right,r.Bottom),new PointF(r.Right-cut,r.Bottom),new PointF(r.Right,r.Bottom-cut)});
          }
          using(var plate=Plate(r,cut))
          using(var tint=new LinearGradientBrush(r,Color.FromArgb(active?55:31,31,155,183),Color.FromArgb(active?52:24,141,33,129),37f))
          using(var outline=new Pen(Color.FromArgb(active?232:145,Cyan),active?1.25f:1f)){
            outline.LineJoin=LineJoin.Bevel;
            g.FillPath(tint,plate);
            g.DrawPath(outline,plate);
          }
          using(var edge=new Pen(Color.FromArgb(active?241:194,Cyan),active?1.5f:1.08f)){
            edge.StartCap=edge.EndCap=LineCap.Flat;
            float x=r.Left+cut+1;
            g.DrawLine(edge,x,r.Top+.85f,x+Math.Min(18,r.Width*.28f),r.Top+.85f);
          }
        }
        if(active||running){
          float half=Math.Min(active?13f:9.5f, r.Width*(active?.24f:.19f));
          float x=r.X+r.Width*.5f,y=r.Bottom-1.9f;
          Color indicator=active?Yellow:Cyan;
          using(var pen=new Pen(Color.FromArgb(active?99:71,indicator),(active?4f:3f))){
            pen.StartCap=pen.EndCap=LineCap.Flat;
            g.DrawLine(pen,x-half,y,x+half,y);
            pen.Color=Color.FromArgb(active?250:210,indicator);pen.Width=active?2.2f:1.5f;
            g.DrawLine(pen,x-half,y,x+half,y);
          }
        }
      }finally{g.Restore(state);}
    }

    static GraphicsPath Plate(RectangleF r,float cut){
      var path=new GraphicsPath();
      path.AddPolygon(new[]{new PointF(r.Left,r.Top+cut),new PointF(r.Left+cut,r.Top),
        new PointF(r.Right,r.Top),new PointF(r.Right,r.Bottom-cut),
        new PointF(r.Right-cut,r.Bottom),new PointF(r.Left,r.Bottom)});
      return path;
    }

    static void Setup(Graphics g,Rectangle bounds){
      g.SetClip(bounds,CombineMode.Intersect);
      g.CompositingMode=CompositingMode.SourceOver;
      g.SmoothingMode=SmoothingMode.AntiAlias;
      g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    }
  }
}
