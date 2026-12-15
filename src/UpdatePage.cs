using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KOT {
  internal sealed class UpdatePage:Panel {
    readonly string root,prefs;
    readonly bool preview;
    readonly Action<string> announce;
    readonly Func<bool> canClose;
    readonly Action finish;
    readonly Func<UpdateOffer> findUpdate;
    readonly Func<UpdateOffer,Action<long>,string> stageUpdate;
    readonly Action<string> launchUpdate;
    readonly Panel content=new UpdateSurface(),card=new UpdateSurface(),line=new Panel();
    readonly Color chipInk=Color.FromArgb(167,231,222),chipBg=Color.FromArgb(27,57,60);
    readonly Label title,version,explanation,status,last,result,transfer,badge;
    readonly CheckBox automatic=new KotCheckBox();
    readonly Button check,notes,later,install;
    readonly Timer timer=new Timer();
    UpdateOffer offer;
    bool checking,staging,closed,saveAuto;
    internal bool Installing{get{return staging;}}
    string announced,themeStatus="";
    bool themeError;
    internal void ApplyUiTheme(){SetStatus(themeStatus,themeError);StyleCheck();}
    DateTime lastCheck=DateTime.MinValue,nextCheck=DateTime.MinValue;
    int dpi=96;
    internal UpdatePage(string root,string data,bool preview,Action<string> announce,Func<bool> canClose,Action finish,
        Func<UpdateOffer> findUpdate=null,Func<UpdateOffer,Action<long>,string> stageUpdate=null,Action<string> launchUpdate=null){
      this.findUpdate=findUpdate??(()=>Updates.Check(root,ReleaseInfo.Version));
      this.stageUpdate=stageUpdate??((item,progress)=>UpdateInstall.Stage(root,item,progress));
      this.launchUpdate=launchUpdate??(stage=>UpdateInstall.Launch(root,stage));
      this.root=root;this.prefs=Path.Combine(data,"update-preferences.txt");this.preview=preview;
      this.announce=announce;this.canClose=canClose;this.finish=finish;
      Name="UpdatesPage";Dock=DockStyle.Fill;BackColor=MainForm.Bg;AutoScroll=true;
      content.BackColor=MainForm.Panel;
      title=Label("Обновления",MainForm.Ink,19,true);
      badge=Label("НЕ ПРОВЕРЕНО",MainForm.Muted,8,true);
      badge.Name="ReleaseBadge";badge.BackColor=MainForm.Bg;badge.TextAlign=ContentAlignment.MiddleCenter;
      line.BackColor=Color.FromArgb(66,48,93);
      version=Label("Установлена версия "+ReleaseInfo.Version,MainForm.Ink);version.Name="InstalledVersion";
      automatic.Name="AutoCheckUpdates";automatic.Text="Проверять обновления автоматически";automatic.ForeColor=MainForm.Ink;
      explanation=Label("Установка только после подтверждения.",MainForm.Muted);
      check=MainForm.ActionButton("Проверить обновления",MainForm.Acid,MainForm.Bg);check.Name="CheckForUpdates";
      status=Label("",MainForm.Muted);status.Name="UpdateStatus";
      last=Label("Последняя проверка: ещё не выполнялась",MainForm.Muted);
      result=Label("",MainForm.Ink,15,true);result.Name="OfferTitle";
      transfer=Label("",MainForm.Muted);transfer.Name="OfferDetails";
      notes=MainForm.ActionButton("Что нового",MainForm.Panel,MainForm.Ink);
      later=MainForm.ActionButton("Позже",MainForm.Panel,MainForm.Ink);
      install=MainForm.ActionButton("Установить",MainForm.Acid,MainForm.Bg);install.Name="InstallUpdate";
      foreach(var b in new[]{check,notes,later,install})b.Dock=DockStyle.None;
      card.Name="UpdateOffer";card.BackColor=Color.FromArgb(35,24,55);
      card.Controls.AddRange(new Control[]{result,transfer,install,notes,later});
      content.Name="UpdatesCard";
      content.Controls.AddRange(new Control[]{title,version,badge,line,automatic,explanation,check,status,last,card});
      Controls.Add(content);
      Resize+=(s,e)=>Arrange();
      check.Click+=async (s,e)=>await CheckNow(true);
      install.Click+=async (s,e)=>await Install();
      later.Click+=(s,e)=>{offer=null;SetState("Установку можно предложить снова при следующей проверке.",false);};
      notes.Click+=(s,e)=>{
        if(offer==null)return;
        try{using(Process.Start(new ProcessStartInfo(offer.Notes){UseShellExecute=true})){}}
        catch(Exception ex){ReportFailure("UPDATE_NOTES","Не удалось открыть страницу GitHub.","Проверь браузер по умолчанию или открой страницу релиза вручную.",ex,true);}
      };
      if(!preview){
        try{automatic.Checked=File.Exists(prefs)&&File.ReadAllText(prefs).Trim()=="true";}catch(IOException ex){Diagnostics.Error("UPDATE_PREF_READ",ex);}catch(UnauthorizedAccessException ex){Diagnostics.Error("UPDATE_PREF_READ",ex);}
        saveAuto=true;
        automatic.CheckedChanged+=(s,e)=>{
          if(!saveAuto)return;
          try{
            Directory.CreateDirectory(data);File.WriteAllText(prefs,automatic.Checked?"true":"false");
            if(automatic.Checked)nextCheck=DateTime.UtcNow;
          }catch(Exception ex){saveAuto=false;automatic.Checked=!automatic.Checked;saveAuto=true;ReportFailure("UPDATE_PREF_SAVE","Не удалось сохранить настройку автообновления.","Проверь доступ к папке настроек KOT.",ex,true);}
        };
        timer.Interval=15000;
        timer.Tick+=async (s,e)=>{if(automatic.Checked&&DateTime.UtcNow>=nextCheck)await CheckNow(false);};
        timer.Start();
      }
      SetState("",false);
    }
    static Label Label(string text,Color color,float pt=10,bool bold=false){
      return new Label{Text=text,ForeColor=color,Font=new Font("Segoe UI",pt,bold?FontStyle.Bold:FontStyle.Regular),
        TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
    }
    internal void SetDpi(int value){dpi=value;Arrange();}
    int P(int x){return (int)Math.Round(x*dpi/96.0);}
    void Arrange(){
      if(ClientSize.Width<32)return;
      int available=Width-P(34)-SystemInformation.VerticalScrollBarWidth;
      int width=Math.Max(1,Math.Min(P(700),available));
      bool compact=width<P(525),narrow=width<P(380);
      int pad=P(narrow?14:24),inner=Math.Max(1,width-2*pad);
      int x=Math.Max(P(8),(Width-SystemInformation.VerticalScrollBarWidth-width)/2);
      int barWidth=Math.Min(P(150),inner);
      title.SetBounds(pad,P(20),narrow?inner:Math.Max(1,inner-barWidth-P(14)),P(37));
      version.SetBounds(pad,P(60),inner,P(27));
      badge.SetBounds(narrow?pad:width-pad-barWidth,P(narrow?91:29),barWidth,P(25));
      int start=narrow?130:102;
      line.SetBounds(pad,P(start),inner,1);
      automatic.SetBounds(pad,P(start+13),inner,P(narrow?48:33));
      explanation.SetBounds(pad+P(20),P(start+(narrow?60:46)),Math.Max(1,inner-P(20)),P(narrow?44:25));
      int actionY=start+(narrow?113:82),actionWidth=Math.Min(inner,P(226));
      check.SetBounds(pad,P(actionY),actionWidth,P(40));
      last.SetBounds(compact?pad:pad+actionWidth+P(16),P(compact?actionY+47:actionY),
        compact?inner:Math.Max(1,inner-actionWidth-P(16)),P(compact?34:40));
      bool hasStatus=!String.IsNullOrWhiteSpace(status.Text);
      int groupBottom=P(compact?actionY+81:actionY+40);
      int statusY=groupBottom+P(14);
      int statusHeight=hasStatus?Math.Max(P(30),TextRenderer.MeasureText(status.Text,status.Font,
        new Size(inner,Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPadding).Height+P(8)):0;
      status.Visible=hasStatus;
      status.SetBounds(pad,statusY,inner,statusHeight);
      int offerY=(hasStatus?status.Bottom:groupBottom)+P(16);
      bool canInstall=offer!=null&&offer.Manifest!=null;
      int cardPad=P(16),rowWidth=Math.Max(1,inner-2*cardPad);
      int resultHeight=Math.Max(P(36),TextRenderer.MeasureText(result.Text,result.Font,
        new Size(rowWidth,Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPadding).Height+P(6));
      int transferHeight=Math.Max(P(40),TextRenderer.MeasureText(transfer.Text,transfer.Font,
        new Size(rowWidth,Int32.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPadding).Height+P(6));
      result.SetBounds(cardPad,P(12),rowWidth,resultHeight);
      transfer.SetBounds(cardPad,result.Bottom+P(4),rowWidth,transferHeight);
      var buttons=canInstall?new[]{install,notes,later}:new[]{notes,later};
      int[] widths=canInstall?new[]{134,122,92}:new[]{152,92};
      bool stack=rowWidth<P(canInstall?368:254);
      int left=cardPad,top=transfer.Bottom+P(13),buttonHeight=P(36);
      for(int i=0;i<buttons.Length;i++){
        int w=stack?rowWidth:P(widths[i]),y=stack?top+P(44)*i:top;
        buttons[i].SetBounds(stack?cardPad:left,y,w,buttonHeight);
        left+=w+P(10);
      }
      int bottom=buttons[buttons.Length-1].Bottom+P(14);
      card.SetBounds(pad,offerY,inner,bottom);
      int height=offer==null?(hasStatus?status.Bottom:groupBottom)+P(16):card.Bottom+P(14);
      content.SetBounds(x,P(20)+AutoScrollPosition.Y,width,height);
      AutoScrollMinSize=new Size(0,height+P(38));
    }
    void SetStatus(string message,bool error){
      themeStatus=message;themeError=error;
      status.ForeColor=UiPalette.Map(error?Color.FromArgb(255,147,183):MainForm.Muted);
      bool current=message=="Установлена актуальная версия.";
      if(error){badge.Text="ОШИБКА";badge.BackColor=UiPalette.Map(Color.FromArgb(76,34,60));badge.ForeColor=status.ForeColor;}
      else if(current){badge.Text="АКТУАЛЬНО";badge.BackColor=UiPalette.Map(chipBg);badge.ForeColor=UiPalette.Map(chipInk);}
      else if(message=="Проверка GitHub…"){badge.Text="ПРОВЕРКА";badge.BackColor=UiPalette.Map(MainForm.Bg);badge.ForeColor=UiPalette.Map(MainForm.Acid);}
      else if(offer!=null){badge.Text="НОВАЯ ВЕРСИЯ";badge.BackColor=UiPalette.Map(Color.FromArgb(63,43,95));badge.ForeColor=UiPalette.Map(MainForm.Ink);}
      else if(lastCheck==DateTime.MinValue){badge.Text="НЕ ПРОВЕРЕНО";badge.BackColor=UiPalette.Map(MainForm.Bg);badge.ForeColor=UiPalette.Map(MainForm.Muted);}
      else{badge.Text="ПРОВЕРЕНО";badge.BackColor=UiPalette.Map(MainForm.Bg);badge.ForeColor=UiPalette.Map(MainForm.Muted);}
      string displayed=current?"":message;
      bool resize=status.Text!=displayed;
      status.Text=displayed;if(resize)Arrange();
    }
    void SetState(string message,bool error){
      SetStatus(message,error);
      last.Text=lastCheck==DateTime.MinValue?"Последняя проверка: ещё не выполнялась":
        "Последняя проверка: "+lastCheck.ToLocalTime().ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture);
      card.Visible=offer!=null;
      bool canInstall=offer!=null&&offer.Manifest!=null;
      install.Visible=canInstall;
      notes.Text=canInstall?"Что нового":"Открыть релиз";
      RefreshActions();StyleCheck();
      if(offer!=null){
        result.Text="Доступна версия "+offer.Tag.Substring(1);
        transfer.Text=offer.Manifest==null?"Для этого релиза доступна ручная установка с GitHub.":
          "Будут скачаны только изменившиеся файлы.\nОбъём загрузки: "+SizeText(offer.Bytes);
      }
      Arrange();
    }
    void StyleCheck(){
      check.BackColor=UiPalette.Map(offer==null?MainForm.Acid:MainForm.Panel);
      check.ForeColor=UiPalette.Map(offer==null?MainForm.Bg:MainForm.Ink);
    }
    void RefreshActions(){
      check.Enabled=notes.Enabled=later.Enabled=!checking&&!staging;
      install.Enabled=!checking&&!staging&&offer!=null&&offer.Manifest!=null;
    }
    static string SizeText(long n){
      if(n<1024)return n+" Б";
      if(n<1048576)return (n/1024.0).ToString("0.#")+" КБ";
      return (n/1048576.0).ToString("0.##")+" МБ";
    }
    void ReportFailure(string code,string message,string help,Exception ex,bool interactive){
      Diagnostics.Error(code,ex);SetStatus(message,true);
      if(interactive&&!preview&&IsHandleCreated&&FindForm()!=null&&FindForm().Visible)KotErrors.Show(FindForm(),code,"Не удалось выполнить обновление",message,help,ex);
    }
    internal async Task CheckNow(bool manual){
      if(checking||staging||closed)return;
      checking=true;offer=null;
      SetState("Проверка GitHub…",false);
      try{
        var found=await Task.Run(findUpdate);
        if(closed)return;
        offer=found;lastCheck=DateTime.UtcNow;nextCheck=lastCheck.AddDays(1);
        if(!manual&&offer!=null&&announced!=offer.Tag){announced=offer.Tag;announce("Доступна версия "+offer.Tag.Substring(1)+". Открой вкладку «Обновления».");}
        SetState(offer==null?"Установлена актуальная версия.":"",false);
      }catch(Exception ex){
        if(closed)return;
        nextCheck=DateTime.UtcNow.AddHours(2);
        SetState(ex is System.Net.WebException?"Не удалось связаться с GitHub. Попробуй ещё раз.":ex.Message,true);
        ReportFailure("UPDATE_CHECK",themeStatus,"Проверь подключение к GitHub и повтори проверку.",ex,manual);
      }finally{checking=false;if(!closed)RefreshActions();}
    }
    async Task Install(){
      if(offer==null||offer.Manifest==null||staging||checking||closed)return;
      staging=true;SetState("Подготовка загрузки…",false);
      string stage=null;
      try{
        var selected=offer;
        var progress=new Progress<long>(bytes=>{if(!closed&&staging)SetStatus("Загружено: "+SizeText(bytes)+" из "+SizeText(selected.Bytes),false);});
        stage=await Task.Run(()=>stageUpdate(selected,n=>((IProgress<long>)progress).Report(n)));
        if(closed){UpdateInstall.TryClean(root,stage);return;}
        if(!canClose())throw new IOException("Дождись применения оформления и повтори установку.");
        SetStatus("Файлы проверены. KOT Windows перезапускается.",false);
        launchUpdate(stage);stage=null;
        finish();
      }catch(Exception ex){
        if(stage!=null)UpdateInstall.TryClean(root,stage);
        if(!closed)ReportFailure("UPDATE_INSTALL",ex is System.Net.WebException?"Не удалось скачать обновление. Текущая версия не изменена.":ex.Message,
          "Проверь подключение, свободное место и права записи в папку KOT, затем повтори установку.",ex,true);
      }finally{staging=false;if(!closed)RefreshActions();}
    }
    internal void SetTestOffer(UpdateOffer value){offer=value;SetState("",false);}
    protected override void Dispose(bool disposing){
      if(disposing){closed=true;timer.Dispose();}
      base.Dispose(disposing);
    }
  }
}
