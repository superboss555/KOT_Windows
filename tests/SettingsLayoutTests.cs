using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KOT {
  internal static class SettingsLayoutTests {
    sealed class ReadOnlyLook:IWindowsLook {
      public Original Capture(){throw new InvalidOperationException("A layout test must not capture Windows settings.");}
      public void Apply(Phase p,string path){throw new InvalidOperationException("A layout test must not apply a wallpaper.");}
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

    internal static void Run(Action<bool,string> check){
      string app=AppDomain.CurrentDomain.BaseDirectory;
      string temp=Path.Combine(Path.GetTempPath(),"KOT-settings-layout-"+Guid.NewGuid().ToString("N"));
      string[] labels={"compact 520x350","portrait 590x650","720p 1280x720","1080p 1920x1080","4K 3840x2160",
        "720p at 125%","1080p at 150%","4K at 200%"};
      var sizes=new[]{new Size(520,350),new Size(590,650),new Size(1280,720),new Size(1920,1080),new Size(3840,2160),
        new Size(1280,720),new Size(1920,1080),new Size(3840,2160)};
      var dpi=new[]{96,96,96,96,96,120,144,192};
      try{
        RunCases(check,app,temp,dpi,labels,sizes);
      }finally{if(Directory.Exists(temp))Directory.Delete(temp);}
    }

    static void RunCases(Action<bool,string> check,string app,string temp,int[] dpi,string[] labels,Size[] sizes){
      using(var form=new MainForm(new Session(new ReadOnlyLook(),app,temp),app,false,true)){
        check(form.Text=="KOT Windows v"+ReleaseInfo.Version,"release version is visible in the window title");
        form.Opacity=0;
        form.Show();
        Application.DoEvents();
        for(int i=0;i<sizes.Length;i++){
          form.LayoutForTest(sizes[i],dpi[i]);
          Application.DoEvents();
          check(form.ClientSize==sizes[i],"settings can be resized to "+labels[i]+" (actual "+form.ClientSize+")");
          var controls=Descendants(form).ToArray();
          var cards=controls.OfType<ViewCard>().ToArray();
          var modes=controls.OfType<ModeTile>().ToArray();
          var phases=controls.OfType<PhaseTile>().ToArray();
          var options=controls.OfType<CheckBox>().ToArray();
          var named=new[]{"Latitude","Longitude","ExampleLocation","ApplyLook","LookStatus"}
            .Select(name=>controls.SingleOrDefault(c=>c.Name==name)).ToArray();
          var scroll=controls.OfType<Panel>().Single(c=>c.Name=="SettingsScroll");
          var vertical=controls.OfType<VScrollBar>().Single(c=>c.Name=="SettingsVertical");
          check(!scroll.AutoScroll&&!scroll.HorizontalScroll.Visible&&!controls.OfType<HScrollBar>().Any(c=>c.Visible),
            "settings never overflow horizontally at "+labels[i]+" viewport="+scroll.Bounds);
          check((i>1||vertical.Visible),"small settings expose vertical scrolling at "+labels[i]);
          check(!controls.OfType<Label>().Any(c=>c.Text=="Пульт оформления"),"removed subtitle at "+labels[i]);
          check(cards.Length==2&&modes.Length==3&&phases.Length==4&&options.Length==2&&named.All(c=>c!=null),
            "all required settings are present at "+labels[i]);
          var current=cards.Single(c=>c.Name=="CurrentPreview");
          var target=cards.Single(c=>c.Name=="TargetPreview");
          check(i<=1 ? current.Top<target.Top : current.Left<target.Left&&current.Top==target.Top,
            "preview layout follows available width at "+labels[i]);
          check(i<=1 ? phases.Select(c=>c.Top).Distinct().Count()>1 : phases.Select(c=>c.Top).Distinct().Count()==1,
            "phase grid follows available width at "+labels[i]);
          var controlsToReach=cards.Cast<Control>().Concat(modes).Concat(phases).Concat(options).Concat(named).ToArray();
          for(int item=0;item<controlsToReach.Length;item++){
            var control=controlsToReach[item];
            check(FullyReachable(form,control),"settings "+item+" ("+control.GetType().Name+" "+control.Name
              +") fully visible after scrolling at "+labels[i]+" bounds:"+control.Bounds);
          }
          if(i<=1)check(vertical.Value>0,"scroll reaches the last setting at "+labels[i]);
          var positions=controlsToReach.Select(c=>c.RectangleToScreen(c.ClientRectangle)).ToArray();
          for(int left=0;left<positions.Length;left++){
            for(int right=left+1;right<positions.Length;right++){
              var overlap=Rectangle.Intersect(positions[left],positions[right]);
              if(overlap.Width>2&&overlap.Height>2)
                check(false,"settings overlap at "+labels[i]+": "
                  +controlsToReach[left].GetType().Name+"/"+controlsToReach[right].GetType().Name+" "+overlap);
            }
          }
        }
        form.Close();
      }
    }
  }
}
