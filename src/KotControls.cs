using System;
using System.Drawing;
using System.Windows.Forms;

namespace KOT {
  // WinForms keeps logical focus after a click. Paint a cue only for keyboard navigation.
  internal sealed class KotInputMode:IMessageFilter,IDisposable {
    readonly Form form;
    internal bool Keyboard {get;private set;}
    internal KotInputMode(Form form){this.form=form;Application.AddMessageFilter(this);}
    public bool PreFilterMessage(ref Message message){
      int m=message.Msg;
      bool mouse=m==0x201||m==0x204||m==0x207||m==0x20B;
      bool key=m==0x100||m==0x104;
      if(!mouse&&!key)return false;
      var target=Control.FromChildHandle(message.HWnd);
      if(target==null||(target!=form&&target.FindForm()!=form))return false;
      if(mouse&&form.ActiveControl is TextBoxBase&&form.ActiveControl.Parent is KotCoordinateField&&IsBlank(target))
        form.ActiveControl=null;
      if(Keyboard!=key){
        Keyboard=key;
        RefreshControl(form.ActiveControl);
        RefreshFocused(form);
      }
      return false;
    }
    static bool IsBlank(Control target){
      for(var item=target;item!=null;item=item.Parent){
        if(item is KotCoordinateField||item is TextBoxBase||item is ButtonBase||item is ScrollBar||
           item is ComboBox||item is LinkLabel)return false;
      }
      return true;
    }
    static void RefreshControl(Control control){if(control!=null)control.Invalidate();}
    static void RefreshFocused(Control owner){
      foreach(Control child in owner.Controls){
        if(child.Focused)child.Invalidate();
        else if(child.ContainsFocus)RefreshFocused(child);
      }
    }
    public void Dispose(){Application.RemoveMessageFilter(this);}
  }
  internal class KotButton:Button {
    bool hover,down;
    internal bool TabSelected {get;set;}
    internal static bool KeyboardCue(Control control){
      var form=control.FindForm() as MainForm;
      return control.Focused&&form!=null&&form.KeyboardFocusVisible;
    }
    internal static void DrawKeyboardCue(Control control,Graphics graphics){
      if(!KeyboardCue(control)||control.Width<11||control.Height<11)return;
      // A small mark distinguishes keyboard focus without outlining the control.
      using(var brush=new SolidBrush(UiPalette.Map(MainForm.Acid)))
        graphics.FillRectangle(brush,5,5,Math.Min(8,control.Width-10),2);
    }
    protected override void OnPaint(PaintEventArgs e){
      Color back=BackColor;
      if(!Enabled)back=UiPalette.Map(MainForm.Panel);
      else if(down)back=ControlPaint.Dark(back,.14f);
      else if(hover)back=ControlPaint.Light(back,.14f);
      KotGeometry.PaintSurround(this,e.Graphics,InvokePaintBackground);
      if(Width<4||Height<4)return;
      bool primary=Name=="ApplyLook";
      int inset=primary?KotGeometry.Cut(e.Graphics,2):1;
      if(Width<=2*inset||Height<=2*inset)return;
      var shape=KotGeometry.CutCorners(inset,inset,Width-2*inset,Height-2*inset,KotGeometry.Cut(e.Graphics,8));
      using(var brush=new SolidBrush(back))e.Graphics.FillPolygon(brush,shape);
      var palette=UiPalette.Current;
      var borderColor=primary?palette.ApplyOutline:TabSelected||hover?palette.Accent:UiPalette.Map(Color.FromArgb(66,49,93));
      using(var border=new Pen(borderColor,primary?KotGeometry.EmphasisStroke(e.Graphics):KotGeometry.Stroke(e.Graphics,TabSelected)))
        e.Graphics.DrawPolygon(border,shape);
      PaintIndicator(e.Graphics);
      var labelBounds=ClientRectangle;
      if(UiThemeArt.HasBadge(palette)&&Width>TextRenderer.MeasureText(Text,Font).Width+KotGeometry.Cut(e.Graphics,60)){
        UiThemeArt.Badge(e.Graphics,ClientRectangle,BackColor,palette);
        labelBounds.Width-=KotGeometry.Cut(e.Graphics,34);
      }
      TextRenderer.DrawText(e.Graphics,Text,Font,labelBounds,Enabled?ForeColor:UiPalette.Map(MainForm.Muted),
        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
      DrawKeyboardCue(this,e.Graphics);
    }
    protected virtual void PaintIndicator(Graphics g){
      if(!UiPalette.Current.Classic&&(TabSelected||hover)){
        int y=Height-3,cut=KotGeometry.Cut(g,10),length=Math.Min(Width-2*cut,Width/3);
        if(length>0){
          using(var strip=new SolidBrush(UiPalette.Map(MainForm.Acid)))g.FillRectangle(strip,cut,y,length,2);
          if(TabSelected&&SystemInformation.IsMenuAnimationEnabled){
            int tail=Math.Min(14,length),travel=Math.Max(1,length-tail+1);
            int x=cut+(Environment.TickCount&Int32.MaxValue)/17%travel;
            using(var glint=new SolidBrush(UiPalette.Map(Color.FromArgb(255,255,221))))g.FillRectangle(glint,x,y,tail,2);
          }
        }
      }
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;down=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left)down=true;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnMouseCaptureChanged(EventArgs e){down=false;Invalidate();base.OnMouseCaptureChanged(e);}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){down=false;Invalidate();base.OnLostFocus(e);}
  }
  internal static class KotGeometry {
    internal static readonly Color Cyan=Color.FromArgb(111,226,237);
    internal static void PaintSurround(Control item,Graphics g,Action<Control,PaintEventArgs> paint){
      var parent=item.Parent;
      if(parent==null||parent.BackColor!=Color.Transparent){
        g.Clear(parent==null?UiPalette.Map(MainForm.Bg):parent.BackColor);
        return;
      }
      var state=g.Save();
      try{
        g.TranslateTransform(-item.Left,-item.Top);
        paint(parent,new PaintEventArgs(g,item.Bounds));
      }finally{g.Restore(state);}
    }
    internal static float EmphasisStroke(Graphics g,bool selected=false){return (selected?3f:2.3f)*g.DpiX/96f;}
    internal static float Stroke(Graphics g,bool active=false){return (active?2.35f:1.6f)*g.DpiX/96f;}
    internal static int Cut(Graphics g,int value){return Math.Max(2,(int)Math.Round(g.DpiX*value/96));}
    internal static void ClipPanel(Control item,int cut){
      if(item.Width<4||item.Height<4)return;
      var old=item.Region;
      using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
        path.AddPolygon(CutCorners(0,0,item.Width+1,item.Height+1,cut));
        item.Region=new Region(path);
      }
      if(old!=null)old.Dispose();
    }
    internal static Point[] CutCorners(int x,int y,int width,int height,int cut){
      int r=x+width-1,b=y+height-1;
      if(UiPalette.Current.Classic)return new[]{new Point(x,y),new Point(r,y),new Point(r,b),new Point(x,b)};
      cut=Math.Min(cut,Math.Min(width,height)/3);
      return new[]{new Point(x,y),new Point(r-cut,y),new Point(r,y+cut),
        new Point(r,b),new Point(x+cut,b),new Point(x,b-cut)};
    }
  }
  internal sealed class KotScrollBar:Control {
    int value,grab;
    bool dragging,hover;
    internal int Maximum{get;set;}
    internal int LargeChange{get;set;}
    internal int SmallChange{get;set;}
    int End{get{return Math.Max(0,Maximum-LargeChange+1);}}
    internal event EventHandler ValueChanged;
    internal int Value{
      get{return value;}
      set{
        int next=Math.Max(0,Math.Min(value,End));
        if(this.value==next)return;
        this.value=next;Invalidate();
        if(ValueChanged!=null)ValueChanged(this,EventArgs.Empty);
      }
    }
    internal KotScrollBar(){
      AccessibleRole=AccessibleRole.ScrollBar;
      AccessibleName="Прокрутка оформления";
      SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
        ControlStyles.ResizeRedraw|ControlStyles.Opaque,true);
    }
    Rectangle Thumb{
      get{
        int track=Math.Max(1,Height-4);
        int h=Math.Min(track,Math.Max(16,(int)Math.Round(track*(LargeChange/Math.Max(1.0,Maximum+1.0)))));
        int y=End==0?0:(int)Math.Round((track-h)*(Value/(double)End));
        return new Rectangle(3,2+y,Math.Max(1,Width-6),h);
      }
    }
    protected override void OnPaint(PaintEventArgs e){
      var p=UiPalette.Current;
      using(var track=new SolidBrush(p.Background))e.Graphics.FillRectangle(track,ClientRectangle);
      using(var edge=new Pen(p.Edge))e.Graphics.DrawLine(edge,0,0,0,Height);
      using(var grip=new SolidBrush(dragging||hover?p.Accent:UiPalette.Mix(p.Edge,p.Signal,.30)))
        e.Graphics.FillRectangle(grip,Thumb);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){
      if(e.Button==MouseButtons.Left){
        var thumb=Thumb;
        if(thumb.Contains(e.Location)){grab=e.Y-thumb.Y;dragging=true;Capture=true;Invalidate();}
        else Value+=e.Y<thumb.Top?-LargeChange:LargeChange;
      }
      base.OnMouseDown(e);
    }
    protected override void OnMouseMove(MouseEventArgs e){
      int travel=Math.Max(0,Height-4-Thumb.Height);
      if(dragging&&travel>0)Value=(int)Math.Round((e.Y-2-grab)*(double)End/travel);
      base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e){
      if(e.Button==MouseButtons.Left&&dragging)Capture=false;
      base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
      dragging=false;Invalidate();base.OnMouseCaptureChanged(e);
    }
  }

  internal sealed class KotCheckBox:CheckBox {
    bool hover;
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;
      if(BackColor==Color.Transparent)base.OnPaintBackground(e);
      else g.Clear(Parent==null?BackColor:Parent.BackColor);
      int size=Math.Max(12,(int)Math.Round(19*g.DpiX/96));
      int x=2,y=(Height-size)/2;
      if(Width<size+3||Height<size)return;
      Color edge=!Enabled?UiPalette.Map(Color.FromArgb(69,58,89)):Checked||hover?UiPalette.Map(MainForm.Acid):UiPalette.Map(MainForm.Violet);
      var shape=KotGeometry.CutCorners(x,y,size,size,Math.Max(3,size/4));
      var body=Checked?UiPalette.Map(Color.FromArgb(59,51,40)):hover?UiPalette.Map(Color.FromArgb(33,43,63)):UiPalette.Map(Color.FromArgb(29,22,48));
      using(var fill=new SolidBrush(body))g.FillPolygon(fill,shape);
      using(var pen=new Pen(edge,KotGeometry.Stroke(g)))g.DrawPolygon(pen,shape);
      if(Checked){
        using(var tick=new Pen(edge,Math.Max(1.5f,size/8f))){
          tick.StartCap=System.Drawing.Drawing2D.LineCap.Square;
          tick.EndCap=System.Drawing.Drawing2D.LineCap.Square;
          g.DrawLines(tick,new[]{new Point(x+size/4,y+size/2),new Point(x+size*2/5,y+size*2/3),new Point(x+size*3/4,y+size/3)});
        }
      }
      int left=size+12;
      TextRenderer.DrawText(g,Text,Font,new Rectangle(left,0,Math.Max(1,Width-left),Height),Enabled?ForeColor:UiPalette.Map(MainForm.Muted),
        TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
      if(KotButton.KeyboardCue(this))using(var marker=new SolidBrush(UiPalette.Map(MainForm.Acid)))g.FillRectangle(marker,x,Math.Min(Height-2,y+size+2),Math.Min(size,8),2);
    }
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnCheckedChanged(EventArgs e){Invalidate();base.OnCheckedChanged(e);}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
  }
  internal sealed class KotNumberField:Panel {
    readonly NumericUpDown input;
    readonly Panel clip=new Panel{TabStop=false};
    int StepWidth{get{return Math.Max(20,input.Font.Height+6);}}
    internal KotNumberField(NumericUpDown number){
      input=number;Dock=DockStyle.Fill;Margin=new Padding(3,3,3,3);
      DoubleBuffered=true;TabStop=false;
      clip.Controls.Add(input);Controls.Add(clip);
      input.Enter+=(s,e)=>Invalidate();input.Leave+=(s,e)=>Invalidate();
      input.FontChanged+=(s,e)=>Place();input.EnabledChanged+=(s,e)=>Invalidate();
      input.SizeChanged+=(s,e)=>Place();
      Place();
    }
    void Place(){
      if(input==null||Width<=StepWidth+10)return;
      // Keep the native numeric editor and clip only its Windows spinner.
      int spinner=SystemInformation.VerticalScrollBarWidth;
      foreach(Control part in input.Controls)if(!(part is TextBoxBase))spinner=part.Width;
      clip.SetBounds(6,(Height-input.Height)/2,Width-StepWidth-10,input.Height);
      input.Width=clip.Width+spinner;
      Invalidate();
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);Place();}
    protected override void OnMouseDown(MouseEventArgs e){
      base.OnMouseDown(e);
      if(!input.Enabled||e.Button!=MouseButtons.Left)return;
      input.Focus();
      if(e.X<Width-StepWidth)return;
      if(e.Y<Height/2)input.UpButton();else input.DownButton();
    }
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;KotGeometry.PaintSurround(this,g,InvokePaintBackground);
      if(Width<=StepWidth||Height<8)return;
      var palette=UiPalette.Current;
      var edge=input.ContainsFocus?palette.Accent:palette.Edge;
      var shape=KotGeometry.CutCorners(0,0,Width,Height,Math.Min(Height/4,StepWidth/3));
      using(var fill=new SolidBrush(input.BackColor))g.FillPolygon(fill,shape);
      using(var pen=new Pen(edge,KotGeometry.Stroke(g))){
        g.DrawPolygon(pen,shape);
        g.DrawLine(pen,Width-StepWidth,1,Width-StepWidth,Height-2);
        pen.Color=input.Enabled?(input.ContainsFocus?palette.Accent:palette.Muted):palette.Edge;
        int x=Width-StepWidth/2,mid=Height/2,r=StepWidth/7;
        foreach(int dir in new[]{-1,1}){
          int y=mid+dir*(Height/5);
          g.DrawLines(pen,new[]{new Point(x-r,y-dir),new Point(x,y+dir*(r-1)),new Point(x+r,y-dir)});
        }
      }
    }
  }

  internal sealed class KotCoordinateField:Panel {
    readonly TextBox input;
    readonly string caption;
    bool hover;
    readonly Color normal=Color.FromArgb(26,20,45),disabled=Color.FromArgb(21,17,36);
    readonly bool degrees;
    internal KotCoordinateField(TextBox input,string caption,bool degrees=true){
      this.degrees=degrees;
      this.input=input;this.caption=caption;
      Name=input.Name+"Field";Dock=DockStyle.Fill;Margin=new Padding(3,2,3,2);TabStop=false;
      input.AccessibleName=caption;
      input.BorderStyle=BorderStyle.None;
      Controls.Add(input);
      input.GotFocus+=(s,e)=>RefreshStyle();input.LostFocus+=(s,e)=>RefreshStyle();
      input.FontChanged+=(s,e)=>Place();
      input.MouseEnter+=(s,e)=>{hover=true;RefreshStyle();};
      input.MouseLeave+=(s,e)=>PointerLeaves();
      RefreshStyle();
    }
    Color Body{get{return UiPalette.Map(Enabled?normal:disabled);}}
    int Unit{get{return Math.Max(11,input.Font.Height);}}
    int Inset{get{return Math.Max(8,Unit/2);}}
    int Header{get{return Math.Max(10,Unit*2/3);}}
    void Place(){
      if(input==null)return;
      int pad=Inset;
      int degree=degrees&&Width>Unit*4?pad+Math.Max(9,Unit/2):0;
      input.SetBounds(pad,Math.Max(Header+2,(Height+Header-input.PreferredHeight)/2),Math.Max(1,Width-2*pad-degree),input.PreferredHeight);
      Invalidate();
    }
    internal void RefreshStyle(){
      if(input==null)return;
      input.BackColor=Body;input.ForeColor=Enabled?UiPalette.Map(MainForm.Ink):UiPalette.Map(MainForm.Muted);Invalidate();
    }
    void PointerLeaves(){hover=ClientRectangle.Contains(PointToClient(Cursor.Position));RefreshStyle();}
    protected override void OnResize(EventArgs e){base.OnResize(e);Place();}
    protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);RefreshStyle();}
    protected override void OnMouseEnter(EventArgs e){hover=true;RefreshStyle();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){PointerLeaves();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e){if(e.Button==MouseButtons.Left&&input.Enabled)input.Focus();base.OnMouseDown(e);}
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;KotGeometry.PaintSurround(this,g,InvokePaintBackground);
      if(Width<4||Height<4)return;
      var shape=KotGeometry.CutCorners(0,0,Width,Height,Math.Max(4,Unit/3));
      bool editing=input.Focused&&Enabled;
      var edge=editing?UiPalette.Map(MainForm.Acid):hover&&Enabled?UiPalette.Map(MainForm.Acid):UiPalette.Map(Color.FromArgb(70,52,101));
      using(var brush=new SolidBrush(Body))g.FillPolygon(brush,shape);
      using(var border=new Pen(edge,KotGeometry.Stroke(g)))g.DrawPolygon(border,shape);
      using(var font=new Font(input.Font.FontFamily,Math.Max(8,Unit*.53f),FontStyle.Bold,GraphicsUnit.Pixel))
        TextRenderer.DrawText(g,caption.ToUpperInvariant(),font,new Rectangle(Inset,1,Math.Max(1,Width-2*Inset),Header),
          editing?UiPalette.Map(MainForm.Acid):UiPalette.Map(MainForm.Muted),TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis|TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
      if(degrees&&Width>Unit*4)TextRenderer.DrawText(g,"°",input.Font,new Rectangle(input.Right,input.Top,Width-input.Right-Inset/2,input.Height),
        editing?UiPalette.Map(MainForm.Acid):UiPalette.Map(MainForm.Muted),TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
      if(editing)using(var glow=new SolidBrush(UiPalette.Map(MainForm.Acid)))g.FillRectangle(glow,Inset,Height-2,Math.Min(Unit*2,Math.Max(1,Width-Inset)),2);
    }
  }
  internal sealed class KotMenuRenderer:ToolStripProfessionalRenderer {
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){
      e.Graphics.Clear(UiPalette.Map(MainForm.Panel));
    }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
      var r=e.AffectedBounds;
      using(var pen=new Pen(UiPalette.Map(Color.FromArgb(76,55,108))))
        e.Graphics.DrawPolygon(pen,KotGeometry.CutCorners(r.X,r.Y,r.Width,r.Height,6));
    }
    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
      if(!e.Item.Selected)return;
      using(var fill=new SolidBrush(UiPalette.Map(Color.FromArgb(56,46,44))))
        e.Graphics.FillPolygon(fill,KotGeometry.CutCorners(2,0,e.Item.Width-4,e.Item.Height,5));
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
      e.TextColor=e.Item.Selected?UiPalette.Map(MainForm.Acid):UiPalette.Map(MainForm.Ink);
      base.OnRenderItemText(e);
    }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
      using(var pen=new Pen(UiPalette.Map(Color.FromArgb(68,50,94))))
        e.Graphics.DrawLine(pen,8,e.Item.Height/2,e.Item.Width-8,e.Item.Height/2);
    }
  }

  internal sealed class UpdateSurface:Panel {
    protected override void OnResize(EventArgs e){base.OnResize(e);KotGeometry.ClipPanel(this,15);}
    protected override void OnPaint(PaintEventArgs e){
      base.OnPaint(e);
      if(Width<4||Height<4)return;
      using(var border=new Pen(UiPalette.Map(Color.FromArgb(65,47,97)),KotGeometry.Stroke(e.Graphics)))e.Graphics.DrawPolygon(border,KotGeometry.CutCorners(0,0,Width,Height,15));
      using(var accent=new SolidBrush(UiPalette.Map(MainForm.Acid)))e.Graphics.FillRectangle(accent,1,0,Math.Min(Width-2,52),2);
    }
  }
}
