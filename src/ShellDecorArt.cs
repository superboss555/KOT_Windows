using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KOT {
  // Цвета и срезы перенесены из Appearance и PosMenuItemUI оболочки Zorin.
  internal static class ShellDecorArt {
    static Color A(int alpha,int hex){return Color.FromArgb(alpha,(hex>>16)&255,(hex>>8)&255,hex&255);}
    static GraphicsPath Shape(Rectangle b,float cut){
      cut=Math.Min(cut,Math.Min(b.Width,b.Height)/3f);
      var p=new GraphicsPath();
      p.AddPolygon(new[]{new PointF(b.Left,b.Top+cut),new PointF(b.Left+cut,b.Top),
        new PointF(b.Right,b.Top),new PointF(b.Right,b.Bottom-cut),
        new PointF(b.Right-cut,b.Bottom),new PointF(b.Left,b.Bottom)});
      return p;
    }
    static void Plate(Graphics g,Rectangle area,int left,int right,int alpha,int edge,int end,int opacity,float cut){
      if(area.Width<5||area.Height<5)return;
      var state=g.Save();
      try{
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var shape=Shape(area,cut))
        using(var fill=new LinearGradientBrush(area,A(alpha,left),A(alpha,right),23f))
        using(var line=new LinearGradientBrush(area,A(opacity,edge),A(opacity,end),30f))
        using(var glow=new Pen(A(38,edge),3))
        using(var outline=new Pen(line,1.2f)){
          g.FillPath(fill,shape);g.DrawPath(glow,shape);g.DrawPath(outline,shape);
          using(var notch=new SolidBrush(A(Math.Min(220,opacity),edge))){
            var width=Math.Min(16,Math.Max(0,area.Width-(int)cut-5));
            if(width>0)g.FillRectangle(notch,area.X+cut+1,area.Y,width,1.7f);
          }
        }
      }finally{g.Restore(state);}
    }
    internal static void PaintItem(Graphics g,Rectangle area,bool selected){
      area.Inflate(-2,-2);
      if(selected)Plate(g,area,0x3f2664,0x701563,89,0x45e4ff,0xfcee0a,220,8);
      else Plate(g,area,0x123e77,0x452466,55,0x45e4ff,0x8456ef,156,7);
    }
    internal static void PaintPopup(Graphics g,Rectangle area,Rectangle hovered){
      area.Inflate(-2,-2);
      Plate(g,area,0x242040,0x47245d,49,0x45e4ff,0xe15bc9,190,12);
      if(!hovered.IsEmpty){
        var inner=area;inner.Inflate(-2,-2);
        var row=Rectangle.Intersect(inner,hovered);
        row.Inflate(-2,-1);
        Plate(g,row,0x1d3c78,0x701563,100,0x45e4ff,0xfcee0a,221,8);
      }
    }
  }
}
