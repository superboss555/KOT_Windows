using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Accessibility;

namespace KOT {
  internal sealed class TaskbarSkin:IDisposable {
    const int FocusedSelectedOrPressed=0x2|0x8;
    const int RunningHasPopup=0x40000000;
    const int NotVisible=0x8000|0x10000;
    internal struct NativeTile {
      public Rectangle Bounds;
      public bool Active,Running;
    }
    sealed class Snapshot {
      public IntPtr List;
      public int Time;
      public Rectangle Tray;
      public NativeTile[] Tiles;
    }
    readonly Func<bool> suspended;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=65};
    volatile Snapshot snapshot;
    sealed class QueryGate {public int Pending;}
    QueryGate query=new QueryGate();
    int generation;
    IntPtr bar,list,start,lastForeground;
    int lastLookup;
    Rectangle knownBounds;
    bool paintedSnapshot;
    StartSkin.Layer layer;
    StartSkin.OwnerAnchor owner;
    bool enabled;
    public TaskbarSkin(Func<bool> paused){suspended=paused;timer.Tick+=(s,e)=>Paint();}
    public void SetEnabled(bool value){
      if(enabled==value)return;
      enabled=value;Interlocked.Increment(ref generation);snapshot=null;query=new QueryGate();
      bar=list=start=lastForeground=IntPtr.Zero;lastLookup=0;knownBounds=Rectangle.Empty;paintedSnapshot=false;
      if(enabled){timer.Start();Paint();}
      else {timer.Stop();Clear();}
    }
    public void Dispose(){SetEnabled(false);timer.Dispose();Clear();}
    void Clear(){
      paintedSnapshot=false;
      if(layer!=null){layer.Dispose();layer=null;}
      if(owner!=null){owner.Dispose();owner=null;}
    }
    void Hide(){paintedSnapshot=false;if(layer!=null)layer.Hide();}
    internal bool Shown{get{return layer!=null&&layer.Shown;}}
    internal IntPtr OverlayHandle{get{return layer==null?IntPtr.Zero:layer.Handle;}}
    internal bool Ready{get{return Shown&&paintedSnapshot;}}
    internal void Prepare(){Paint(true);}
    void Paint(bool force=false){
      if(!enabled)return;
      if(!force&&suspended!=null&&suspended())return;
      try{
        var current=FindWindow("Shell_TrayWnd",null);
        Rectangle rect;
        if(!StartSkin.TryVisibleTray(current,out rect)){Hide();return;}
        int tick=Environment.TickCount;
        if(current!=bar||unchecked(tick-lastLookup)>(list==IntPtr.Zero?360:1400)||list!=IntPtr.Zero&&!IsWindow(list)){
          IntPtr oldList=list;
          bar=current;
          list=FindChild(bar,"MSTaskListWClass");
          start=FindChild(bar,"Start");
          lastLookup=tick;
          if(oldList!=list)InvalidateSnapshot();
        }
        if(knownBounds!=rect){knownBounds=rect;InvalidateSnapshot();}
        var ready=snapshot;var gate=query;
        bool valid=ready!=null&&ready.List==list&&ready.Tray==rect&&unchecked(tick-ready.Time)<12000;
        var foreground=GetForegroundWindow();
        if(list!=IntPtr.Zero&&(!valid||lastForeground!=foreground||unchecked(tick-ready.Time)>430)&&
           Interlocked.CompareExchange(ref gate.Pending,1,0)==0){
          lastForeground=foreground;var target=list;int id=Volatile.Read(ref generation);
          ThreadPool.QueueUserWorkItem(_=>{
            try{
              NativeTile[] tiles;
              if(TryReadTiles(target,out tiles)&&id==Volatile.Read(ref generation))
                snapshot=new Snapshot{List=target,Tray=rect,Tiles=tiles,Time=Environment.TickCount};
            }finally{Interlocked.Exchange(ref gate.Pending,0);}
          });
        }
        Point cursor=Cursor.Position;
        Rectangle skip;
        if(!Bounds(start,out skip)||!rect.Contains(skip))skip=Rectangle.Empty;
        if(!skip.IsEmpty)skip.Offset(-rect.X,-rect.Y);
        var marked=new List<NativeTile>();
        int key=17;
        if(valid)
          foreach(var tile in ready.Tiles){
            if(!rect.Contains(tile.Bounds))continue;
            bool hot=tile.Bounds.Contains(cursor);
            if(!tile.Active&&!tile.Running&&!hot)continue;
            var element=tile;
            element.Bounds.Offset(-rect.X,-rect.Y);
            marked.Add(element);
            unchecked{key=key*31+element.Bounds.GetHashCode();key=key*31+(element.Active?4:0)+(element.Running?2:0)+(hot?1:0);}
          }
        if(layer==null){owner=new StartSkin.OwnerAnchor();layer=new StartSkin.Layer(owner.Handle);}
        unchecked{key=key*31+skip.GetHashCode();}
        if(!layer.Update(rect,key,g=>{
          var area=new Rectangle(Point.Empty,rect.Size);
          var saved=g.Save();
          if(!skip.IsEmpty){var inset=skip;inset.Inflate(-2,-2);g.ExcludeClip(inset);}
          foreach(var tile in marked)MaskNativeMarker(g,tile.Bounds,rect);
          TaskbarArt.PaintPanel(g,area);
          g.Restore(saved);
          foreach(var tile in marked){
            var absolute=tile.Bounds;absolute.Offset(rect.X,rect.Y);
            TaskbarArt.PaintButton(g,tile.Bounds,absolute.Contains(cursor),tile.Active,tile.Running);
          }
        },force))Hide();
        else {paintedSnapshot=valid;layer.KeepAbove(current);}
      }catch(Exception){Hide();}
    }
    void InvalidateSnapshot(){
      paintedSnapshot=false;snapshot=null;query=new QueryGate();Interlocked.Increment(ref generation);
    }
    static void MaskNativeMarker(Graphics g,Rectangle button,Rectangle bar){
      var screen=Screen.FromRectangle(bar).Bounds;
      Rectangle mask;
      if(bar.Width>=bar.Height){
        bool top=Math.Abs((long)bar.Top-screen.Top)<=Math.Abs((long)screen.Bottom-bar.Bottom);
        mask=new Rectangle(button.Left,top?button.Top:button.Bottom-3,button.Width,3);
      }else{
        bool left=Math.Abs((long)bar.Left-screen.Left)<=Math.Abs((long)screen.Right-bar.Right);
        mask=new Rectangle(left?button.Left:button.Right-3,button.Top,3,button.Height);
      }
      using(var dark=new SolidBrush(Color.FromArgb(25,17,39)))g.FillRectangle(dark,mask);
    }
    internal static NativeTile[] ReadTiles(IntPtr taskList){
      NativeTile[] tiles;
      return TryReadTiles(taskList,out tiles)?tiles:new NativeTile[0];
    }
    // Временная ошибка MSAA не стирает последний достоверный набор кнопок.
    static bool TryReadTiles(IntPtr taskList,out NativeTile[] result){
      result=null;
      if(taskList==IntPtr.Zero)return false;
      var tiles=new List<NativeTile>();
      Guid iid=new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");
      IAccessible access=null;
      try{
        if(AccessibleObjectFromWindow(taskList,unchecked((uint)-4),ref iid,out access)!=0||access==null)return false;
        int count=Math.Min(access.accChildCount,160),fail=0;
        for(int i=1;i<=count;i++)try{
          object item=i;
          if(Convert.ToInt32(access.get_accRole(item))!=43)continue;
          int state=Convert.ToInt32(access.get_accState(item));
          if((state&NotVisible)!=0)continue;
          int x,y,w,h;access.accLocation(out x,out y,out w,out h,item);
          if(w<12||h<12||w>550||h>195)continue;
          bool active=(state&FocusedSelectedOrPressed)!=0;
          tiles.Add(new NativeTile{Bounds=new Rectangle(x,y,w,h),Active=active,Running=active||(state&RunningHasPopup)!=0});
        }catch(Exception){fail++;}
        if(count>0&&tiles.Count==0&&fail>0)return false;
        result=tiles.ToArray();return true;
      }catch(Exception){return false;}
      finally{if(access!=null&&Marshal.IsComObject(access))Marshal.ReleaseComObject(access);}
    }
    internal static string Probe(){
      var native=ReadTiles(FindChild(FindWindow("Shell_TrayWnd",null),"MSTaskListWClass"));
      int running=0,active=0;
      foreach(var slot in native){if(slot.Active)active++;if(slot.Running)running++;}
      return "Native taskbar buttons="+native.Length+", running="+running+", active="+active;
    }
    static IntPtr FindChild(IntPtr parent,string cls){
      IntPtr answer=IntPtr.Zero;
      if(parent==IntPtr.Zero)return answer;
      EnumChildWindows(parent,(w,d)=>{
        var b=new StringBuilder(96);
        if(GetClassName(w,b,b.Capacity)==0||b.ToString()!=cls)return true;
        answer=w;return false;
      },IntPtr.Zero);
      return answer;
    }
    static bool Bounds(IntPtr window,out Rectangle b){
      Rect r;
      if(window==IntPtr.Zero||!GetWindowRect(window,out r)){b=Rectangle.Empty;return false;}
      b=Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
      return b.Width>0&&b.Height>0;
    }
    [StructLayout(LayoutKind.Sequential)]struct Rect{public int Left,Top,Right,Bottom;}
    delegate bool EnumChild(IntPtr w,IntPtr data);
    [DllImport("oleacc.dll")]static extern int AccessibleObjectFromWindow(IntPtr window,uint obj,ref Guid id,[MarshalAs(UnmanagedType.Interface)]out IAccessible access);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder buffer,int max);
    [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr window,EnumChild callback,IntPtr data);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect box);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  }
}
