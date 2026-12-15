using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KOT {
  internal static class KotErrors {
    static bool open;
    internal static void Show(IWin32Window owner,string code,string title,string explanation,string solution,Exception error=null,bool settings=false){
      Diagnostics.Error(code,error);
      if(open)return;
      open=true;
      try{ShowCore(owner,code,title,explanation,solution,settings,false);}
      catch(Exception ex){
        Diagnostics.Error("UI_DIALOG",ex);
        MessageBox.Show(explanation+"\n\n"+solution+"\n\n"+code,"KOT Windows",MessageBoxButtons.OK,MessageBoxIcon.Warning);
      }finally{open=false;}
    }
    internal static bool Confirm(IWin32Window owner,string title,string explanation,string solution){
      return ShowCore(owner,null,title,explanation,solution,false,true)==DialogResult.Yes;
    }
    internal static DialogResult ShowCore(IWin32Window owner,string code,string title,string explanation,string solution,bool settings,bool confirm,Action<Form> prepare=null){
      var palette=UiPalette.Current;
      using(var dialog=new Form{
        Text="KOT Windows • "+title,AutoScaleMode=AutoScaleMode.Dpi,FormBorderStyle=FormBorderStyle.FixedDialog,
        MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=owner==null,StartPosition=owner==null?FormStartPosition.CenterScreen:FormStartPosition.CenterParent,
        BackColor=palette.Background,ForeColor=palette.Text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink
      }){
        using(var bodyFont=new Font("Segoe UI",10))
        using(var titleFont=new Font("Segoe UI",14,FontStyle.Bold)){
          dialog.Font=bodyFont;
          var body=new TableLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,ColumnCount=1,Padding=new Padding(20),BackColor=palette.Surface};
          dialog.Controls.Add(body);
          body.Controls.Add(Label(title,titleFont,palette.Accent));
          body.Controls.Add(Label(explanation,bodyFont,palette.Text));
          if(!String.IsNullOrEmpty(solution))body.Controls.Add(Label(solution,bodyFont,palette.Muted));
          if(code!=null)body.Controls.Add(Label("Код: "+code,bodyFont,palette.Signal));
          var buttons=new FlowLayoutPanel{AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Dock=DockStyle.Fill};
          body.Controls.Add(buttons);
          var close=Button(confirm?"Отмена":"Закрыть",palette);
          close.DialogResult=DialogResult.Cancel;buttons.Controls.Add(close);dialog.CancelButton=close;dialog.AcceptButton=close;
          if(confirm){
            var yes=Button("Продолжить",palette);yes.DialogResult=DialogResult.Yes;buttons.Controls.Add(yes);
          }else{
            if(File.Exists(Diagnostics.LogPath)){
              var logs=Button("Открыть лог",palette);buttons.Controls.Add(logs);
              logs.Click+=(s,e)=>Open(Diagnostics.LogPath,"LOG_OPEN");
            }
            if(settings){
              var background=Button("Параметры фона",palette);buttons.Controls.Add(background);
              background.Click+=(s,e)=>Open("ms-settings:personalization-background","SETTINGS_OPEN");
            }
          }
          if(prepare!=null)prepare(dialog);
          return owner==null?dialog.ShowDialog():dialog.ShowDialog(owner);
        }
      }
    }
    static Label Label(string text,Font font,Color color){
      return new Label{Text=text,Font=font,ForeColor=color,AutoSize=true,MaximumSize=new Size(445,0),Margin=new Padding(0,0,0,12)};
    }
    static Button Button(string text,UiPalette palette){
      var b=MainForm.ActionButton(text,palette.Background,palette.Text);
      b.Dock=DockStyle.None;b.AutoSize=true;b.MinimumSize=new Size(116,34);return b;
    }
    internal static void Open(string path,string code){
      try{using(Process.Start(new ProcessStartInfo(path){UseShellExecute=true})){}}
      catch(Exception ex){
        Diagnostics.Error(code,ex);
        MessageBox.Show("Windows не смогла открыть этот пункт. Код: "+code,"KOT Windows",MessageBoxButtons.OK,MessageBoxIcon.Warning);
      }
    }
  }
}
