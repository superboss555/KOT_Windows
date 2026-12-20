using System;
using System.Drawing;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace KOT {
  sealed class ModeTile:KotButton {
    readonly Stopwatch hoverTime=new Stopwatch();
    public ModeTile(string title,string summary){
      Text=title;AccessibleDescription=summary;Dock=DockStyle.Fill;Cursor=Cursors.Hand;
      BackColor=MainForm.Panel;ForeColor=MainForm.Ink;Font=new Font("Segoe UI",10,FontStyle.Bold);
      FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
    }
    public void Mark(bool selected){if(TabSelected!=selected){TabSelected=selected;Invalidate();}}
    protected override void OnMouseEnter(EventArgs e){hoverTime.Restart();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hoverTime.Reset();base.OnMouseLeave(e);}
    internal void AnimateHover(){if(hoverTime.IsRunning&&Enabled&&Visible)Invalidate();}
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
    protected override void PaintIndicator(Graphics g){
      if(hoverTime.IsRunning&&Enabled&&SystemInformation.IsMenuAnimationEnabled)
        PaintHover(g,Width,Height,hoverTime.Elapsed.TotalSeconds);
      else if(TabSelected)base.PaintIndicator(g);
    }
  }

  sealed class ViewCard:Panel {
    readonly PictureBox picture=new PictureBox();
    readonly Label note,kind,head;
    internal string Heading{get{return head.Text;}set{head.Text=picture.AccessibleName=value;}}
    readonly TableLayoutPanel sections;
    string imageKey;
    Phase? animated,stillRing;
    bool renderRing,ambient=true;
    WallpaperArt art;
    WallpaperFrame frame;
    Size frameSize,monitor;
    LayerStyle style;
    DisplayTarget target;
    Rectangle area;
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
      head=MainForm.LabelFor(section,accent);head.Font=new Font("Segoe UI",10,FontStyle.Bold);table.Controls.Add(head,0,0);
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
    public void Animate(Phase? p,bool ring=false,Phase? still=null,bool ambient=true){
      if(animated!=p||renderRing!=ring||stillRing!=still||this.ambient!=ambient){animated=p;renderRing=ring;stillRing=still;this.ambient=ambient;picture.Invalidate();}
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
        Size screen=monitor.IsEmpty?art.Size:monitor;
        double zoom=Math.Min(size.Width/(double)screen.Width,size.Height/(double)screen.Height);
        int w=Math.Max(1,(int)Math.Round(screen.Width*zoom)),h=Math.Max(1,(int)Math.Round(screen.Height*zoom));
        area=new Rectangle((size.Width-w)/2,(size.Height-h)/2,w,h);
        frame=new WallpaperFrame(art,area.Size,picture.BackColor,screen,style,target);
        frameSize=size;
      }
      var state=e.Graphics.Save();
      try{
        e.Graphics.SetClip(area,CombineMode.Intersect);
        e.Graphics.TranslateTransform(area.X,area.Y);
        frame.Paint(e.Graphics,animated??stillRing,Clock.Elapsed.TotalSeconds,animated.HasValue?renderRing:stillRing.HasValue,animated.HasValue,ambient);
      }finally{e.Graphics.Restore(state);}
    }
    public void Present(WallpaperView view,string label,Size screen=default(Size),LayerStyle layers=null,DisplayTarget display=null){
      if(style!=layers||!Object.Equals(target==null?null:target.ToString(),display==null?null:display.ToString())){
        style=layers;target=display;ClearFrame();picture.Invalidate();
      }
      WallpaperPath=view==null?null:view.Path;
      string theme=view==null||view.Light==null?"":view.Light.Value?"  ·  Светлая тема":"  ·  Тёмная тема";
      kind.Text=label+theme;
      // A real solid-color desktop still uses its Windows color; image margins belong to the card.
      solidDesktop=view!=null&&String.IsNullOrEmpty(WallpaperPath)?(Color?)view.Background:null;
      ApplyUiTheme();
      string stamp=String.IsNullOrEmpty(WallpaperPath)?"":WallpaperPath+"|"+File.GetLastWriteTimeUtc(WallpaperPath).Ticks;
      string message=view==null?"":view.Note;
      if(layers!=null)stamp+="|"+layers.Background+"|"+layers.Character+"|"+layers.Pose;
      if(stamp!=imageKey||monitor!=screen){
        ClearFrame();
        if(art!=null){art.Dispose();art=null;}
        imageKey=stamp;monitor=screen;
        if(!String.IsNullOrEmpty(WallpaperPath)){
          try{art=WallpaperArt.Open(screen.IsEmpty?WallpaperPath:WallpaperLayout.SourceFor(WallpaperPath,screen),style:layers);}
          catch(Exception ex){Diagnostics.Error("PREVIEW_ART",ex);imageKey=null;}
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
