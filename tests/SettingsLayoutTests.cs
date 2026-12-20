using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KOT {
  internal static class SettingsLayoutTests {
    sealed class ReadOnlyLook:IWindowsLook {
      public Original Capture(){throw new InvalidOperationException("A layout test must not capture Windows settings.");}
      public void Apply(Phase p,string path,LayerStyle style){throw new InvalidOperationException("A layout test must not apply a wallpaper.");}
      public void Restore(Original before){throw new InvalidOperationException("A layout test must not restore Windows settings.");}
    }

    static IEnumerable<Control> Descendants(Control parent){
      foreach(Control child in parent.Controls){
        yield return child;
        foreach(var item in Descendants(child))yield return item;
      }
    }

    static bool FullyReachable(MainForm form,Control target){
      form.EnsureSettingVisible(target);
      Application.DoEvents();
      var area=target.RectangleToScreen(target.ClientRectangle);
      if(!target.Visible||area.Width<1||area.Height<1)return false;
      for(Control parent=target.Parent;parent!=null;parent=parent.Parent){
        var clip=parent.RectangleToScreen(parent.ClientRectangle);
        clip.Inflate(2,2);
        if(!clip.Contains(area))return false;
        if(parent==form)return true;
      }
      return false;
    }

    internal static void Run(Action<bool,string> check,bool include4K=true){
      string app=AppDomain.CurrentDomain.BaseDirectory;
      string temp=Path.Combine(Path.GetTempPath(),"KOT-settings-layout-"+Guid.NewGuid().ToString("N"));
      string[] labels={"compact 520x350","portrait 590x650","720p 1280x720","1080p 1920x1080","4K 3840x2160",
        "720p at 125%","1080p at 150%","4K at 200%"};
      var sizes=new[]{new Size(520,350),new Size(590,650),new Size(1280,720),new Size(1920,1080),new Size(3840,2160),
        new Size(1280,720),new Size(1920,1080),new Size(3840,2160)};
      var dpi=new[]{96,96,96,96,96,120,144,192};
      try{
        var supported=Enumerable.Range(0,sizes.Length).Where(i=>include4K||sizes[i].Width!=3840).ToArray();
        RunCases(check,app,temp,supported.Select(i=>dpi[i]).ToArray(),supported.Select(i=>labels[i]).ToArray(),supported.Select(i=>sizes[i]).ToArray());
        RunThemes(check,app,temp);
      }finally{if(Directory.Exists(temp))Directory.Delete(temp);}
    }

    static void RunThemes(Action<bool,string> check,string app,string temp){
      string file=Path.Combine(temp,"ui-theme.txt");
      using(var bitmap=new Bitmap(520,350))
      using(var graphics=Graphics.FromImage(bitmap)){
        foreach(var palette in UiPalette.All){
          graphics.Clear(palette.Poster);
          UiThemeArt.Backdrop(graphics,new Rectangle(0,0,520,350),palette);
          int painted=0;
          for(int y=4;y<350;y+=4)for(int x=4;x<520;x+=4)
            if(bitmap.GetPixel(x,y).ToArgb()!=palette.Poster.ToArgb())painted++;
          check(UiThemeArt.Active(palette)?painted>180:painted==0,"themed backdrop paints only where intended: "+palette.Key);
          if(!UiThemeArt.HasBadge(palette))continue;
          graphics.Clear(palette.Surface);
          UiThemeArt.Badge(graphics,new Rectangle(0,0,140,34),palette.Surface,palette);
          int farthest=-1;
          for(int y=0;y<34;y++)for(int x=0;x<140;x++)
            if(bitmap.GetPixel(x,y).ToArgb()!=palette.Surface.ToArgb())farthest=Math.Max(farthest,x);
          check(farthest>=100&&farthest<=128,"button badge has at least 11 px right clearance at 96 DPI: "+palette.Key);
        }
      }
      try{
        using(var form=new MainForm(new Session(new ReadOnlyLook(),app,temp),app,false,true,updateData:temp)){
          form.Opacity=0;form.Show();form.LayoutForTest(new Size(1000,770),96);Application.DoEvents();
          Func<string,Control> named=name=>form.Controls.Find(name,true).Single();
          string wallpaper=form.CurrentPath;
          var appearance=(Button)named("AppearanceTab");
          var themes=(Button)named("ThemesTab");
          var updates=(Button)named("UpdatesTab");
          check(appearance.Left<themes.Left&&themes.Left<updates.Left,"Themes is the middle tab");
          var visiblePages=new[]{named("SettingsScroll"),named("ThemesPage"),named("UpdatesPage")};
          bool showedBlank=false;
          EventHandler checkVisible=(s,e)=>{if(!visiblePages.Any(page=>page.Visible))showedBlank=true;};
          foreach(var page in visiblePages)page.VisibleChanged+=checkVisible;
          foreach(var palette in UiPalette.All){
            themes.PerformClick();Application.DoEvents();
            var row=(Button)named("Theme-"+palette.Key);
            check(named("ThemesPage").Visible&&!named("UpdatesPage").Visible&&row.Visible,"theme card reachable: "+palette.Key);
            row.PerformClick();Application.DoEvents();
            var outer=UiThemeArt.Active(palette)?Color.Transparent:palette.Background;
            check(File.ReadAllText(file)==palette.Key&&named("ThemesPage").BackColor==outer,
              "selected palette updates the live theme page and saves separately: "+palette.Key);
            var brand=named("SettingsBrand");
            check(brand.Parent.BackColor==outer&&brand.BackColor==outer&&
              brand.Parent.Parent.BackColor==palette.Poster&&
              brand.ForeColor==(palette.Poster==palette.Background?palette.Accent:palette.Background),
              "poster masthead uses readable lettering: "+palette.Key);
            check(named("CloseWindow").ForeColor==palette.Accent,"title controls follow "+palette.Key);
            updates.PerformClick();Application.DoEvents();
            check(named("UpdatesPage").BackColor==outer&&
              named("CheckForUpdates").BackColor==palette.Accent&&named("UpdatesCard").BackColor==palette.Surface,
              "update controls follow "+palette.Key);
            appearance.PerformClick();Application.DoEvents();
            check(form.BackColor==palette.Background&&named("SettingsScroll").BackColor==outer&&
              named("SettingsLayout").BackColor==(palette.Key=="nightcity"?Color.Transparent:palette.Background)&&
              named("CurrentPreview").BackColor==palette.Surface,
              "appearance controls follow "+palette.Key);
            form.SelectPreview(Phase.Day);
            Application.DoEvents();
            check(named("SinglePreset").Text=="Базовый · Лагерь Альдекальдо · День","named preset in "+palette.Key);
            int applyOutline=OutlineRows(named("ApplyLook"),palette.ApplyOutline);
            check(Contrast(palette.ApplyOutline,palette.Accent)>=3,"apply border contrasts with fill: "+palette.Key);
            check(applyOutline>=2,"apply button border in "+palette.Key);
            if(palette.Key=="nightcity")check(named("SinglePreset").Parent.BackColor==Color.Transparent&&
              named("LocationPicker").BackColor==Color.Transparent&&named("CityMatchHint").BackColor==Color.Transparent,
              "city backdrop remains visible behind the phase and location controls");
            check(form.CurrentPath==wallpaper&&!File.Exists(Path.Combine(temp,"settings.json")),
              "changing interface theme never applies or saves desktop wallpaper");
          }
          for(int i=0;i<8;i++){
            updates.PerformClick();themes.PerformClick();appearance.PerformClick();
          }
          check(!showedBlank&&visiblePages.Count(page=>page.Visible)==1,
            "forward, reverse and rapid tab changes leave no blank intermediate page");
          foreach(var page in visiblePages)page.VisibleChanged-=checkVisible;
          form.Close();
        }
        using(var newForm=new MainForm(new Session(new ReadOnlyLook(),app,temp),app,false,true,updateData:temp)){
          check(newForm.BackColor==UiPalette.All[4].Background,"application opens in the saved interface theme");
        }
      }finally{if(File.Exists(file))File.Delete(file);}
    }

    static double Luma(Color c){
      Func<int,double> linear=v=>v<=10?v/3294.6:Math.Pow((v/255.0+.055)/1.055,2.4);
      return .2126*linear(c.R)+.7152*linear(c.G)+.0722*linear(c.B);
    }
    static double Contrast(Color a,Color b){
      double x=Luma(a)+.05,y=Luma(b)+.05;
      return Math.Max(x,y)/Math.Min(x,y);
    }
    static int OutlineRows(Control control,Color color){
      using(var image=new Bitmap(control.Width,control.Height)){
        control.DrawToBitmap(image,control.ClientRectangle);
        int rows=0;
        for(int y=0;y<7;y++)if(image.GetPixel(control.Width/2,y).ToArgb()==color.ToArgb())rows++;
        return rows;
      }
    }

    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);

    static void CheckTitle(MainForm form,Action<bool,string> check){
      const int lane=1000,width=MainForm.TitlePulseWidth;
      double cycle=(lane+width+2)/(double)MainForm.TitlePulseSpeed;
      double first=MainForm.TitleGlintX(7,lane,width,96);
      double next=MainForm.TitleGlintX(7+.03,lane,width,96);
      check(Math.Abs(next-first-MainForm.TitlePulseSpeed*.03)<.01,"title animation advances by elapsed time with subpixel precision");
      using(var bitmap=new Bitmap(lane+4,3))
      using(var graphics=Graphics.FromImage(bitmap)){
        foreach(double seconds in new[]{cycle-.001,cycle+.001}){
          graphics.Clear(Color.Black);
          MainForm.PaintTitleGlint(graphics,lane,0,96,seconds);
          check(bitmap.GetPixel(0,0).ToArgb()==Color.Black.ToArgb()&&
            bitmap.GetPixel(lane-1,0).ToArgb()==Color.Black.ToArgb(),"glint crosses the loop boundary offscreen");
        }
        var original=UiPalette.Current;
        try{
          foreach(var palette in UiPalette.All){
            UiPalette.Current=palette;
            var title=UiPalette.Map(Color.FromArgb(22,17,36));
            var tint=MainForm.TitlePulseColor(palette);
            graphics.Clear(title);
            var time=(150+width+1)/(double)MainForm.TitlePulseSpeed;
            MainForm.PaintTitleGlint(graphics,lane,0,96,time);
            var center=bitmap.GetPixel(222,2);
            check(center.ToArgb()==tint.ToArgb()&&bitmap.GetPixel(140,2).ToArgb()==title.ToArgb()&&
              Math.Abs(tint.R-title.R)+Math.Abs(tint.G-title.G)+Math.Abs(tint.B-title.B)>180,
              "bright three-pixel pulse uses its own palette and has clear contrast: "+palette.Key);
          }
        }finally{UiPalette.Current=original;}
      }
      using(var bitmap=new Bitmap(290,54))
      using(var g=Graphics.FromImage(bitmap)){
        int[] end=new int[2];
        for(int i=0;i<end.Length;i++){
          g.Clear(Color.Black);ModeTile.PaintHover(g,290,54,.25+i*.23);
          for(int x=0;x<290;x++)if(bitmap.GetPixel(x,49).ToArgb()!=Color.Black.ToArgb())end[i]=x;
        }
        check(end[0]>40&&end[1]>end[0]+40&&end[1]<276,"mode hover pulse moves across the card without crossing its inset");
      }
      var work=Screen.FromControl(form).WorkingArea;
      form.Bounds=new Rectangle(work.Left+25,work.Top+25,666,540);
      Application.DoEvents();
      var bar=form.Controls.Find("KotTitleBar",true).Single();
      var inside=form.Controls.Find("SettingsScroll",true).Single();
      SendMessage(form.Handle,0x0200,IntPtr.Zero,IntPtr.Zero);
      check(form.Cursor==Cursors.Default&&inside.Cursor==Cursors.Default,"edge hover cursor never leaks into child controls");
      Func<string,Button> action=name=>(Button)form.Controls.Find(name,true).Single();
      var close=action("CloseWindow");
      var maximize=action("MaximizeWindow");
      var minimize=action("MinimizeWindow");
      check(new[]{minimize,maximize,close}.All(b=>b.Width>=30&&b.Height>=24&&FullyReachable(form,b))
        &&minimize.Right==maximize.Left&&maximize.Right==close.Left,"title buttons visibly fill separate hit targets");
      Func<Point,int> hit=p=>SendMessage(form.Handle,0x0084,IntPtr.Zero,(IntPtr)((p.X&0xffff)|(p.Y<<16))).ToInt32();
      check(hit(bar.PointToScreen(new Point(90,15)))==1,"custom drag area receives client mouse events");
      check(hit(close.PointToScreen(new Point(15,15)))==1,"custom close receives client clicks");
      var bounds=form.Bounds;
      maximize.PerformClick();Application.DoEvents();
      check(form.WindowState==FormWindowState.Maximized&&maximize.AccessibleName=="Восстановить","custom maximize changes its action");
      var client=form.RectangleToScreen(form.ClientRectangle);
      check(form.Bounds==work&&client==work,
        "maximized custom title stays inside working area "+client+" vs "+work);
      maximize.PerformClick();Application.DoEvents();
      check(form.WindowState==FormWindowState.Normal&&form.Bounds==bounds,"custom restore keeps normal bounds: "+form.Bounds+" vs "+bounds);
      minimize.PerformClick();Application.DoEvents();
      check(form.WindowState==FormWindowState.Minimized,"custom minimize keeps native minimizing");
      form.WindowState=FormWindowState.Normal;Application.DoEvents();
      close.PerformClick();Application.DoEvents();
      check(form.IsDisposed,"custom close routes through the existing close handler");
    }

    static void RunCases(Action<bool,string> check,string app,string temp,int[] dpi,string[] labels,Size[] sizes){
      using(var form=new MainForm(new Session(new ReadOnlyLook(),app,temp),app,false,true)){
        check(form.Text=="KOT Windows v"+ReleaseInfo.Version,"release version is visible in the window title");
        form.Opacity=0;
        form.Show();
        Application.DoEvents();
        check(!form.Controls.Find("LocationPicker",true)[0].Visible,"location controls hidden outside dynamic mode");
        form.SelectSolarPreview(53.1959,50.1002);
        Application.DoEvents();
        form.LayoutForTest(new Size(1278,962),96);
        Application.DoEvents();
        check(!form.Controls.Find("SettingsVertical",true)[0].Visible,
          "dynamic layout fits the reported 1278x962 client without a stray scrollbar");
        for(int i=0;i<sizes.Length;i++){
          // Each layout starts at the top. FullyReachable scrolls to the footer of the previous case.
          ((KotScrollBar)form.Controls.Find("SettingsVertical",true).Single()).Value=0;
          form.LayoutForTest(sizes[i],dpi[i]);
          Application.DoEvents();
          check(form.ClientSize==sizes[i],"settings can be resized to "+labels[i]+" (actual "+form.ClientSize+")");
          var controls=Descendants(form).ToArray();
          var cards=controls.OfType<ViewCard>().ToArray();
          var modes=controls.OfType<ModeTile>().Where(c=>c.Name.StartsWith("Mode")).ToArray();
          var phases=controls.OfType<KotDropDown>().Where(c=>c.Name.StartsWith("SolarPreset")).ToArray();
          var single=controls.Single(c=>c.Name=="SinglePreset");
          var options=controls.OfType<CheckBox>().Where(c=>c.Visible).ToArray();
          var named=new[]{"Latitude","Longitude","LocationCoordinates","LocationTimeZone","LocationCity","EditLayers","ApplyLook","LookStatus"}
            .Select(name=>controls.SingleOrDefault(c=>c.Name==name)).ToArray();
          var scroll=controls.OfType<Panel>().Single(c=>c.Name=="SettingsScroll");
          var vertical=controls.OfType<KotScrollBar>().Single(c=>c.Name=="SettingsVertical");
          check(!scroll.AutoScroll&&!scroll.HorizontalScroll.Visible&&!controls.OfType<HScrollBar>().Any(c=>c.Visible),
            "settings never overflow horizontally at "+labels[i]+" viewport="+scroll.Bounds);
          check((i>1||vertical.Visible),"small settings expose vertical scrolling at "+labels[i]);
          check(!controls.OfType<Label>().Any(c=>c.Text=="Пульт оформления"),"removed subtitle at "+labels[i]);
          check(cards.Length==2&&modes.Length==3&&phases.Length==4&&options.Length==1&&options[0].Name=="StartWithWindows"&&named.All(c=>c!=null),
            "all required settings are present at "+labels[i]);
          foreach(string field in new[]{"Latitude","Longitude"}){
            var native=(TextBox)controls.Single(c=>c.Name==field);
            check(native.Parent is KotCoordinateField&&native.BorderStyle==BorderStyle.None&&
                  native.Parent.ClientRectangle.Contains(native.Bounds),"styled coordinate retains an unclipped native editor at "+labels[i]);
          }
          check(options.All(c=>c is KotCheckBox),"appearance checkboxes use KOT visuals at "+labels[i]);
          var current=cards.Single(c=>c.Name=="CurrentPreview");
          var target=cards.Single(c=>c.Name=="TargetPreview");
          var constructor=named.Single(c=>c!=null&&c.Name=="EditLayers");
          var library=controls.Single(c=>c.Name=="SceneLibrary");
          check(library.Visible&&Math.Abs(library.Width-constructor.Width)<=4&&library.Left>=constructor.Right,"library beside constructor at "+labels[i]);
          check(constructor is ModeTile&&modes.All(m=>m.Font.Bold&&m.Font.Size==constructor.Font.Size),"same toolbar rendering and typography");
          check(scroll.RectangleToScreen(scroll.ClientRectangle).Contains(constructor.RectangleToScreen(constructor.ClientRectangle))&&
                constructor.PointToScreen(Point.Empty).Y<=modes[0].PointToScreen(Point.Empty).Y+2,
                "wallpaper constructor is visible in the top toolbar at "+labels[i]);
          check(!single.Visible&&phases.All(c=>c.Visible&&c.Items.Count>=4&&FullyReachable(form,c)),"solar assignments at "+labels[i]);
          check(i<=1 ? current.Top<target.Top : current.Left<target.Left&&current.Top==target.Top,
            "preview layout follows available width at "+labels[i]);

          int headerLeft=current.PointToScreen(Point.Empty).X;
          var nav=controls.Single(c=>c.Name=="AppearanceTab");
          if(i==3){
            int gap=modes.Min(c=>c.PointToScreen(Point.Empty).Y)-nav.PointToScreen(new Point(0,nav.Height)).Y;
            check(nav.Width>=165&&nav.Height>=38&&gap>=24,"primary tabs are enlarged and separate from mode buttons");
          }
          var brand=controls.Single(c=>c.Name=="SettingsBrand");
          var close=controls.Single(c=>c.Name=="CloseWindow");
          var titleBand=controls.Single(c=>c.Name=="KotTitleBar");
          int headerRight=titleBand.PointToScreen(new Point(titleBand.Width,0)).X;
          check(Math.Abs(nav.PointToScreen(Point.Empty).X-headerLeft)<=1&&
                Math.Abs(brand.PointToScreen(new Point(brand.Padding.Left,0)).X-headerLeft)<=4&&
                Math.Abs(close.PointToScreen(new Point(close.Width,0)).X-headerRight)<=1,
                "brand and tabs align with previews while title controls stay at the window edge at "+labels[i]+" "+headerLeft+"/"+nav.PointToScreen(Point.Empty).X+
                " "+headerRight+"/"+close.PointToScreen(new Point(close.Width,0)).X);
          if(i==3){
            using(var brandFrame=new Bitmap(brand.Width,brand.Height)){
              brand.DrawToBitmap(brandFrame,brand.ClientRectangle);
              int lit=0;
              for(int y=0;y<brand.Height;y++)for(int x=0;x<Math.Min(brand.Width,340);x++)
                if(brandFrame.GetPixel(x,y).R>180)lit++;
              check(lit>100,"wide window actually paints the KOT header text");
            }
          }
          var locationButton=controls.Single(c=>c.Name=="LocationCoordinates");
          var primary=controls.Single(c=>c.Name=="ApplyLook");
          check(locationButton.Width==controls.Single(c=>c.Name=="LocationCity").Width&&primary.Height==constructor.Height&&(i<=1||Math.Abs(primary.Width-constructor.Width)<=4),
                "equal size buttons at "+labels[i]);
          var controlsToReach=cards.Cast<Control>().Concat(modes).Concat(options).Concat(named).ToArray();
          for(int item=0;item<controlsToReach.Length;item++){
            var control=controlsToReach[item];
            check(FullyReachable(form,control),"settings "+item+" ("+control.GetType().Name+" "+control.Name
              +") fully visible after scrolling at "+labels[i]+" bounds:"+control.Bounds);
          }
          if(i<=1)check(vertical.Value>0,"scroll reaches the last setting at "+labels[i]);
          check(!controls.Any(c=>c.Name=="Templates"),"disabled template controls are not created at "+labels[i]);
          var positions=controlsToReach.Select(c=>c.RectangleToScreen(c.ClientRectangle)).ToArray();
          for(int left=0;left<positions.Length;left++){
            for(int right=left+1;right<positions.Length;right++){
              var overlap=Rectangle.Intersect(positions[left],positions[right]);
              if(overlap.Width>2&&overlap.Height>2)
                check(false,"settings overlap at "+labels[i]+": "
                  +controlsToReach[left].GetType().Name+"/"+controlsToReach[right].GetType().Name+" "+overlap);
            }
          }
          var cityButton=(Button)controls.Single(c=>c.Name=="LocationCity");
          cityButton.PerformClick();Application.DoEvents();
          var city=controls.Single(c=>c.Name=="CityPicker");
          check(city.Height==cityButton.Height&&(i<=1||city.Top==cityButton.Top),"aligned city picker "+labels[i]);
          ((Button)locationButton).PerformClick();
          form.SelectPreview(Phase.Dawn);Application.DoEvents();
          check(!locationButton.Visible&&phases.All(c=>!c.Visible)&&FullyReachable(form,single),"manual preset picker at "+labels[i]);
          form.SelectSolarPreview(53.1959,50.1002);
        }
        form.Close();
      }
      using(var form=new MainForm(new Session(new ReadOnlyLook(),app,temp),app,false,true)){
        form.Opacity=0;form.Size=new Size(1160,820);form.Show();Application.DoEvents();
        form.SelectPreview(Phase.Dawn);
        var entry=(Button)form.Controls.Find("EditLayers",true).Single();
        int windows=Application.OpenForms.Count;
        check(entry.Text=="Конструктор обоев","constructor is named on the appearance page");
        entry.PerformClick();Application.DoEvents();
        var editor=(LayerEditor)form.Controls.Find("LayerEditor",true).Single();
        var tabs=Descendants(editor).OfType<Button>().Where(c=>c.Text=="Рабочий стол"||c.Text=="Экран блокировки").ToArray();
        check(tabs.Length==2&&Math.Abs(tabs[0].Width-tabs[1].Width)<=1&&tabs[0].Height==tabs[1].Height,"equal editor target tabs");
        check(editor.FindForm()==form&&editor.Visible&&!entry.Visible&&Application.OpenForms.Count==windows,"constructor replaces appearance content without a new window");
        var back=(Button)editor.Controls.Find("BackToAppearance",true).Single();
        check(back.Visible&&editor.Controls.Find("WallpaperAnimation",true).Single().Visible,"embedded constructor exposes Back and ambient controls");
        var scene=(KotDropDown)editor.Controls.Find("WallpaperScene",true).Single();
        check(scene.Items.Count==Backdrop.All.Length&&editor.FixedScene==Phase.Dawn,"all scene backgrounds");
        check(KotDropDown.ScrollPosition(0,204,0)==0&&KotDropDown.ScrollPosition(0,204,1)==204&&
          KotDropDown.ScrollPosition(0,204,.25)>0&&KotDropDown.ScrollPosition(0,204,.25)<KotDropDown.ScrollPosition(0,204,.5)&&
          KotDropDown.ScrollPosition(204,0,.5)>0&&KotDropDown.ScrollPosition(204,0,.5)<204,
          "wheel animation has intermediate pixel positions in both directions");
        var backgrounds=scene.Items.Cast<Backdrop>().ToArray();
        check(backgrounds.SequenceEqual(Backdrop.All.OrderBy(b=>b.Photo).ThenBy(b=>b.Place).ThenBy(b=>b.Time)),
          "art first, photos second, then place and time in each group");
        int photoStart=Array.FindIndex(backgrounds,b=>b.Photo);
        if(photoStart>0){
          check(scene.GroupHeading(0)=="Арты"&&scene.GroupHeading(photoStart)=="Фото"&&
            Enumerable.Range(0,backgrounds.Length).Count(i=>scene.GroupHeading(i)!=null)==2,
            "art and photo headings do not add selectable entries");
          check(scene.GetItemHeight(0)>scene.GetItemHeight(1)&&scene.GetItemHeight(photoStart)>scene.GetItemHeight(photoStart+1),
            "native popup reserves a taller band at both group boundaries");
          scene.SelectedIndex=photoStart;
          check(Backdrop.Index(editor.FixedScene,editor.Draft.Desktop)==Array.IndexOf(Backdrop.All,backgrounds[photoStart]),
            "first photo selects the correct existing background");
          scene.SelectedIndex=0;
        }else check(scene.GroupHeading==null,"art-only build omits redundant headings");
        var reset=(Button)editor.Controls.Find("ResetLayerPosition",true).Single();
        check(reset.Text=="По умолчанию"&&reset.Visible,"reset is visible without opening precise settings");
        editor.Draft.Desktop.Set(false,"",new LayerPosition{X=.67,Y=.63,Scale=85});
        editor.Draft.Desktop.Set(true,"",new LayerPosition{Scale=73});
        editor.Draft.Lock.Set(false,"",new LayerPosition{Scale=92});
        editor.Draft.Desktop.CatOpacity=64;
        reset.PerformClick();
        var centered=editor.Draft.Desktop.Get(false,"");
        check(!centered.X.HasValue&&!centered.Y.HasValue&&centered.Scale==100&&editor.Draft.Desktop.Get(true,"").Scale==73&&
          editor.Draft.Lock.Get(false,"").Scale==92&&editor.Draft.Desktop.CatOpacity==64,"reset changes only position and size of the selected object in its scope");
        var section=(ComboBox)editor.Controls.Find("LayerSection",true).Single();
        var objects=(ComboBox)editor.Controls.Find("LayerObject",true).Single();
        var details=(CheckBox)editor.Controls.Find("LayerDetails",true).Single();
        details.Checked=true;
        var size=Descendants(editor).OfType<NumericUpDown>().Single(n=>n.AccessibleName=="Размер");
        objects.SelectedIndex=1;size.Value=81;
        check(editor.Draft.Desktop.Get(true,"").Scale==81&&editor.Draft.Desktop.Get(false,"").Scale==100,"size affects chosen object");
        check(Descendants(editor).OfType<NumericUpDown>().All(n=>n.BorderStyle==BorderStyle.None&&n.Parent.Parent is KotNumberField),"custom numeric fields");
        section.SelectedItem="Кольцо";
        var ringReset=(Button)editor.Controls.Find("ResetRingEffects",true).Single();
        var lineReset=(Button)editor.Controls.Find("ResetLineEffects",true).Single();
        var ringTint=(ComboBox)editor.Controls.Find("RingTint",true).Single();
        var lineTint=(ComboBox)editor.Controls.Find("LineTint",true).Single();
        ringTint.SelectedIndex=2;lineTint.SelectedIndex=3;
        foreach(var n in Descendants(ringReset.Parent).OfType<NumericUpDown>())n.Value=n.Maximum;
        foreach(var n in Descendants(lineReset.Parent).OfType<NumericUpDown>())n.Value=n.Maximum;
        var json=new System.Web.Script.Serialization.JavaScriptSerializer();
        var style=editor.Draft.Desktop;string modifiedLines=json.Serialize(style.Lines);
        check(ringReset.Visible&&!lineReset.Visible,"ring reset is visible only on its tab");
        ringReset.PerformClick();
        check(json.Serialize(style.RingEffect)==json.Serialize(new PulseSettings())&&json.Serialize(style.Lines)==modifiedLines,
          "ring defaults include all controls without resetting the lines");
        ringTint.SelectedIndex=4;
        section.SelectedItem="Импульс";
        check(lineReset.Visible&&!ringReset.Visible,"line reset is visible only on its tab");
        var brightness=Descendants(lineReset.Parent).OfType<NumericUpDown>().Single(n=>n.AccessibleName=="Яркость, %");
        var entryBox=brightness.Controls.OfType<TextBox>().Single();
        entryBox.Focus();entryBox.SelectAll();entryBox.SelectedText="1";entryBox.SelectedText="0";
        check(style.Lines.Brightness==10&&entryBox.Focused,"typed brightness applied without leaving input");
        lineReset.PerformClick();
        check(json.Serialize(style.Lines)==json.Serialize(new LineSettings())&&style.RingEffect.Tint==4&&style.CatOpacity==64,
          "line defaults restore pause and density without changing the ring or other layers");
        section.SelectedItem="Фон линии";
        var track=(CheckBox)editor.Controls.Find("LineTrackEnabled",true).Single();
        var trackTint=(ComboBox)editor.Controls.Find("LineTrackTint",true).Single();
        check(track.Visible&&track.Checked,"line background can be adjusted independently");
        trackTint.SelectedIndex=5;track.Checked=false;
        section.SelectedItem="Обводка";
        var contour=(CheckBox)editor.Controls.Find("LineContourEnabled",true).Single();
        var contourTint=(ComboBox)editor.Controls.Find("LineContourTint",true).Single();
        var contourReset=(Button)editor.Controls.Find("ResetLineContour",true).Single();
        contourTint.SelectedIndex=6;style.Lines.Speed=175;
        contour.Checked=false;
        check(contourReset.Visible&&!style.Lines.Contour&&!contourTint.Enabled&&style.Lines.ContourTint==6,"contour toggle keeps its customization");
        contourReset.PerformClick();
        check(style.Lines.Contour&&style.Lines.ContourTint==0&&!style.Lines.Track&&style.Lines.TrackTint==5&&style.Lines.Speed==175,"outline reset does not reset the track or the impulse");
        section.SelectedItem="Мерцание звёзд";
        var starReset=(Button)editor.Controls.Find("ResetStarEffects",true).Single();
        foreach(var n in Descendants(starReset.Parent).OfType<NumericUpDown>())n.Value=n.Maximum;
        check(starReset.Visible&&style.Stars.Speed==300&&style.Stars.Size==250&&style.Stars.Brightness==300,"star fields update draft");
        starReset.PerformClick();
        check(json.Serialize(style.Stars)==json.Serialize(new StarSettings())&&style.Lines.Speed==175&&style.RingEffect.Tint==4,"star reset only");
        tabs.Single(b=>b.Text=="Экран блокировки").PerformClick();
        check(!section.Visible&&editor.Controls.Find("LockLayerTitle",true).Single().Visible&&!starReset.Visible,"lock screen stays static");
        tabs.Single(b=>b.Text=="Рабочий стол").PerformClick();
        check(section.Visible&&section.Enabled&&reset.Visible,"return to layers");
        foreach(var photo in backgrounds.Where(b=>b.Place>=4)){
          scene.SelectedItem=photo;
          check(editor.FixedScene==photo.Time&&style.Background==photo.FileName&&editor.Draft.Lock.Background==photo.FileName,
            "photo selection "+photo.Name);
          check(style.RingEffect.Tint==4&&style.Lines.Speed==175&&!style.Lines.Track&&style.Lines.TrackTint==5,
            "photo preserves custom effects "+photo.Name);
        }
        foreach(Phase phase in Enum.GetValues(typeof(Phase))){
          scene.SelectedItem=Backdrop.All[(int)phase];Application.DoEvents();
          check(editor.FixedScene==phase&&style.Lines.Speed==175&&style.CatOpacity==64,"switch scene without losing draft "+phase);
        }
        back.PerformClick();Application.DoEvents();
        check(form.PreviewPath==Looks.ImagePath(app,Phase.Dawn),"Back discards scene choice");
        check(entry.Visible&&editor.IsDisposed,"Back restores appearance and closes the draft");
        form.Close();
      }
      using(var form=new MainForm(new Session(new ReadOnlyLook(),app,temp),app,false,true)){
        form.Opacity=0;
        form.Show();
        Application.DoEvents();
        var card=(ViewCard)form.Controls.Find("CurrentPreview",true).Single();
        var picture=form.Controls.Find("WallpaperPreview",true).First(c=>card.Contains(c));
        form.LayoutForTest(new Size(1160,820),96);
        string image=Path.Combine(temp,"preview.png");
        Directory.CreateDirectory(temp);
        using(var sample=new Bitmap(180,320)){
          using(var paint=Graphics.FromImage(sample))paint.Clear(Color.Orange);
          sample.Save(image,System.Drawing.Imaging.ImageFormat.Png);
        }
        card.Present(new WallpaperView{Path=image,Background=Color.Black},"");
        using(var rendered=new Bitmap(picture.Width,picture.Height)){
          picture.DrawToBitmap(rendered,picture.ClientRectangle);
          check(rendered.GetPixel(1,picture.Height/2).ToArgb()==MainForm.Panel.ToArgb(),
            "wide current preview margins blend into the card instead of using the Windows background (pixel "+rendered.GetPixel(1,picture.Height/2)+")");
          check(rendered.GetPixel(picture.Width/2,picture.Height/2).R>200,"preview keeps the artwork");
        }
        card.Present(new WallpaperView{Background=Color.Black},"");
        check(picture.BackColor==Color.Black,"an actual solid black desktop is still shown as black");
        File.Delete(image);
        CheckTitle(form,check);
      }
    }
  }
}
