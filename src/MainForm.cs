using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KOT {
  sealed partial class MainForm:Form {
    internal static readonly Color Bg=Color.FromArgb(15,13,27), Panel=Color.FromArgb(26,21,43), Ink=Color.FromArgb(246,241,255),
      Muted=Color.FromArgb(182,167,214), Violet=Color.FromArgb(180,137,255), Acid=Color.FromArgb(241,249,135);
    static readonly string[] ModeNames={"Исходный вид","Одна сцена","По солнцу"};
    static readonly string[] ModeInfo={"Вернуть оформление Windows","Выбрать один шаблон","Менять сцену по положению солнца"};

    readonly Func<DateTimeOffset> clock;
    readonly Session session;
    readonly string app;
    readonly TextBox latitude=new TextBox{Name="Latitude"},longitude=new TextBox{Name="Longitude"};
    readonly LocationPicker location;
    readonly Label modeHint, status;
    readonly Button apply;
    readonly ModeTile layers=new ModeTile("Конструктор обоев","Настроить персонажа, кольцо, подпись и эффекты обоев.");
    LayerEditor layerEditor;
    DisplayTarget primary;
    System.Collections.Generic.HashSet<string> displayIds;
    readonly CheckBox startup=new KotCheckBox();
    readonly ModeTile[] modes=new ModeTile[3];
    readonly Control[] phases=new Control[4];
    readonly KotDropDown[] pickers=new KotDropDown[5];
    readonly Panel presetPanel=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Color.Transparent};
    ScenePreset previewScene;
    bool fillingScenes,missingScene;
    readonly ViewCard current=new ViewCard("Сейчас",Muted),draft=new ViewCard("После применения",Acid);
    readonly NotifyIcon tray;
    readonly Icon shellIcon;
    readonly Timer timer=new Timer(),previewTimer=new Timer();
    readonly WallpaperWorker desktop=new WallpaperWorker();
    readonly LockScreenSync lockScreen=new LockScreenSync();
    readonly ExplorerFocus explorerFocus;
    readonly KotInputMode inputMode;
    internal bool KeyboardFocusVisible {get{return inputMode!=null&&inputMode.Keyboard;}}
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
    Action lastProblem;
    int? livePendingAt;
    bool liveFaultShown;
    bool lockFaultShown;
    readonly TableLayoutPanel chrome=new ThemeChrome{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=new Padding(0)};
    readonly Panel pages=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)};
    readonly TableLayoutPanel navigation=Columns(3);
    readonly Button themesTab=ActionButton("Темы",Panel,Ink);
    readonly ThemePage themePage;
    readonly string themePath;
    readonly Dictionary<Control,Color[]> originalUiColors=new Dictionary<Control,Color[]>();
    int pageIndex;
    readonly Panel navBand=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)};
    readonly Panel brandBand=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)};
    readonly Label brand=LabelFor("KOT  /  WINDOWS",Acid);
    readonly Button appearanceTab=ActionButton("Оформление",Panel,Ink),updatesTab=ActionButton("Обновления",Panel,Ink);
    readonly UpdatePage updatePage;
    readonly Panel viewport=new Panel{Dock=DockStyle.Fill,Name="SettingsScroll"};
    readonly KotScrollBar vertical=new KotScrollBar{Name="SettingsVertical",Visible=false,TabStop=false};
    readonly TableLayoutPanel dashboard=new TableLayoutPanel{ColumnCount=1,RowCount=8,Margin=new Padding(0),Name="SettingsLayout"};
    readonly TableLayoutPanel modeStrip=Columns(3),compare=Columns(2),phaseStrip=Columns(4),command=Columns(2);

    readonly Dictionary<Control,Font> baseFonts=new Dictionary<Control,Font>();
    readonly List<Font> scaledFonts=new List<Font>();
    int testDpi,layoutDpi,layoutWidth,layoutHeight;
    bool arranging,layoutReady;
    Mode layoutMode;
    bool showModeHint,showLocationHint;
    string windowScreen;


    public MainForm(Session session,string app,bool startHidden,bool testPreview=false,Func<DateTimeOffset> now=null,string updateData=null) {
      this.app=app;this.session=session;this.testPreview=testPreview;this.clock=now??(()=>DateTimeOffset.Now);
      UiPalette.Current=UiPalette.All[3];
      string userData=updateData??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows");
      themePath=testPreview&&updateData==null?null:Path.Combine(userData,"ui-theme.txt");
#if KOT_SHELL_STYLE
      startSkin=new StartSkin(()=>activeCover!=null&&activeCover.IsCovering);
      shellDecor=new ShellDecor(()=>activeCover!=null&&activeCover.IsCovering);
      taskbarSkin=new TaskbarSkin(()=>activeCover!=null&&activeCover.IsCovering);
#else
      startSkin=null;shellDecor=null;taskbarSkin=null;
#endif
      inputMode=new KotInputMode(this);
      explorerFocus=testPreview?null:new ExplorerFocus(true);
      selectedMode=session.Config.Mode;fixedLook=session.Config.Fixed;
      Text="KOT Windows v"+ReleaseInfo.Version; BackColor=Bg;ForeColor=Ink;Font=new Font("Segoe UI",10);
      FormBorderStyle=FormBorderStyle.None;
      StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=true;
      FitWindow(Screen.FromPoint(Cursor.Position),true);
      if(startHidden)WindowState=FormWindowState.Minimized;
      shellIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??(Icon)SystemIcons.Application.Clone();Icon=shellIcon;

      var root=dashboard;
      viewport.BackColor=root.BackColor=Bg;viewport.Controls.Add(root);viewport.Controls.Add(vertical);pages.Controls.Add(viewport);
      vertical.ValueChanged+=(s,e)=>dashboard.Top=-vertical.Value;
      viewport.MouseWheel+=ScrollSettings;
      vertical.MouseWheel+=ScrollSettings;
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      for(int i=0;i<8;i++)root.RowStyles.Add(new RowStyle(SizeType.Absolute,1));
      brand.Name="SettingsBrand";brand.Font=new Font("Segoe UI",25,FontStyle.Bold);
      brand.Margin=new Padding(0);
      chrome.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      chrome.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
      chrome.RowStyles.Add(new RowStyle(SizeType.Absolute,54));
      chrome.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
      chrome.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      AddTitleBar();
      brandBand.Controls.Add(brand);
      chrome.Controls.Add(brandBand,0,1);
      navigation.Name="SettingsTabs";appearanceTab.Name="AppearanceTab";updatesTab.Name="UpdatesTab";
      themesTab.Name="ThemesTab";
      navigation.Controls.Add(appearanceTab,0,0);navigation.Controls.Add(themesTab,1,0);navigation.Controls.Add(updatesTab,2,0);
      navigation.Dock=DockStyle.Left;
      navBand.Controls.Add(navigation);
      foreach(var tab in new[]{appearanceTab,themesTab,updatesTab})tab.Font=new Font("Segoe UI",11,FontStyle.Bold);
      navBand.Paint+=(s,e)=>{
        int y=navBand.ClientSize.Height-1,right=navBand.ClientSize.Width-navBand.Padding.Right;
        if(y>=0&&right>navBand.Padding.Left)
          using(var line=new Pen(UiPalette.Map(Color.FromArgb(65,48,92))))e.Graphics.DrawLine(line,navBand.Padding.Left+appearanceTab.Margin.Left,y,right-1,y);
      };
      chrome.Controls.Add(navBand,0,2);chrome.Controls.Add(pages,0,3);Controls.Add(chrome);

      for(int i=0;i<3;i++){
        Mode m=(Mode)i;
        modes[i]=new ModeTile(ModeNames[i],ModeInfo[i]);modes[i].Name="Mode"+m;
        modes[i].Click+=(s,e)=>{selectedMode=m;previewSlot=-1;UpdatePreview(true);};
        modeStrip.Controls.Add(modes[i],i,0);
      }
      root.Controls.Add(modeStrip,0,1);
      modeHint=LabelFor("",Muted);modeHint.AutoEllipsis=true;root.Controls.Add(modeHint,0,2);

      compare.Name="SettingsPreviews";current.Name="CurrentPreview";draft.Name="TargetPreview";
      compare.Controls.Add(current,0,0);compare.Controls.Add(draft,1,0);root.Controls.Add(compare,0,3);
      root.Controls.Add(presetPanel,0,4);
      presetPanel.Controls.Add(phaseStrip);
      for(int i=0;i<pickers.Length;i++){
        bool single=i==4;
        string title=single?"Шаблон":Looks.Names[i];
        var picker=pickers[i]=ScenePicker(single?"SinglePreset":"SolarPreset"+(Phase)i,title);
        picker.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
        var cell=Columns(1);
        cell.BackColor=Color.Transparent;
        cell.RowCount=2;cell.RowStyles[0].SizeType=SizeType.Absolute;
        cell.RowStyles.Add(new RowStyle(SizeType.Percent,63));
        cell.Controls.Add(LabelFor(title,Acid),0,0);cell.Controls.Add(picker,0,1);
        if(single)presetPanel.Controls.Add(cell);
        else{phases[i]=cell;phaseStrip.Controls.Add(cell,i,0);}
        int index=i;
        picker.SelectedIndexChanged+=(s,e)=>{
          if(fillingScenes)return;
          previewSlot=single?-1:index;UpdatePreview(true);
        };
        picker.SelectionChangeCommitted+=(s,e)=>{
          if(!single){previewSlot=index;UpdatePreview(false);}
        };
      }
      FillScenes(session.Config.Scenes);
      location=new LocationPicker(latitude,longitude,session.Config);
      root.Controls.Add(location,0,5);

      startup.Name="StartWithWindows";startup.Dock=DockStyle.Fill;startup.Text="Запускать вместе с Windows";startup.Checked=WindowsLook.StartsWithWindows;startup.ForeColor=Muted;
      startup.CheckedChanged+=(s,e)=>{if(busy)return;try{WindowsLook.SetStartup(startup.Checked,Application.ExecutablePath);}catch(Exception ex){busy=true;startup.Checked=!startup.Checked;busy=false;ReportIssue("AUTOSTART","Не удалось сохранить автозапуск",ex.Message,"Проверь права на настройки текущего пользователя и повтори.",ex);}};
      command.Controls.Add(startup,0,0);
      layers.Name="EditLayers";layers.Click+=(s,e)=>EditLayers();layers.Dock=DockStyle.None;layers.Anchor=AnchorStyles.Left;
      modeStrip.ColumnCount=5;modeStrip.Controls.Add(layers,3,0);
      modeStrip.Controls.Add(libraryButton,4,0);
      libraryButton.Click+=(s,e)=>OpenLibrary(previewScene);
      apply=ActionButton("Применить",Acid,Bg);apply.Name="ApplyLook";apply.Click+=(s,e)=>Apply();command.Controls.Add(apply,1,0);root.Controls.Add(command,0,6);
      status=LabelFor("",Muted);status.Name="LookStatus";status.AutoEllipsis=true;root.Controls.Add(status,0,7);

      var menu=new ContextMenuStrip{Renderer=new KotMenuRenderer()};
      titleBar.ContextMenuStrip=menu;
      Disposed+=(s,e)=>menu.Dispose();
      menu.Items.Add("Открыть KOT Windows",null,(s,e)=>OpenWindow());
      menu.Items.Add("Вернуть исходный вид",null,(s,e)=>{selectedMode=Mode.Base;Apply();});
      menu.Items.Add(new ToolStripSeparator());
      menu.Items.Add("Перезапустить KOT",null,(s,e)=>RestartKOT());
      var lastError=menu.Items.Add("Последняя ошибка",null,(s,e)=>{if(lastProblem!=null)lastProblem();});
      menu.Items.Add("Открыть журнал KOT",null,(s,e)=>KotErrors.Open(Diagnostics.LogPath,"LOG_OPEN"));
      menu.Opening+=(s,e)=>lastError.Enabled=lastProblem!=null;
      menu.Items.Add("Выйти из KOT",null,(s,e)=>ExitKOT());
      menu.Items.Add("Удалить KOT Windows…",null,(s,e)=>UninstallKOT());
      tray=new NotifyIcon{Text="KOT Windows",Icon=shellIcon,ContextMenuStrip=menu,Visible=!testPreview};tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)OpenWindow();};
      updatePage=new UpdatePage(app,updateData??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KOT Windows"),
        testPreview,message=>{updatesTab.Text="Обновления •";tray.ShowBalloonTip(4500,"KOT Windows",message,ToolTipIcon.Info);},
        ()=>!busy&&!exiting,ExitKOT);
      pages.Controls.Add(updatePage);
      themePage=new ThemePage(p=>SetUiPalette(p,true));
      pages.Controls.Add(themePage);
      themesTab.Click+=(s,e)=>ShowPage(1);
      appearanceTab.Click+=(s,e)=>ShowUpdates(false);
      updatesTab.Click+=(s,e)=>ShowUpdates(true);
      tray.BalloonTipClicked+=(s,e)=>{if(lastProblem!=null&&status.ForeColor==UiPalette.Map(Color.FromArgb(255,130,176)))lastProblem();else if(updatesTab.Text.EndsWith("•",StringComparison.Ordinal)){OpenWindow();ShowUpdates(true);}};
      ShowUpdates(false);
      location.Changed+=()=>{previewSlot=-1;UpdatePreview(true);};
      if(!testPreview)RefreshMonitorWallpapers();
      RefreshCurrent();
      Notice(CurrentStatus(),false);
      if(!testPreview){
        timer.Interval=5000;timer.Tick+=(s,e)=>{RefreshMonitorWallpapers();Tick();lockScreen.Poll();CheckLockScreen();SyncLive();CheckLive();Diagnostics.Maintain();if(Visible&&WindowState!=FormWindowState.Minimized)RefreshCurrent();};timer.Start();
        previewTimer.Interval=30;previewTimer.Tick+=(s,e)=>{
          if(!movingWindow&&Visible&&WindowState!=FormWindowState.Minimized){
            if(pageIndex==0){current.Frame();draft.Frame();}else if(pageIndex==4)libraryPreview.Frame();AnimateTitle();
            if(pageIndex==0&&Form.ActiveForm==this&&SystemInformation.IsMenuAnimationEnabled){
              foreach(var mode in modes)mode.AnimateHover();
              layers.AnimateHover();libraryButton.AnimateHover();
            }
          }
        };previewTimer.Start();
        Activated+=(s,e)=>BeginInvoke(new Action(()=>{if(Visible&&!IsDisposed&&WindowState!=FormWindowState.Minimized)RefreshCurrent();}));
      }
      Shown+=(s,e)=>{
        if(!testPreview){session.ObserveCurrentWallpaper(currentView.Path,clock());if(session.Config.Mode==Mode.Static)lockScreen.ObserveStaticStartup(app,currentView.Path,session.Config.Layers.Lock);SetShellDecor(true);Tick();SyncLive();Notice(CurrentStatus(),false);}
      };
      RememberFonts(this);
      RememberUiColors(this);
      SetUiPalette(UiPalette.Read(themePath),false);
      layoutReady=true;
      viewport.Resize+=(s,e)=>LayoutDashboard();
      Load+=(s,e)=>{if(!testPreview&&WindowState==FormWindowState.Normal)FitWindow(Screen.FromControl(this),false);LayoutDashboard();};
      LayoutDashboard();
      FormClosing+=(s,e)=>{
        if(!exiting&&e.CloseReason==CloseReason.UserClosing&&!testPreview){e.Cancel=true;Hide();return;}
        timer.Stop();previewTimer.Stop();desktop.Stop();tray.Visible=false;
      };
      Disposed+=(s,e)=>{ClearThumbnails();inputMode.Dispose();timer.Dispose();previewTimer.Dispose();desktop.Dispose();lockScreen.Dispose();if(explorerFocus!=null)explorerFocus.Dispose();if(startSkin!=null)startSkin.Dispose();if(shellDecor!=null)shellDecor.Dispose();if(taskbarSkin!=null)taskbarSkin.Dispose();tray.Dispose();shellIcon.Dispose();foreach(var f in scaledFonts)f.Dispose();};
    }

    protected override void SetVisibleCore(bool value){
      if(!value||Visible||WindowState==FormWindowState.Minimized||Opacity==0){
        base.SetVisibleCore(value);return;
      }
      // Paint the entire child window tree before exposing the first frame.
      double opacity=Opacity;
      Opacity=0;
      try{
        base.SetVisibleCore(true);
        Refresh();
      }finally{if(!IsDisposed)Opacity=opacity;}
    }

    void ShowUpdates(bool show){ShowPage(show?2:0);}
    void ShowPage(int index){
      pageIndex=index;
      var next=index==4?(Control)library:index==3?(Control)layerEditor:index==0?viewport:index==1?themePage:(Control)updatePage;
      // Reveal the next page before removing the previous one, with no empty background in between.
      next.BringToFront();
      next.Show();
      if(index==0)LayoutDashboard();
      foreach(Control page in pages.Controls)if(page!=next)page.Hide();
      if(index!=4&&library!=null){library.Dispose();library=null;libraryList=null;libraryPreview=null;}
      if(index!=3&&layerEditor!=null){layerEditor.Dispose();layerEditor=null;}
      if(index==2)updatesTab.Text="Обновления";
      StyleNavigation();
    }
    void StyleNavigation(){
      var tabs=new[]{appearanceTab,themesTab,updatesTab};
      for(int i=0;i<tabs.Length;i++){
        var tab=(KotButton)tabs[i];bool active=i==(pageIndex>=3?0:pageIndex);
        tab.BackColor=UiPalette.Map(active?Color.FromArgb(57,37,86):Panel);
        tab.ForeColor=UiPalette.Map(active?Ink:Muted);
        tab.TabSelected=active;tab.Invalidate();
      }
    }
    void RememberUiColors(Control owner){
      if(!(owner is PictureBox))originalUiColors[owner]=new[]{owner.BackColor,owner.ForeColor};
      foreach(Control child in owner.Controls)RememberUiColors(child);
    }
    void SetUiPalette(UiPalette palette,bool save){
      if(save&&themePath!=null){
        try{Directory.CreateDirectory(Path.GetDirectoryName(themePath));File.WriteAllText(themePath,palette.Key);}
        catch(IOException ex){ReportIssue("THEME_SAVE","Не удалось сохранить тему",ex.Message,"Проверь доступ к папке настроек KOT.",ex);return;}
        catch(UnauthorizedAccessException ex){ReportIssue("THEME_SAVE","Не удалось сохранить тему",ex.Message,"Проверь доступ к папке настроек KOT.",ex);return;}
      }
      UiPalette.Current=palette;
      SuspendLayout();
      try{
        foreach(var entry in originalUiColors){
          var c=entry.Key;
          c.BackColor=UiPalette.Map(entry.Value[0]);c.ForeColor=UiPalette.Map(entry.Value[1]);
          var field=c as KotCoordinateField;if(field!=null)field.RefreshStyle();
          if(c is ViewCard||c is UpdateSurface)KotGeometry.ClipPanel(c,15);
        }
        if(UiThemeArt.Active(palette)){
          chrome.BackColor=palette.Poster;
          // One composition, visible through the header and page margins.
          brandBand.BackColor=brand.BackColor=navBand.BackColor=pages.BackColor=
            viewport.BackColor=themePage.BackColor=updatePage.BackColor=Color.Transparent;
          if(UiThemeArt.HasBadge(palette))brand.ForeColor=palette.Background;
          if(palette.Key=="nightcity"){
            dashboard.BackColor=compare.BackColor=modeStrip.BackColor=modeHint.BackColor=status.BackColor=command.BackColor=
              phaseStrip.BackColor=startup.BackColor=Color.Transparent;
            location.ShowBackdrop();
          }
        }
        current.ApplyUiTheme();draft.ApplyUiTheme();
        location.StyleSources();updatePage.ApplyUiTheme();
        themePage.Mark(palette);StyleNavigation();
        Invalidate(true);
      }finally{ResumeLayout(false);}
    }
    void FillScenes(ScenePlan plan){
      var choices=session.Choices();
      fillingScenes=true;missingScene=choices.Length<4;
      try{
        for(int i=0;i<pickers.Length;i++){
          var picker=pickers[i];
          var name=plan==null?null:i==4?plan.Single:plan.Solar[i];
          var slot=i==4?fixedLook:(Phase)i;
          var scene=session.Resolve(name,slot);
          picker.Items.Clear();picker.Items.AddRange(choices);picker.SelectedItem=scene;
          if(scene==null||scene.Name!=(name??Looks.Pictures[(int)slot]))missingScene=true;
        }
      }finally{fillingScenes=false;}
    }
    ScenePlan DraftPlan(){
      var plan=new ScenePlan();
      for(int i=0;i<pickers.Length;i++){
        var scene=pickers[i].SelectedItem as ScenePreset;
        if(scene==null)continue;
        if(i==4)plan.Single=scene.Name;else plan.Solar[i]=scene.Name;
      }
      return plan;
    }
    internal void SelectPreview(Phase p){
      selectedMode=Mode.Static;pickers[4].SelectedItem=session.Resolve(null,p);UpdatePreview(true);
    }
    internal void SelectSolarPreview(double lat,double lon){
      previewSlot=-1;selectedMode=Mode.Dynamic;location.Choose(LocationSource.Coordinates);
      latitude.Text=lat.ToString(CultureInfo.InvariantCulture);
      longitude.Text=lon.ToString(CultureInfo.InvariantCulture);
      UpdatePreview(true);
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
    int[] LayoutRows(int w,int height,bool solar,int dpi){
      bool compact=w<690,tiny=w<440;
      int[] rows={0,tiny?230:w<960?92:46,compact?44:36,0,0,solar?(w>=850?92:120):0,
        compact?92:46,compact?42:32};
      if(!showModeHint)rows[2]=12;
      if(solar&&!showLocationHint)rows[5]=w>=850?68:104;
      rows[4]=selectedMode==Mode.Base?0:solar&&w<900?132:66;
      for(int i=0;i<rows.Length;i++)rows[i]=Px(rows[i],dpi);
      // Size the previews after reserving the actual height of the controls and padding.
      rows[3]=Math.Max(Px(compact?360:180,dpi),
        Math.Min(Px(compact?520:560,dpi),height-LayoutHeight(rows,dpi)));
      return rows;
    }
    static int LayoutHeight(int[] rows,int dpi){
      int height=Px(14,dpi)+Px(10,dpi);
      foreach(int row in rows)height+=row;
      return height;
    }
    int chromeDpi;
    void LayoutChrome(int dpi){
      if(dpi==chromeDpi)return;
      chromeDpi=dpi;
      chrome.RowStyles[0].Height=Px(32,dpi);
      chrome.RowStyles[1].Height=Px(54,dpi);
      chrome.RowStyles[2].Height=Px(60,dpi);
      SizeTitleButtons(dpi);

      updatePage.SetDpi(dpi);themePage.SetDpi(dpi);
    }
    void LayoutDashboard(){
      if(!layoutReady||arranging||viewport.Width<=0||viewport.Height<=0)return;
      int dpi=SettingDpi();
      bool solar=selectedMode==Mode.Dynamic;
      bool hint=modeHint.Text.Length>0,locationHint=solar&&location.HasHint;
      if(dpi==layoutDpi&&layoutWidth==viewport.Width&&layoutHeight==viewport.Height&&layoutMode==selectedMode&&
        showModeHint==hint&&showLocationHint==locationHint)return;
      showModeHint=hint;showLocationHint=locationHint;
      layoutMode=selectedMode;
      arranging=true;dashboard.SuspendLayout();
      int previousScroll=vertical.Value;
      try{
                if(dpi!=layoutDpi){ScaleFonts(dpi);current.PrepareTypography(dpi);draft.PrepareTypography(dpi);}
        LayoutChrome(dpi);

        layoutDpi=dpi;layoutWidth=viewport.Width;layoutHeight=viewport.Height;
        int w=(int)(Math.Min(Px(1420,dpi),layoutWidth)*96.0/dpi);
        int scroll=0;
        if(LayoutHeight(LayoutRows(w,layoutHeight,solar,dpi),dpi)>layoutHeight){
          scroll=Px(20,dpi);
          try{scroll=Math.Max(scroll,GetSystemMetricsForDpi(2,(uint)dpi)+2);}catch(EntryPointNotFoundException){}
        }
        int available=Math.Max(1,layoutWidth-scroll);
        int width=Math.Min(Px(1420,dpi),available);
        w=(int)(width*96.0/dpi);
        bool compact=w<690,tiny=w<440;
        int[] heights=LayoutRows(w,layoutHeight,solar,dpi);
        dashboard.Padding=new Padding(Px(w<420?10:22,dpi),Px(14,dpi),Px(w<420?10:22,dpi),Px(10,dpi));
        for(int i=0;i<heights.Length;i++)dashboard.RowStyles[i].Height=heights[i];
        var choices=new Control[]{modes[0],modes[1],modes[2],layers,libraryButton};
        if(tiny)Arrange(modeStrip,choices,new[]{100f},new[]{2,3,4,0,1},null,5);
        else if(w<960)Arrange(modeStrip,choices,new[]{17f,16f,17f,17f,16f,17f},new[]{6,8,10,0,3},new[]{2,2,2,3,3},2);
        else Arrange(modeStrip,choices,new[]{20f,20f,20f,20f,20f},Positions(5),null,1);
        Arrange(compare,new Control[]{current,draft},compact?new[]{100f}:new[]{50f,50f},Positions(2),null,compact?2:1);
        Arrange(phaseStrip,phases,w<900?new[]{50f,50f}:new[]{25f,25f,25f,25f},Positions(4),null,w<900?2:1);
        foreach(var picker in pickers){
          ((TableLayoutPanel)picker.Parent).RowStyles[0].Height=Px(22,dpi);
          picker.ItemHeight=Px(28,dpi);picker.DropDownWidth=Px(400,dpi);
        }
        location.ScaleLayout(dpi);

        var buttonMargin=new Padding(Px(3,dpi));
        foreach(var tile in modes)tile.Margin=buttonMargin;
        libraryButton.Margin=layers.Margin=apply.Margin=buttonMargin;
        var commands=new Control[]{startup,apply};
        if(compact)Arrange(command,commands,new[]{100f},Positions(2),null,2);
        else Arrange(command,commands,w<960?new[]{50f,50f}:new[]{80f,20f},Positions(2),null,1);
        layers.Dock=DockStyle.Fill;
        apply.Dock=DockStyle.Fill;
        int total=LayoutHeight(heights,dpi);
        bool needsScroll=total>layoutHeight;
        vertical.Visible=needsScroll;
        if(needsScroll){
          vertical.Bounds=new Rectangle(layoutWidth-scroll,0,scroll,layoutHeight);
          vertical.Maximum=Math.Max(0,total-1);
          vertical.LargeChange=Math.Max(1,layoutHeight);
          vertical.SmallChange=Px(32,dpi);
          vertical.Value=Math.Min(previousScroll,Math.Max(0,total-layoutHeight));
          vertical.Invalidate();
          vertical.BringToFront();
        }else vertical.Value=0;
        dashboard.SetBounds((available-width)/2,-vertical.Value,width,total);
        int left=dashboard.Left+dashboard.Padding.Left+current.Margin.Left;
        int right=layoutWidth-dashboard.Right+dashboard.Padding.Right+draft.Margin.Right;
        brandBand.Padding=new Padding(Math.Max(0,left-4),0,0,0);
        navBand.Padding=new Padding(Math.Max(0,left-appearanceTab.Margin.Left),Px(2,dpi),right,Px(12,dpi));
        navigation.Width=Math.Max(1,Math.Min(Px(528,dpi),layoutWidth-left-right));
        navBand.Invalidate();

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
    bool movingWindow;
    protected override void WndProc(ref Message m){
      if(m.Msg==0x0231)movingWindow=true; // WM_ENTERSIZEMOVE
      if(m.Msg==0x0232)movingWindow=false;
      if(HandleTitleMessage(ref m))return;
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
    internal static Button ActionButton(string name,Color back,Color fore){
      var b=new KotButton{Text=name,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,BackColor=back,ForeColor=fore,Cursor=Cursors.Hand,Font=new Font("Segoe UI",10,FontStyle.Bold)};
      b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=ControlPaint.Light(back,.14f);return b;
    }

    void RestartKOT(){
      if(busy||exiting)return;
      try{
        using(var parent=System.Diagnostics.Process.GetCurrentProcess())
        using(var next=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
          Application.ExecutablePath,"--restart-after "+parent.Id.ToString(CultureInfo.InvariantCulture)){
          WorkingDirectory=app,UseShellExecute=false,CreateNoWindow=true
        })){
          if(next==null)throw new InvalidOperationException("Не удалось запустить KOT Windows.");
        }
        Diagnostics.Info("RESTART","handoff started");ExitKOT();
      }catch(Exception ex){ReportIssue("RESTART_START","Не удалось перезапустить KOT",ex.Message,"Закрой KOT через трей и снова открой его ярлыком.",ex);}
    }
    void UninstallKOT(){
      if(testPreview||exiting||busy||activeCover!=null&&activeCover.IsCovering||updatePage.Installing)return;
      if(MessageBox.Show("Восстановить рабочий стол и экран блокировки, затем удалить KOT Windows и его настройки?",
          "Удаление KOT Windows",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
      var data=Path.GetDirectoryName(themePath);
      timer.Stop();busy=true;
      try{
        var script=Uninstaller.Prepare(app,data,System.Diagnostics.Process.GetCurrentProcess().Id);
        if(!desktop.StopAndWait(3000))throw new IOException("Не удалось остановить живые обои. Файлы не удалены.");
        SetShellDecor(false);
        lockScreen.StopAndWait();
        if(!session.HasBackup&&session.Config.Mode!=Mode.Base)
          throw new IOException("Нет сохранённого оформления рабочего стола. Сначала восстанови его вручную; файлы не удалены.");
        LockScreenSync.RestoreOriginal(data);
        var cfg=session.Config;
        session.Select(Mode.Base,cfg.Fixed,cfg.HasLocation,cfg.Latitude,cfg.Longitude,clock());
        using(Uninstaller.Launch(script)){}
        ExitKOT();
      }catch(Exception ex){
        if(!exiting){timer.Start();SyncLive();RefreshCurrent();}
        ReportIssue("UNINSTALL","Удаление KOT остановлено",ex.Message,"Устрани указанную причину и повтори удаление.",ex,true);
      }finally{busy=false;}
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
    static string LocationKey(bool valid,double latitude,double longitude,LocationInput input){
      if(!valid)return "";
      var source=input==null?LocationSource.Coordinates:input.Authority??input.Source;
      string id=source==LocationSource.City?input.CityId:source==LocationSource.TimeZone?input.TimeZoneId:"";
      return source+"|"+id+"|"+latitude.ToString("R",CultureInfo.InvariantCulture)+"|"+longitude.ToString("R",CultureInfo.InvariantCulture);
    }
    void RefreshCurrent(){
      try{currentView=WindowsLook.ReadDesktop();}
      catch(Exception ex){Diagnostics.Error("DESKTOP_READ",ex);currentView=new WallpaperView{Background=Panel,Note="Windows не вернула данные об обоях."};}
      bool live=desktop.Active&&desktop.RendersRing;
      if(live)currentView.Path=desktop.ActivePath;
      current.Present(currentView,"Основной монитор",live?Screen.PrimaryScreen.Bounds.Size:Size.Empty,live?session.Config.Layers.Desktop:null,live?primary:null);
      current.Animate(desktop.Active?session.Applied??session.Current(clock()):(Phase?)null,desktop.RendersRing,null,!session.Config.ReduceMotion);
      UpdatePreview(false);
    }
    void UpdatePreview(bool userChanged){
      for(int i=0;i<modes.Length;i++)modes[i].Mark(i==(int)selectedMode);
      double lat,lon;bool known=location.Read(out lat,out lon);
      bool solar=selectedMode==Mode.Dynamic;
      location.Visible=solar;
      presetPanel.Visible=selectedMode!=Mode.Base;
      phaseStrip.Visible=solar;pickers[4].Parent.Visible=selectedMode==Mode.Static;
      var single=pickers[4].SelectedItem as ScenePreset;
      if(single!=null)fixedLook=single.Picture;
      int nowSlot=solar&&known?(int)Sun.At(clock(),lat,lon):4;
      int slot=solar&&previewSlot>=0?previewSlot:nowSlot;
      draft.Heading=slot!=nowSlot?"Предпросмотр • "+Looks.Names[slot]:"После применения";
      previewScene=pickers[slot].SelectedItem as ScenePreset;
      if(previewScene!=null&&!session.Available(previewScene.Picture,previewScene.Layers.Desktop)){
        FillScenes(DraftPlan());
        previewScene=pickers[slot].SelectedItem as ScenePreset;
      }
      bool available=previewScene!=null;
      apply.Enabled=selectedMode==Mode.Base||available;
      libraryButton.Enabled=layers.Enabled=available;
      Phase? next=available&&(selectedMode==Mode.Static||solar&&(known||previewSlot>=0))?(Phase?)previewScene.Picture:null;
      draft.Animate(next,true,next,available&&!previewScene.ReduceMotion);
      if(selectedMode==Mode.Base){
        try{
          var original=session.OriginalPreview();
          draft.Present(original??currentView,original==null?"Без изменений":"Исходный вид");
          modeHint.Text=original==null?"":"Вернутся обои и цвета, сохранённые до первого применения.";
        }catch(Exception ex){Diagnostics.Error("BACKUP_READ",ex);draft.Present(null,"Снимок недоступен");modeHint.Text="Не удалось прочитать сохранённый исходный вид.";apply.Enabled=false;}
      }else if(next.HasValue){
        Phase p=next.Value;
        string note=solar&&known?(slot!=nowSlot?"Сейчас по солнцу · "+Looks.Names[nowSlot]:location.PreviewNote):null;
        draft.Present(new WallpaperView{Path=Looks.ImagePath(app,p),Background=Panel,Light=ShellStyleEnabled?(bool?)Looks.Light(p):null,Note=note},Looks.PictureLabel(previewScene.Name),Screen.PrimaryScreen.Bounds.Size,previewScene.Layers.Desktop,primary);
        modeHint.Text=missingScene?"Недоступные шаблоны заменены резервными.":solar&&!known?location.NeedLocation:"";
      }else if(!available){
        draft.Present(null,"Картинки недоступны");
        modeHint.Text="Восстановите файлы в папке assets и перезапустите KOT. Текущие обои сохранены.";
      }else{
        draft.Present(null,"Местоположение не задано");
        modeHint.Text=location.NeedLocation;
      }
      LayoutDashboard();
      var config=session.Config;
      var plan=DraftPlan();
      var savedPlan=config.Scenes??new ScenePlan();
      string key=selectedMode+"|"+(solar?ScenePlan.Key(LocationKey(known,lat,lon,location.Snapshot()),ScenePlan.Key(plan.Solar)):plan.Single);
      string saved=config.Mode+"|"+(config.Mode==Mode.Dynamic?ScenePlan.Key(LocationKey(config.HasLocation,config.Latitude,config.Longitude,config.Location),
        ScenePlan.Key(Array.ConvertAll(new[]{0,1,2,3},i=>savedPlan.Solar[i]??Looks.Pictures[i]))):savedPlan.Single??Looks.Pictures[(int)config.Fixed]);
      if(selectedMode==Mode.Base)apply.Text=session.HasBackup?"Вернуть исходный вид":"Оставить как есть";
      else apply.Text=solar&&!known?"Указать место":"Применить";
      if(userChanged || (activePreviewKey!=key && key!=saved))Notice(key==saved?CurrentStatus():"Изменения не применены.",false);
      activePreviewKey=key;
    }
    void SetShellDecor(bool resume){
      if(explorerFocus!=null)explorerFocus.SetEnabled(resume&&session.Config.Mode!=Mode.Base);
#if KOT_SHELL_STYLE
      if(testPreview)return;
      bool enabled=resume&&session.HasBackup&&session.Config.Mode!=Mode.Base;
      startSkin.SetEnabled(enabled);
      shellDecor.SetEnabled(enabled);
      taskbarSkin.SetEnabled(enabled);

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

    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
      if(pageIndex==3&&keyData==Keys.Escape&&!layerEditor.HasOpenSelector){layerEditor.CancelEdit();return true;}
      if(pageIndex==4&&keyData==Keys.Escape&&!libraryList.DroppedDown){ShowPage(0);libraryButton.Focus();return true;}
      return base.ProcessCmdKey(ref msg,keyData);
    }
    void EditLayers(ScenePreset fromLibrary=null){
      bool returnToLibrary=pageIndex==4;
      var source=fromLibrary??previewScene;
      if(source==null)return;
      var original=session.Custom(fromLibrary)?fromLibrary:null;
      try{
        layerEditor=new LayerEditor(app,source.Picture,!source.ReduceMotion,source.Layers,WindowsLook.Displays());
        if(original!=null)layerEditor.PresetName.Text=original.Name;
        layerEditor.Finished+=commit=>{
          string name=layerEditor.PresetName.Text.Trim();
          if(commit){
            try{source=session.SaveScene(name,layerEditor.FixedScene,layerEditor.Draft,layerEditor.Ambient,original);}
            catch(Exception ex){layerEditor.SaveError(ex.Message);return;}
            RefreshScenes(original,source);
          }
          if(returnToLibrary){OpenLibrary(source);return;}
          ShowPage(0);
          if(commit)Notice("Шаблон «"+name+"» сохранён.",false);
          else layers.Focus();
        };
        pages.Controls.Add(layerEditor);ShowPage(3);
      }catch(Exception ex){ReportIssue("LAYER_EDITOR","Не удалось открыть слои",ex.Message,"Проверь файлы выбранной сцены.",ex);}
    }
    void Apply(){
      if(activeCover!=null&&activeCover.IsCovering)return;
      var mode=selectedMode;var phase=fixedLook;
      double lat,lon;bool known=location.Read(out lat,out lon);
      if(mode==Mode.Dynamic&&!known){
        ReportIssue("LOCATION_INPUT","Проверь местоположение",location.NeedLocation,
          "Укажи широту и долготу или выбери город либо часовой пояс.",null);
        location.FocusEntry();
        return;
      }
      var saved=session.Config;
      if(mode!=Mode.Dynamic){known=saved.HasLocation;lat=saved.Latitude;lon=saved.Longitude;}
      bool changesDesktop=mode!=Mode.Base||session.HasBackup||desktop.Active;
      BlackCurtain curtain=null;
      bool restoreSpotlight=false;
      Exception failure=null;
      var timing=System.Diagnostics.Stopwatch.StartNew();applyWindowsMs=applyPreviewMs=0;
      bool success=false;
      try{
        if(!testPreview&&mode!=Mode.Base&&WindowsLook.IsSpotlight&&
          !KotErrors.Confirm(Visible?this:null,"Windows Spotlight",
            "KOT переключит фон Windows на «Фото», чтобы применить оформление.",
            "После возврата в базовый режим включить Windows Spotlight можно в параметрах фона."))return;
        restoreSpotlight=!testPreview&&mode==Mode.Base&&session.OriginalWasSpotlight();
        curtain=!testPreview&&changesDesktop?BlackCurtain.Begin(5900,200,2450):null;
        activeCover=curtain;
        if(curtain!=null&&!curtain.IsCovering)throw new IOException("Не получилось подготовить чёрный переход. Оформление не изменилось.");
        if(changesDesktop&&!desktop.StopAndWait(1100))
          throw new IOException("Предыдущий живой фон ещё закрывается. Повтори через секунду.");
        if(mode==Mode.Base)SetShellDecor(false);
        if(curtain!=null)curtain.Report(37);
        var input=mode==Mode.Dynamic?location.Snapshot():null;
        var plan=DraftPlan();
        if(mode==Mode.Dynamic){
          phase=saved.Fixed;
          plan.Single=saved.Scenes==null?null:saved.Scenes.Single;
        }else if(saved.Scenes!=null)plan.Solar=saved.Scenes.Solar;
        else plan.Solar=new string[4];
        session.Select(mode,phase,known,lat,lon,clock(),location:input,scenes:plan);
        if(!testPreview)lockScreen.Observe(session.Config.Mode,session.Applied,app,session.Config.Layers.Lock);
        applyWindowsMs=timing.ElapsedMilliseconds;
        if(curtain!=null)curtain.Report(74);
        tickFault=null;tickRetryAt=0;

        SyncLive();
        if(curtain!=null){desktop.WaitForLatest(850);liveAvailable=desktop.Active;curtain.Report(93);}
        previewSlot=-1;RefreshCurrent();Notice(CurrentStatus(),false);
        applyPreviewMs=timing.ElapsedMilliseconds;success=true;
        if(!testPreview)Diagnostics.Info("LOOK_APPLIED",mode+" "+(session.Applied.HasValue?session.Applied.Value.ToString():"original"));
      }catch(Exception ex){
        failure=ex;
        if(!testPreview)Diagnostics.Error("LOOK_APPLY",ex);
        SyncLive();RefreshCurrent();
      }finally{FinishTransition(curtain,success);}
      if(failure!=null)ReportIssue("LOOK_APPLY","Не удалось применить оформление",failure.Message,
        "Повтори действие. Если Windows не включила режим «Фото», выбери его в параметрах фона.",failure,true);
      else if(success&&restoreSpotlight&&!WindowsLook.IsSpotlight)
        ReportIssue("SPOTLIGHT_RESTORE","Восстановление Windows Spotlight","Исходное фото восстановлено.",
          "Чтобы вернуть Windows Spotlight, открой параметры фона и выбери «Windows Spotlight».",null,true);
    }
    void Tick(){
      if(session.Config.Mode==Mode.Base||activeCover!=null&&activeCover.IsCovering)return;
      if(tickFault!=null&&unchecked(Environment.TickCount-tickRetryAt)<0)return;
      var now=clock();
      bool changing=session.NeedsChange(now);
      if(session.Config.Mode==Mode.Static&&!changing)return;
      BlackCurtain cover=null;
      bool success=false;
      try{
        if(changing&&!testPreview&&WindowsLook.IsSpotlight)throw new IOException("В Windows включён Spotlight. Примени режим KOT вручную, чтобы подтвердить переключение на «Фото».");
        if(changing&&!testPreview&&DesktopForeground()){
          cover=BlackCurtain.Begin(5900,200,850);activeCover=cover;
          if(!cover.IsCovering)throw new IOException("Не получилось подготовить чёрный переход.");
        }
        if(changing){if(!desktop.StopAndWait(1100))throw new IOException("Предыдущий живой фон ещё закрывается.");}
        if(cover!=null)cover.Report(37);
        session.Tick(now);
        if(!testPreview)lockScreen.Observe(session.Config.Mode,session.Applied,app,session.Config.Layers.Lock);
        if(changing)SyncLive();
        if(cover!=null){cover.Report(74);desktop.WaitForLatest(850);liveAvailable=desktop.Active;}
        success=true;
        if(tickFault!=null){tickFault=null;tickRetryAt=0;Notice(CurrentStatus(),false);}
      }catch(Exception ex){
        bool changed=tickFault!=ex.Message;
        tickFault=ex.Message;tickRetryAt=unchecked(Environment.TickCount+30000);
        if(changed){
          string message=ex.Message+" Повтор через 30 секунд.";
          ReportIssue("SOLAR_TICK","Не удалось сменить сцену по солнцу",message,"Если ошибка повторится, примени режим заново.",ex,true,true);
        }
      }finally{
        if(changing||cover!=null)FinishTransition(cover,success);
      }
    }
    void RefreshMonitorWallpapers(){
      if(activeCover!=null&&activeCover.IsCovering)return;
      string current=LiveDesktop.DisplaySignature();
      if(current==null||current==displaySignature)return;
      try{
        var displays=WindowsLook.Displays();
        ClearThumbnails();primary=displays[0];
        var ids=new System.Collections.Generic.HashSet<string>(displays.ConvertAll(d=>d.Id),StringComparer.OrdinalIgnoreCase);
        var added=new System.Collections.Generic.HashSet<string>(ids,StringComparer.OrdinalIgnoreCase);
        if(displayIds==null)added.Clear();else added.ExceptWith(displayIds);
        if(session.Config.Mode!=Mode.Base&&session.HasBackup){
          WindowsLook.RefreshArt(app,session.Config.Layers.Desktop,session.Applied??session.Current(clock()),added,session.RememberMonitor);
          WindowsLook.TrimFrames(session.OriginalMonitorPaths());
          if(displaySignature!=null&&session.Config.Mode==Mode.Static)
            lockScreen.ObserveStaticStartup(app,WindowsLook.ReadDesktop().Path,session.Config.Layers.Lock);
        }
        displayIds=ids;
      }catch(Exception ex){Diagnostics.Error("DISPLAY_REFRESH",ex);return;}
      displaySignature=current;
    }
    void SyncLive(){
      var style=session.Config.Layers.Desktop;
      bool ambient=!session.Config.ReduceMotion;
      Phase phase=session.Applied??session.Current(clock());
      liveWanted=session.HasBackup&&session.Config.Mode!=Mode.Base&&session.Available(phase,style)&&(ambient||style.Ring&&(style.RingOpacity>0||style.ShadeOpacity>0));
      if(!liveWanted){desktop.Stop();liveAvailable=false;livePendingAt=null;liveFaultShown=false;return;}
      if(!livePendingAt.HasValue)livePendingAt=Environment.TickCount;
      bool prior=liveAvailable;
      string oldStatus=CurrentStatus();
      // Once Select/Tick succeeds, the session knows the exact scene. Reading it back
      // from Explorer at this point can still return the previous image.
      liveAvailable=session.Applied.HasValue
        ?desktop.Start(Looks.ImagePath(app,phase),phase,true,true,style,ambient)
        :desktop.StartConfigured(app,phase,style,ambient);
      if(prior!=liveAvailable&&status.Text==oldStatus)Notice(CurrentStatus(),false);
    }
    void CheckLive(){
      if(!liveWanted||!livePendingAt.HasValue)return;
      if(desktop.Active){
        if(liveFaultShown)Diagnostics.Info("LIVE_RECOVERED","renderer active");
        liveFaultShown=false;livePendingAt=Environment.TickCount;return;
      }
      if(liveFaultShown||unchecked(Environment.TickCount-livePendingAt.Value)<8000)return;
      string reason=desktop.Failure;
      if(reason==null&&unchecked(Environment.TickCount-livePendingAt.Value)<15000)return;
      liveFaultShown=true;
      ReportIssue("LIVE_FALLBACK","Живые обои не запустились",
        (reason??"KOT не получил подтверждение запуска анимации.")+" Рабочий стол показывает статичную сцену.",
        "Попробуй перезапустить KOT через значок рядом с часами. Если ошибка повторится, приложи лог.",null,false,true);
    }
    void CheckLockScreen(){
      if(lockScreen.Failure==null){lockFaultShown=false;return;}
      if(lockFaultShown)return;
      lockFaultShown=true;
      ReportIssue("LOCK_SCREEN","Экран блокировки не обновился",
        "Windows не приняла новое изображение. Обои рабочего стола от этого не меняются.",
        "Проверь, что Windows разрешает менять изображение экрана блокировки. KOT повторит попытку автоматически.",
        lockScreen.Failure,false,true);
    }
    void ReportIssue(string code,string title,string message,string solution,Exception ex,bool settings=false,bool background=false){
      Notice(message,true);
      if(testPreview)return;
      Diagnostics.Error(code,ex);
      lastProblem=()=>KotErrors.Show(Visible&&WindowState!=FormWindowState.Minimized?this:null,code,title,message,solution,ex,settings);
      if(background){
        if(Visible&&WindowState!=FormWindowState.Minimized&&Form.ActiveForm==this)lastProblem();
        else tray.ShowBalloonTip(5000,title,message,ToolTipIcon.Warning);
      }else lastProblem();
    }
    string CurrentStatus(){
      Mode m=session.Config.Mode;
      if(m==Mode.Base)return session.HasBackup?"Есть сохранённый исходный вид.":"Исходный вид Windows";
      Phase phase=session.Applied??session.Current(clock());
      return (m==Mode.Dynamic?"По солнцу":"Статический режим")+"  •  "+Looks.PictureLabel(session.Config.Scenes==null?Looks.Pictures[(int)phase]:session.Config.Scenes.Active)+(liveWanted?(liveAvailable?"  •  живые обои":"  •  статичный резерв"):"");
    }
    void Notice(string text,bool error){status.Text=text;status.ForeColor=UiPalette.Map(error?Color.FromArgb(255,130,176):Muted);}
  }
}
