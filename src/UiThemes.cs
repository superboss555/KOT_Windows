using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace KOT {
  internal sealed class UiPalette {
    internal readonly string Key,Name,Caption;
    internal readonly Color Background,Surface,Text,Muted,Accent,Signal,Edge,Poster;
    UiPalette(string key,string name,string caption,int background,int surface,int text,int muted,int accent,int signal,int edge,int poster=-1){
      Key=key;Name=name;Caption=caption;
      Background=C(background);Surface=C(surface);Text=C(text);Muted=C(muted);
      Accent=C(accent);Signal=C(signal);Edge=C(edge);Poster=poster<0?Background:C(poster);
    }
    static Color C(int rgb){return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);}
    internal static readonly UiPalette[] All={
      new UiPalette("light","Светлая","Белые поверхности и спокойные синие акценты",0xf0f3f8,0xffffff,0x1b2537,0x49596f,0x2559c4,0x266587,0xaab7cc),
      new UiPalette("dark","Тёмная","Графитовые поверхности и мягкие холодные акценты",0x16181c,0x25282f,0xf2f4f8,0xb2b9c7,0x9fbcff,0x7dd6e2,0x515968),
      new UiPalette("voltage","Киберпанк · Высокое напряжение","Кислотный жёлтый и электрический синий",0x061c2e,0x0b3550,0xf4fcff,0xb6e7f7,0xffed00,0x00e5ff,0x1889c4,0xffed00),
      new UiPalette("nightcity","Киберпанк · Ночной город","Фиолетовый неон и лимонный жёлтый · исходный стиль",0x0f0d1b,0x1a152b,0xf6f1ff,0xb6a7d6,0xf1f987,0x6fe2ed,0x463465),
      new UiPalette("overdrive","Киберпанк · Неоновый разгон","Кислотные мята, розовый и лазерный синий",0x15103f,0x202471,0xf5f5ff,0xcad7ff,0x36ffc0,0x00e1ff,0xe934c7,0xff32d6)
    };
    internal static UiPalette Current=All[3];
    internal bool Classic{get{return Key=="light"||Key=="dark";}}
    internal Color ApplyOutline{get{
      switch(Key){
        case "overdrive":return C(0xbe007e);
        case "nightcity":return C(0x684994);
        case "dark":return C(0x5b6277);
        default:return Edge;
      }
    }}
    internal static Color Mix(Color a,Color b,double t){
      return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
    }
    internal static Color Map(Color c){
      var p=Current;
      if(p==All[3]||c==Color.Transparent||c.IsEmpty)return c;
      if(c.IsSystemColor)return c==SystemColors.WindowText||c==SystemColors.ControlText?p.Text:
        c==SystemColors.Window?p.Surface:p.Background;
      int rgb=c.ToArgb()&0xffffff;
      Color v;
      switch(rgb){
        case 0x0f0d1b:v=p.Background;break;
        case 0x1a152b:v=p.Surface;break;
        case 0xf6f1ff:v=p.Text;break;
        case 0xb6a7d6:v=p.Muted;break;
        case 0xf1f987:v=p.Accent;break;
        case 0x6fe2ed:v=p.Signal;break;
        case 0xb489ff:v=p.Key=="overdrive"?C(0xff57dc):p.Signal;break;
        case 0x392556:case 0x372750:case 0x352c2f:case 0x38302c:case 0x3b3328:
          v=Mix(p.Surface,p.Key=="overdrive"?C(0xff39ca):p.Accent,p.Classic?.15:.23);break;
        case 0x1b393c:v=Mix(p.Surface,p.Signal,.15);break;
        case 0xa7e7de:v=p.Signal;break;
        case 0x4c223c:v=Mix(p.Surface,C(0xf23c82),.22);break;
        default:
          if(c.R>220&&c.G<172&&c.B>130)v=p.Key=="light"?C(0xa12851):C(0xff90b4);
          else if(c.R>=220&&c.G>=200)v=p.Accent;
          else if(c.R>=105&&c.G<150)v=Mix(p.Edge,p.Signal,.42);
          else if(c.R>=61||c.B>=84)v=p.Edge;
          else if(c.R>=39)v=Mix(p.Surface,p.Edge,.22);
          else if(c.R>=21)v=Mix(p.Background,p.Surface,Math.Max(.25,Math.Min(1,(c.R-15)/14.0)));
          else v=p.Background;
          break;
      }
      return Color.FromArgb(c.A,v);
    }
    internal static UiPalette Read(string path){
      try{
        if(File.Exists(path)){
          string key=File.ReadAllText(path).Trim();
          foreach(var palette in All)if(palette.Key==key)return palette;
        }
      }catch(IOException){}catch(UnauthorizedAccessException){}
      return All[3];
    }
  }

  internal sealed class ThemeChrome:TableLayoutPanel {
    Bitmap backdrop;
    UiPalette cachedPalette;
    int cachedTop;
    internal ThemeChrome(){
      SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnPaintBackground(PaintEventArgs e){
      var palette=UiPalette.Current;
      var size=ClientSize;
      if(!UiThemeArt.Active(palette)||size.Width<1||size.Height<1){
        ClearBackdrop();
        base.OnPaintBackground(e);
        return;
      }
      int top=RowStyles.Count==0?0:Math.Min(size.Height,(int)RowStyles[0].Height);
      var art=new Rectangle(0,top,size.Width,size.Height-top);
      if((long)size.Width*size.Height>12000000){
        ClearBackdrop();
        base.OnPaintBackground(e);
        UiThemeArt.Backdrop(e.Graphics,art,palette);
        return;
      }
      if(backdrop==null||backdrop.Size!=size||cachedPalette!=palette||cachedTop!=top||
         backdrop.HorizontalResolution!=e.Graphics.DpiX||backdrop.VerticalResolution!=e.Graphics.DpiY){
        ClearBackdrop();
        backdrop=new Bitmap(size.Width,size.Height);
        backdrop.SetResolution(e.Graphics.DpiX,e.Graphics.DpiY);
        using(var canvas=Graphics.FromImage(backdrop)){
          canvas.Clear(palette.Poster);
          UiThemeArt.Backdrop(canvas,art,palette);
        }
        cachedPalette=palette;cachedTop=top;
      }
      e.Graphics.DrawImageUnscaled(backdrop,0,0);
    }
    void ClearBackdrop(){if(backdrop!=null){backdrop.Dispose();backdrop=null;}}
    protected override void Dispose(bool disposing){if(disposing)ClearBackdrop();base.Dispose(disposing);}
  }

  internal static class UiThemeArt {
    internal static bool HasBadge(UiPalette p){return p.Poster!=p.Background;}
    internal static bool Active(UiPalette p){return HasBadge(p)||p.Key=="nightcity";}

    internal static void Backdrop(Graphics g,Rectangle area,UiPalette p){
      if(!Active(p)||area.Width<1||area.Height<1)return;
      var state=g.Save();
      try{
        g.SetClip(area,CombineMode.Intersect);
        g.TranslateTransform(area.X,area.Y);
        float unit=g.DpiX/96f;
        g.ScaleTransform(unit,unit);
        float w=area.Width/unit,h=area.Height/unit;
        if(p.Key=="nightcity"){NightCity(g,w,h,p);return;}
        if(p.Key=="voltage"){
          using(var grid=new Pen(Color.FromArgb(42,p.Surface)))
          using(var trace=new Pen(Color.FromArgb(190,p.Surface),2))
          using(var terminal=new SolidBrush(p.Surface)){
            for(int y=16;y<h;y+=40)g.DrawLine(grid,0,y,w,y);
            for(int x=16;x<w;x+=40)g.DrawLine(grid,x,0,x,h);
            for(int i=0;i<6;i++){
              float y=h*(i+1)/7f, offset=12+i%3*16,reach=Math.Min(165,w*.22f);
              g.DrawLines(trace,new[]{new PointF(0,y),new PointF(offset,y),new PointF(offset+18,y-18),new PointF(reach,y-18)});
              g.FillRectangle(terminal,reach-2,y-20,5,5);
              g.DrawLines(trace,new[]{new PointF(w,y+14),new PointF(w-offset,y+14),new PointF(w-offset-18,y+32),new PointF(w-reach,y+32)});
              g.FillRectangle(terminal,w-reach-2,y+30,5,5);
            }
            for(int i=0;i<8;i++){
              float x=w-17-i*11;
              g.FillPolygon(terminal,new[]{new PointF(x,6),new PointF(x+5,6),new PointF(x-7,19),new PointF(x-12,19)});
            }
          }
        }else{
          using(var wash=new LinearGradientBrush(new RectangleF(0,0,w,h),p.Poster,UiPalette.Mix(p.Poster,p.Surface,.68),35f))
            g.FillRectangle(wash,0,0,w,h);
          g.SmoothingMode=SmoothingMode.AntiAlias;
          float radius=Math.Min(260,Math.Max(86,Math.Min(w*.24f,h*.65f)));
          for(int side=0;side<2;side++){
            float x=side==0?25:w-25,y=h*(side==0?.64f:.31f);
            for(int i=0;i<4;i++){
              float r=radius-i*15;
              Color neon=i%2==0?p.Accent:p.Signal;
              using(var glow=new Pen(Color.FromArgb(42,neon),8))
              using(var line=new Pen(Color.FromArgb(218,neon),i%2==0?2:1)){
                if(i==2)line.DashStyle=DashStyle.Dash;
                g.DrawArc(glow,x-r,y-r,r*2,r*2,side*180f-85+i*17,180-i*27);
                g.DrawArc(line,x-r,y-r,r*2,r*2,side*180f-85+i*17,180-i*27);
              }
            }
          }
          using(var beams=new Pen(Color.FromArgb(144,p.Accent),2)){
            g.DrawLine(beams,0,h*.75f,w*.23f,h*.43f);
            g.DrawLine(beams,w*.77f,h*.53f,w,h*.21f);
          }
          using(var dot=new SolidBrush(Color.FromArgb(188,p.Signal)))
            for(int i=0;i<8;i++)g.FillEllipse(dot,w-18-i*13,h-15,4,4);
        }
      }finally{g.Restore(state);}
    }

    static void NightCity(Graphics g,float w,float h,UiPalette p){
      using(var sky=new LinearGradientBrush(new RectangleF(0,0,w,h),p.Background,p.Background,90f)){
        sky.InterpolationColors=new ColorBlend{
          Positions=new[]{0f,.30f,.61f,.80f,1f},
          Colors=new[]{p.Background,Color.FromArgb(26,19,59),Color.FromArgb(64,30,84),Color.FromArgb(35,19,61),p.Background}
        };
        g.FillRectangle(sky,0,0,w,h);
      }
      var rng=new Random(2077);
      using(var star=new SolidBrush(Color.FromArgb(110,193,174,237)))
        for(int i=0;i<Math.Min(95,w/12);i++){
          float x=(float)rng.NextDouble()*w,y=15+(float)rng.NextDouble()*h*.47f;
          g.FillEllipse(star,x,y,i%9==0?2:1,i%9==0?2:1);
        }
      if(w>=690&&h>=300){
        float x=w-125,y=Math.Min(112,h*.17f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var ring=new Pen(Color.FromArgb(40,173,121,241)))
          for(int i=1;i<4;i++)g.DrawEllipse(ring,x-24-i*5,y-24-i*5,48+i*10,48+i*10);
        using(var moon=new SolidBrush(Color.FromArgb(122,190,157,243))){
          using(var disc=new GraphicsPath()){
            disc.AddEllipse(x-18,y-18,36,36);
            using(var shadow=new GraphicsPath()){
              shadow.AddEllipse(x-11,y-23,36,36);
              using(var crescent=new Region(disc)){crescent.Exclude(shadow);g.FillRegion(moon,crescent);}
            }
          }
        }
        g.SmoothingMode=SmoothingMode.None;
      }
      Color[] facades={Color.FromArgb(36,25,67),Color.FromArgb(24,21,51),Color.FromArgb(16,14,35)};
      Color[] neon={Color.FromArgb(105,179,157,231),Color.FromArgb(126,89,205,230),Color.FromArgb(97,242,124,205),Color.FromArgb(107,241,249,135)};
      var lamps=Array.ConvertAll(neon,c=>new SolidBrush(c));
      try{
        float baseY=h;
        for(int layer=0;layer<3;layer++){
          using(var wall=new SolidBrush(facades[layer]))
          using(var edge=new Pen(Color.FromArgb(81,115,91,171))){
            for(float x=-20;x<w;){
              int span=rng.Next(23+layer*6,51+layer*9),step=rng.Next(5,12);
              float rise=h*(layer==0?.38f:layer==1?.29f:.20f)*(0.45f+(float)rng.NextDouble()*.9f);
              float roof=baseY-rise,shoulder=roof+step;
              g.FillPolygon(wall,new[]{new PointF(x,baseY),new PointF(x,shoulder),new PointF(x+5,shoulder),
                new PointF(x+5,roof),new PointF(x+span-11,roof),new PointF(x+span-3,shoulder),
                new PointF(x+span,shoulder),new PointF(x+span,baseY)});
              if(layer>0){
                g.DrawLine(edge,x+5,roof,x+span-11,roof);
                if(rng.Next(4)==0){
                  float mast=x+span*.60f;
                  g.DrawLine(edge,mast,roof,mast,roof-15);
                  g.FillRectangle(lamps[2],mast-1,roof-16,3,2);
                }
                for(float y=shoulder+8;y<baseY-10;y+=9)
                  for(float col=x+5;col<x+span-5;col+=8)
                    if(rng.Next(5)==0)g.FillRectangle(lamps[rng.Next(lamps.Length)],col,y,4,2);
              }
              x+=span+rng.Next(3,9);
            }
          }
        }
      }finally{foreach(var lamp in lamps)lamp.Dispose();}
    }

    internal static void Badge(Graphics g,Rectangle bounds,Color background,UiPalette p){
      int unit=KotGeometry.Cut(g,2), right=bounds.Right-12*unit,y=bounds.Top+bounds.Height/2;
      Color ink=background==p.Accent?p.Background:p.Accent;
      Color signal=background==p.Accent?p.Background:p.Signal;
      using(var a=new Pen(ink,unit))
      using(var s=new Pen(signal,unit)){
        if(p.Key=="voltage"){
          for(int i=0;i<3;i++)g.DrawLine(i==2?s:a,right+i*2*unit,y+2*unit,right+(i*2+2)*unit,y-2*unit);
        }else{
          int d=5*unit;
          g.DrawArc(a,right,y-d/2,d,d,-100,245);
          g.DrawArc(s,right-unit,y-d/2-unit,d+2*unit,d+2*unit,75,178);
        }
      }
    }
  }

  internal sealed class ThemePage:Panel {
    readonly ThemeChoice[] buttons=new ThemeChoice[UiPalette.All.Length];
    readonly TableLayoutPanel card;
    readonly Label title,explanation;
    int dpi=96;
    internal ThemePage(Action<UiPalette> change){
      Name="ThemesPage";Dock=DockStyle.Fill;BackColor=MainForm.Bg;AutoScroll=true;
      card=new TableLayoutPanel{Dock=DockStyle.None,ColumnCount=1,RowCount=7,BackColor=MainForm.Panel,Name="ThemeChoices"};
      card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      title=MainForm.LabelFor("Темы приложения",MainForm.Ink);title.Font=new Font("Segoe UI",19,FontStyle.Bold);
      explanation=MainForm.LabelFor("Тема меняет только интерфейс KOT. Рабочий стол и обои остаются прежними.",MainForm.Muted);
      card.Controls.Add(title,0,0);card.Controls.Add(explanation,0,1);
      for(int i=0;i<buttons.Length;i++){
        var palette=UiPalette.All[i];var button=buttons[i]=new ThemeChoice(palette);
        button.Click+=(s,e)=>change(palette);
        card.Controls.Add(button,0,i+2);
      }
      Controls.Add(card);Resize+=(s,e)=>Arrange();
    }
    internal void SetDpi(int value){dpi=value;Arrange();}
    internal void Mark(UiPalette current){
      foreach(var choice in buttons)choice.Mark(current);
      KotGeometry.ClipPanel(card,P(15));
    }
    int P(int n){return (int)Math.Round(n*dpi/96.0);}
    void Arrange(){
      if(Width<30)return;
      int width=Math.Max(1,Math.Min(P(720),Width-P(38)));
      card.Padding=new Padding(P(14));
      card.RowStyles.Clear();
      card.RowStyles.Add(new RowStyle(SizeType.Absolute,P(45)));
      card.RowStyles.Add(new RowStyle(SizeType.Absolute,P(width<P(420)?48:36)));
      for(int i=0;i<buttons.Length;i++)card.RowStyles.Add(new RowStyle(SizeType.Absolute,P(58)));
      int height=P(28)+P(45)+P(width<P(420)?48:36)+buttons.Length*P(58);
      card.SetBounds(Math.Max(0,(Width-width)/2),P(20)+AutoScrollPosition.Y,width,height);
      AutoScrollMinSize=new Size(0,height+P(36));
      KotGeometry.ClipPanel(card,P(15));
    }
    sealed class ThemeChoice:Button {
      readonly UiPalette palette;
      bool selected,hover;
      internal ThemeChoice(UiPalette palette){
        this.palette=palette;Name="Theme-"+palette.Key;Text=palette.Name;AccessibleName=Text;
        AccessibleDescription=palette.Caption;Dock=DockStyle.Fill;Margin=new Padding(3,3,3,3);
        Cursor=Cursors.Hand;
        SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint,true);
      }
      internal void Mark(UiPalette current){
        selected=palette==current;
        AccessibleDescription=palette.Caption+(selected?" · выбрана":"");Invalidate();
      }
      protected override void OnPaint(PaintEventArgs e){
        var here=UiPalette.Current;var g=e.Graphics;
        g.Clear(Parent==null?here.Background:Parent.BackColor);
        if(Width<8||Height<8)return;
        var shape=KotGeometry.CutCorners(1,1,Width-2,Height-2,KotGeometry.Cut(g,9));
        using(var fill=new SolidBrush(selected||hover?UiPalette.Mix(here.Surface,here.Accent,.14):here.Background))g.FillPolygon(fill,shape);
        using(var edge=new Pen(selected||hover?here.Accent:here.Edge,KotGeometry.Stroke(g,selected)))g.DrawPolygon(edge,shape);
        int x=KotGeometry.Cut(g,13),chip=KotGeometry.Cut(g,16),right=Width-KotGeometry.Cut(g,11);
        int reserve=Width>265?(chip+4)*3:0;
        int lines=Font.Height+1;
        using(var bold=new Font(Font,FontStyle.Bold)){
          TextRenderer.DrawText(g,palette.Name,bold,new Rectangle(x,Height/2-lines,Math.Max(1,right-x-reserve),lines),here.Text,
            TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
        }
        TextRenderer.DrawText(g,palette.Caption,Font,new Rectangle(x,Height/2,Math.Max(1,right-x-reserve),lines),here.Muted,
          TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
        if(reserve>0){
          foreach(var color in new[]{palette.Poster,palette.Poster==palette.Accent?palette.Surface:palette.Accent,palette.Signal}){
            using(var ink=new SolidBrush(color))g.FillRectangle(ink,right-chip,Height/2-chip/2,chip,chip);
            using(var pen=new Pen(here.Edge))g.DrawRectangle(pen,right-chip,Height/2-chip/2,chip,chip);
            right-=chip+4;
          }
        }
        KotButton.DrawKeyboardCue(this,g);
      }
      protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
      protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
      protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
      protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    }
  }
}