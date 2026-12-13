using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace KOT {
  internal sealed class ShellDecor:IDisposable {
    sealed class Request {
      public IntPtr Pane,Root,Popup;
      public Point Cursor;
      public Rectangle PaneBox,PopupBox;
    }
    sealed class StyleState {
      public Request Source;
      public Rectangle Hover,PopupRow;
      public readonly List<Rectangle> Selection=new List<Rectangle>();
      public int Captured;
    }
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=95};
    readonly Func<bool> suspended;
    readonly List<StartSkin.Layer> selection=new List<StartSkin.Layer>();
    StartSkin.Layer hover,context;
    StartSkin.OwnerAnchor owner;
    volatile StyleState answer;
    sealed class QueryGate {public int Pending;}
    QueryGate query=new QueryGate();
    int generation;
    bool running,prepared;
    public ShellDecor(Func<bool> paused){suspended=paused;timer.Tick+=(s,e)=>Refresh(false);}
    public void SetEnabled(bool value){
      if(value==running)return;
      running=value;prepared=false;Interlocked.Increment(ref generation);answer=null;query=new QueryGate();
      if(!value){timer.Stop();Clear();return;}
      timer.Start();Refresh(false);
    }
    public void Dispose(){SetEnabled(false);timer.Dispose();Clear();}
    StartSkin.Layer MakeLayer(){
      if(owner==null)owner=new StartSkin.OwnerAnchor();
      return new StartSkin.Layer(owner.Handle);
    }
    void Hide(){
      if(hover!=null)hover.Hide();
      if(context!=null)context.Hide();
      foreach(var layer in selection)layer.Hide();
    }
    void Clear(){
      if(hover!=null){hover.Dispose();hover=null;}
      if(context!=null){context.Dispose();context=null;}
      foreach(var layer in selection)layer.Dispose();
      selection.Clear();
      if(owner!=null){owner.Dispose();owner=null;}
    }
    internal void Prepare(){if(!running)return;prepared=true;Refresh(true);}
    void Refresh(bool force){
      if(!running)return;
      if(!force&&suspended!=null&&suspended()){if(!prepared)Hide();return;}
      if(!force)prepared=false;
      try{
        Request request=FindTargets();
        if(request.Pane==IntPtr.Zero&&request.Popup==IntPtr.Zero){Hide();return;}
        var gate=query;
        if(Interlocked.CompareExchange(ref gate.Pending,1,0)==0){
          int id=Volatile.Read(ref generation);
          ThreadPool.QueueUserWorkItem(_=>{
            try{
              var snapshot=Read(request);
              if(id==Volatile.Read(ref generation))answer=snapshot;
            }finally{Interlocked.Exchange(ref gate.Pending,0);}
          });
        }
        var ready=answer;
        bool valid=ready!=null&&unchecked(Environment.TickCount-ready.Captured)<340;
        if(request.Popup!=IntPtr.Zero){
          if(context==null)context=MakeLayer();
          var r=request.PopupBox;
          var row=valid&&ready.Source.Popup==request.Popup&&ready.PopupRow.Contains(request.Cursor)?ready.PopupRow:Rectangle.Empty;
          if(!row.IsEmpty)row.Offset(-r.X,-r.Y);
          if(!context.Update(r,1+row.GetHashCode(),g=>ShellDecorArt.PaintPopup(g,new Rectangle(Point.Empty,r.Size),row)))context.Hide();
          if(hover!=null)hover.Hide();
          foreach(var layer in selection)layer.Hide();
          return;
        }
        if(context!=null)context.Hide();
        if(!valid||ready.Source.Pane!=request.Pane){if(hover!=null)hover.Hide();foreach(var layer in selection)layer.Hide();return;}
        int n=0;
        foreach(var item in ready.Selection){
          if(!VisibleItem(item,request))continue;
          if(n==selection.Count)selection.Add(MakeLayer());
          PaintItem(selection[n++],item,true);
        }
        for(int i=n;i<selection.Count;i++)selection[i].Hide();
        var h=ready.Hover;
        if(!h.IsEmpty&&h.Contains(request.Cursor)&&!ready.Selection.Contains(h)&&VisibleItem(h,request)){
          if(hover==null)hover=MakeLayer();
          PaintItem(hover,h,false);
        }else if(hover!=null)hover.Hide();
      }catch(Exception){Hide();}
    }
    static void PaintItem(StartSkin.Layer layer,Rectangle r,bool selected){
      if(!layer.Update(r,selected?2:1,g=>ShellDecorArt.PaintItem(g,new Rectangle(Point.Empty,r.Size),selected)))layer.Hide();
    }
    static bool VisibleItem(Rectangle rect,Request request){
      if(rect.Width<10||rect.Height<10)return false;
      var center=new Point(rect.X+rect.Width/2,rect.Y+rect.Height/2);
      var hit=WindowFromPoint(center);
      return hit==request.Pane||IsChild(request.Pane,hit);
    }
    static Request FindTargets(){
      var q=new Request{Cursor=Cursor.Position};
      IntPtr hit=WindowFromPoint(q.Cursor),foreground=GetForegroundWindow();
      var root=GetAncestor(foreground,2);
      uint shellPid,ownPid;
      GetWindowThreadProcessId(GetShellWindow(),out shellPid);
      var gui=new Gui{Size=Marshal.SizeOf(typeof(Gui))};
      bool hasGui=GetGUIThreadInfo(0,ref gui);
      IntPtr popup=GetAncestor(hit,2);
      if(ClassOf(popup)=="#32768"&&IsShellWindow(popup,shellPid)&&Bounds(popup,out q.PopupBox)){
        q.Popup=popup;return q;
      }
      if(hasGui&&(gui.Flags&0x14)!=0&&gui.MenuOwner!=IntPtr.Zero&&IsShellWindow(gui.MenuOwner,shellPid)){
        GetWindowThreadProcessId(gui.MenuOwner,out ownPid);
        EnumWindows((w,p)=>{
          uint candidate;
          GetWindowThreadProcessId(w,out candidate);
          if(candidate!=ownPid||ClassOf(w)!="#32768"||!IsWindowVisible(w)||!Bounds(w,out q.PopupBox))return true;
          q.Popup=w;return false;
        },IntPtr.Zero);
        if(q.Popup!=IntPtr.Zero)return q;
      }
      if(!IsExplorerRoot(root,shellPid))return q;
      q.Root=root;
      var pane=FindFilePane(hit,root);
      if(pane==IntPtr.Zero&&hasGui)pane=FindFilePane(gui.Focus,root);
      if(pane==IntPtr.Zero)EnumChildWindows(root,(w,p)=>{
        if(!IsWindowVisible(w))return true;
        string name=ClassOf(w);
        if(name!="SysListView32"&&name!="DirectUIHWND")return true;
        var candidate=FindFilePane(w,root);
        if(candidate==IntPtr.Zero)return true;
        pane=candidate;return false;
      },IntPtr.Zero);
      if(pane!=IntPtr.Zero&&Bounds(pane,out q.PaneBox))q.Pane=pane;
      return q;
    }
    internal static string Probe(){
      var q=FindTargets();
      var r=Read(q);
      return "Explorer content="+(q.Pane!=IntPtr.Zero)+"; popup="+(q.Popup!=IntPtr.Zero)+
        "; hover="+(!r.Hover.IsEmpty)+"; selection="+r.Selection.Count+"; menu row="+(!r.PopupRow.IsEmpty)+
        "; scope="+ClassOf(q.Root);
    }
    static StyleState Read(Request request){
      var result=new StyleState{Source=request};
      try{
        var mouse=new System.Windows.Point(request.Cursor.X,request.Cursor.Y);
        if(request.Popup!=IntPtr.Zero){
          if(request.PopupBox.Contains(request.Cursor)){
            var row=ParentOfType(AutomationElement.FromPoint(mouse),true);
            if(row!=null&&row.Current.IsEnabled)result.PopupRow=ElementBox(row,request.PopupBox,true);
          }
        }else if(request.Pane!=IntPtr.Zero){
          AutomationElement element=null,container=null;
          if(request.PaneBox.Contains(request.Cursor)){
            element=ParentOfType(AutomationElement.FromPoint(mouse),false);
            if(element!=null){
              var h=ElementBox(element,request.PaneBox,false);
              if(h.Contains(request.Cursor))result.Hover=h;
              object current;
              if(element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out current)){
                var item=(SelectionItemPattern)current;
                container=item.Current.SelectionContainer;
                if(item.Current.IsSelected&&!h.IsEmpty)result.Selection.Add(h);
              }
            }
          }
          if(container==null){
            var view=AutomationElement.FromHandle(request.Pane);
            object pattern;
            if(view.TryGetCurrentPattern(SelectionPattern.Pattern,out pattern))container=view;
            else container=view.FindFirst(TreeScope.Descendants,new AndCondition(
              new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.List),
              new PropertyCondition(AutomationElement.IsSelectionPatternAvailableProperty,true)));
          }
          if(container!=null){
            object p;
            if(container.TryGetCurrentPattern(SelectionPattern.Pattern,out p)){
              var items=((SelectionPattern)p).Current.GetSelection();
              if(items!=null)foreach(var item in items){
                var b=ElementBox(item,request.PaneBox,false);
                if(!b.IsEmpty&&!result.Selection.Contains(b))result.Selection.Add(b);
                if(result.Selection.Count>=12)break;
              }
            }
          }
        }
      }catch(Exception){}
      result.Captured=Environment.TickCount;return result;
    }
    static AutomationElement ParentOfType(AutomationElement el,bool menu){
      for(int i=0;i<6&&el!=null;i++){
        var type=el.Current.ControlType;
        if(menu?type==ControlType.MenuItem:type==ControlType.ListItem||type==ControlType.DataItem)return el;
        if(type==ControlType.Window||type==ControlType.Pane||type==ControlType.Menu)return null;
        el=TreeWalker.ControlViewWalker.GetParent(el);
      }
      return null;
    }
    static Rectangle ElementBox(AutomationElement el,Rectangle clip,bool menu){
      if(el.Current.IsOffscreen)return Rectangle.Empty;
      var r=el.Current.BoundingRectangle;
      if(r.IsEmpty||Double.IsInfinity(r.Width)||Double.IsNaN(r.Left)||r.Width<6||r.Height<8||r.Height>(menu?92:285))return Rectangle.Empty;
      var box=Rectangle.FromLTRB((int)Math.Floor(r.Left),(int)Math.Floor(r.Top),(int)Math.Ceiling(r.Right),(int)Math.Ceiling(r.Bottom));
      var cropped=Rectangle.Intersect(box,clip);
      return cropped.Width>=8&&cropped.Height>=8&&cropped.Height>=box.Height*.63?cropped:Rectangle.Empty;
    }
    static IntPtr FindFilePane(IntPtr hit,IntPtr root){
      if(hit==IntPtr.Zero||GetAncestor(hit,2)!=root)return IntPtr.Zero;
      IntPtr content=IntPtr.Zero;
      for(var w=hit;w!=IntPtr.Zero&&w!=root;w=GetAncestor(w,1)){
        string name=ClassOf(w);
        if(content==IntPtr.Zero&&(name=="SysListView32"||name=="DirectUIHWND"))content=w;
        if(name=="SHELLDLL_DefView")return content;
      }
      return IntPtr.Zero;
    }
    static bool IsExplorerRoot(IntPtr root,uint shellPid){
      var name=ClassOf(root);
      return (name=="Progman"||name=="WorkerW"||name=="CabinetWClass"||name=="ExploreWClass")&&IsShellWindow(root,shellPid);
    }
    static bool IsShellWindow(IntPtr w,uint shellPid){
      uint pid;GetWindowThreadProcessId(w,out pid);
      if(pid==0)return false;
      if(pid==shellPid)return true;
      try{
        using(var process=Process.GetProcessById((int)pid))
          return String.Equals(process.MainModule.FileName,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),StringComparison.OrdinalIgnoreCase);
      }catch(Exception){return false;}
    }
    static bool Bounds(IntPtr w,out Rectangle b){
      Rect r;
      if(!GetWindowRect(w,out r)){b=Rectangle.Empty;return false;}
      b=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
      b=Rectangle.Intersect(Screen.FromRectangle(b).Bounds,b);
      return b.Width>=10&&b.Height>=10;
    }
    static string ClassOf(IntPtr w){
      var s=new StringBuilder(96);
      return w!=IntPtr.Zero&&GetClassName(w,s,s.Capacity)!=0?s.ToString():"";
    }
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct Gui{
      public int Size,Flags;public IntPtr Active,Focus,Capture,MenuOwner,MoveSize,Caret;public Rect CaretBox;
    }
    delegate bool EnumCallback(IntPtr window,IntPtr param);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr w,uint flag);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
    [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint thread,ref Gui info);
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumCallback fn,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,EnumCallback fn,IntPtr data);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")]static extern bool IsChild(IntPtr parent,IntPtr child);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr w,out Rect rect);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr w,StringBuilder s,int size);
  }
}
