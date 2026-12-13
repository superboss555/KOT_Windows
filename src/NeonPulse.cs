using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace KOT {
  internal static class NeonPulse {
    const double Turn = Math.PI * 2;
    static readonly Color[,] Palette = {
      { RGB(0xffbe80), RGB(0xff62bd), RGB(0x75faff) },
      { RGB(0xffde38), RGB(0x22dfff), RGB(0xca46f5) },
      { RGB(0xffb067), RGB(0xff448d), RGB(0x9b72ff) },
      { RGB(0xff48cd), RGB(0x37d9ff), RGB(0xf2ff75) }
    };
    static readonly Color[] DaySignal = { RGB(0xad21f0), RGB(0x007eff), RGB(0xea1397), RGB(0x00a1ef) };
    static readonly float[][] Traces = {
      new[]{.018f,.30f, .13f,.30f, .19f,.21f, .285f,.21f},
      new[]{.012f,.70f, .115f,.70f, .174f,.78f, .291f,.78f},
      new[]{.982f,.29f, .867f,.29f, .805f,.20f, .716f,.20f},
      new[]{.985f,.70f, .879f,.70f, .824f,.78f, .717f,.78f}
    };
    static readonly float[] Stars = {
      .105f,.14f, .20f,.11f, .285f,.15f, .093f,.43f, .187f,.38f, .28f,.48f,
      .13f,.58f, .216f,.66f, .255f,.59f, .079f,.82f, .273f,.85f,
      .875f,.13f, .798f,.14f, .729f,.11f, .898f,.43f, .809f,.39f, .722f,.46f,
      .856f,.57f, .772f,.63f, .736f,.60f, .901f,.82f, .738f,.85f
    };

    internal static void Paint(Graphics g, Rectangle area, Phase phase, double seconds, bool drawRing = true) {
      if(area.Width < 10 || area.Height < 10) return;
      var previous = g.SmoothingMode;
      var offset = g.PixelOffsetMode;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      try {
        float scale = Math.Max(.6f, Math.Min(area.Width/1920f, area.Height/1080f));
        int pal = (int)phase;
        using(var p = new Pen(Color.White)){
          p.StartCap=LineCap.Round; p.EndCap=LineCap.Round; p.LineJoin=LineJoin.Round;
          if(drawRing)DrawRing(g,area,p,pal,seconds,scale);
          DrawTraces(g,area,p,pal,seconds,scale);
          if(phase!=Phase.Day)DrawStars(g,area,p,seconds,scale);
        }
      } finally { g.SmoothingMode=previous;g.PixelOffsetMode=offset; }
    }



    internal static void PaintRing(Graphics g, Rectangle area, Phase phase, double seconds) {
      if(area.Width<10||area.Height<10)return;
      var smoothing=g.SmoothingMode;
      var offset=g.PixelOffsetMode;
      g.SmoothingMode=SmoothingMode.AntiAlias;
      g.PixelOffsetMode=PixelOffsetMode.HighQuality;
      try {
        using(var p=new Pen(Color.White)){
          float scale=Math.Max(.6f,Math.Min(area.Width/1920f,area.Height/1080f));
          DrawRing(g,area,p,(int)phase,seconds,scale);
        }
      } finally {g.SmoothingMode=smoothing;g.PixelOffsetMode=offset;}
    }

    // Мягкий градиент проходит по фону внутри диска; силуэт рисуется следующим слоем.
    internal static void PaintInterior(Graphics g,Rectangle area,Phase phase,double seconds){
      if(area.Width<10||area.Height<10)return;
      float r=Math.Min(area.Width,area.Height)*.265f;
      float cx=area.Left+area.Width*.5f,cy=area.Top+area.Height*.5f;
      float y=cy+(float)Math.Sin(seconds*Turn/20-.47)*r*1.24f;
      float h=r*.225f;
      if(y-h*.62f>=cy+r||y+h*.38f<=cy-r)return;
      RectangleF band=new RectangleF(cx-r,y-h*.62f,r*2,h);
      Color tint=Palette[(int)phase,1];
      Color peak=Mix(tint,Color.White,.55f);
      bool daylight=phase==Phase.Day;
      var state=g.Save();
      try{
        using(var disk=new GraphicsPath())
        using(var glow=new LinearGradientBrush(band,Color.Transparent,Color.Transparent,90f)){
          disk.AddEllipse(cx-r,cy-r,r*2,r*2);
          g.SetClip(disk,CombineMode.Intersect);
          var gradient=new ColorBlend(6);
          gradient.Positions=new[]{0f,.31f,.56f,.67f,.80f,1f};
          gradient.Colors=new[]{Color.FromArgb(0,tint),Color.FromArgb(daylight?23:21,tint),
            Color.FromArgb(daylight?52:48,tint),Color.FromArgb(daylight?92:103,peak),
            Color.FromArgb(33,tint),Color.FromArgb(0,tint)};
          glow.InterpolationColors=gradient;
          g.FillRectangle(glow,band);
        }
      }finally{g.Restore(state);}
    }

    // Одна окружность; световые зоны меняют длину, скорость и яркость на той же линии.
    static void DrawRing(Graphics g,Rectangle a,Pen p,int pal,double t,float u){
      float radius=Math.Min(a.Height,a.Width)*.275f;
      var bounds=new RectangleF(a.Left+a.Width*.5f-radius,a.Top+a.Height*.5f-radius,radius*2,radius*2);
      Color accent=Palette[pal,2];
      if(pal==(int)Phase.Day)accent=RGB(0x9f43dc);
      p.StartCap=p.EndCap=LineCap.Flat;
      p.Color=Color.FromArgb(22,accent);p.Width=14*u;g.DrawEllipse(p,bounds);
      p.Color=Color.FromArgb(60,accent);p.Width=6*u;g.DrawEllipse(p,bounds);
      p.Color=Color.FromArgb(182,accent);p.Width=2.4f*u;g.DrawEllipse(p,bounds);
      float rotation=(float)(t*11.8%360);
      for(int i=0;i<3;i++){
        float center=rotation-86+i*120+(float)(Math.Sin(t*Turn/(23+6*i)+i*1.9)*11);
        float span=(float)(71+27*Math.Sin(t*Turn/(14+5*i)+i*2.4));
        float strength=(float)(.79+.13*Math.Sin(t*Turn/(13+5*i)+i*1.3));
        float width=(float)(1.1+.6*Math.Sin(t*Turn/(9+4*i)+i*2.1));
        Color c=Mix(Palette[pal,i],Color.White,(float)(.16+.13*Math.Sin(t*Turn/(20+7*i)+i)));
        const int slices=20;
        for(int j=0;j<slices;j++){
          float q=(j+.5f)/slices;
          float edge=(float)Math.Sin(q*Math.PI);
          float glow=edge*edge*strength;
          float start=center-span*.5f+span*j/slices;
          float sweep=span/slices+.20f;
          Arc(g,p,bounds,start,sweep,c,(int)(79*glow),(5f+width*glow)*u);
          Arc(g,p,bounds,start,sweep,Mix(c,Color.White,.36f*glow),(int)(246*glow),(2.5f+width*glow)*u);
        }
      }
      p.StartCap=p.EndCap=LineCap.Round;
    }

    // Импульсы синхронно пробегают по четырём длинным линиям по краям.
    internal struct StarPoint {
      internal readonly float X,Y,Radius;
      internal StarPoint(float x,float y,float radius){X=x;Y=y;Radius=radius;}
    }

    internal static void PaintV7Sky(Graphics g,Rectangle area,Phase phase,double seconds,StarPoint[] stars){
      if(phase==Phase.Day||stars==null||stars.Length==0)return;
      var smoothing=g.SmoothingMode;
      g.SmoothingMode=SmoothingMode.AntiAlias;
      try{
        using(var brush=new SolidBrush(Color.White)){
          for(int i=0;i<stars.Length;i++){
            StarPoint p=stars[i];
            double angle=seconds*Turn/(3.9+(i%13)*.31)+i*2.399963;
            float brightness=(float)(.5+.5*Math.Sin(angle));
            brightness*=brightness;
            if(brightness<.12f)continue;
            float radius=Math.Max(.64f, p.Radius*area.Height)*(.87f+.33f*brightness);
            float x=X(area,p.X),y=Y(area,p.Y);
            brush.Color=Color.FromArgb((int)(22*brightness),205,212,255);
            g.FillEllipse(brush,x-radius*1.8f,y-radius*1.8f,radius*3.6f,radius*3.6f);
            brush.Color=Color.FromArgb((int)(82*brightness),246,244,255);
            g.FillEllipse(brush,x-radius,y-radius,radius*2,radius*2);
          }
        }
      }finally{g.SmoothingMode=smoothing;}
    }

    internal static void PaintV7(Graphics g,Rectangle area,Phase phase,double seconds,bool drawRing,Rectangle? viewport=null){
      if(area.Width<10||area.Height<10)return;
      var smoothing=g.SmoothingMode;
      var offset=g.PixelOffsetMode;
      g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
      try{
        float scale=Math.Max(.6f,Math.Min(area.Width/1920f,area.Height/1080f));
        using(var pen=new Pen(Color.White)){
          pen.StartCap=pen.EndCap=LineCap.Flat;
          pen.LineJoin=LineJoin.Bevel;
          DrawTaperedTraces(g,area,viewport??area,pen,(int)phase,seconds,scale);
          if(drawRing)DrawConcentric(g,area,pen,(int)phase,seconds,scale);
        }
      }finally{g.SmoothingMode=smoothing;g.PixelOffsetMode=offset;}
    }

    internal static void PaintV7Ring(Graphics g,Rectangle area,Phase phase){
      if(area.Width<10||area.Height<10)return;
      var smoothing=g.SmoothingMode;
      var offset=g.PixelOffsetMode;
      g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
      try{
        float scale=Math.Max(.6f,Math.Min(area.Width/1920f,area.Height/1080f));
        using(var pen=new Pen(Color.White)){
          pen.StartCap=pen.EndCap=LineCap.Flat;
          DrawConcentric(g,area,pen,(int)phase,0,scale);
        }
      }finally{g.SmoothingMode=smoothing;g.PixelOffsetMode=offset;}
    }

    // Внешние дуги идут каждая по своей окружности и никогда не заходят на силуэт.
    static void DrawConcentric(Graphics g,Rectangle area,Pen pen,int pal,double seconds,float u){
      float cx=area.Left+area.Width*.5f,cy=area.Top+area.Height*.5f,side=Math.Min(area.Width,area.Height);
      float r=side*.275f;
      var core=new RectangleF(cx-r,cy-r,2*r,2*r);
      Color tone=pal==(int)Phase.Day?RGB(0x9957ca):Mix(Palette[pal,1],Palette[pal,2],.42f);
      pen.Color=Color.FromArgb(23,tone);pen.Width=10*u;g.DrawEllipse(pen,core);
      pen.Color=Color.FromArgb(52,tone);pen.Width=4.8f*u;g.DrawEllipse(pen,core);
      pen.Color=Color.FromArgb(155,tone);pen.Width=1.6f*u;g.DrawEllipse(pen,core);
      for(int i=0;i<3;i++){
        double breath=seconds*Turn/(17+i*6)+i*2.1;
        r=side*(.292f+.017f*i+.0031f*(float)Math.Sin(breath));
        var track=new RectangleF(cx-r,cy-r,2*r,2*r);
        float center=(float)((seconds*(i==1?-14.8:23.5-5.4*i)+9*Math.Sin(breath))%360)+i*117-84;
        float span=(float)(71+33*Math.Sin(seconds*Turn/(12.5+i*4.7)+i*2.23)+12*Math.Sin(breath));
        float width=(float)(1.91+.64*Math.Sin(seconds*Turn/(11.3+i*2.7)+i));
        Color c=Mix(Palette[pal,i],Color.White,(float)(.12+.12*Math.Sin(seconds*Turn/(29+i*11)+i)));
        pen.Color=Color.FromArgb(31,c);pen.Width=.85f*u;g.DrawEllipse(pen,track);
        const int slices=22;
        for(int j=0;j<slices;j++){
          float mid=(j+.5f)/slices;
          float taper=Math.Min(1,Math.Min(mid/.25f,(1-mid)/.28f));
          taper*=taper*(3-2*taper);
          float start=center-span*.5f+span*j/slices;
          float sweep=span/slices+.20f;
          Arc(g,pen,track,start,sweep,c,(int)(47*taper),(width*taper+5.5f)*u);
          Arc(g,pen,track,start,sweep,Mix(c,Color.White,.28f*taper),(int)(238*taper),(.65f+width*taper)*u);
        }
      }
    }

    // Сплошная трасса без круглых торцов; волна сужается и гаснет с обеих сторон.
    static void DrawTaperedTraces(Graphics g,Rectangle composition,Rectangle viewport,Pen p,int pal,double t,float u){
      // На узком экране линии идут над кругом и под ним, чтобы не пересекать кота.
      bool vertical=viewport.Width<viewport.Height*1.38 && viewport!=composition;
      float r=Math.Min(composition.Width,composition.Height)*.34f;
      float center=composition.Top+composition.Height*.5f;
      int top=Math.Max(1,(int)(center-r-viewport.Top)),bottom=Math.Max(1,(int)(viewport.Bottom-(center+r)));
      double period=t/3.75;
      float progress=(float)(period-Math.Floor(period));
      bool day=pal==(int)Phase.Day;
      for(int i=0;i<Traces.Length;i++){
        float[] path=Traces[i];
        Rectangle a=viewport;
        if(vertical){
          bool upper=(i&1)==0;
          a=new Rectangle(viewport.Left,upper?viewport.Top:viewport.Bottom-bottom,viewport.Width,upper?top:bottom);
        }
        Color c=day?DaySignal[i]:Palette[pal,(i+1)%3];
        p.Color=Color.FromArgb(day?146:93,c);p.Width=(day?2.2f:1.55f)*u;
        var points=new[]{new PointF(X(a,path[0]),Y(a,path[1])),new PointF(X(a,path[2]),Y(a,path[3])),
                         new PointF(X(a,path[4]),Y(a,path[5])),new PointF(X(a,path[6]),Y(a,path[7]))};
        g.DrawLines(p,points);
        float d1=Length(path,0,a),d2=Length(path,2,a),d3=Length(path,4,a),sum=d1+d2+d3;
        float span=.36f*sum;
        float front=(progress*1.55f-.075f)*sum;
        float back=front-span;
        if(front<=0||back>=sum)continue;
        const int pieces=19;
        float seam=Math.Min(span/pieces*.3f,1.4f*u);
        for(int j=0;j<pieces;j++){
          float pos=(j+.5f)/pieces;
          float fade=Math.Min(pos/.71f,(1-pos)/.29f);
          fade=fade*fade*(3-2*fade);
          float start=back+span*j/pieces,end=back+span*(j+1)/pieces;
          if(j>0)start-=seam;
          if(j+1<pieces)end+=seam;
          p.Color=Color.FromArgb((int)((day?104:74)*fade),c);
          p.Width=(1.2f+9.2f*fade)*u;
          Stroke(g,a,p,path,d1,d2,d3,start,end);
          p.Color=Color.FromArgb((int)(247*fade),Mix(c,Color.White,(day?.27f:.58f)*fade));
          p.Width=(.67f+(day?3.9f:3.0f)*fade)*u;
          Stroke(g,a,p,path,d1,d2,d3,start,end);
        }
      }
    }

    static void DrawTraces(Graphics g,Rectangle a,Pen p,int pal,double t,float u) {
      double progress=t/3.65;
      float main=(float)(progress-Math.Floor(progress));
      bool day=pal==(int)Phase.Day;
      for(int i=0;i<Traces.Length;i++){
        float[] path=Traces[i];
        Color c=day?DaySignal[i]:Palette[pal,(i+1)%3];
        float d1=Length(path,0,a),d2=Length(path,2,a),d3=Length(path,4,a);
        p.Color=Color.FromArgb(day?142:92,c);p.Width=(day?2.25f:1.5f)*u;
        Track(g,a,p,path);
        Burst(g,a,p,path,d1,d2,d3,c,main,.33f,u,day);
      }
    }
    static void Track(Graphics g,Rectangle a,Pen p,float[] path){
      for(int j=0;j<6;j+=2)
        g.DrawLine(p,X(a,path[j]),Y(a,path[j+1]),X(a,path[j+2]),Y(a,path[j+3]));
    }
    static void Burst(Graphics g,Rectangle a,Pen p,float[] path,float d1,float d2,float d3,
                      Color c,float progress,float span,float u,bool day){
      const int bands=7;
      float total=d1+d2+d3;
      float end=(progress*(1.14f+span)-.07f)*total;
      float tail=total*span;
      if(end<=0 || end-tail>=total)return;
      for(int k=0;k<bands;k++){
        float hi=end-tail*k/bands,lo=end-tail*(k+1)/bands;
        float Fade=(bands-k)/(float)bands;
        p.Color=Color.FromArgb((int)((day?145:97)*Fade),c);
        p.Width=(3.8f+8.8f*Fade)*u;
        Stroke(g,a,p,path,d1,d2,d3,lo,hi);
        p.Color=Color.FromArgb((int)(251*Fade),Mix(c,Color.White,day?.08f+.33f*Fade:.12f+.65f*Fade));
        p.Width=(1.5f+(day?3.5f:2.5f)*Fade)*u;
        Stroke(g,a,p,path,d1,d2,d3,lo,hi);
      }
    }

    static void DrawStars(Graphics g,Rectangle a,Pen p,double t,float u) {
      for(int i=0;i<Stars.Length;i+=2){
        double wave=.5+.5*Math.Sin(t*Turn/(2.3+(i%11)*.42)+i*2.687);
        float x=X(a,Stars[i]),y=Y(a,Stars[i+1]),r=(float)(1.4+4.6*wave*wave)*u;
        p.Color=Color.FromArgb((int)(35+157*wave*wave),Color.White);p.Width=Math.Max(1,1.2f*u);
        Cross(g,p,x,y,r);
      }
    }
    static void Cross(Graphics g,Pen p,float x,float y,float r){
      g.DrawLine(p,x-r,y,x+r,y);
      g.DrawLine(p,x,y-r,x,y+r);
    }

    static void Arc(Graphics g,Pen p,RectangleF r,float begin,float sweep,Color c,int alpha,float w){
      p.Color=Color.FromArgb(alpha,c);p.Width=w;g.DrawArc(p,r,begin,sweep);
    }
    static void Stroke(Graphics g,Rectangle a,Pen p,float[] path,float d1,float d2,float d3,float lo,float hi){
      Slice(g,a,p,path,0,d1,lo,hi);
      Slice(g,a,p,path,2,d2,lo-d1,hi-d1);
      Slice(g,a,p,path,4,d3,lo-d1-d2,hi-d1-d2);
    }
    static void Slice(Graphics g,Rectangle a,Pen p,float[] path,int j,float length,float lo,float hi){
      if(lo>=length||hi<=0) return;
      float x=X(a,path[j]),y=Y(a,path[j+1]),dx=X(a,path[j+2])-x,dy=Y(a,path[j+3])-y;
      float l=Math.Max(0,lo)/length,h=Math.Min(hi,length)/length;
      g.DrawLine(p,x+dx*l,y+dy*l,x+dx*h,y+dy*h);
    }
    static float Length(float[] path,int j,Rectangle a){
      float dx=(path[j+2]-path[j])*a.Width,dy=(path[j+3]-path[j+1])*a.Height;
      return (float)Math.Sqrt(dx*dx+dy*dy);
    }
    static float X(Rectangle a,float x){return a.Left+a.Width*x;}
    static float Y(Rectangle a,float y){return a.Top+a.Height*y;}
    static Color RGB(int hex){return Color.FromArgb(hex>>16,hex>>8&255,hex&255);}
    static Color Mix(Color a,Color b,float t){
      return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
    }
  }
}



