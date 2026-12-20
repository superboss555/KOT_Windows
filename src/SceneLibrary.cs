using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace KOT {
  sealed partial class MainForm {
    readonly ModeTile libraryButton=new ModeTile("Шаблоны","Изменить, переименовать или удалить шаблон."){Name="SceneLibrary"};
    readonly Dictionary<ScenePreset,Bitmap> thumbnails=new Dictionary<ScenePreset,Bitmap>();
    readonly Queue<ScenePreset> pendingThumbnails=new Queue<ScenePreset>();
    bool renderingThumbnails;
    int thumbnailVersion;
    Panel library;
    ViewCard libraryPreview;
    KotDropDown libraryList;
    int previewSlot=-1;

    void ClearThumbnails(){
      thumbnailVersion++;pendingThumbnails.Clear();
      foreach(var image in thumbnails.Values)if(image!=null)image.Dispose();
      thumbnails.Clear();
    }
    KotDropDown ScenePicker(string name,string label){
      var box=new KotDropDown(name,label,"Нет картинок"){Thumbnail=item=>Thumbnail((ScenePreset)item),DrawMode=DrawMode.OwnerDrawVariable};
      box.DropDownHeight=Px(346,SettingDpi());
      return box;
    }
    Image Thumbnail(ScenePreset scene){
      Bitmap image;
      if(thumbnails.TryGetValue(scene,out image))return image;
      thumbnails.Add(scene,null);
      pendingThumbnails.Enqueue(scene);
      if(!renderingThumbnails)RenderThumbnails();
      return null;
    }
    async void RenderThumbnails(){
      renderingThumbnails=true;
      try{
        while(pendingThumbnails.Count!=0){
          var scene=pendingThumbnails.Dequeue();
          int version=thumbnailVersion;
          var screen=Screen.PrimaryScreen.Bounds.Size;
          var display=primary;
          var image=await System.Threading.Tasks.Task.Run(()=>RenderThumbnail(scene,screen,display));
          if(version!=thumbnailVersion||IsDisposed){
            if(image!=null)image.Dispose();
            continue;
          }
          thumbnails[scene]=image;
          foreach(var picker in pickers)if(picker!=null)picker.RefreshThumbnails();
          if(libraryList!=null)libraryList.RefreshThumbnails();
        }
      }finally{renderingThumbnails=false;}
    }
    Bitmap RenderThumbnail(ScenePreset scene,Size screen,DisplayTarget display){
      Bitmap image=null;
      var size=new Size(Math.Max(1,144*screen.Width/screen.Height),144);
      try{
        using(var art=WallpaperArt.Open(WallpaperLayout.SourceFor(Looks.ImagePath(app,scene.Picture),screen),style:scene.Layers.Desktop))
        using(var frame=new WallpaperFrame(art,size,Panel,screen,scene.Layers.Desktop,display)){
          image=new Bitmap(size.Width,size.Height);
          using(var g=Graphics.FromImage(image))frame.Paint(g,scene.Picture,1,true,true,!scene.ReduceMotion);
          return image;
        }
      }catch(Exception ex){
        if(image!=null)image.Dispose();
        Diagnostics.Error("PRESET_PREVIEW",ex);return null;
      }
    }

    void RefreshScenes(ScenePreset previous,ScenePreset replacement){
      var plan=DraftPlan();
      if(previous!=null)plan.Reassign(previous.Name,replacement==null?null:replacement.Name,fixedLook);
      ClearThumbnails();FillScenes(plan);UpdatePreview(false);
      if(previous!=null&&replacement!=null&&session.Config.Scenes!=null&&
         session.Config.Scenes.Active==replacement.Name&&session.NeedsChange(clock())){
        Tick();RefreshCurrent();
      }
    }

    void OpenLibrary(ScenePreset selected){
      int dpi=SettingDpi();
      var palette=UiPalette.Current;
      library=new Panel{Name="PresetLibrary",Dock=DockStyle.Fill,AutoScroll=true,
        BackColor=palette.Background,Padding=new Padding(Px(22,dpi),Px(14,dpi),Px(22,dpi),Px(18,dpi))};
      var body=Columns(2);
      body.MinimumSize=new Size(Px(700,dpi),Px(438,dpi));
      body.ColumnStyles[0].Width=62;body.ColumnStyles[1].Width=38;
      library.Controls.Add(body);
      var card=libraryPreview=new ViewCard("Предпросмотр шаблона",Acid);
      MapPreviewColors(card);
      card.PrepareTypography(dpi);body.Controls.Add(card,0,0);
      var tools=Columns(1);tools.Padding=new Padding(Px(26,dpi),0,0,0);
      body.Controls.Add(tools,1,0);
      var box=libraryList=ScenePicker("ManagePreset","Шаблон");
      box.Anchor=AnchorStyles.Left|AnchorStyles.Right;box.ItemHeight=Px(29,dpi);
      box.DropDownWidth=Px(400,dpi);
      var field=new TextBox{Name="RenameField",MaxLength=48};
      var edit=ActionButton("Редактировать шаблон",palette.Accent,palette.Background);edit.Name="EditPreset";
      var rename=ActionButton("Переименовать",palette.Surface,palette.Text);rename.Name="RenamePreset";
      var remove=ActionButton("Удалить шаблон",palette.Surface,palette.Text);remove.Name="DeletePreset";
      var back=ActionButton("Назад",palette.Surface,palette.Text);back.Name="CloseLibrary";
      var info=LabelFor("",palette.Muted);info.TextAlign=ContentAlignment.TopLeft;
      info.Padding=new Padding(0,Px(10,dpi),0,0);
      var rows=new Control[]{LabelFor("Мои шаблоны",palette.Accent),box,null,edit,null,
        new KotCoordinateField(field,"Новое имя",false),null,rename,null,remove,info,back};
      int[] heights={30,44,8,46,30,50,6,46,30,46,0,46};
      tools.RowCount=rows.Length;tools.RowStyles.Clear();
      for(int i=0;i<rows.Length;i++){
        tools.RowStyles.Add(heights[i]==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,Px(heights[i],dpi)));
        if(rows[i]!=null)tools.Controls.Add(rows[i],0,i);
      }
      box.SelectedIndexChanged+=(s,e)=>{
        var item=box.SelectedItem as ScenePreset;
        if(item==null)return;
        field.Text=item.Name;
        info.Text="";
        card.Animate(item.Picture,true,item.Picture,!item.ReduceMotion);
        card.Present(new WallpaperView{Path=Looks.ImagePath(app,item.Picture),Note=Backdrop.All[Backdrop.Index(item.Picture,item.Layers.Desktop)].Name},
          item.Name,Screen.PrimaryScreen.Bounds.Size,item.Layers.Desktop,primary);
      };
      Action<ScenePreset> reload=item=>{
        box.Items.Clear();box.Items.AddRange(Array.FindAll(session.Choices(),session.Custom));
        if(box.Items.Count==0){
          body.Visible=false;
          var empty=Columns(1);
          empty.Padding=new Padding(Px(14,dpi));
          empty.RowCount=4;
          empty.RowStyles.Add(new RowStyle(SizeType.Absolute,Px(54,dpi)));
          empty.RowStyles.Add(new RowStyle(SizeType.Absolute,Px(54,dpi)));
          empty.RowStyles.Add(new RowStyle(SizeType.Percent,100));
          var title=LabelFor("Пока нет своих шаблонов",palette.Text);
          title.TextAlign=ContentAlignment.MiddleCenter;title.Anchor=AnchorStyles.Bottom;
          title.Size=new Size(Px(270,dpi),Px(44,dpi));
          var create=ActionButton("Создать шаблон",palette.Accent,palette.Background);
          create.Name="CreatePreset";create.Click+=(s,e)=>EditLayers();
          create.Anchor=back.Anchor=AnchorStyles.None;
          create.Size=back.Size=new Size(Px(240,dpi),Px(40,dpi));
          empty.Controls.Add(title,0,0);empty.Controls.Add(create,0,1);empty.Controls.Add(back,0,2);
          library.Controls.Add(empty);empty.BringToFront();
          return;
        }
        box.SelectedItem=item;
        if(box.SelectedIndex<0)box.SelectedIndex=0;
      };
      reload(selected);
      back.Click+=(s,e)=>{ShowPage(0);libraryButton.Focus();};
      edit.Click+=(s,e)=>EditLayers((ScenePreset)box.SelectedItem);
      rename.Click+=(s,e)=>{
        var item=(ScenePreset)box.SelectedItem;
        try{
          var updated=session.SaveScene(field.Text,item.Picture,item.Layers,!item.ReduceMotion,item);
          RefreshScenes(item,updated);reload(updated);
        }catch(Exception ex){info.Text=ex.Message;}
      };
      remove.Click+=(s,e)=>{
        var item=(ScenePreset)box.SelectedItem;
        if(!KotErrors.Confirm(this,"Удалить «"+item.Name+"»?","Удаление нельзя отменить.",
          "Вместо этого шаблона KOT подставит базовые сцены в обоих режимах."))return;
        try{
          session.DeleteScene(item);RefreshScenes(item,null);reload(null);
        }catch(Exception ex){info.Text=ex.Message;}
      };
      pages.Controls.Add(library);ShowPage(4);
    }
    void MapPreviewColors(Control owner){
      foreach(Control child in owner.Controls)MapPreviewColors(child);
      owner.BackColor=UiPalette.Map(owner.BackColor);
      owner.ForeColor=UiPalette.Map(owner.ForeColor);
    }
  }
}
