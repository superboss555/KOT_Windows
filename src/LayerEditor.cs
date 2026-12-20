using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KOT {
  internal sealed class LayerEditor:UserControl {
    readonly UiPalette palette=UiPalette.Current;
    readonly PictureBox picture=new PictureBox{Dock=DockStyle.Fill,Name="LayerPreview",AccessibleName="Предпросмотр слоёв"};
    readonly KotDropDown monitor=new KotDropDown("LayerMonitor","Какой монитор показываем",""),
      scope=new KotDropDown("LayerScope","Куда применяем","");
    readonly NumericUpDown x=Number("X",65535),y=Number("Y",65535),scale=Number("Размер",200),
      catAlpha=Number("Непрозрачность персонажа",100),ringAlpha=Number("Непрозрачность дуг",100),shadeAlpha=Number("Непрозрачность фона кольца",100);
    readonly CheckBox cat=Toggle("CatVisible","Персонаж"),ring=Toggle("RingVisible","Кольцо и фон"),signature=Toggle("SignatureVisible","Подпись");
    readonly KotDropDown character=new KotDropDown("LayerCharacter","Персонаж","");
    readonly KotDropDown pose=new KotDropDown("LayerPose","Поза","");
    readonly List<DisplayTarget> displays;
    readonly string app;
    readonly Dictionary<Backdrop,Image> previews=new Dictionary<Backdrop,Image>();
    bool previewsClosed;
    readonly KotDropDown scene=new KotDropDown("WallpaperScene","Картинка обоев","");
    readonly KotDropDown sceneSort=new KotDropDown("WallpaperSceneSort","Сортировка фонов","");
    bool sortingScenes;
    Phase phase;
    Action updateStarNote;
    internal Phase FixedScene{get{return phase;}}
    internal readonly TextBox PresetName=new TextBox{Name="PresetName",MaxLength=48};
    readonly Label notice;
    internal void SaveError(string message){notice.Text=message;PresetName.Focus();}
    readonly CheckBox animation=Toggle("WallpaperAnimation","Линии и мерцание звёзд");
    internal bool Ambient{get{return animation.Checked;}}
    internal event Action<bool> Finished;
    internal void CancelEdit(){if(Finished!=null)Finished(false);}
    readonly KotDropDown ringColor=new KotDropDown("RingTint","Цвет кольца",""),lineColor=new KotDropDown("LineTint","Цвет линий","");
    readonly KotDropDown contourColor=new KotDropDown("LineContourTint","Цвет обводки",""),
      trackColor=new KotDropDown("LineTrackTint","Цвет фоновой линии","");
    readonly KotDropDown section=new KotDropDown("LayerSection","Слои и эффекты",""),
      objects=new KotDropDown("LayerObject","Объект для перемещения","");
    internal bool HasOpenSelector{get{return scene.DroppedDown||sceneSort.DroppedDown||character.DroppedDown||pose.DroppedDown||section.DroppedDown||objects.DroppedDown||monitor.DroppedDown||scope.DroppedDown||ringColor.DroppedDown||lineColor.DroppedDown||contourColor.DroppedDown||trackColor.DroppedDown;}}
    readonly Timer timer=new Timer{Interval=33};
    readonly Stopwatch time=Stopwatch.StartNew();
    readonly KotButton desktop,lockScreen;
    readonly Label hint,sectionTitle,lockTitle;
    internal readonly WallpaperLayers Draft;
    WallpaperArt art;
    WallpaperFrame frame;
    Rectangle area;
    LayerGeometry geometry;
    DisplayTarget target;
    bool locked,loading,drag;
    Point offset;
    LayerStyle Style{get{return locked?Draft.Lock:Draft.Desktop;}}
    bool lettering{get{return objects.SelectedIndex==1;}}
    string Key{get{return !locked&&scope.SelectedIndex==1?target.Id:"";}}

    static NumericUpDown Number(string label,int max){
      var field=new NumericUpDown{AccessibleName=label,Maximum=max,TextAlign=HorizontalAlignment.Center,
        BorderStyle=BorderStyle.None,BackColor=UiPalette.Current.Background,ForeColor=UiPalette.Current.Text};
      // Commit valid digits immediately, but allow incomplete input such as the "1" in "10".
      field.TextChanged+=(s,e)=>{
        int value;
        if(Int32.TryParse(field.Text,out value)&&value>=field.Minimum&&value<=field.Maximum)field.Value=value;
      };
      return field;
    }
    static CheckBox Toggle(string name,string title){
      return new KotCheckBox{Name=name,Text=title,Dock=DockStyle.Fill,ForeColor=UiPalette.Current.Text,Margin=new Padding(4,1,1,1)};
    }
    static TableLayoutPanel Grid(int[] columns,params int[] rows){
      var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=columns.Length,RowCount=rows.Length,Margin=Padding.Empty};
      foreach(int col in columns)panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,col));
      foreach(int row in rows)panel.RowStyles.Add(row==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,row));
      return panel;
    }
    Label Caption(string text,bool accent=false){
      var label=MainForm.LabelFor(text,accent?palette.Accent:palette.Muted);
      if(accent)label.Font=new Font(Font,FontStyle.Bold);
      return label;
    }
    KotButton Action(string text,EventHandler click){
      var button=(KotButton)MainForm.ActionButton(text,palette.Surface,palette.Text);
      button.Click+=click;return button;
    }
    void Highlight(KotButton button,bool selected){
      button.TabSelected=selected;button.ForeColor=selected?palette.Accent:palette.Muted;
      button.Invalidate();
    }

    NumericUpDown EffectNumber(TableLayoutPanel panel,int row,string label,int value,int min,int max,int step,Action<int> set){
      var field=Number(label,max);
      field.Minimum=min;field.Value=value;field.Increment=step;
      field.ValueChanged+=(s,e)=>{set((int)field.Value);picture.Invalidate();};
      panel.Controls.Add(Caption(label),0,row);panel.Controls.Add(new KotNumberField(field),1,row);
      return field;
    }
    TableLayoutPanel EffectFields(PulseSettings effect,KotDropDown color){
      var lines=effect as LineSettings;
      var panel=lines==null?Grid(new[]{53,47},40,40,40,40,40,44,0):Grid(new[]{53,47},40,40,40,40,40,40,40,44,0);
      color.Dock=DockStyle.Fill;color.ItemHeight=28;
      color.Items.AddRange(PulseSettings.Names);color.SelectedIndex=effect.Tint;
      color.SelectedIndexChanged+=(s,e)=>{effect.Tint=color.SelectedIndex;picture.Invalidate();};
      panel.Controls.Add(Caption("Цвет"),0,0);panel.Controls.Add(color,1,0);
      var speed=EffectNumber(panel,1,"Скорость, %",effect.Speed,10,300,5,v=>effect.Speed=v);
      var brightness=EffectNumber(panel,2,"Яркость, %",effect.Brightness,10,200,5,v=>effect.Brightness=v);
      var thickness=EffectNumber(panel,3,"Толщина, %",effect.Thickness,25,250,5,v=>effect.Thickness=v);
      var glow=EffectNumber(panel,4,"Свечение, %",effect.Glow,0,300,5,v=>effect.Glow=v);
      NumericUpDown pause=null,density=null;
      if(lines!=null){
        pause=EffectNumber(panel,5,"Пауза, мс",lines.PauseMs,0,10000,100,v=>lines.PauseMs=v);
        density=EffectNumber(panel,6,"Плотность импульсов",lines.Density,1,4,1,v=>lines.Density=v);
      }
      var reset=Action("По умолчанию",(s,e)=>{
        PulseSettings defaults=lines==null?new PulseSettings():new LineSettings();
        color.SelectedIndex=defaults.Tint;
        speed.Value=defaults.Speed;brightness.Value=defaults.Brightness;
        thickness.Value=defaults.Thickness;glow.Value=defaults.Glow;
        if(lines!=null){var d=(LineSettings)defaults;pause.Value=d.PauseMs;density.Value=d.Density;}
      });
      reset.Name=lines==null?"ResetRingEffects":"ResetLineEffects";
      reset.AccessibleDescription=lines==null?"Вернуть стандартные эффекты кольца.":"Вернуть стандартные эффекты линий.";
      panel.Controls.Add(reset,0,lines==null?5:7);panel.SetColumnSpan(reset,2);
      return panel;
    }
    Control StrokeFields(LineSettings lines,bool outline){
      var fields=Grid(new[]{53,47},40,40,40,40,44,0);
      var color=outline?contourColor:trackColor;
      var enabled=outline?Toggle("LineContourEnabled","Показывать обводку"):Toggle("LineTrackEnabled","Показывать фоновую линию");
      enabled.Checked=outline?lines.Contour:lines.Track;
      fields.Controls.Add(enabled,0,0);fields.SetColumnSpan(enabled,2);
      color.Dock=DockStyle.Fill;color.ItemHeight=28;
      color.Items.AddRange(PulseSettings.Names);color.Items[0]=outline?"Чёрный":"Цвет импульса";
      color.SelectedIndex=outline?lines.ContourTint:lines.TrackTint;
      color.SelectedIndexChanged+=(s,e)=>{if(outline)lines.ContourTint=color.SelectedIndex;else lines.TrackTint=color.SelectedIndex;picture.Invalidate();};
      fields.Controls.Add(Caption("Цвет"),0,1);fields.Controls.Add(color,1,1);
      var width=EffectNumber(fields,2,"Толщина, %",outline?lines.ContourWidth:lines.TrackWidth,25,200,5,v=>{if(outline)lines.ContourWidth=v;else lines.TrackWidth=v;});
      var opacity=EffectNumber(fields,3,"Непрозрачность, %",outline?lines.ContourOpacity:lines.TrackOpacity,0,100,5,v=>{if(outline)lines.ContourOpacity=v;else lines.TrackOpacity=v;});
      Action refresh=()=>{
        if(outline)lines.Contour=enabled.Checked;else lines.Track=enabled.Checked;
        color.Enabled=width.Enabled=opacity.Enabled=enabled.Checked;picture.Invalidate();
      };
      enabled.CheckedChanged+=(s,e)=>refresh();refresh();
      var reset=Action("По умолчанию",(s,e)=>{
        var defaults=new LineSettings();
        enabled.Checked=outline?defaults.Contour:defaults.Track;
        color.SelectedIndex=outline?defaults.ContourTint:defaults.TrackTint;
        width.Value=outline?defaults.ContourWidth:defaults.TrackWidth;
        opacity.Value=outline?defaults.ContourOpacity:defaults.TrackOpacity;
      });
      reset.Name=outline?"ResetLineContour":"ResetLineTrack";fields.Controls.Add(reset,0,4);fields.SetColumnSpan(reset,2);
      return fields;
    }
    Control StarFields(StarSettings stars){
      var fields=Grid(new[]{56,44},40,40,40,44,70,0);
      var speed=EffectNumber(fields,0,"Скорость, %",stars.Speed,0,300,5,v=>stars.Speed=v);
      var brightness=EffectNumber(fields,1,"Яркость, %",stars.Brightness,0,300,5,v=>{stars.Brightness=v;RefreshFrame();});
      var size=EffectNumber(fields,2,"Размер бликов, %",stars.Size,25,250,5,v=>stars.Size=v);
      var reset=Action("По умолчанию",(s,e)=>{
        var defaults=new StarSettings();
        speed.Value=defaults.Speed;brightness.Value=defaults.Brightness;size.Value=defaults.Size;
      });
      reset.Name="ResetStarEffects";
      fields.Controls.Add(reset,0,3);fields.SetColumnSpan(reset,2);
      var note=Caption("");
      updateStarNote=()=>note.Text=art==null||art.PaintedStars.Length==0?"В этой сцене нет звёзд.":
        Ambient?"Скорость 0% — без мерцания. Яркость 0% — без звёзд.":"Мерцание выключено в слоях.";
      animation.CheckedChanged+=(s,e)=>updateStarNote();
      fields.Controls.Add(note,0,4);fields.SetColumnSpan(note,2);
      return fields;
    }
    internal LayerEditor(string app,Phase phase,bool moving,WallpaperLayers saved,List<DisplayTarget> displays){
      this.phase=phase;this.displays=displays;Draft=saved.Copy();
      animation.Checked=moving;animation.AccessibleDescription="Показывать движущиеся линии и мерцание звёзд там, где они есть. На кольцо настройка не влияет.";
      this.app=app;
      Name="LayerEditor";Dock=DockStyle.Fill;Size=new Size(1120,640);AutoScroll=true;AutoScrollMinSize=new Size(760,640);
      Font=new Font("Segoe UI",10);BackColor=palette.Background;ForeColor=palette.Text;
      AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
      Padding=new Padding(19,14,19,15);
      var root=Grid(new[]{100},46,0,46);
      var head=Grid(new[]{60,20,20},0);
      var headingRow=Grid(new[]{48,52},0);headingRow.Margin=new Padding(0,0,15,0);
      var title=Caption("Конструктор обоев",true);
      title.Font=new Font(Font.FontFamily,16,FontStyle.Bold);headingRow.Controls.Add(title,0,0);
      scene.Thumbnail=item=>BackgroundPreview((Backdrop)item);
      scene.ScrollThumbnail=item=>CachedPreview((Backdrop)item);
      scene.DrawMode=DrawMode.OwnerDrawVariable;
      scene.DropDownWidth=460;scene.DropDownHeight=410;
      sceneSort.Items.AddRange(new object[]{"Группа / локация / время","Группа / название","Группа / время / название","По названию","По времени / названию"});
      sceneSort.SelectedIndex=0;
      SortBackgrounds();
      sceneSort.SelectedIndexChanged+=(s,e)=>SortBackgrounds();
      // Decode the big images off the UI thread; scrolling only draws ready thumbnails.
      System.Threading.ThreadPool.QueueUserWorkItem(_=>{
        foreach(var backdrop in Backdrop.All){
          lock(previews)if(previewsClosed)return;
          BackgroundPreview(backdrop);
          if(scene.IsHandleCreated&&!scene.IsDisposed){
            try{scene.BeginInvoke(new Action(scene.RefreshThumbnails));}
            catch(InvalidOperationException){}
          }
        }
      });
      scene.SelectedItem=Backdrop.All[Backdrop.Index(phase,Draft.Desktop)];
      scene.Anchor=AnchorStyles.Left|AnchorStyles.Right;scene.ItemHeight=26;
      headingRow.Controls.Add(scene,1,0);head.Controls.Add(headingRow,0,0);
      desktop=Action("Рабочий стол",(s,e)=>SelectTarget(false));
      lockScreen=Action("Экран блокировки",(s,e)=>SelectTarget(true));
      head.Controls.Add(desktop,1,0);head.Controls.Add(lockScreen,2,0);
      root.Controls.Add(head,0,0);
      var body=Grid(new[]{60,40},0);body.Padding=new Padding(0,12,0,12);
      var left=Grid(new[]{100},66,34,0,46);left.Margin=new Padding(3,0,15,0);
      var selector=Grid(new[]{50,50},24,42);
      foreach(var drop in new[]{monitor,scope}){drop.Dock=DockStyle.Fill;drop.ItemHeight=26;}
      for(int i=0;i<displays.Count;i++){
        Size size=displays[i].Size;
        monitor.Items.Add((i==0?"Основной":"Монитор "+(i+1))+" · "+size.Width+"×"+size.Height);
      }
      scope.Items.AddRange(new object[]{"Все мониторы","Выбранный монитор"});
      monitor.SelectedIndex=scope.SelectedIndex=0;
      monitor.SelectedIndexChanged+=(s,e)=>{if(!loading)SelectTarget(locked);};
      scope.SelectedIndexChanged+=(s,e)=>ReadFields();
      selector.Controls.Add(Caption(monitor.AccessibleName),0,0);selector.Controls.Add(Caption(scope.AccessibleName),1,0);
      selector.Controls.Add(monitor,0,1);selector.Controls.Add(scope,1,1);
      var sorter=Grid(new[]{36,64},0);
      sorter.Controls.Add(Caption("Сортировка фонов"),0,0);
      sceneSort.Anchor=AnchorStyles.Left|AnchorStyles.Right;sceneSort.ItemHeight=26;sceneSort.DropDownWidth=270;
      sorter.Controls.Add(sceneSort,1,0);
      left.Controls.Add(selector,0,0);left.Controls.Add(sorter,0,1);left.Controls.Add(picture,0,2);
      hint=Caption("");left.Controls.Add(hint,0,3);body.Controls.Add(left,0,0);
      var right=Grid(new[]{100},66,26,26,26,24,38,32,8,40,0);
      right.BackColor=palette.Surface;right.Padding=new Padding(15,8,15,8);
      var cast=Grid(new[]{35,65},33,33);
      cast.Controls.Add(cat,0,0);cat.CheckedChanged+=VisibilityChanged;
      character.Items.AddRange(Characters.Names);
      character.Dock=DockStyle.Fill;character.Margin=Padding.Empty;character.ItemHeight=24;
      character.DropDownWidth=320;
      character.Visible=Characters.Names.Length>1;
      cast.Controls.Add(character,1,0);
      pose.Items.Add("По времени суток");
      for(int i=1;i<=Looks.Files.Length;i++)pose.Items.Add("Поза "+i);
      pose.Dock=DockStyle.Fill;pose.Margin=Padding.Empty;pose.ItemHeight=24;
      cast.Controls.Add(Caption("Поза"),0,1);cast.Controls.Add(pose,1,1);
      right.Controls.Add(cast,0,0);
      int row=1;
      foreach(var check in new[]{ring,signature}){
        right.Controls.Add(check,0,row++);check.CheckedChanged+=VisibilityChanged;
      }
      right.Controls.Add(animation,0,3);
      animation.CheckedChanged+=(s,e)=>picture.Invalidate();
      var labels=Grid(new[]{62,38},0);
      labels.Controls.Add(Caption("Объект",true),0,0);
      labels.Controls.Add(Caption("Размер, %",true),1,0);
      right.Controls.Add(labels,0,4);
      var position=Grid(new[]{62,38},0);
      objects.Items.AddRange(new object[]{"Персонаж и кольцо","Подпись"});
      objects.SelectedIndex=0;objects.ItemHeight=30;objects.Dock=DockStyle.Fill;
      objects.SelectedIndexChanged+=(s,e)=>ReadFields();
      position.Controls.Add(objects,0,0);position.Controls.Add(new KotNumberField(scale),1,0);
      right.Controls.Add(position,0,5);
      var details=Grid(new[]{100},21,36,22,21,38);
      details.Visible=false;
      var expand=Toggle("LayerDetails","Точная настройка");
      expand.CheckedChanged+=(s,e)=>{
        right.RowStyles[7].Height=(int)Math.Round((expand.Checked?138:8)*right.RowStyles[0].Height/66);
        details.Visible=expand.Checked;
      };
      var reset=Action("По умолчанию",(s,e)=>{Style.Set(lettering,Key,new LayerPosition());ReadFields();});
      reset.Name="ResetLayerPosition";reset.AccessibleDescription="Сбросить положение и размер выбранного объекта.";
      right.Controls.Add(expand,0,6);right.Controls.Add(details,0,7);right.Controls.Add(reset,0,8);
      var names=Grid(new[]{50,50},0);var numbers=Grid(new[]{50,50},0);
      names.Controls.Add(Caption("X центра"),0,0);names.Controls.Add(Caption("Y центра"),1,0);
      numbers.Controls.Add(new KotNumberField(x),0,0);numbers.Controls.Add(new KotNumberField(y),1,0);
      scale.Minimum=10;
      foreach(var field in new[]{x,y,scale}){
        field.ValueChanged+=PositionChanged;
        field.Validated+=(s,e)=>ReadFields();
      }
      details.Controls.Add(names,0,0);details.Controls.Add(numbers,0,1);
      var opacity=Grid(new[]{33,34,33},0);var values=Grid(new[]{33,34,33},0);
      var alpha=new[]{catAlpha,ringAlpha,shadeAlpha};
      var captions=new[]{"Персонаж","Дуги","Фон"};
      for(int i=0;i<3;i++){
        opacity.Controls.Add(Caption(captions[i]),i,0);
        values.Controls.Add(new KotNumberField(alpha[i]),i,0);alpha[i].ValueChanged+=VisibilityChanged;
      }
      details.Controls.Add(Caption("Непрозрачность, %",true),0,2);
      details.Controls.Add(opacity,0,3);details.Controls.Add(values,0,4);
      var settings=Grid(new[]{100},24,42,0);
      section.Items.AddRange(new object[]{"Слои и положение","Кольцо","Импульс","Фон линии","Обводка","Мерцание звёзд"});
      section.ItemHeight=26;section.Dock=DockStyle.Fill;
      sectionTitle=Caption(section.AccessibleName);
      settings.Controls.Add(sectionTitle,0,0);
      var heading=new Panel{Dock=DockStyle.Fill,Margin=new Padding(3)};
      lockTitle=Caption("Слои и положение",true);lockTitle.Name="LockLayerTitle";
      heading.Controls.Add(section);heading.Controls.Add(lockTitle);
      settings.Controls.Add(heading,0,1);
      var sidebar=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=palette.Surface};
      var style=Draft.Desktop;
      var groups=new Control[]{right,EffectFields(style.RingEffect,ringColor),EffectFields(style.Lines,lineColor),
        StrokeFields(style.Lines,false),StrokeFields(style.Lines,true),StarFields(style.Stars)};
      foreach(var group in groups){group.Padding=right.Padding;group.Visible=false;sidebar.Controls.Add(group);}
      section.SelectedIndexChanged+=(s,e)=>{
        for(int i=0;i<groups.Length;i++)groups[i].Visible=i==section.SelectedIndex;
      };
      section.SelectedIndex=0;
      settings.Controls.Add(sidebar,0,2);body.Controls.Add(settings,1,0);
      root.Controls.Add(body,0,1);
      var footer=Grid(new[]{32,25,17,26},0);
      footer.Controls.Add(new KotCoordinateField(PresetName,"Имя шаблона",false),0,0);
      notice=Caption("");
      footer.Controls.Add(notice,1,0);
      PresetName.TextChanged+=(s,e)=>notice.Text="";
      var cancel=Action("Назад",(s,e)=>CancelEdit());
      cancel.Name="BackToAppearance";
      var apply=Action("Сохранить шаблон",(s,e)=>{if(Finished!=null)Finished(true);});
      apply.Name="SaveScene";apply.ForeColor=palette.Background;apply.BackColor=palette.Accent;
      footer.Controls.Add(cancel,2,0);footer.Controls.Add(apply,3,0);
      root.Controls.Add(footer,0,2);Controls.Add(root);
      picture.BackColor=palette.Surface;picture.Paint+=PaintPreview;
      picture.Resize+=(s,e)=>RefreshFrame();
      picture.MouseDown+=BeginDrag;picture.MouseMove+=MoveLayer;
      picture.MouseUp+=(s,e)=>{drag=false;picture.Capture=false;};
      picture.MouseCaptureChanged+=(s,e)=>{if(!picture.Capture)drag=false;};
      timer.Tick+=(s,e)=>{if(!locked&&Visible&&(Ambient||Style.Ring))picture.Invalidate();};
      EventHandler selectCharacter=(s,e)=>{
        if(loading||character.SelectedIndex<0||pose.SelectedIndex<0)return;
        int previousId=Style.Character,previousPose=Style.Pose;
        Style.Character=character.SelectedIndex;
        Style.Pose=pose.SelectedIndex;
        try{LoadScene((Backdrop)scene.SelectedItem);notice.Text="";}
        catch(Exception ex){
          Style.Character=previousId;Style.Pose=previousPose;ReadFields();
          notice.Text="Не удалось загрузить персонажа.";
          Diagnostics.Error("LAYER_CHARACTER",ex);
        }
      };
      character.SelectedIndexChanged+=selectCharacter;
      pose.SelectedIndexChanged+=selectCharacter;
      SelectTarget(false);
      var previous=(Backdrop)scene.SelectedItem;
      scene.SelectedIndexChanged+=(s,e)=>{
        var selected=scene.SelectedItem as Backdrop;
        if(sortingScenes||selected==null||selected==previous)return;
        try{
          LoadScene(selected,true);
          previous=selected;
          notice.Text="";
        }catch(Exception ex){
          scene.SelectedItem=previous;
          notice.Text="Не удалось открыть сцену. Выберите другую.";
          Diagnostics.Error("LAYER_SCENE",ex);
        }
      };
      timer.Start();
    }

    void SortBackgrounds(){
      var selected=scene.SelectedItem as Backdrop;
      var grouped=Backdrop.All.OrderBy(b=>b.Photo);
      var alpha=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("ru-RU"),true);
      int order=sceneSort.SelectedIndex;
      var sorted=(order==1?grouped.ThenBy(b=>b.Name,alpha):
        order==2?grouped.ThenBy(b=>b.Time).ThenBy(b=>b.Name,alpha):
        order==3?Backdrop.All.OrderBy(b=>b.Name,alpha):
        order==4?Backdrop.All.OrderBy(b=>b.Time).ThenBy(b=>b.Name,alpha):
        grouped.ThenBy(b=>b.Place).ThenBy(b=>b.Time)).ToArray();
      int photoStart=Array.FindIndex(sorted,b=>b.Photo);
      scene.GroupHeading=order<3&&photoStart>0?(Func<int,string>)(i=>i==0?"Арты":i==photoStart?"Фото":null):null;
      sortingScenes=true;
      scene.BeginUpdate();
      try{
        scene.Items.Clear();scene.Items.AddRange(sorted);
        if(selected!=null)scene.SelectedItem=selected;
      }finally{scene.EndUpdate();sortingScenes=false;}
    }

    void SelectTarget(bool isLock){
      if(target!=null&&locked&&isLock)return;
      locked=isLock;
      if(locked)section.SelectedIndex=0;
      section.Visible=sectionTitle.Visible=!locked;
      lockTitle.Visible=locked;
      Highlight(desktop,!locked);Highlight(lockScreen,locked);
      monitor.Enabled=scope.Enabled=!locked;animation.Visible=!locked;
      loading=true;
      if(locked){savedMonitor=monitor.SelectedIndex;monitor.SelectedIndex=0;}
      else if(savedMonitor>=0){monitor.SelectedIndex=savedMonitor;savedMonitor=-1;}
      loading=false;
      target=locked?new DisplayTarget(displays[0].Size):displays[monitor.SelectedIndex];
      LoadScene((Backdrop)scene.SelectedItem);
    }
    Image CachedPreview(Backdrop item){
      lock(previews){
        Image thumb;
        return previews.TryGetValue(item,out thumb)?thumb:null;
      }
    }
    Image BackgroundPreview(Backdrop item){
      Image thumb=CachedPreview(item);
      if(thumb!=null)return thumb;
      string file=Path.Combine(app,"assets",Looks.ArtPack,"background",item.FileName);
      try{
        using(var source=Image.FromFile(file))thumb=new Bitmap(source,224,126);
        lock(previews){
          Image ready;
          if(previewsClosed){thumb.Dispose();return null;}
          if(previews.TryGetValue(item,out ready)){thumb.Dispose();return ready;}
          previews.Add(item,thumb);
          return thumb;
        }
      }catch(Exception ex){Diagnostics.Warning("BACKGROUND_PREVIEW",item.FileName,ex);return null;}
    }
    void LoadScene(Backdrop selected,bool changeBackground=false){
      if(!changeBackground)selected=Backdrop.All[Backdrop.Index(selected.Time,Style)];
      string flat=Looks.ImagePath(app,selected.Time);
      var next=WallpaperArt.Open(WallpaperLayout.SourceFor(flat,target.Size),true,selected,Style);
      if(next.Shade==null){next.Dispose();throw new FileNotFoundException("Нет раздельных слоёв для "+flat);}
      if(art!=null)art.Dispose();art=next;
      if(changeBackground)Draft.Desktop.Background=Draft.Lock.Background=selected.Original?null:selected.FileName;
      phase=selected.Time;updateStarNote();
      ReadFields();
    }
    int savedMonitor=-1;
    void SelectObject(bool isSignature){
      section.SelectedIndex=0;
      int index=isSignature?1:0;
      if(objects.SelectedIndex==index)ReadFields();
      else objects.SelectedIndex=index;
    }
    void ReadFields(){
      if(loading||target==null)return;
      loading=true;
      geometry=new LayerGeometry(target,Style,target.Size);
      var rect=lettering?geometry.Signature:geometry.Group;
      x.Maximum=target.Size.Width;y.Maximum=target.Size.Height;scale.Maximum=lettering?200:140;
      x.Value=rect.Left+rect.Width/2;y.Value=rect.Top+rect.Height/2;
      scale.Value=LayerGeometry.Clamp(Style.Get(lettering,target.Id).Scale,10,(int)scale.Maximum);
      character.SelectedIndex=Characters.Index(Style.Character);
      pose.SelectedIndex=Style.Pose;
      cat.Checked=Style.Cat;ring.Checked=Style.Ring;signature.Checked=Style.Signature;
      catAlpha.Value=Style.CatOpacity;ringAlpha.Value=Style.RingOpacity;shadeAlpha.Value=Style.ShadeOpacity;
      character.Enabled=catAlpha.Enabled=Style.Cat;ringAlpha.Enabled=shadeAlpha.Enabled=Style.Ring;
      pose.Enabled=Style.Cat&&!Characters.IsBadge(Style.Character);
      hint.Text=locked?"Статичный кадр · Основной монитор":scope.SelectedIndex==0?
        "Объекты можно перетаскивать мышью.":"Для этого монитора меняются только положение и размер.";
      loading=false;RefreshFrame();
    }
    void VisibilityChanged(object sender,EventArgs e){
      if(loading)return;
      Style.Cat=cat.Checked;Style.Ring=ring.Checked;Style.Signature=signature.Checked;
      Style.CatOpacity=(int)catAlpha.Value;Style.RingOpacity=(int)ringAlpha.Value;Style.ShadeOpacity=(int)shadeAlpha.Value;
      character.Enabled=Style.Cat;
      pose.Enabled=Style.Cat&&!Characters.IsBadge(Style.Character);
      if(sender is CheckBox)SelectObject(sender==signature);
      else RefreshFrame();
    }
    void PositionChanged(object sender,EventArgs e){
      if(loading)return;
      var position=Style.Get(lettering,target.Id).Copy();
      if(sender==x)position.X=(double)x.Value/target.Size.Width;
      if(sender==y)position.Y=(double)y.Value/target.Size.Height;
      if(sender==scale)position.Scale=(int)scale.Value;
      Style.Set(lettering,Key,position);
      geometry=new LayerGeometry(target,Style,target.Size);
      RefreshFrame();
    }
    Point ToScreen(Point p){
      return new Point((int)Math.Round((p.X-area.Left)*target.Size.Width/(double)area.Width),
        (int)Math.Round((p.Y-area.Top)*target.Size.Height/(double)area.Height));
    }
    bool? ObjectAt(Point point){
      if(Style.Signature&&geometry.Signature.Contains(point))return true;
      if((Style.Cat||Style.Ring)&&geometry.Group.Contains(point))return false;
      return null;
    }
    void BeginDrag(object sender,MouseEventArgs e){
      if(!area.Contains(e.Location)||e.Button!=MouseButtons.Left)return;
      var point=ToScreen(e.Location);
      var hit=ObjectAt(point);
      if(hit==null)return;
      SelectObject(hit.Value);
      offset=new Point((int)x.Value-point.X,(int)y.Value-point.Y);
      drag=true;picture.Capture=true;
    }
    void MoveLayer(object sender,MouseEventArgs e){
      if(area.IsEmpty)return;
      var point=ToScreen(e.Location);
      picture.Cursor=drag||ObjectAt(point)!=null?Cursors.SizeAll:Cursors.Default;
      if(!drag)return;
      var position=Style.Get(lettering,target.Id).Copy();
      position.X=(point.X+offset.X)/(double)target.Size.Width;
      position.Y=(point.Y+offset.Y)/(double)target.Size.Height;
      Style.Set(lettering,Key,position);ReadFields();
    }
    void RefreshFrame(){
      if(frame!=null){frame.Dispose();frame=null;}
      picture.Invalidate();
    }
    void PaintPreview(object sender,PaintEventArgs e){
      if(art==null||picture.Width<2||picture.Height<2)return;
      if(frame==null){
        double zoom=Math.Min(picture.Width/(double)target.Size.Width,picture.Height/(double)target.Size.Height);
        int w=Math.Max(1,(int)Math.Round(target.Size.Width*zoom)),h=Math.Max(1,(int)Math.Round(target.Size.Height*zoom));
        area=new Rectangle((picture.Width-w)/2,(picture.Height-h)/2,w,h);
        frame=new WallpaperFrame(art,area.Size,picture.BackColor,target.Size,Style,target);
      }
      e.Graphics.SetClip(area);e.Graphics.TranslateTransform(area.X,area.Y);
      frame.Paint(e.Graphics,phase,time.Elapsed.TotalSeconds,true,!locked,Ambient);
    }
    protected override void Dispose(bool disposing){
      if(disposing){
        lock(previews){previewsClosed=true;foreach(var thumb in previews.Values)thumb.Dispose();previews.Clear();}
        timer.Dispose();if(frame!=null)frame.Dispose();if(art!=null)art.Dispose();}
      base.Dispose(disposing);
    }
  }
}
