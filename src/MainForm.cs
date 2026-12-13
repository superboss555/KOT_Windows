using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KOT {
  sealed class MainForm:Form {
    internal static readonly Color Bg=Color.FromArgb(15,13,27), Panel=Color.FromArgb(26,21,43), Ink=Color.FromArgb(246,241,255),
      Muted=Color.FromArgb(182,167,214), Violet=Color.FromArgb(180,137,255), Acid=Color.FromArgb(241,249,135);
    static readonly string[] ModeNames={"Базовая","Статическая","Динамическая"};
    static readonly string[] ModeInfo={"Исходный вид","Один из четырёх видов","Смена по солнцу"};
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
    string tickFault,activePreviewKey;
    bool liveWanted,liveAvailable;
    int retryAt,tickRetryAt;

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
      Text="KOT Windows"; BackColor=Bg;ForeColor=Ink;Font=new Font("Segoe UI",10);
      StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=true;
      if(startHidden)WindowState=FormWindowState.Minimized;
      Size=new Size(1160,820);MinimumSize=new Size(800,700);
      shellIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??(Icon)SystemIcons.Application.Clone();Icon=shellIcon;

      var root=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Bg,Padding=new Padding(22,14,22,10),ColumnCount=1,RowCount=8};
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      foreach(int h in new[]{55,65,30,0,95,38,44,30})
        root.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
      Controls.Add(root);
      var title=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Margin=new Padding(0)};
      title.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,58));title.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,42));
      var brand=LabelFor("KOT  /  WINDOWS",Acid);brand.Font=new Font("Segoe UI",25,FontStyle.Bold);title.Controls.Add(brand,0,0);
      var tag=LabelFor("Пульт оформления",Muted);tag.TextAlign=ContentAlignment.MiddleRight;title.Controls.Add(tag,1,0);
      root.Controls.Add(title,0,0);

      var modeStrip=Columns(3);
      for(int i=0;i<3;i++){
        Mode m=(Mode)i;
        modes[i]=new ModeTile(ModeNames[i],ModeInfo[i]);modes[i].Name="Mode"+m;
        modes[i].Click+=(s,e)=>{selectedMode=m;UpdatePreview(true);};
        modeStrip.Controls.Add(modes[i],i,0);
      }
      root.Controls.Add(modeStrip,0,1);
      modeHint=LabelFor("",Muted);modeHint.AutoEllipsis=true;root.Controls.Add(modeHint,0,2);

      var compare=Columns(2);compare.Margin=new Padding(0,1,0,5);
      compare.Controls.Add(current,0,0);compare.Controls.Add(draft,1,0);root.Controls.Add(compare,0,3);
      var phaseStrip=Columns(4);
      for(int i=0;i<4;i++){
        Phase p=(Phase)i;
        phases[i]=new PhaseTile(p,Looks.ImagePath(app,p));
        phases[i].Click+=(s,e)=>{if(selectedMode==Mode.Static){fixedLook=p;UpdatePreview(false);}};
        phaseStrip.Controls.Add(phases[i],i,0);
      }
      root.Controls.Add(phaseStrip,0,4);
      var loc=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(1)};
      var coord=new Label{Text="Широта / долгота",ForeColor=Muted,AutoSize=true,Margin=new Padding(0,9,8,0)};
      loc.Controls.Add(coord);SetInput(latitude,"Широта");SetInput(longitude,"Долгота");
      latitude.Name="Latitude";longitude.Name="Longitude";loc.Controls.Add(latitude);loc.Controls.Add(longitude);
      example=ActionButton("Самара",Panel,Ink);example.Name="ExampleLocation";
      example.Width=137;example.Height=30;example.Dock=DockStyle.None;
      example.Click+=(s,e)=>{
        latitude.Text=SampleLatitude.ToString(CultureInfo.InvariantCulture);
        longitude.Text=SampleLongitude.ToString(CultureInfo.InvariantCulture);
        UpdatePreview(true);
      };
      loc.Controls.Add(example);
      root.Controls.Add(loc,0,5);

      var command=Columns(3);
      startup.Dock=DockStyle.Fill;startup.Text="Запускать вместе с Windows";startup.Checked=WindowsLook.StartsWithWindows;startup.ForeColor=Muted;
      startup.CheckedChanged+=(s,e)=>{if(busy)return;try{WindowsLook.SetStartup(startup.Checked,Application.ExecutablePath);}catch(Exception ex){busy=true;startup.Checked=!startup.Checked;busy=false;Notice(ex.Message,true);}};
      command.Controls.Add(startup,0,0);
      motion.Dock=DockStyle.Fill;motion.Text="Живые обои";motion.Checked=!session.Config.ReduceMotion;motion.ForeColor=Muted;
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
        timer.Interval=5000;timer.Tick+=(s,e)=>{Tick();lockScreen.Poll();SyncLive(false);if(Visible&&WindowState!=FormWindowState.Minimized)RefreshCurrent();};timer.Start();
        previewTimer.Interval=30;previewTimer.Tick+=(s,e)=>{if(Visible&&WindowState!=FormWindowState.Minimized){current.Frame();draft.Frame();}};previewTimer.Start();
        Activated+=(s,e)=>BeginInvoke(new Action(()=>{if(Visible&&!IsDisposed&&WindowState!=FormWindowState.Minimized)RefreshCurrent();}));
      }
      Shown+=(s,e)=>{
        if(!testPreview){session.ObserveCurrentWallpaper(currentView.Path,clock());if(session.Config.Mode==Mode.Static)lockScreen.ObserveStaticStartup(app,currentView.Path);SetShellDecor(true);Tick();SyncLive(true);Notice(CurrentStatus(),false);}
      };
      FormClosing+=(s,e)=>{
        if(!exiting&&e.CloseReason==CloseReason.UserClosing&&!testPreview){e.Cancel=true;WindowState=FormWindowState.Minimized;return;}
        timer.Stop();previewTimer.Stop();desktop.Stop();tray.Visible=false;
      };
      Disposed+=(s,e)=>{timer.Dispose();previewTimer.Dispose();desktop.Dispose();lockScreen.Dispose();if(explorerFocus!=null)explorerFocus.Dispose();if(startSkin!=null)startSkin.Dispose();if(shellDecor!=null)shellDecor.Dispose();if(taskbarSkin!=null)taskbarSkin.Dispose();tray.Dispose();shellIcon.Dispose();};
    }

    internal void SelectPreview(Phase p){selectedMode=Mode.Static;fixedLook=p;UpdatePreview(true);}
    internal void SelectSolarPreview(double lat,double lon){
      latitude.Text=lat.ToString(CultureInfo.InvariantCulture);longitude.Text=lon.ToString(CultureInfo.InvariantCulture);
      selectedMode=Mode.Dynamic;UpdatePreview(true);
    }
    internal string PreviewPath {get{return draft.WallpaperPath;}}
    internal string CurrentPath {get{return current.WallpaperPath;}}
    internal bool CanApply {get{return apply.Enabled;}}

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
      bool onScreen=false;
      foreach(Screen screen in Screen.AllScreens)
        if(screen.WorkingArea.IntersectsWith(Rectangle.Inflate(Bounds,-50,-50)))onScreen=true;
      if(!onScreen&&Screen.PrimaryScreen!=null){
        Rectangle b=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(b.Left+Math.Max(0,(b.Width-Width)/2),b.Top+Math.Max(0,(b.Height-Height)/2));
      }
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
        tickFault=null;tickRetryAt=retryAt=0;

        SyncLive(true);
        if(curtain!=null){desktop.WaitForLatest(430);curtain.Report(93);}
        RefreshCurrent();Notice(CurrentStatus(),false);
        applyPreviewMs=timing.ElapsedMilliseconds;success=true;
      }catch(Exception ex){
        SyncLive(true);RefreshCurrent();Notice(ex.Message,true);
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
        if(old!=session.Applied){retryAt=0;SyncLive(true);}
        if(cover!=null){cover.Report(74);desktop.WaitForLatest(430);}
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
    void SyncLive(bool immediate){
      liveWanted=session.HasBackup&&session.Config.Mode!=Mode.Base&&!session.Config.ReduceMotion;
      if(!liveWanted){desktop.Stop();liveAvailable=false;return;}
      if(!immediate&&unchecked(Environment.TickCount-retryAt)<0&&!desktop.Active)return;
      Phase phase=session.Applied??session.Current(clock());
      bool prior=liveAvailable;
      string oldStatus=CurrentStatus();
      liveAvailable=desktop.StartConfigured(app,phase);
      if(prior!=liveAvailable&&status.Text==oldStatus)Notice(CurrentStatus(),false);
      if(!liveAvailable)retryAt=unchecked(Environment.TickCount+30000);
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
