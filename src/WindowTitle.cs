using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KOT {
  sealed partial class MainForm {
    static readonly Color TitleBack=Color.FromArgb(22,17,36);
    TitleSurface titleBar;
    FlowLayoutPanel titleActions;
    Button minimizeTitle,maximizeTitle,closeTitle;
    Rectangle normalTitleBounds,edgeOrigin;
    Point edgeAnchor;
    int edgeDrag;
    int TitleEdge {get{return Px(5,SettingDpi());}}

    void AddTitleBar(){
      titleBar=new TitleSurface{Dock=DockStyle.Fill,Name="KotTitleBar",BackColor=TitleBack,Margin=new Padding(0)};
      titleActions=new FlowLayoutPanel{Dock=DockStyle.Right,FlowDirection=FlowDirection.LeftToRight,
        WrapContents=false,Margin=new Padding(0),Padding=new Padding(0),BackColor=TitleBack};
      minimizeTitle=AddTitleAction("MinimizeWindow","Свернуть","−",()=>WindowState=FormWindowState.Minimized);
      maximizeTitle=AddTitleAction("MaximizeWindow","Развернуть","□",ToggleMaximize);
      closeTitle=AddTitleAction("CloseWindow","Закрыть окно в трей","×",Close);
      titleBar.Controls.Add(titleActions);
      chrome.Controls.Add(titleBar,0,0);
      Resize+=(s,e)=>RefreshTitleState();
      Activated+=(s,e)=>titleBar.Invalidate();
      Deactivate+=(s,e)=>titleBar.Invalidate();
      RefreshTitleState();
    }

    Button AddTitleAction(string name,string label,string glyph,Action action){
      var button=ActionButton(glyph,TitleBack,Acid);
      button.Name=name;button.AccessibleName=label;button.Margin=new Padding(0);
      button.Dock=DockStyle.None;button.Anchor=AnchorStyles.Top|AnchorStyles.Left;
      button.Font=new Font("Segoe UI Symbol",12);
      button.Click+=(s,e)=>BeginInvoke(action);
      titleActions.Controls.Add(button);
      return button;
    }

    void SizeTitleButtons(int dpi){
      int w=Px(44,dpi),h=Px(30,dpi);
      titleActions.Width=3*w;
      minimizeTitle.Size=maximizeTitle.Size=closeTitle.Size=new Size(w,h);
      RefreshTitleState();
    }

    void ToggleMaximize(){
      if(WindowState==FormWindowState.Maximized){
        WindowState=FormWindowState.Normal;
        if(!normalTitleBounds.IsEmpty)Bounds=normalTitleBounds;
      }else{
        normalTitleBounds=Bounds;
        WindowState=FormWindowState.Maximized;
      }
    }

    void RefreshTitleState(){
      bool expanded=WindowState==FormWindowState.Maximized;
      maximizeTitle.Text=expanded?"❐":"□";
      maximizeTitle.AccessibleName=expanded?"Восстановить":"Развернуть";
      var pad=new Padding(expanded?0:TitleEdge);
      if(Padding!=pad)Padding=pad;
      Invalidate();
    }

    void AnimateTitle(){
      if(titleBar==null||!SystemInformation.IsMenuAnimationEnabled||Form.ActiveForm!=this)return;
      int band=Px(4,SettingDpi());
      titleBar.Invalidate(new Rectangle(0,Math.Max(0,titleBar.Height-band),Math.Max(1,titleActions.Left),band));
      var tab=pageIndex==2?updatesTab:pageIndex==1?themesTab:appearanceTab;
      tab.Invalidate(new Rectangle(0,Math.Max(0,tab.Height-3),tab.Width,3));
    }

    protected override void OnPaint(PaintEventArgs e){
      base.OnPaint(e);
      if(WindowState!=FormWindowState.Normal||ClientSize.Width<2||ClientSize.Height<2)return;
      using(var pen=new Pen(UiPalette.Map(Color.FromArgb(71,55,96)),KotGeometry.Stroke(e.Graphics)))
        e.Graphics.DrawRectangle(pen,0,0,ClientSize.Width-1,ClientSize.Height-1);
    }

    int ResizeEdges(Point p){
      if(WindowState!=FormWindowState.Normal||!ClientRectangle.Contains(p))return 0;
      int edge=TitleEdge;
      return (p.X<edge?1:p.X>=ClientSize.Width-edge?2:0)|(p.Y<edge?4:p.Y>=ClientSize.Height-edge?8:0);
    }
    protected override void OnMouseMove(MouseEventArgs e){
      base.OnMouseMove(e);
      if(edgeDrag!=0&&Capture){
        Cursor.Current=ResizeCursor(edgeDrag);
        var p=PointToScreen(e.Location);int dx=p.X-edgeAnchor.X,dy=p.Y-edgeAnchor.Y;
        int l=edgeOrigin.Left,r=edgeOrigin.Right,t=edgeOrigin.Top,b=edgeOrigin.Bottom;
        if((edgeDrag&1)!=0)l=Math.Min(l+dx,r-MinimumSize.Width);
        if((edgeDrag&2)!=0)r=Math.Max(r+dx,l+MinimumSize.Width);
        if((edgeDrag&4)!=0)t=Math.Min(t+dy,b-MinimumSize.Height);
        if((edgeDrag&8)!=0)b=Math.Max(b+dy,t+MinimumSize.Height);
        Bounds=Rectangle.FromLTRB(l,t,r,b);return;
      }
    }
    static Cursor ResizeCursor(int hit){
      return hit==5||hit==10?Cursors.SizeNWSE:hit==6||hit==9?Cursors.SizeNESW:
        (hit&3)!=0?Cursors.SizeWE:(hit&12)!=0?Cursors.SizeNS:Cursors.Default;
    }
    protected override void OnMouseDown(MouseEventArgs e){
      base.OnMouseDown(e);
      if(e.Button==MouseButtons.Left&&(edgeDrag=ResizeEdges(e.Location))!=0){
        edgeOrigin=Bounds;edgeAnchor=PointToScreen(e.Location);Capture=true;
      }
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
      base.OnMouseCaptureChanged(e);
      if(!Capture)edgeDrag=0;
    }
    protected override void OnMouseUp(MouseEventArgs e){
      if(e.Button==MouseButtons.Left&&edgeDrag!=0){edgeDrag=0;Capture=false;}
      base.OnMouseUp(e);
    }

    internal const int TitlePulseWidth=132,TitlePulseSpeed=72;
    internal static Color TitlePulseColor(UiPalette palette){return palette.Key=="voltage"?palette.Signal:palette.Accent;}
    internal static float TitleGlintX(double seconds,int lane,int width,int dpi){
      double path=lane+width+2;
      return (float)((seconds*Px(TitlePulseSpeed,dpi))%path-width-1);
    }

    internal static void PaintTitleGlint(Graphics g,int lane,int y,int dpi,double seconds){
      int width=Px(TitlePulseWidth,dpi),height=Px(3,dpi);
      var tint=TitlePulseColor(UiPalette.Current);
      if(lane<1||width<2)return;
      float x=TitleGlintX(seconds,lane,width,dpi);
      float start=Math.Max(0,x), end=Math.Min(lane,x+width);
      if(end<=start)return;
      var area=new RectangleF(x,y,width,height);
      var clear=Color.FromArgb(0,tint);
      using(var glow=new LinearGradientBrush(area,clear,clear,LinearGradientMode.Horizontal)){
        glow.InterpolationColors=new ColorBlend{
          Positions=new[]{0f,.28f,.49f,.64f,1f},
          Colors=new[]{clear,Color.FromArgb(166,tint),tint,tint,clear}
        };
        g.FillRectangle(glow,start,y,end-start,height);
      }
    }

    sealed class TitleSurface:Panel {
      static readonly Stopwatch clock=Stopwatch.StartNew();
      bool moving;
      Point anchor,origin;
      public TitleSurface(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,true);}
      protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var form=FindForm() as MainForm;
        if(form==null)return;
        int dpi=form.SettingDpi(),icon=Px(17,dpi),left=Px(12,dpi);
        int textLeft=left+icon+Px(9,dpi),right=form.titleActions.Left;
        int band=Px(4,dpi),rail=Px(2,dpi);
        bool redrawCaption=e.ClipRectangle.Top<Height-band;
        if(redrawCaption){
          e.Graphics.DrawIcon(form.Icon,new Rectangle(left,(Height-icon)/2,icon,icon));
          TextRenderer.DrawText(e.Graphics,form.Text,Font,new Rectangle(textLeft,0,Math.Max(0,right-textLeft-Px(8,dpi)),Height),
            UiPalette.Map(Ink),TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
        var tint=TitlePulseColor(UiPalette.Current);
        using(var brush=new SolidBrush(UiPalette.Mix(BackColor,tint,.38)))
          e.Graphics.FillRectangle(brush,0,Math.Max(0,Height-rail),Width,rail);
        if(redrawCaption)using(var brush=new SolidBrush(Form.ActiveForm==form?UiPalette.Map(Acid):UiPalette.Map(Muted)))
          e.Graphics.FillPolygon(brush,new[]{new Point(0,Px(8,dpi)),new Point(Px(4,dpi),Px(12,dpi)),
            new Point(Px(4,dpi),Px(20,dpi)),new Point(0,Px(24,dpi))});
        if(Form.ActiveForm==form&&SystemInformation.IsMenuAnimationEnabled)
          PaintTitleGlint(e.Graphics,right,Height-Px(3,dpi),dpi,clock.Elapsed.TotalSeconds);
      }
      protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        var form=(MainForm)FindForm();
        moving=true;anchor=PointToScreen(e.Location);origin=form.Location;Capture=true;
      }
      protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(!moving||!Capture)return;
        var form=(MainForm)FindForm();Point cursor=PointToScreen(e.Location);
        if(form.WindowState==FormWindowState.Maximized){
          if(Math.Abs(cursor.X-anchor.X)<6&&Math.Abs(cursor.Y-anchor.Y)<6)return;
          double fraction=Math.Max(0,Math.Min(1,e.X/(double)Math.Max(1,Width)));
          form.ToggleMaximize();
          origin=new Point(cursor.X-(int)(form.Width*fraction),cursor.Y-Math.Min(e.Y,Height-1));
          anchor=cursor;Capture=true;moving=true;
        }
        form.Location=new Point(origin.X+cursor.X-anchor.X,origin.Y+cursor.Y-anchor.Y);
      }
      protected override void OnMouseUp(MouseEventArgs e){
        moving=false;Capture=false;base.OnMouseUp(e);
      }
      protected override void OnMouseCaptureChanged(EventArgs e){
        if(!Capture)moving=false;base.OnMouseCaptureChanged(e);
      }
      protected override void OnMouseDoubleClick(MouseEventArgs e){
        base.OnMouseDoubleClick(e);if(e.Button==MouseButtons.Left)((MainForm)FindForm()).ToggleMaximize();
      }
    }

    protected override CreateParams CreateParams {
      get {
        var parameters=base.CreateParams;
        parameters.Style|=0x000B0000; // System menu plus minimize/maximize; no non-client frame.
        return parameters;
      }
    }

    bool HandleTitleMessage(ref Message m){
      // WM_SETCURSOR for a child is forwarded to its parent. Never override the child's cursor.
      if(m.Msg==0x0020&&m.WParam==m.HWnd&&(m.LParam.ToInt64()&0xffff)==1){
        int hit=edgeDrag!=0?edgeDrag:ResizeEdges(PointToClient(Cursor.Position));
        if(hit!=0){Cursor.Current=ResizeCursor(hit);m.Result=(IntPtr)1;return true;}
      }
      if(m.Msg!=0x0024||m.LParam==IntPtr.Zero)return false;
      base.WndProc(ref m);
      var screen=Screen.FromHandle(m.HWnd);
      var work=screen.WorkingArea;var full=screen.Bounds;
      var limits=(WindowLimits)Marshal.PtrToStructure(m.LParam,typeof(WindowLimits));
      limits.MaxPosition=new Point(work.Left-full.Left,work.Top-full.Top);
      limits.MaxSize=new Point(work.Width,work.Height);
      Marshal.StructureToPtr(limits,m.LParam,false);
      return true;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct WindowLimits {public Point Reserved,MaxSize,MaxPosition,MinTrack,MaxTrack;}
  }
}
