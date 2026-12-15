using System;
using System.Drawing;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace KOT {
  sealed class ModeTile:Button {
    readonly string title,summary;
    bool picked,hover;
    readonly Stopwatch hoverTime=new Stopwatch();
    public ModeTile(string title,string summary) {
      this.title=title;this.summary=summary;Text=title;AccessibleDescription=summary;
      Dock=DockStyle.Fill;Margin=new Padding(3);Cursor=Cursors.Hand;
      SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
    }
    public void Mark(bool selected){if(picked!=selected){picked=selected;Invalidate();}}
    protected override void OnMouseEnter(EventArgs e){hover=true;hoverTime.Restart();Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;hoverTime.Reset();Invalidate();base.OnMouseLeave(e);}
    internal void AnimateHover(){if(hover&&Enabled&&Visible)Invalidate();}
    internal static void PaintHover(Graphics g,int width,int height,double seconds){
      int inset=KotGeometry.Cut(g,14);
      int lane=width-2*inset;
      if(lane<=0||height<12)return;
      var state=g.Save();
      try{
        g.TranslateTransform(inset,0);
        MainForm.PaintTitleGlint(g,lane,height-KotGeometry.Cut(g,6),(int)Math.Round(g.DpiX),seconds*4+.32);
      }finally{g.Restore(state);}
    }
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.Clear(UiPalette.Map(MainForm.Bg));
      if(Width<4||Height<4)return;
      var shape=KotGeometry.CutCorners(1,1,Width-2,Height-2,KotGeometry.Cut(g,12));
      var palette=UiPalette.Current;
      var body=picked?UiPalette.Map(Color.FromArgb(53,44,47)):palette.Surface;
      if(hover&&Enabled)body=UiPalette.Mix(body,palette.Accent,.12);
      using(var fill=new SolidBrush(body))g.FillPolygon(fill,shape);
      int side=Math.Max(7,Font.Height*3/4),lineHeight=Font.Height+2;
      int top=Math.Max(2,(Height-2*lineHeight)/2);
      using(var p=new Pen(picked||hover&&Enabled?palette.Accent:UiPalette.Map(Color.FromArgb(64,49,91)),KotGeometry.Stroke(g,picked)))
        g.DrawPolygon(p,shape);
      using(var t=new Font(Font,FontStyle.Bold)){
        TextRenderer.DrawText(g,title,t,new Rectangle(side,top,Math.Max(1,Width-2*side),lineHeight),UiPalette.Map(MainForm.Ink),TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
      }
      TextRenderer.DrawText(g,summary,Font,new Rectangle(side,top+lineHeight,Math.Max(1,Width-2*side),lineHeight),UiPalette.Map(MainForm.Muted),TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
      if(hover&&Enabled&&SystemInformation.IsMenuAnimationEnabled)
        PaintHover(g,Width,Height,hoverTime.Elapsed.TotalSeconds);
      KotButton.DrawKeyboardCue(this,g);
    }
  }

  sealed class PhaseTile:Button {
    readonly Image thumb;
    readonly Phase phase;
    bool picked,usable;
    public PhaseTile(Phase phase,string path){
      this.phase=phase;Text=Looks.Names[(int)phase];
      Dock=DockStyle.Fill;Margin=new Padding(3,3,3,6);
      SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
      try{using(var source=Image.FromFile(path))thumb=new Bitmap(source,350,197);}catch(Exception ex){Diagnostics.Error("PREVIEW_THUMB",ex);}
    }
    public void Mark(bool selected,bool clickable){
      if(selected!=picked||clickable!=usable){
        picked=selected;usable=clickable;Cursor=usable?Cursors.Hand:Cursors.Default;TabStop=usable;Invalidate();
      }
    }
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;
      KotGeometry.PaintSurround(this,g,InvokePaintBackground);
      if(Width<4||Height<4)return;
      int inset=KotGeometry.Cut(g,2);
      if(Width<=2*inset||Height<=2*inset)return;
      var shape=KotGeometry.CutCorners(inset,inset,Width-2*inset,Height-2*inset,KotGeometry.Cut(g,11));
      using(var clip=new GraphicsPath()){
        clip.AddPolygon(shape);g.SetClip(clip,CombineMode.Intersect);
      }
      if(thumb!=null){
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        int h=(int)(Width*(double)thumb.Height/thumb.Width);
        if(h>=Height)g.DrawImage(thumb,new Rectangle(0,(Height-h)/2,Width,h));
        else {int w=(int)(Height*(double)thumb.Width/thumb.Height);g.DrawImage(thumb,new Rectangle((Width-w)/2,0,w,Height));}
      }
      if(!usable&&!picked)using(var veil=new SolidBrush(UiPalette.Map(Color.FromArgb(120,13,11,25))))g.FillRectangle(veil,ClientRectangle);
      int bar=Math.Min(Height,Math.Max(22,Font.Height+7));
      using(var fill=new SolidBrush(UiPalette.Map(Color.FromArgb(227,12,9,24))))g.FillRectangle(fill,0,Height-bar,Width,bar);
      TextRenderer.DrawText(g,Text,Font,new Rectangle(7,Height-bar,Width-14,bar),picked?UiPalette.Map(MainForm.Ink):UiPalette.Map(MainForm.Muted),TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis);
      g.ResetClip();
      var palette=UiPalette.Current;
      Color edge=picked?palette.Accent:UiPalette.Mix(palette.Edge,palette.Signal,.38);
      using(var border=new Pen(edge,KotGeometry.EmphasisStroke(g,picked)))
        g.DrawPolygon(border,shape);
      if(usable)KotButton.DrawKeyboardCue(this,g);
    }
    protected override void Dispose(bool disposing){if(disposing&&thumb!=null)thumb.Dispose();base.Dispose(disposing);}
  }

  sealed class ViewCard:Panel {
    readonly PictureBox picture=new PictureBox();
    readonly Label note,kind;
    readonly TableLayoutPanel sections;
    string imageKey;
    Phase? animated,stillRing;
    bool renderRing;
    WallpaperArt art;
    WallpaperFrame frame;
    Size frameSize;
    Color? solidDesktop;
    internal void ApplyUiTheme(){
      Color outside=solidDesktop??BackColor;
      if(picture.BackColor!=outside){picture.BackColor=outside;ClearFrame();picture.Invalidate();}
    }
    static readonly Stopwatch Clock=Stopwatch.StartNew();
    public string WallpaperPath {get;private set;}
    public ViewCard(string section,Color accent){
      Dock=DockStyle.Fill;Margin=new Padding(3,0,3,0);Padding=new Padding(9,5,9,4);BackColor=MainForm.Panel;
      var table=sections=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=4,ColumnCount=1,Margin=new Padding(0),BackColor=MainForm.Panel};
      table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      table.RowStyles.Add(new RowStyle(SizeType.Absolute,25));
      table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      table.RowStyles.Add(new RowStyle(SizeType.Absolute,26));
      table.RowStyles.Add(new RowStyle(SizeType.Absolute,20));
      var head=MainForm.LabelFor(section,accent);head.Font=new Font("Segoe UI",10,FontStyle.Bold);table.Controls.Add(head,0,0);
      head.Paint+=(s,e)=>{
        var palette=UiPalette.Current;
        if(UiThemeArt.HasBadge(palette)&&head.Width>TextRenderer.MeasureText(head.Text,head.Font).Width+KotGeometry.Cut(e.Graphics,36))
          UiThemeArt.Badge(e.Graphics,head.ClientRectangle,head.BackColor,palette);
      };
      picture.Dock=DockStyle.Fill;picture.Margin=new Padding(0);
      picture.Name="WallpaperPreview";picture.BackColor=MainForm.Panel;picture.AccessibleName=section;picture.Paint+=DrawMotion;
      table.Controls.Add(picture,0,1);
      kind=MainForm.LabelFor("",MainForm.Ink);kind.Font=new Font("Segoe UI",10,FontStyle.Bold);kind.AutoEllipsis=true;table.Controls.Add(kind,0,2);
      note=MainForm.LabelFor("",MainForm.Muted);note.Font=new Font("Segoe UI",9);note.AutoEllipsis=true;table.Controls.Add(note,0,3);
      Controls.Add(table);
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);KotGeometry.ClipPanel(this,15);}
    public void PrepareTypography(int dpi){
      float scale=dpi/96f;
      Padding=new Padding((int)(9*scale),(int)(5*scale),(int)(9*scale),(int)(4*scale));
      sections.RowStyles[0].Height=(int)Math.Ceiling(25*scale);
      sections.RowStyles[2].Height=(int)Math.Ceiling(26*scale);
      sections.RowStyles[3].Height=(int)Math.Ceiling(20*scale);
    }
    public void Animate(Phase? p,bool ring=false,Phase? still=null){
      if(animated!=p||renderRing!=ring||stillRing!=still){animated=p;renderRing=ring;stillRing=still;picture.Invalidate();}
    }
    public void Frame(){if(animated.HasValue&&Visible)picture.Invalidate();}
    void ClearFrame(){
      if(frame!=null){frame.Dispose();frame=null;}
    }
    void DrawMotion(object sender,PaintEventArgs e){
      Size size=picture.ClientSize;
      if(art==null||size.Width<=0||size.Height<=0)return;
      if(frame==null||frameSize!=size){
        ClearFrame();
        double zoom=Math.Min(size.Width/(double)art.Size.Width,size.Height/(double)art.Size.Height);
        int w=Math.Max(1,(int)Math.Round(art.Size.Width*zoom)),h=Math.Max(1,(int)Math.Round(art.Size.Height*zoom));
        var area=new Rectangle((size.Width-w)/2,(size.Height-h)/2,w,h);
        frame=new WallpaperFrame(art,size,area,picture.BackColor);
        frameSize=size;
      }
      frame.Paint(e.Graphics,animated??stillRing,Clock.Elapsed.TotalSeconds,animated.HasValue?renderRing:stillRing.HasValue,animated.HasValue);
    }
    public void Present(WallpaperView view,string label,bool draft){
      WallpaperPath=view==null?null:view.Path;
      string theme=view==null||view.Light==null?"":view.Light.Value?"  ·  Светлая тема":"  ·  Тёмная тема";
      kind.Text=label+theme;
      // A real solid-color desktop still uses its Windows color; image margins belong to the card.
      solidDesktop=view!=null&&String.IsNullOrEmpty(WallpaperPath)?(Color?)view.Background:null;
      ApplyUiTheme();
      string stamp=String.IsNullOrEmpty(WallpaperPath)?"":WallpaperPath+"|"+File.GetLastWriteTimeUtc(WallpaperPath).Ticks;
      string message=view==null?"":view.Note;
      if(stamp!=imageKey){
        ClearFrame();
        if(art!=null){art.Dispose();art=null;}
        imageKey=stamp;
        if(!String.IsNullOrEmpty(WallpaperPath)){
          try{art=WallpaperArt.Open(WallpaperPath);}catch(Exception ex){Diagnostics.Error("PREVIEW_ART",ex);imageKey=null;}
        }
        picture.Invalidate();
      }
      if(!String.IsNullOrEmpty(WallpaperPath)&&art==null)message="Файл обоев недоступен для предпросмотра.";
      if(String.IsNullOrEmpty(message)&&view!=null&&String.IsNullOrEmpty(WallpaperPath))message="Сплошной цвет.";
      note.Text=message??"";
      picture.AccessibleDescription=kind.Text+" "+note.Text;
    }
    protected override void Dispose(bool disposing){
      if(disposing){ClearFrame();if(art!=null){art.Dispose();art=null;}}
      base.Dispose(disposing);
    }
  }
}
