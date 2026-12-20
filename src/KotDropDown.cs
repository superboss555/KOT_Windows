using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KOT {
  // Keep the native drop-down semantics and accessibility; replace only the paint.
  internal sealed class KotDropDown:ComboBox {
    static readonly Color Field=Color.FromArgb(26,20,45), Edge=Color.FromArgb(81,60,126),
      Divider=Color.FromArgb(53,41,83), ArrowWell=Color.FromArgb(36,27,63),
      Row=Color.FromArgb(27,21,45), Alternate=Color.FromArgb(31,24,51), Chosen=Color.FromArgb(55,39,80);
    readonly string placeholder;
    readonly ListFrame frame;
    bool hover,open;

    internal KotDropDown(string name,string label,string placeholder){
      Name=name;AccessibleName=label;this.placeholder=placeholder;frame=new ListFrame(this);
      DropDownStyle=ComboBoxStyle.DropDownList;DrawMode=DrawMode.OwnerDrawFixed;
      FlatStyle=FlatStyle.Flat;BackColor=Field;ForeColor=MainForm.Ink;
      MaxDropDownItems=12;IntegralHeight=true;
      SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
    }
    static int Px(Graphics g,int units){return Math.Max(1,(int)Math.Round(units*g.DpiX/96.0));}
    static readonly TextFormatFlags TextFlags=TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
    internal Func<object,Image> Thumbnail;
    internal Func<int,string> GroupHeading;
    internal Func<object,Image> ScrollThumbnail;
    internal static double ScrollPosition(double from,double to,double progress){
      double remaining=1-Math.Max(0,Math.Min(1,progress));
      return to+(from-to)*remaining*remaining*remaining;
    }
    protected override void OnMeasureItem(MeasureItemEventArgs e){
      base.OnMeasureItem(e);
      if(Thumbnail!=null)e.ItemHeight=Px(e.Graphics,68);
      if(GroupHeading!=null&&GroupHeading(e.Index)!=null)e.ItemHeight+=Px(e.Graphics,34);
    }
    protected override void OnDrawItem(DrawItemEventArgs e){
      int index=e.Index;
      if(e.Bounds.Width<4||e.Bounds.Height<3)return;
      bool face=(e.State&DrawItemState.ComboBoxEdit)!=0;
      if(face)return;
      PaintRow(e.Graphics,e.Font,index,e.Bounds,(e.State&DrawItemState.Selected)!=0);
    }
    void PaintRow(Graphics g,Font font,int index,Rectangle area,bool highlighted){
      string heading=GroupHeading==null?null:GroupHeading(index);
      if(heading!=null){
        var band=new Rectangle(area.X,area.Y,area.Width,Px(g,34));
        int gap=Px(g,5);
        using(var fill=new SolidBrush(UiPalette.Map(ArrowWell)))g.FillRectangle(fill,band);
        var label=new Rectangle(band.X,band.Y+gap,band.Width,band.Height-2*gap);
        using(var fill=new SolidBrush(UiPalette.Map(MainForm.Acid)))g.FillRectangle(fill,label);
        using(var bold=new Font(font,FontStyle.Bold))
          DrawText(g,heading,bold,label,UiPalette.Map(Field));
        area.Y+=band.Height;area.Height-=band.Height;
      }
      using(var fill=new SolidBrush(highlighted?UiPalette.Map(Chosen):(index%2==0?UiPalette.Map(Row):UiPalette.Map(Alternate))))
        g.FillRectangle(fill,area);
      if(highlighted)using(var marker=new SolidBrush(UiPalette.Map(MainForm.Acid)))
        g.FillRectangle(marker,area.X,area.Y,Px(g,3),area.Height);
      if(index<0||index>=Items.Count)return;
      if(Thumbnail!=null){
        var thumb=(ScrollThumbnail??Thumbnail)(Items[index]);
        int pad=Px(g,5),h=Math.Max(1,area.Height-2*pad),w=thumb==null?h*16/9:h*thumb.Width/thumb.Height;
        if(thumb!=null)g.DrawImage(thumb,area.X+2*pad,area.Y+pad,w,h);
        area.X+=w+2*pad;area.Width-=w+2*pad;
      }
      DrawText(g,GetItemText(Items[index]),font,area,UiPalette.Map(MainForm.Ink));
    }
    static void DrawText(Graphics g,string text,Font font,Rectangle area,Color color){
      int pad=Px(g,10),left=pad;
      if(text.StartsWith("(UTC",StringComparison.OrdinalIgnoreCase)){
        int paren=text.IndexOf(')');
        if(paren>=0){
          string offset=text.Substring(1,paren-1);
          int tagWidth=Px(g,84);
          if(area.Width>=tagWidth+Px(g,60)){
            var tag=new Rectangle(area.X+pad,area.Y,tagWidth,area.Height);
            TextRenderer.DrawText(g,offset,font,tag,UiPalette.Map(KotGeometry.Cyan),TextFlags);
            left+=tagWidth+Px(g,8);text=text.Substring(paren+1).TrimStart();
          }
        }
      }
      var rest=new Rectangle(area.X+left,area.Y,Math.Max(1,area.Width-left-Px(g,6)),area.Height);
      TextRenderer.DrawText(g,text,font,rest,color,TextFlags);
    }
    void PaintField(Graphics g){
      int w=ClientSize.Width,h=ClientSize.Height;
      if(w<10||h<8)return;
      bool active=Enabled&&(open||Focused);
      int arrowWidth=Math.Min(w/3,Px(g,34)),sep=w-arrowWidth;
      int center=sep+arrowWidth/2,middle=h/2,arm=Px(g,4);
      var shape=KotGeometry.CutCorners(0,0,w,h,Px(g,7));
      KotGeometry.PaintSurround(this,g,InvokePaintBackground);
      using(var fill=new SolidBrush(UiPalette.Map(Field)))g.FillPolygon(fill,shape);
      var save=g.Save();
      using(var clip=new GraphicsPath()){
        clip.AddPolygon(shape);g.SetClip(clip,CombineMode.Intersect);
        using(var shade=new SolidBrush(UiPalette.Map(ArrowWell)))g.FillRectangle(shade,sep,0,arrowWidth,h);
      }
      g.Restore(save);
      using(var rule=new Pen(UiPalette.Map(Divider)))g.DrawLine(rule,sep,2,sep,h-3);
      Color accent=active||hover?UiPalette.Map(MainForm.Acid):UiPalette.Map(Edge);
      using(var border=new Pen(accent,KotGeometry.Stroke(g)))g.DrawPolygon(border,shape);
      using(var arrow=new Pen(active||hover?UiPalette.Map(MainForm.Acid):UiPalette.Map(MainForm.Muted),Px(g,2))){
        int dir=open?-1:1;
        g.DrawLines(arrow,new[]{new Point(center-arm,middle-dir*arm/2),new Point(center,middle+dir*arm/2),
          new Point(center+arm,middle-dir*arm/2)});
      }
      string label=SelectedIndex>=0?GetItemText(SelectedItem):placeholder;
      var preset=SelectedItem as ScenePreset;
      if(preset!=null&&preset.BuiltIn&&w<Px(g,320))
        label="Базовый · "+Looks.Names[(int)preset.Picture];
      DrawText(g,label,Font,new Rectangle(0,0,sep,h),
        SelectedIndex>=0&&Enabled?UiPalette.Map(MainForm.Ink):UiPalette.Map(MainForm.Muted));
    }
    internal void RefreshThumbnails(){frame.RefreshContent();}
    void AttachList(){
      if(!IsHandleCreated)return;
      var info=new ComboInfo{Size=Marshal.SizeOf(typeof(ComboInfo))};
      if(GetComboBoxInfo(Handle,ref info)&&info.List!=IntPtr.Zero)frame.Attach(info.List);
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);AttachList();}
    protected override void OnDropDown(EventArgs e){
      open=true;AttachList();Invalidate();base.OnDropDown(e);
    }
    protected override void OnDropDownClosed(EventArgs e){
      open=false;frame.ResetScroll();Invalidate();base.OnDropDownClosed(e);
    }
    protected override void OnSelectedIndexChanged(EventArgs e){Invalidate();base.OnSelectedIndexChanged(e);}
    protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    protected override void OnHandleDestroyed(EventArgs e){frame.Detach();base.OnHandleDestroyed(e);}
    protected override void Dispose(bool disposing){try{base.Dispose(disposing);}finally{if(disposing)frame.Dispose();}}
    // Let WinForms paint the face into its buffer, not over an already visible native frame.
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){PaintField(e.Graphics);}
    protected override void WndProc(ref Message m){
      const int Erase=0x0014,Print=0x0317,PrintClient=0x0318;
      // Mouse, keyboard and CB_SHOWDROPDOWN can enter the native show path.
      if(m.Msg==0x0201||m.Msg==0x0100||m.Msg==0x0104||m.Msg==0x014f)AttachList();
      if(m.Msg==0x020a&&open&&frame.Handle!=IntPtr.Zero){
        frame.Wheel(unchecked((short)(m.WParam.ToInt64()>>16)));
        m.Result=IntPtr.Zero;return;
      }
      if(m.Msg==Erase){m.Result=(IntPtr)1;return;}
      if((m.Msg==Print||m.Msg==PrintClient)&&m.WParam!=IntPtr.Zero){
        using(var g=Graphics.FromHdc(m.WParam))PaintField(g);
        m.Result=IntPtr.Zero;return;
      }
      base.WndProc(ref m);
    }

    sealed class ListFrame:NativeWindow {
      readonly KotDropDown owner;
      readonly Timer motion=new Timer{Interval=15};
      readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch();
      double origin,position;
      int destination;
      int[] offsets;
      internal ListFrame(KotDropDown owner){this.owner=owner;motion.Tick+=(s,e)=>Advance();}
      internal void Dispose(){Detach();motion.Dispose();}
      internal void RefreshContent(){
        if(Handle!=IntPtr.Zero&&IsWindowVisible(Handle))RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x0001);
      }
      internal void Attach(IntPtr list){if(Handle==list)return;Detach();AssignHandle(list);}
      int wheelRemainder,thumbAnchor,firstRow;
      bool dragging,barPress;
      internal void ResetScroll(){if(motion.Enabled)motion.Stop();wheelRemainder=0;dragging=barPress=false;}
      internal void Detach(){ResetScroll();if(Handle!=IntPtr.Zero)ReleaseHandle();}

      int Top{get{return (int)SendMessage(Handle,0x018e,IntPtr.Zero,IntPtr.Zero);}}
      void SetTop(int n){
        var range=new RangeInfo{Size=Marshal.SizeOf(typeof(RangeInfo)),Mask=3};
        if(!GetScrollInfo(Handle,1,ref range))return;
        int target=Math.Max(range.Min,Math.Min(n,range.Max-Math.Max(0,(int)range.Page-1)));
        if(target==Top)return;
        SendMessage(Handle,0x000b,IntPtr.Zero,IntPtr.Zero);
        try{SendMessage(Handle,0x0197,(IntPtr)target,IntPtr.Zero);}
        finally{SendMessage(Handle,0x000b,(IntPtr)1,IntPtr.Zero);}
        // Repaint rows without an intermediate erase or a native scrollbar frame.
        RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x0821);
      }
      internal void Wheel(int delta){
        wheelRemainder+=delta;
        int steps=wheelRemainder/120;wheelRemainder%=120;
        if(steps==0)return;
        int lines=SystemInformation.MouseWheelScrollLines;
        if(lines<0){
          var range=new RangeInfo{Size=Marshal.SizeOf(typeof(RangeInfo)),Mask=2};
          lines=GetScrollInfo(Handle,1,ref range)?Math.Max(1,(int)range.Page-1):1;
        }
        if(lines<=0)return;
        if(owner.ScrollThumbnail==null){SetTop(Top-steps*lines);return;}
        var bounds=new RangeInfo{Size=Marshal.SizeOf(typeof(RangeInfo)),Mask=3};
        if(!GetScrollInfo(Handle,1,ref bounds))return;
        bool active=motion.Enabled;
        int current=active?destination:Top;
        int next=Math.Max(bounds.Min,Math.Min(current-steps*lines,bounds.Max-Math.Max(0,(int)bounds.Page-1)));
        if(next==current)return;
        if(!active){
          offsets=new int[owner.Items.Count+1];
          for(int i=0;i<owner.Items.Count;i++)
            offsets[i+1]=offsets[i]+owner.GetItemHeight(i);
          position=offsets[current];
        }
        origin=position;destination=next;elapsed.Restart();motion.Start();
      }
      void Advance(){
        if(Handle==IntPtr.Zero||!IsWindowVisible(Handle)){motion.Stop();return;}
        double progress=elapsed.Elapsed.TotalMilliseconds/150;
        if(progress>=1){FinishMotion();return;}
        position=ScrollPosition(origin,offsets[destination],progress);
        RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x0101);
      }
      void FinishMotion(){
        if(!motion.Enabled)return;
        motion.Stop();SetTop(destination);
        RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x0101);
      }
      int RowAt(int offset){
        int match=Array.BinarySearch(offsets,offset);
        return match>=0?match:~match-1;
      }
      void PaintMotion(){
        Rect box;
        if(!GetClientRect(Handle,out box)||box.Right<1||box.Bottom<1)return;
        int offset=(int)Math.Round(position),first=RowAt(offset);
        using(var g=Graphics.FromHwnd(Handle))
        using(var buffer=BufferedGraphicsManager.Current.Allocate(g,new Rectangle(0,0,box.Right,box.Bottom))){
          var view=buffer.Graphics;
          view.Clear(UiPalette.Map(Row));
          for(int i=first;i<owner.Items.Count&&offsets[i]-offset<box.Bottom;i++)
            owner.PaintRow(view,owner.Font,i,new Rectangle(0,offsets[i]-offset,box.Right,offsets[i+1]-offsets[i]),
              i==owner.SelectedIndex);
          buffer.Render(g);
        }
      }
      protected override void WndProc(ref Message m){
        int message=m.Msg;
        if(motion.Enabled){
          if(message==0x000f){PaintMotion();ValidateRect(Handle,IntPtr.Zero);m.Result=IntPtr.Zero;return;}
          if(message==0x0200){m.Result=IntPtr.Zero;return;}
          if(message==0x0201){
            int y=unchecked((short)(m.LParam.ToInt64()>>16)),row=RowAt((int)Math.Round(position)+y);
            if(y>=0&&row>=0&&row<owner.Items.Count){
              FinishMotion();owner.SelectedIndex=row;owner.DroppedDown=false;m.Result=IntPtr.Zero;return;
            }
          }
          if(message==0x0100||message==0x0115||message==0x00a1)FinishMotion();
        }
        // Windows snapshots the popup before showing it, including any partial last row.
        if((message==0x0317||message==0x0318)&&m.WParam!=IntPtr.Zero){
          Rect bounds,client;
          if(GetWindowRect(Handle,out bounds)&&GetClientRect(Handle,out client)){
            bool frame=message==0x0317&&(m.LParam.ToInt64()&2)!=0;
            using(var g=Graphics.FromHdc(m.WParam)){
              if(message==0x0318||(m.LParam.ToInt64()&4)!=0){
                int inset=frame?Math.Max(0,(bounds.Bottom-bounds.Top-client.Bottom)/2):0;
                using(var fill=new SolidBrush(UiPalette.Map(Row)))
                  g.FillRectangle(fill,0,0,frame?bounds.Right-bounds.Left:client.Right,client.Bottom+2*inset);
                int y=inset;
                for(int i=Math.Max(0,Top);i<owner.Items.Count&&y<client.Bottom+inset;i++){
                  int height=owner.GetItemHeight(i);
                  owner.PaintRow(g,owner.Font,i,new Rectangle(inset,y,client.Right,height),i==owner.SelectedIndex);
                  y+=height;
                }
              }
              if(frame)PaintFrame(g,bounds);
            }
            m.Result=IntPtr.Zero;return;
          }
        }
        if(message==0x0085||message==0x0086){
          RepaintFrame();m.Result=message==0x0086?(IntPtr)1:IntPtr.Zero;return;
        }
        if(message==0x0014&&m.WParam!=IntPtr.Zero){
          using(var g=Graphics.FromHdc(m.WParam))
          using(var fill=new SolidBrush(UiPalette.Map(Row)))g.FillRectangle(fill,g.VisibleClipBounds);
          m.Result=(IntPtr)1;return;
        }
        if(message==0x0115){
          int command=(int)(m.WParam.ToInt64()&0xffff);
          var range=new RangeInfo{Size=Marshal.SizeOf(typeof(RangeInfo)),Mask=3};
          if(GetScrollInfo(Handle,1,ref range)){
            int page=Math.Max(1,(int)range.Page-1),top=Top;
            if(command==0)SetTop(top-1);
            else if(command==1)SetTop(top+1);
            else if(command==2)SetTop(top-page);
            else if(command==3)SetTop(top+page);
            else if(command==4||command==5)SetTop((int)((m.WParam.ToInt64()>>16)&0xffff));
            else if(command==6)SetTop(range.Min);
            else if(command==7)SetTop(range.Max);
          }
          m.Result=IntPtr.Zero;return;
        }
        if(message==0x020a){Wheel(unchecked((short)(m.WParam.ToInt64()>>16)));m.Result=IntPtr.Zero;return;}
        if(message==0x00a1||message==0x0201||message==0x00a0||message==0x0200||
           message==0x00a2||message==0x0202){
          var info=new ScrollInfo{Size=Marshal.SizeOf(typeof(ScrollInfo))};
          int y=Cursor.Position.Y;
          bool down=message==0x00a1||message==0x0201,up=message==0x00a2||message==0x0202;
          bool over=GetScrollBarInfo(Handle,-5,ref info)&&(info.State0&0x18000)==0&&
            Cursor.Position.X>=info.Bounds.Left&&Cursor.Position.X<info.Bounds.Right&&y>=info.Bounds.Top&&y<info.Bounds.Bottom;
          if(dragging&&!up&&!down){
            var range=new RangeInfo{Size=Marshal.SizeOf(typeof(RangeInfo)),Mask=3};
            int span=info.Bounds.Bottom-info.Bounds.Top-2*info.Line-(info.ThumbBottom-info.ThumbTop);
            if(span>0&&GetScrollInfo(Handle,1,ref range)){
              int rows=Math.Max(0,range.Max-range.Min-Math.Max(0,(int)range.Page-1));
              SetTop(firstRow+(int)Math.Round((y-thumbAnchor)*(double)rows/span));
            }
            m.Result=IntPtr.Zero;return;
          }
          if(up&&barPress){dragging=barPress=false;RepaintFrame();m.Result=IntPtr.Zero;return;}
          if(over){
            if(down){
              barPress=true;
              int relative=y-info.Bounds.Top;
              if(relative>=info.ThumbTop&&relative<info.ThumbBottom){dragging=true;thumbAnchor=y;firstRow=Top;}
              else{
                var range=new RangeInfo{Size=Marshal.SizeOf(typeof(RangeInfo)),Mask=2};
                int page=GetScrollInfo(Handle,1,ref range)?Math.Max(1,(int)range.Page-1):1;
                int step=relative<info.Line?-1:y>=info.Bounds.Bottom-info.Line?1:relative<info.ThumbTop?-page:page;
                SetTop(Top+step);
              }
            }
            RepaintFrame();m.Result=IntPtr.Zero;return;
          }
        }
        base.WndProc(ref m);
        if(message==0x0086||message==0x000f||message==0x0115||message==0x0100||message==0x0197)RepaintFrame();
      }

      void RepaintFrame(){
        if(Handle==IntPtr.Zero||!IsWindowVisible(Handle))return;
        Rect bounds;
        if(!GetWindowRect(Handle,out bounds))return;
        var dc=GetWindowDC(Handle);
        if(dc==IntPtr.Zero)return;
        try{
          using(var g=Graphics.FromHdc(dc))PaintFrame(g,bounds);
        }finally{ReleaseDC(Handle,dc);}
      }
      void PaintFrame(Graphics g,Rect bounds){
        using(var pen=new Pen(UiPalette.Map(Edge)))
          g.DrawRectangle(pen,0,0,Math.Max(0,bounds.Right-bounds.Left-1),Math.Max(0,bounds.Bottom-bounds.Top-1));
        PaintScroll(g,bounds);
      }
      void PaintScroll(Graphics g,Rect window){
        var info=new ScrollInfo{Size=Marshal.SizeOf(typeof(ScrollInfo))};
        if(!GetScrollBarInfo(Handle,-5,ref info)||(info.State0&0x18000)!=0)return;
        int x=info.Bounds.Left-window.Left,y=info.Bounds.Top-window.Top;
        int w=info.Bounds.Right-info.Bounds.Left,h=info.Bounds.Bottom-info.Bounds.Top;
        if(x<1||y<0||w<6||h<10||x+w>window.Right-window.Left||y+h>window.Bottom-window.Top)return;
        int line=Math.Max(0,Math.Min(info.Line,h/2));
        using(var track=new SolidBrush(UiPalette.Map(Color.FromArgb(20,15,35))))g.FillRectangle(track,x,y,w,h);
        using(var well=new SolidBrush(UiPalette.Map(ArrowWell))){
          g.FillRectangle(well,x,y,w,line);g.FillRectangle(well,x,y+h-line,w,line);
        }
        var thumb=Rectangle.Intersect(new Rectangle(x+3,y+info.ThumbTop,Math.Max(1,w-6),Math.Max(0,info.ThumbBottom-info.ThumbTop)),
          new Rectangle(x,y+line,w,Math.Max(0,h-2*line)));
        if(!thumb.IsEmpty)using(var grip=new SolidBrush(UiPalette.Map(Color.FromArgb(110,79,164))))g.FillRectangle(grip,thumb);
        if(line<6)return;
        int cx=x+w/2,cy=y+line/2,cy2=y+h-line/2,arm=Math.Max(2,Math.Min(w,line)/5);
        using(var arrow=new Pen(UiPalette.Map(MainForm.Muted))){
          g.DrawLines(arrow,new[]{new Point(cx-arm,cy+1),new Point(cx,cy-2),new Point(cx+arm,cy+1)});
          g.DrawLines(arrow,new[]{new Point(cx-arm,cy2-1),new Point(cx,cy2+2),new Point(cx+arm,cy2-1)});
        }
      }
    }
    [StructLayout(LayoutKind.Sequential)]struct Rect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct ComboInfo {public int Size;public Rect Item,Button;public int ButtonState;public IntPtr Combo,Edit,List;}
    [StructLayout(LayoutKind.Sequential)]struct ScrollInfo {
      public int Size;public Rect Bounds;public int Line,ThumbTop,ThumbBottom,Reserved;
      public uint State0,State1,State2,State3,State4,State5;
    }
    [StructLayout(LayoutKind.Sequential)]struct RangeInfo {
      public int Size,Mask,Min,Max;public uint Page;public int Position,TrackPosition;
    }
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern bool GetScrollInfo(IntPtr h,int bar,ref RangeInfo info);
    [DllImport("user32.dll")]static extern bool RedrawWindow(IntPtr h,IntPtr rect,IntPtr region,uint flags);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool GetScrollBarInfo(IntPtr window,int objectId,ref ScrollInfo info);
    [DllImport("user32.dll")]static extern bool GetComboBoxInfo(IntPtr window,ref ComboInfo info);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")]static extern bool ValidateRect(IntPtr window,IntPtr rect);
    [DllImport("user32.dll")]static extern IntPtr GetWindowDC(IntPtr window);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr window,IntPtr dc);
  }
}
