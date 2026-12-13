using System;
using System.Drawing;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace KOT {
  sealed class ModeTile:Button {
    readonly string title,summary;
    bool picked;
    public ModeTile(string title,string summary) {
      this.title=title;this.summary=summary;Text=title;AccessibleDescription=summary;
      Dock=DockStyle.Fill;Margin=new Padding(3);Cursor=Cursors.Hand;
      SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
    }
    public void Mark(bool selected){if(picked!=selected){picked=selected;Invalidate();}}
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.Clear(picked?Color.FromArgb(51,36,77):MainForm.Panel);
      if(Width<4||Height<4)return;
      int side=Math.Max(7,Font.Height*3/4),lineHeight=Font.Height+2;
      int top=Math.Max(2,(Height-2*lineHeight)/2);
      using(var p=new Pen(picked?MainForm.Violet:Color.FromArgb(64,49,91),picked?2:1))
        g.DrawRectangle(p,1,1,Width-3,Height-3);
      using(var t=new Font(Font,FontStyle.Bold)){
        TextRenderer.DrawText(g,title,t,new Rectangle(side,top,Math.Max(1,Width-2*side),lineHeight),MainForm.Ink,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
      }
      TextRenderer.DrawText(g,summary,Font,new Rectangle(side,top+lineHeight,Math.Max(1,Width-2*side),lineHeight),MainForm.Muted,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter);
      if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),MainForm.Acid,MainForm.Panel);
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
      try{using(var source=Image.FromFile(path))thumb=new Bitmap(source,350,197);}catch(Exception){}
    }
    public void Mark(bool selected,bool clickable){
      if(selected!=picked||clickable!=usable){
        picked=selected;usable=clickable;Cursor=usable?Cursors.Hand:Cursors.Default;TabStop=usable;Invalidate();
      }
    }
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;
      g.Clear(MainForm.Panel);
      if(Width<4||Height<4)return;
      if(thumb!=null){
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        int h=(int)(Width*(double)thumb.Height/thumb.Width);
        if(h>=Height)g.DrawImage(thumb,new Rectangle(0,(Height-h)/2,Width,h));
        else {int w=(int)(Height*(double)thumb.Width/thumb.Height);g.DrawImage(thumb,new Rectangle((Width-w)/2,0,w,Height));}
      }
      if(!usable&&!picked)using(var veil=new SolidBrush(Color.FromArgb(120,13,11,25)))g.FillRectangle(veil,ClientRectangle);
      int bar=Math.Min(Height,Math.Max(22,Font.Height+7));
      using(var fill=new SolidBrush(Color.FromArgb(227,12,9,24)))g.FillRectangle(fill,0,Height-bar,Width,bar);
      TextRenderer.DrawText(g,Text,Font,new Rectangle(7,Height-bar,Width-14,bar),picked?MainForm.Ink:MainForm.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis);
      using(var border=new Pen(picked?Looks.Accents[(int)phase]:Color.FromArgb(89,64,124),picked?3:1))
        g.DrawRectangle(border,1,1,Width-3,Height-3);
      if(Focused&&usable&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),MainForm.Acid,MainForm.Panel);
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
      picture.Dock=DockStyle.Fill;picture.Margin=new Padding(0);
      picture.BackColor=MainForm.Bg;picture.AccessibleName=section;picture.Paint+=DrawMotion;
      table.Controls.Add(picture,0,1);
      kind=MainForm.LabelFor("",MainForm.Ink);kind.Font=new Font("Segoe UI",10,FontStyle.Bold);kind.AutoEllipsis=true;table.Controls.Add(kind,0,2);
      note=MainForm.LabelFor("",MainForm.Muted);note.Font=new Font("Segoe UI",9);note.AutoEllipsis=true;table.Controls.Add(note,0,3);
      Controls.Add(table);
    }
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
      Color outside=view==null?MainForm.Bg:view.Background;
      if(picture.BackColor!=outside){picture.BackColor=outside;ClearFrame();}
      string stamp=String.IsNullOrEmpty(WallpaperPath)?"":WallpaperPath+"|"+File.GetLastWriteTimeUtc(WallpaperPath).Ticks;
      string message=view==null?"":view.Note;
      if(stamp!=imageKey){
        ClearFrame();
        if(art!=null){art.Dispose();art=null;}
        imageKey=stamp;
        if(!String.IsNullOrEmpty(WallpaperPath)){
          try{art=WallpaperArt.Open(WallpaperPath);}catch(Exception){imageKey=null;}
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
