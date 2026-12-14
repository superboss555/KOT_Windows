using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace KOT {
  // Читаем только отпускание основной кнопки в файловой области; ввод не перехватываем.
  internal sealed class ExplorerFocus:NativeWindow,IDisposable {
    const int WmInput=0xff, WmUpdate=0x128, WmQuery=0x129, HideFocus=0x10000;
    const int ListSelectedCount=0x1032,ListNextItem=0x100c,ListItemFocused=1;
    readonly bool desktopOnly;
    readonly Timer settle=new Timer{Interval=36};
    readonly Dictionary<IntPtr,uint> changed=new Dictionary<IntPtr,uint>();
    bool registered;
    Point pressed;
    IntPtr pressedTarget,pending;
    internal bool Registered {get{return registered;}}
    public ExplorerFocus(bool desktopOnly=false){
      this.desktopOnly=desktopOnly;
      settle.Tick+=(s,e)=>Commit();
    }
    public void SetEnabled(bool enable){
      if(enable==registered)return;
      if(enable){
        if(Handle==IntPtr.Zero)CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
        registered=RegisterRawInputDevices(new[]{new Device{Page=1,Usage=2,Flags=0x100,Target=Handle}},1,(uint)Marshal.SizeOf(typeof(Device)));
      }else{
        RegisterRawInputDevices(new[]{new Device{Page=1,Usage=2,Flags=1}},1,(uint)Marshal.SizeOf(typeof(Device)));
        registered=false;pressedTarget=pending=IntPtr.Zero;settle.Stop();
        foreach(var entry in changed){
          uint owner;
          GetWindowThreadProcessId(entry.Key,out owner);
          if(owner==entry.Value&&IsExplorer(owner))PostMessage(entry.Key,WmUpdate,new IntPtr(HideFocus|2),IntPtr.Zero);
        }
        changed.Clear();
      }
    }
    protected override void WndProc(ref Message message){
      if(registered&&message.Msg==WmInput){
        Packet input;
        uint bytes=(uint)Marshal.SizeOf(typeof(Packet));
        uint header=(uint)Marshal.SizeOf(typeof(Header));
        if(GetRawInputData(message.LParam,0x10000003,out input,ref bytes,header)!=uint.MaxValue&&
           input.Header.Type==0&&input.Mouse.Buttons!=0)ReadButtons(input.Mouse.Buttons);
      }
      base.WndProc(ref message);
    }
    static bool Modifier(){return GetAsyncKeyState(0x10)<0||GetAsyncKeyState(0x11)<0||GetAsyncKeyState(0x12)<0;}
    void ReadButtons(ushort flags){
      bool swap=GetSystemMetrics(23)!=0;
      if((flags&(swap?4:1))!=0){
        pressedTarget=IntPtr.Zero;pending=IntPtr.Zero;settle.Stop();
        if(GetCursorPos(out pressed)&&!Modifier())pressedTarget=FileArea(pressed);
      }
      if((flags&(swap?8:2))!=0){
        var target=pressedTarget;pressedTarget=IntPtr.Zero;
        Point release;
        if(target==IntPtr.Zero||Modifier()||!GetCursorPos(out release))return;
        var drag=SystemInformation.DragSize;
        if(!SmallClick(pressed,release,drag)||FileArea(release)!=target)return;
        pending=target;settle.Stop();settle.Start();
      }
    }
    internal static bool SmallClick(Point a,Point b,Size drag){
      return Math.Abs((long)a.X-b.X)<=Math.Max(1,drag.Width/2)&&Math.Abs((long)a.Y-b.Y)<=Math.Max(1,drag.Height/2);
    }
    void Commit(){
      settle.Stop();
      var target=pending;pending=IntPtr.Zero;
      if(!registered||target==IntPtr.Zero||Modifier())return;
      uint owner;
      GetWindowThreadProcessId(target,out owner);
      if(!IsExplorer(owner)||!IsWindow(target))return;
      if(ClassOf(target)=="SysListView32"){
        IntPtr selected;
        if(SendMessageTimeout(target,ListSelectedCount,IntPtr.Zero,IntPtr.Zero,2,35,out selected)==IntPtr.Zero||selected!=IntPtr.Zero)return;
      }
      bool changedCue=SuppressCue(target);
      if(ClassOf(target)=="SysListView32"){
        IntPtr focused;
        // An already-hidden cue can still be on screen after Explorer finishes deselecting an icon.
        // Redraw the list without erasing its background and without changing selection or focus.
        if(SendMessageTimeout(target,ListNextItem,new IntPtr(-1),new IntPtr(ListItemFocused),2,35,out focused)!=IntPtr.Zero&&focused.ToInt64()>=0)
          InvalidateRect(target,IntPtr.Zero,false);
      }
      if(changedCue){
        if(changed.Count>96){
          var stale=new List<IntPtr>();
          foreach(var item in changed)if(!IsWindow(item.Key))stale.Add(item.Key);
          foreach(var handle in stale)changed.Remove(handle);
        }
        changed[target]=owner;
      }
    }
    internal static bool SuppressCue(IntPtr target){
      IntPtr before;
      if(SendMessageTimeout(target,WmQuery,IntPtr.Zero,IntPtr.Zero,2,35,out before)==IntPtr.Zero||
         (before.ToInt64()&1)!=0)return false;
      return PostMessage(target,WmUpdate,new IntPtr(HideFocus|1),IntPtr.Zero);
    }
    IntPtr FileArea(Point cursor){
      var hit=WindowFromPoint(cursor);
      IntPtr root=GetAncestor(hit,2);
      string kind=ClassOf(root);
      bool desktop=kind=="Progman"||kind=="WorkerW";
      if(!desktop&&(desktopOnly||(kind!="CabinetWClass"&&kind!="ExploreWClass")))return IntPtr.Zero;
      IntPtr content=IntPtr.Zero;
      for(IntPtr h=hit;h!=IntPtr.Zero&&h!=root;h=GetAncestor(h,1)){
        string cls=ClassOf(h);
        if(content==IntPtr.Zero&&(cls=="SysListView32"||cls=="DirectUIHWND"))content=h;
        if(cls=="SHELLDLL_DefView"&&content!=IntPtr.Zero){
          uint owner;
          GetWindowThreadProcessId(content,out owner);
          return IsExplorer(owner)?content:IntPtr.Zero;
        }
      }
      return IntPtr.Zero;
    }
    static string ClassOf(IntPtr w){
      var buffer=new StringBuilder(128);
      return w!=IntPtr.Zero&&GetClassName(w,buffer,buffer.Capacity)!=0?buffer.ToString():"";
    }
    static bool IsExplorer(uint owner){
      if(owner==0)return false;
      uint desktop;
      GetWindowThreadProcessId(GetShellWindow(),out desktop);
      if(owner==desktop)return true;
      try{
        using(var p=Process.GetProcessById((int)owner))
          return String.Equals(p.MainModule.FileName,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),StringComparison.OrdinalIgnoreCase);
      }catch(Exception){return false;}
    }
    public void Dispose(){SetEnabled(false);settle.Dispose();if(Handle!=IntPtr.Zero)DestroyHandle();}
    [StructLayout(LayoutKind.Sequential)]struct Device{public ushort Page,Usage;public uint Flags;public IntPtr Target;}
    [StructLayout(LayoutKind.Sequential)]struct Header{public uint Type,Size;public IntPtr Device,Param;}
    [StructLayout(LayoutKind.Explicit,Size=24)]struct Mouse{[FieldOffset(4)]public ushort Buttons;}
    [StructLayout(LayoutKind.Sequential)]struct Packet{public Header Header;public Mouse Mouse;}
    [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
    [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr raw,uint cmd,out Packet data,ref uint size,uint header);
    [DllImport("user32.dll")]static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")]static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder buff,int cap);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")]static extern bool InvalidateRect(IntPtr window,IntPtr rect,bool erase);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr window,int message,IntPtr wp,IntPtr lp);
    [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr window,int message,IntPtr wp,IntPtr lp,uint flags,uint ms,out IntPtr result);
  }
}
