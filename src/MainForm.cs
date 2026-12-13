using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KOT {
  sealed class MainForm:Form {
    internal static readonly Color Bg=Color.FromArgb(15,13,27), Panel=Color.FromArgb(26,21,43), Ink=Color.FromArgb(246,241,255),
      Muted=Color.FromArgb(182,167,214), Violet=Color.FromArgb(180,137,255), Acid=Color.FromArgb(241,249,135);
    static readonly string[] ModeNames={"Базовая","Статическая","Динамическая"};
    static readonly string[] ModeInfo={"Исходный вид","Один вид","Смена по солнцу"};
    const double SampleLatitude=53.1959,SampleLongitude=50.1002;
    readonly Func<DateTimeOffset> clock;
    readonly Session session;
    readonly string app;
    readonly TextBox latitude=new TextBox(),longitude=new TextBox();
    readonly Label modeHint, status;
    readonly Button apply, example;
    readonly CheckBox startup=new CheckBox(),motion=new CheckBox();
    readonly ModeTile[] modes=new ModeTile[3];
    readonly PhaseTile[] phases=new PhaseTile[4];
    readonly ViewCard current=new ViewCard("СЕЙЧАС",Muted),draft=new ViewCard("ПОСЛЕ ПРИМЕНЕНИЯ",Acid);
    readonly NotifyIcon tray;
    readonly Icon shellIcon;
    readonly Timer timer=new Timer(),previewTimer=new Timer();
    readonly WallpaperWorker desktop=new WallpaperWorker();
    readonly LockScreenSync lockScreen=new LockScreenSync();
    readonly ExplorerFocus explorerFocus;
#if KOT_SHELL_STYLE
    static readonly bool ShellStyleEnabled=true;
#else
    static readonly bool ShellStyleEnabled=false;
#endif
    WallpaperView currentView;
    Mode selectedMode;
    Phase fixedLook;
    bool exiting,busy;
    readonly bool testPreview;
    BlackCurtain activeCover;
    long applyWindowsMs,applyPreviewMs;
    readonly StartSkin startSkin;
    readonly ShellDecor shellDecor;
    readonly TaskbarSkin taskbarSkin;
    string tickFault,activePreviewKey,displaySignature;
    bool liveWanted,liveAvailable;
    int tickRetryAt;
    readonly Panel viewport=new Panel{Dock=DockStyle.Fill,Name="SettingsScroll"};
    readonly VScrollBar vertical=new VScrollBar{Name="SettingsVertical",Visible=false,TabStop=false};
    readonly TableLayoutPanel dashboard=new TableLayoutPanel{ColumnCount=1,RowCount=8,Margin=new Padding(0),Name="SettingsLayout"};
    readonly TableLayoutPanel modeStrip=Columns(3),compare=Columns(2),phaseStrip=Columns(4),loc=Columns(4),command=Columns(3);
    readonly Label coordinateLabel=new Label{Text="Широта / долгота",Dock=DockStyle.Fill,
      TextAlign=ContentAlignment.MiddleLeft,ForeColor=Muted,AutoEllipsis=true};
    readonly Dictionary<Control,Font> baseFonts=new Dictionary<Control,Font>();
    readonly List<Font> scaledFonts=new List<Font>();
    int testDpi,layoutDpi,layoutWidth,layoutHeight;
    bool arranging,layoutReady;
    string windowScreen;


    public MainForm(Session session,string app,bool startHidden,bool testPreview=false,Func<DateTimeOffset> now=null) {
      this.app=app;this.session=session;this.testPreview=testPreview;this.clock=now??(()=>DateTimeOffset.Now);
#if KOT_SHELL_STYLE
      explorerFocus=new ExplorerFocus();
      startSkin=new StartSkin(()=>activeCover!=null&&activeCover.IsCovering);
      shellDecor=new ShellDecor(()=>activeCover!=null&&activeCover.IsCovering);
      taskbarSkin=new TaskbarSkin(()=>activeCover!=null&&activeCover.IsCovering);
#else
      explorerFocus=null;startSkin=null;shellDecor=null;taskbarSkin=null;
#endif
      selectedMode=session.Config.Mode;fixedLook=session.Config.Fixed;
      Text="KOT Windows v"+ReleaseInfo.Version; BackColor=Bg;ForeColor=Ink;Font=new Font("Segoe UI",10);
      StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=true;
      FitWindow(Screen.FromPoint(Cursor.Position),true);
      if(startHidden)WindowState=FormWindowState.Minimized;
      shellIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??(Icon)SystemIcons.Application.Clone();Icon=shellIcon;

      var root=dashboard;
      viewport.BackColor=root.BackColor=Bg;viewport.Controls.Add(root);viewport.Controls.Add(vertical);Controls.Add(viewport);
      vertical.ValueChanged+=(s,e)=>dashboard.Top=-vertical.Value;
      viewport.MouseWheel+=ScrollSettings;
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      for(int i=0;i<8;i++)root.RowStyles.Add(new RowStyle(SizeType.Absolute,1));
      var brand=LabelFor("KOT  /  WINDOWS",Acid);brand.Font=new Font("Segoe UI",25,FontStyle.Bold);
      root.Controls.Add(brand,0,0);

      for(int i=0;i<3;i++){
        Mode m=(Mode)i;
        modes[i]=new ModeTile(ModeNames[i],ModeInfo[i]);modes[i].Name="Mode"+m;
        modes[i].Click+=(s,e)=>{selectedMode=m;UpdatePreview(true);};
        modeStrip.Controls.Add(modes[i],i,0);
      }
      root.Controls.Add(modeStrip,0,1);
      modeHint=LabelFor("",Muted);modeHint.AutoEllipsis=true;root.Controls.Add(modeHint,0,2);

      compare.Name="SettingsPreviews";current.Name="CurrentPreview";draft.Name="TargetPreview";
      compare.Controls.Add(current,0,0);compare.Controls.Add(draft,1,0);root.Controls.Add(compare,0,3);
      for(int i=0;i<4;i++){
        Phase p=(Phase)i;
        phases[i]=new PhaseTile(p,Looks.ImagePath(app,p));phases[i].Name="Phase"+p;
        phases[i].Click+=(s,e)=>{if(selectedMode==Mode.Static){fixedLook=p;UpdatePreview(false);}};
        phaseStrip.Controls.Add(phases[i],i,0);
      }
      root.Controls.Add(phaseStrip,0,4);
      loc.Controls.Add(coordinateLabel,0,0);SetInput(latitude,"Широта");SetInput(longitude,"Долгота");
      latitude.Name="Latitude";longitude.Name="Longitude";loc.Controls.Add(latitude,1,0);loc.Controls.Add(longitude,2,0);
      example=ActionButton("Самара",Panel,Ink);example.Name="ExampleLocation";
      example.Click+=(s,e)=>{
        latitude.Text=SampleLatitude.ToString(CultureInfo.InvariantCulture);
        longitude.Text=SampleLongitude.ToString(CultureInfo.InvariantCulture);
        UpdatePreview(true);
      };
      loc.Controls.Add(example,3,0);
      root.Controls.Add(loc,0,5);

      startup.Name="StartWithWindows";startup.Dock=DockStyle.Fill;startup.Text="Запускать вместе с Windows";startup.Checked=WindowsLook.StartsWithWindows;startup.ForeColor=Muted;
      startup.CheckedChanged+=(s,e)=>{if(busy)return;try{WindowsLook.SetStartup(startup.Checked,Application.ExecutablePath);}catch(Exception ex){busy=true;startup.Checked=!startup.Checked;busy=false;Notice(ex.Message,true);}};
      command.Controls.Add(startup,0,0);
      motion.Name="LiveWallpaper";motion.Dock=DockStyle.Fill;motion.Text="Живые обои";motion.Checked=!session.Config.ReduceMotion;motion.ForeColor=Muted;
      motion.CheckedChanged+=(s,e)=>UpdatePreview(true);command.Controls.Add(motion,1,0);
      apply=ActionButton("Применить",Acid,Bg);apply.Name="ApplyLook";apply.Click+=(s,e)=>Apply();command.Controls.Add(apply,2,0);root.Controls.Add(command,0,6);
      status=LabelFor("",Muted);status.Name="LookStatus";status.AutoEllipsis=true;root.Controls.Add(status,0,7);

      var menu=new ContextMenuStrip();
      menu.Items.Add("Открыть KOT Windows",null,(s,e)=>OpenWindow());
      menu.Items.Add("Вернуть исходный вид",null,(s,e)=>{selectedMode=Mode.Base;Apply();});
      menu.Items.Add(new ToolStripSeparator());
      menu.Items.Add("Перезапустить KOT",null,(s,e)=>RestartKOT());
      menu.Items.Add("Выйти из KOT",null,(s,e)=>ExitKOT());
      tray=new NotifyIcon{Text="KOT Windows",Icon=shellIcon,ContextMenuStrip=menu,Visible=!testPreview};tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)OpenWindow();};
      if(session.Config.HasLocation){
        latitude.Text=session.Config.Latitude.ToString(CultureInfo.InvariantCulture);
        longitude.Text=session.Config.Longitude.ToString(CultureInfo.InvariantCulture);
      }
      latitude.TextChanged+=(s,e)=>UpdatePreview(false);longitude.TextChanged+=(s,e)=>UpdatePreview(false);
      RefreshCurrent();
      Notice(CurrentStatus(),false);
      if(!testPreview){
        timer.Interval=5000;timer.Tick+=(s,e)=>{RefreshMonitorWallpapers();Tick();lockScreen.Poll();SyncLive();if(Visible&&WindowState!=FormWindowState.Minimized)RefreshCurrent();};timer.Start();
        previewTimer.Interval=30;previewTimer.Tick+=(s,e)=>{if(Visible&&WindowState!=FormWindowState.Minimized){current.Frame();draft.Frame();}};previewTimer.Start();
        Activated+=(s,e)=>BeginInvoke(new Action(()=>{if(Visible&&!IsDisposed&&WindowState!=FormWindowState.Minimized)RefreshCurrent();}));
      }
      Shown+=(s,e)=>{
        if(!testPreview){RefreshMonitorWallpapers();session.ObserveCurrentWallpaper(currentView.Path,clock());if(session.Config.Mode==Mode.Static)lockScreen.ObserveStaticStartup(app,currentView.Path);SetShellDecor(true);Tick();SyncLive();Notice(CurrentStatus(),false);}
      };
      RememberFonts(this);
      layoutReady=true;
      viewport.Resize+=(s,e)=>LayoutDashboard();
      Shown+=(s,e)=>{if(!testPreview&&WindowState==FormWindowState.Normal)FitWindow(Screen.FromControl(this),false);LayoutDashboard();};
      LayoutDashboard();
      FormClosing+=(s,e)=>{
        if(!exiting&&e.CloseReason==CloseReason.UserClosing&&!testPreview){e.Cancel=true;Hide();return;}
        timer.Stop();previewTimer.Stop();desktop.Stop();tray.Visible=false;
      };
      Disposed+=(s,e)=>{timer.Dispose();previewTimer.Dispose();desktop.Dispose();lockScreen.Dispose();if(explorerFocus!=null)explorerFocus.Dispose();if(startSkin!=null)startSkin.Dispose();if(shellDecor!=null)shellDecor.Dispose();if(taskbarSkin!=null)taskbarSkin.Dispose();tray.Dispose();shellIcon.Dispose();foreach(var f in scaledFonts)f.Dispose();};
    }

    internal void SelectPreview(Phase p){selectedMode=Mode.Static;fixedLook=p;UpdatePreview(true);}
    internal void SelectSolarPreview(double lat,double lon){
      latitude.Text=lat.ToString(CultureInfo.InvariantCulture);longitude.Text=lon.ToString(CultureInfo.InvariantCulture);
      selectedMode=Mode.Dynamic;UpdatePreview(true);
    }
    internal string PreviewPath {get{return draft.WallpaperPath;}}
    internal string CurrentPath {get{return current.WallpaperPath;}}
    internal bool CanApply {get{return apply.Enabled;}}

    // Layout uses effective pixels, keeping an accessible vertical scroll on short displays.
    void RememberFonts(Control parent){
      foreach(Control c in parent.Controls){
        if(c==vertical)continue;
        baseFonts[c]=c.Font;
        if(dashboard.Contains(c)){
          c.GotFocus+=(sender,args)=>EnsureSettingVisible(c);
          c.MouseWheel+=ScrollSettings;
        }
        RememberFonts(c);
      }
    }
    void ScaleFonts(int dpi){
      var old=scaledFonts.ToArray();scaledFonts.Clear();
      var fonts=new Dictionary<string,Font>();
      foreach(var pair in baseFonts){
        Font f=pair.Value,scaled;string key=f.Name+"|"+f.SizeInPoints+"|"+f.Style;
        if(!fonts.TryGetValue(key,out scaled)){
          scaled=new Font(f.FontFamily,Math.Max(1,f.SizeInPoints*dpi/72f),f.Style,GraphicsUnit.Pixel);
          fonts.Add(key,scaled);scaledFonts.Add(scaled);
        }
        pair.Key.Font=scaled;
      }
      foreach(var f in old)f.Dispose();
    }
    int SettingDpi(){
      if(testDpi>0)return testDpi;
      if(IsHandleCreated){
        try{uint d=GetDpiForWindow(Handle);if(d>0)return (int)d;}
        catch(EntryPointNotFoundException){}
      }
      return 96;
    }
    static int Px(int value,int dpi){return (int)Math.Round(value*dpi/96.0);}
    void FitWindow(Screen screen,bool initial){
      if(screen==null)return;
      Rectangle a=screen.WorkingArea;int dpi=SettingDpi();windowScreen=screen.DeviceName;
      MinimumSize=new Size(Math.Min(a.Width,Px(290,dpi)),Math.Min(a.Height,Px(210,dpi)));
      int w=Math.Min(a.Width,initial?Px(1160,dpi):Width),h=Math.Min(a.Height,initial?Px(820,dpi):Height);
      bool off=!a.IntersectsWith(Rectangle.Inflate(Bounds,-40,-40));
      if(initial||off){Bounds=new Rectangle(a.Left+(a.Width-w)/2,a.Top+(a.Height-h)/2,w,h);return;}
      Bounds=new Rectangle(Math.Max(a.Left,Math.Min(Left,a.Right-w)),Math.Max(a.Top,Math.Min(Top,a.Bottom-h)),w,h);
    }
    static void Arrange(TableLayoutPanel panel,Control[] items,float[] widths,int[] positions,int[] spans,int rows){
      panel.SuspendLayout();
      try{
        int n=widths.Length;
        panel.ColumnCount=Math.Max(panel.ColumnCount,n);panel.RowCount=Math.Max(panel.RowCount,rows);
        for(int i=0;i<items.Length;i++){
          panel.SetColumnSpan(items[i],1);
          panel.SetCellPosition(items[i],new TableLayoutPanelCellPosition(positions[i]%n,positions[i]/n));
          if(spans!=null)panel.SetColumnSpan(items[i],spans[i]);
        }
        panel.ColumnCount=n;panel.RowCount=rows;
        panel.ColumnStyles.Clear();panel.RowStyles.Clear();
        foreach(float w in widths)panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,w));
        for(int i=0;i<rows;i++)panel.RowStyles.Add(new RowStyle(SizeType.Percent,100f/rows));
      }finally{panel.ResumeLayout(false);}
    }
    static int[] Positions(int length){var result=new int[length];for(int i=0;i<length;i++)result[i]=i;return result;}
    static int[] LayoutRows(int w,int h){
      bool compact=w<690,tiny=w<440;
      int preview=compact?Math.Max(360,Math.Min(520,h-360)):Math.Max(204,Math.Min(560,h-397));
      return new[]{58,tiny?160:63,compact?46:30,preview,compact?144:92,compact?75:40,
        tiny?122:compact?82:46,compact?42:32};
    }
    static int LayoutHeight(int[] rows,int dpi){
      int height=Px(14,dpi)+Px(10,dpi);
      foreach(int row in rows)height+=Px(row,dpi);
      return height;
    }
    void LayoutDashboard(){
      if(!layoutReady||arranging||viewport.Width<=0||viewport.Height<=0)return;
      int dpi=SettingDpi();
      if(dpi==layoutDpi&&layoutWidth==viewport.Width&&layoutHeight==viewport.Height)return;
      arranging=true;dashboard.SuspendLayout();
      int previousScroll=vertical.Value;
      try{
        if(dpi!=layoutDpi){ScaleFonts(dpi);current.PrepareTypography(dpi);draft.PrepareTypography(dpi);}
        layoutDpi=dpi;layoutWidth=viewport.Width;layoutHeight=viewport.Height;
        int h=(int)(layoutHeight*96.0/dpi),w=(int)(layoutWidth*96.0/dpi);
        int scroll=0;
        if(LayoutHeight(LayoutRows(w,h),dpi)>layoutHeight){
          scroll=Px(20,dpi);
          try{scroll=Math.Max(scroll,GetSystemMetricsForDpi(2,(uint)dpi)+2);}catch(EntryPointNotFoundException){}
        }
        int available=Math.Max(1,layoutWidth-scroll);
        int width=Math.Min(Px(1420,dpi),available);
        w=(int)(width*96.0/dpi);
        bool compact=w<690,tiny=w<440;
        int[] heights=LayoutRows(w,h);
        dashboard.Padding=new Padding(Px(w<420?10:22,dpi),Px(14,dpi),Px(w<420?10:22,dpi),Px(10,dpi));
        for(int i=0;i<heights.Length;i++)dashboard.RowStyles[i].Height=Px(heights[i],dpi);
        Arrange(modeStrip,modes,tiny?new[]{100f}:new[]{33.34f,33.33f,33.33f},Positions(3),null,tiny?3:1);
        Arrange(compare,new Control[]{current,draft},compact?new[]{100f}:new[]{50f,50f},Positions(2),null,compact?2:1);
        Arrange(phaseStrip,phases,compact?new[]{50f,50f}:new[]{25f,25f,25f,25f},Positions(4),null,compact?2:1);
        Arrange(loc,new Control[]{coordinateLabel,latitude,longitude,example},compact?new[]{55f,45f}:new[]{29f,19f,19f,33f},compact?new[]{0,2,3,1}:Positions(4),null,compact?2:1);
        Arrange(command,new Control[]{startup,motion,apply},tiny?new[]{100f}:compact?new[]{58f,42f}:new[]{37f,28f,35f},tiny?Positions(3):compact?new[]{0,1,2}:Positions(3),compact&&!tiny?new[]{1,1,2}:null,tiny?3:compact?2:1);
        int total=LayoutHeight(heights,dpi);
        bool needsScroll=total>layoutHeight;
        vertical.Visible=needsScroll;
        if(needsScroll){
          vertical.Bounds=new Rectangle(layoutWidth-scroll,0,scroll,layoutHeight);
          vertical.Maximum=Math.Max(0,total-1);
          vertical.LargeChange=Math.Max(1,layoutHeight);
          vertical.SmallChange=Px(32,dpi);
          vertical.Value=Math.Min(previousScroll,Math.Max(0,total-layoutHeight));
          vertical.BringToFront();
        }else vertical.Value=0;
        dashboard.SetBounds((available-width)/2,-vertical.Value,width,total);
      }finally{dashboard.ResumeLayout(true);arranging=false;}
    }
    void ScrollSettings(object sender,MouseEventArgs e){
      if(!vertical.Visible||e.Delta==0)return;
      var handled=e as HandledMouseEventArgs;
      if(handled!=null){if(handled.Handled)return;handled.Handled=true;}
      SetScroll(vertical.Value-e.Delta*vertical.SmallChange/120);
    }
    void SetScroll(int value){
      if(!vertical.Visible)return;
      vertical.Value=Math.Max(0,Math.Min(value,vertical.Maximum-vertical.LargeChange+1));
    }
    internal void EnsureSettingVisible(Control control){
      if(!vertical.Visible||control==null||!dashboard.Contains(control))return;
      var r=viewport.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
      if(r.Top<0||r.Height>viewport.Height)SetScroll(vertical.Value+r.Top);
      else if(r.Bottom>viewport.Height)SetScroll(vertical.Value+r.Bottom-viewport.Height);
    }
    internal void LayoutForTest(Size client,int dpi){
      if(!testPreview)throw new InvalidOperationException();
      testDpi=dpi;MinimumSize=Size.Empty;ClientSize=client;LayoutDashboard();PerformLayout();
    }
    protected override void WndProc(ref Message m){
      const int DpiChanged=0x02E0,DisplayChange=0x007E,ExitSizeMove=0x0232;
      if(m.Msg!=DpiChanged){
        int msg=m.Msg;base.WndProc(ref m);
        if(layoutReady&&!testPreview&&Visible&&WindowState==FormWindowState.Normal&&(msg==DisplayChange||msg==ExitSizeMove)){
          var screen=Screen.FromControl(this);
          if(msg==DisplayChange||screen.DeviceName!=windowScreen)FitWindow(screen,false);
        }
        return;
      }
      var r=(DpiRect)Marshal.PtrToStructure(m.LParam,typeof(DpiRect));
      base.WndProc(ref m);
      if(layoutReady&&WindowState==FormWindowState.Normal){
        Bounds=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
        FitWindow(Screen.FromControl(this),false);
      }
      LayoutDashboard();
    }
    [StructLayout(LayoutKind.Sequential)]struct DpiRect {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")]static extern int GetSystemMetricsForDpi(int n,uint dpi);

    static TableLayoutPanel Columns(int columns){
      var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=columns,RowCount=1,Margin=new Padding(0)};
      for(int i=0;i<columns;i++)layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns));
      layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));return layout;
    }
    internal static Label LabelFor(string text,Color color){
      return new Label{Text=text,Dock=DockStyle.Fill,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(3,0,3,0)};
    }
    static Button ActionButton(string name,Color back,Color fore){
      var b=new Button{Text=name,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,BackColor=back,ForeColor=fore,Cursor=Cursors.Hand,Font=new Font("Segoe UI",10,FontStyle.Bold)};
      b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=ControlPaint.Light(back,.14f);return b;
    }
    static void SetInput(TextBox t,string label){
      t.AccessibleName=label;t.Width=83;t.BackColor=Panel;t.ForeColor=Ink;t.BorderStyle=BorderStyle.FixedSingle;t.Margin=new Padding(0,7,8,0);
    }
    void RestartKOT(){
      try{
        string script=Path.Combine(app,"Restart-KOT.ps1");
        if(!File.Exists(script))throw new IOException("Файл перезапуска не найден рядом с KOT Windows.");
        string ps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ps,"-NoProfile -File \""+script+"\" -ShowSettings"){
          WorkingDirectory=app,UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden
        }).Dispose();
      }catch(Exception ex){Notice(ex.Message,true);if(!Visible)tray.ShowBalloonTip(4000,"KOT Windows",ex.Message,ToolTipIcon.Warning);}
    }
    internal void ExitKOT(){if(IsDisposed||exiting)return;exiting=true;Close();}
    internal void OpenWindow(){
      if(IsDisposed||exiting)return;
      if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
      var screen=Screen.FromRectangle(Bounds);
      if(WindowState==FormWindowState.Normal)FitWindow(screen,false);
      Show();
      BringToFront();
      Activate();
      if(GetForegroundWindow()!=Handle&&!SetForegroundWindow(Handle))FlashWindow(Handle,true);
    }
    static bool DesktopForeground(){
      var window=GetForegroundWindow();
      if(window==IntPtr.Zero)return false;
      var name=new System.Text.StringBuilder(48);
      return GetClassName(window,name,name.Capacity)!=0&&(name.ToString()=="Progman"||name.ToString()=="WorkerW");
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int capacity);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")]static extern bool FlashWindow(IntPtr h,bool invert);
    static bool ReadCoordinate(string text,out double value){
      return Double.TryParse(text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!Double.IsNaN(value)&&!Double.IsInfinity(value);
    }
    bool ReadLocation(out double lat,out double lon){
      lat=lon=0;
      return ReadCoordinate(latitude.Text,out lat)&&ReadCoordinate(longitude.Text,out lon)&&Session.ValidLocation(lat,lon);
    }
    void RefreshCurrent(){
      try{currentView=WindowsLook.ReadDesktop();}
      catch(Exception){currentView=new WallpaperView{Background=Panel,Note="Windows не вернула данные об обоях."};}
      if(desktop.Active&&desktop.RendersRing)currentView.Path=desktop.ActivePath;
      current.Present(currentView,"Основной монитор",false);
      current.Animate(desktop.Active?session.Applied??session.Current(clock()):(Phase?)null,desktop.RendersRing);
      UpdatePreview(false);
    }
    void UpdatePreview(bool userChanged){
      for(int i=0;i<modes.Length;i++)modes[i].Mark(i==(int)selectedMode);
      double lat,lon;bool known=ReadLocation(out lat,out lon);
      bool solar=selectedMode==Mode.Dynamic;
      latitude.Enabled=longitude.Enabled=example.Enabled=solar;
      Phase? next=selectedMode==Mode.Static?(Phase?)fixedLook:solar&&known?
        (Phase?)Sun.At(clock(),lat,lon):null;
      for(int i=0;i<phases.Length;i++)phases[i].Mark(next.HasValue&&i==(int)next.Value,selectedMode==Mode.Static);
      apply.Enabled=true;
      motion.Enabled=selectedMode!=Mode.Base;
      draft.Animate(motion.Enabled&&motion.Checked?next:null,true,next);
      if(selectedMode==Mode.Base){
        try{
          var original=session.OriginalPreview();
          draft.Present(original??currentView,original==null?"Без изменений":"Исходный вид",true);
          modeHint.Text=original==null?"Оформление Windows останется прежним.":"KOT вернёт обои и цвета, сохранённые до первого применения.";
        }catch(IOException){draft.Present(null,"Снимок недоступен",true);modeHint.Text="Не удалось прочитать сохранённый исходный вид.";apply.Enabled=false;}
      }else if(next.HasValue){
        Phase p=next.Value;
        string note=solar?"По солнцу в текущий момент":null;
        draft.Present(new WallpaperView{Path=Looks.ImagePath(app,p),Background=Panel,Light=ShellStyleEnabled?(bool?)Looks.Light(p):null,Note=note},Looks.Names[(int)p],true);
        modeHint.Text=solar?"Координаты готовы. Нажми «Включить режим по солнцу».":"Выбери время суток. Предпросмотр не меняет рабочий стол.";
      }else{
        draft.Present(null,"Нужны координаты для расчёта солнца",true);
        modeHint.Text="Введи свои координаты или выбери «Самара».";
      }
      string key=selectedMode+"|"+fixedLook+"|"+latitude.Text+"|"+longitude.Text+"|"+motion.Checked;
      string saved=session.Config.Mode+"|"+session.Config.Fixed+"|"+(session.Config.HasLocation?session.Config.Latitude.ToString(CultureInfo.InvariantCulture):"")+"|"+(session.Config.HasLocation?session.Config.Longitude.ToString(CultureInfo.InvariantCulture):"")+"|"+(!session.Config.ReduceMotion);
      if(selectedMode==Mode.Base)apply.Text=session.HasBackup?"Вернуть исходное оформление":"Оставить как есть";
      else apply.Text=solar?(known?"Включить режим по солнцу":"Настроить координаты"):"Применить оформление";
      if(userChanged || (activePreviewKey!=key && key!=saved))Notice(key==saved?CurrentStatus():"Предпросмотр • изменения ещё не применены.",false);
      activePreviewKey=key;
    }
    void SetShellDecor(bool resume){
#if KOT_SHELL_STYLE
      if(testPreview)return;
      bool enabled=resume&&session.HasBackup&&session.Config.Mode!=Mode.Base;
      startSkin.SetEnabled(enabled);
      shellDecor.SetEnabled(enabled);
      taskbarSkin.SetEnabled(enabled);
      explorerFocus.SetEnabled(enabled);
#endif
    }
    void FinishTransition(BlackCurtain cover,bool success){
      try{
        SetShellDecor(true);
        if(ShellStyleEnabled&&cover!=null&&cover.IsCovering&&!testPreview&&session.HasBackup&&session.Config.Mode!=Mode.Base){
          var wait=System.Diagnostics.Stopwatch.StartNew();
          do{
            startSkin.Prepare();taskbarSkin.Prepare();shellDecor.Prepare();
            if(ShellReadyUnderCover)break;
            System.Threading.Thread.Sleep(30);
          }while(wait.ElapsedMilliseconds<1650&&cover.IsCovering);
        }
        if(cover!=null&&success)cover.Complete();
      }finally{if(cover!=null)cover.Dispose();}
    }
    internal bool ShellReadyUnderCover {get{
      return ShellStartShown&&taskbarSkin!=null&&taskbarSkin.Ready&&
        BlackCurtain.IsBehindBoundary(startSkin.OverlayHandle)&&BlackCurtain.IsBehindBoundary(taskbarSkin.OverlayHandle);
    }}
    internal string RevealStatus(){return "nativeMs="+applyWindowsMs+" previewMs="+applyPreviewMs+" cover="+TransitionShown+" start="+ShellStartShown+
      " bar="+ShellTaskbarShown+" ready="+(taskbarSkin!=null&&taskbarSkin.Ready)+
      " startBelow="+(startSkin!=null&&BlackCurtain.IsBehindBoundary(startSkin.OverlayHandle))+
      " barBelow="+(taskbarSkin!=null&&BlackCurtain.IsBehindBoundary(taskbarSkin.OverlayHandle))+"; "+StartSkin.Probe()+"; "+TaskbarSkin.Probe();}
    internal bool ShellStartShown {get{return startSkin!=null&&startSkin.ButtonShown;}}
    internal bool ShellTaskbarShown {get{return taskbarSkin!=null&&taskbarSkin.Shown;}}
    internal bool TransitionShown {get{return activeCover!=null&&activeCover.IsCovering;}}
    internal void ApplySelectedLook(){Apply();}
    internal bool DesktopFrameActive {get{return desktop.Active;}}
    internal string DesktopFramePath {get{return desktop.ActivePath;}}
    internal long DesktopPaintedFrames {get{return desktop.PaintedFrames;}}
    internal void TickCurrentLook(){Tick();}

    void Apply(){
      if(activeCover!=null&&activeCover.IsCovering)return;
      double lat,lon;bool known=ReadLocation(out lat,out lon);
      if(selectedMode==Mode.Dynamic&&!known){
        Notice("Введи широту и долготу или выбери «Самара».",true);
        latitude.Focus();
        return;
      }
      var saved=session.Config;
      if(!known&&selectedMode!=Mode.Dynamic&&saved.HasLocation){known=true;lat=saved.Latitude;lon=saved.Longitude;}
      bool changesDesktop=selectedMode!=Mode.Base||session.HasBackup||desktop.Active;
      BlackCurtain curtain=!testPreview&&changesDesktop?BlackCurtain.Begin(5900,200,2450):null;
      activeCover=curtain;
      var timing=System.Diagnostics.Stopwatch.StartNew();applyWindowsMs=applyPreviewMs=0;
      bool success=false;
      try{
        if(curtain!=null&&!curtain.IsCovering)throw new IOException("Не получилось подготовить чёрный переход. Оформление не изменилось.");
        if(changesDesktop&&!desktop.StopAndWait(1100))
          throw new IOException("Предыдущий живой фон ещё закрывается. Повтори через секунду.");
        if(selectedMode==Mode.Base)SetShellDecor(false);
        if(curtain!=null)curtain.Report(37);
        session.Select(selectedMode,fixedLook,known,lat,lon,clock(),motion.Checked);
        if(!testPreview)lockScreen.Observe(session.Config.Mode,session.Applied,app);
        applyWindowsMs=timing.ElapsedMilliseconds;
        if(curtain!=null)curtain.Report(74);
        tickFault=null;tickRetryAt=0;

        SyncLive();
        if(curtain!=null){desktop.WaitForLatest(850);liveAvailable=desktop.Active;curtain.Report(93);}
        RefreshCurrent();Notice(CurrentStatus(),false);
        applyPreviewMs=timing.ElapsedMilliseconds;success=true;
      }catch(Exception ex){
        SyncLive();RefreshCurrent();Notice(ex.Message,true);
        if(!Visible||WindowState==FormWindowState.Minimized)tray.ShowBalloonTip(4000,"KOT Windows",ex.Message,ToolTipIcon.Warning);
      }finally{FinishTransition(curtain,success);}
    }
    void Tick(){
      if(session.Config.Mode!=Mode.Dynamic||activeCover!=null&&activeCover.IsCovering)return;
      if(tickFault!=null&&unchecked(Environment.TickCount-tickRetryAt)<0)return;
      var now=clock();
      var old=session.Applied;
      bool changing=old!=session.Current(now);
      BlackCurtain cover=null;
      bool success=false;
      try{
        if(changing&&!testPreview&&DesktopForeground()){
          cover=BlackCurtain.Begin(5900,200,850);activeCover=cover;
          if(!cover.IsCovering)throw new IOException("Не получилось подготовить чёрный переход.");
        }
        if(changing){if(!desktop.StopAndWait(1100))throw new IOException("Предыдущий живой фон ещё закрывается.");}
        if(cover!=null)cover.Report(37);
        session.Tick(now);
        if(!testPreview)lockScreen.Observe(session.Config.Mode,session.Applied,app);
        if(old!=session.Applied)SyncLive();
        if(cover!=null){cover.Report(74);desktop.WaitForLatest(850);liveAvailable=desktop.Active;}
        success=true;
        if(tickFault!=null){tickFault=null;tickRetryAt=0;Notice(CurrentStatus(),false);}
      }catch(Exception ex){
        bool changed=tickFault!=ex.Message;
        tickFault=ex.Message;tickRetryAt=unchecked(Environment.TickCount+30000);
        if(changed){
          string message=ex.Message+" Повтор через 30 секунд.";
          Notice(message,true);
          if(!Visible||WindowState==FormWindowState.Minimized)tray.ShowBalloonTip(4000,"KOT Windows",message,ToolTipIcon.Warning);
        }
      }finally{
        if(changing||cover!=null)FinishTransition(cover,success);
      }
    }
    void RefreshMonitorWallpapers(){
      if(activeCover!=null&&activeCover.IsCovering)return;
      string current=LiveDesktop.DisplaySignature();
      if(current==displaySignature)return;
      if(session.Config.Mode!=Mode.Base&&session.HasBackup){
        try{WindowsLook.RefreshArt(app);}
        catch(Exception){return;} // The display may still be reconnecting.
      }
      displaySignature=current;
    }
    void SyncLive(){
      liveWanted=session.HasBackup&&session.Config.Mode!=Mode.Base&&!session.Config.ReduceMotion;
      if(!liveWanted){desktop.Stop();liveAvailable=false;return;}
      Phase phase=session.Applied??session.Current(clock());
      bool prior=liveAvailable;
      string oldStatus=CurrentStatus();
      // Once Select/Tick succeeds, the session knows the exact scene. Reading it back
      // from Explorer at this point can still return the previous image.
      liveAvailable=session.Applied.HasValue
        ?desktop.Start(Looks.ImagePath(app,phase),phase)
        :desktop.StartConfigured(app,phase);
      if(prior!=liveAvailable&&status.Text==oldStatus)Notice(CurrentStatus(),false);
    }
    string CurrentStatus(){
      Mode m=session.Config.Mode;
      if(m==Mode.Base)return session.HasBackup?"Есть сохранённый исходный вид.":"Базовый режим • KOT не меняет Windows.";
      Phase phase=session.Applied??session.Current(clock());
      return (m==Mode.Dynamic?"По солнцу":"Статический режим")+"  •  "+Looks.Names[(int)phase]+(m==Mode.Dynamic?"  •  работает в трее":"")+(liveWanted?(liveAvailable?"  •  живые обои":"  •  статичный резерв"):"");
    }
    void Notice(string text,bool error){status.Text=text;status.ForeColor=error?Color.FromArgb(255,130,176):Muted;}
  }
}
