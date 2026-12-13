using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CodeImp.DoomBuilder.Actions;
using CodeImp.DoomBuilder.Editing;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Rendering;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	public partial class BuilderPlug
	{
		private IsoSession iso;
		private ToolStripButton isoButton;
		private MouseEventArgs physicalMove;

		public override void OnEditMouseMove(MouseEventArgs e)
		{
			physicalMove=InOrbit?e:null;
			base.OnEditMouseMove(e);
		}

		internal MouseEventArgs OrbitMouse(MouseEventArgs e)
		{
			// Synthetic moves from ClassicMode already use native renderer coordinates.
			if(!InOrbit || !ReferenceEquals(e,physicalMove)) return e;
			physicalMove=null;
			return iso.MapMove(e);
		}

		internal void RevealBuild(IEnumerable<Sector> rooms)
		{
			if(InOrbit) iso.RevealBuild(rooms);
		}

		internal bool OutsideOrbit(object item) {return InOrbit && iso.IsHidden(item);}

		internal void TrimOrbitSelection() {if(InOrbit) iso.TrimSelection();}

		public override void OnActionEnd(CodeImp.DoomBuilder.Actions.Action action)
		{
			base.OnActionEnd(action);
			if(InOrbit && (action.ShortName.StartsWith("raise") || action.ShortName.StartsWith("lower") ||
				action.ShortName=="classicedit" || action.ShortName=="pasteproperties")) iso.RequestFrame();
			if(InOrbit && action.ShortName.IndexOf("select",StringComparison.OrdinalIgnoreCase)>=0)
				iso.TrimSelection();
		}
		internal bool InOrbit {get {return iso!=null && iso.Active;}}
		private void InitOrbit()
		{
			isoButton=new ToolStripButton("ISO") {DisplayStyle=ToolStripItemDisplayStyle.Text,
				ToolTipText="Isolate and orbit selected geometry (Ctrl+Shift+I). Without a selection, drag a box."};
			isoButton.Click+=(s,e)=>{ToggleOrbit(); General.Interface.FocusDisplay();};
			General.Interface.AddButton(isoButton,ToolbarSection.Views);
		}

		[BeginAction("isolateorbit")]
		private void ToggleOrbit()
		{
			if(iso!=null)
			{
				if(General.Editing.Mode!=null && General.Editing.Mode.Attributes.Volatile)
				{
					General.Interface.DisplayStatus(StatusType.Warning,"Finish or cancel the current drawing or transform first."); return;
				}
				EndOrbit(true); return;
			}
			var mode=General.Editing.Mode as BaseClassicMode;
			if(General.Map==null || mode==null || mode.Attributes.Volatile)
			{
				General.Interface.DisplayStatus(StatusType.Warning,"Start ISO from a regular 2D editing mode."); return;
			}
			iso=new IsoSession(()=>EndOrbit(true));
			isoButton.Checked=true;
			try { iso.Begin(); }
			catch(Exception ex) { EndOrbit(true); General.Interface.DisplayStatus(StatusType.Warning,"ISO could not start. "+ex.Message); }
		}

		private void EndOrbit(bool restore)
		{
			var old=iso;
			iso=null;
			if(isoButton!=null) isoButton.Checked=false;
			if(old!=null) old.Stop(restore);
		}

		internal static readonly PixelColor BuildOutline=new PixelColor(255,202,151,255);
		internal IEnumerable<Sidedef> EditingBoundary()
		{
			var rooms=EditingRooms;
			if(rooms==null) yield break;
			foreach(var sector in rooms)
			{
				if(sector.IsDisposed || OutsideOrbit(sector)) continue;
				foreach(var side in sector.Sidedefs)
					if(side.Other==null || !rooms.Contains(side.Other.Sector)) yield return side;
			}
		}

		private void DrawBuildBoundary()
		{
			if(EditingRooms==null || General.Map==null || General.Editing.Mode.Attributes.Volatile) return;
			var r=General.Map.Renderer2D;
			if(!r.StartOverlay(false)) return;
			try
			{
				foreach(var side in EditingBoundary())
				{
					var line=side.Line;
					if(line.Length>0) r.RenderLine(line.Start.Position,line.End.Position,1.45f,BuildOutline,true);
				}
			}
			finally {r.Finish();}
		}

		public override void OnPresentDisplayBegin()
		{
			base.OnPresentDisplayBegin();
			if(!(General.Editing.Mode is BaseClassicMode)) return;
			if(iso==null) {DrawBuildBoundary();return;}
			try { iso.Render(); }
			catch(Exception ex)
			{
				EndOrbit(false);
				General.Interface.DisplayStatus(StatusType.Warning,"ISO returned to plan view. "+ex.Message);
			}
		}
	}

	// A view, not a substitute editing engine. Mouse positions are projected back into
	// the stock classic renderer's coordinate space before its normal action dispatch.
	internal sealed partial class IsoSession : IMessageFilter
	{
		private readonly Control display=General.Interface.Display;
		private readonly IRenderer2D renderer=General.Map.Renderer2D;
		private readonly IsoCamera camera=new IsoCamera();
		private readonly System.Action close;
		private readonly HashSet<int> hidden=new HashSet<int>();
		private readonly HashSet<Linedef> extra=new HashSet<Linedef>();
		private readonly HashSet<Vertex> loose=new HashSet<Vertex>();
		private readonly HashSet<Thing> objects=new HashSet<Thing>();
		private readonly Vector2D original;
		private readonly float originalScale;
		private double baseZ,lockedZ;
		private Point anchor,previous,mouse;
		private enum Gesture { None,Box,Orbit,Pan,Zoom }
		private Gesture gesture;
		private int release;
		private int ignoreUp;
		private bool dragging,stopped,rendering;
		internal bool Active { get; private set; }
		private BaseClassicMode Mode { get {return General.Editing.Mode as BaseClassicMode;} }

		internal IsoSession(System.Action finish)
		{
			close=finish;
			original=new Vector2D(renderer.OffsetX,renderer.OffsetY); originalScale=renderer.Scale;
		}

		internal void Begin()
		{
			var map=General.Map.Map;
			var sectors=new HashSet<Sector>(map.GetSelectedSectors(true));
			foreach(var t in map.GetSelectedThings(true)) objects.Add(t);
			if(sectors.Count==0)
			{
				foreach(var l in map.GetSelectedLinedefs(true)) extra.Add(l);
				foreach(var v in map.GetSelectedVertices(true))
				{
					loose.Add(v);
					if(map.SelectedLinedefsCount==0)
						foreach(var l in v.Linedefs) extra.Add(l);
				}
				foreach(var l in extra)
				{
					if(l.Front!=null) sectors.Add(l.Front.Sector);
					if(l.Back!=null) sectors.Add(l.Back.Sector);
				}
				foreach(var t in objects)
				{
					var s=map.GetSectorByCoordinates(t.Position);
					if(s!=null) sectors.Add(s);
				}
			}
			imageTimer.Tick+=(sender,args)=> { imageTimer.Stop(); loadFrames++; RequestFrame(); };
			General.Interface.OnEditFormValuesChanged+=PreviewEdit;
			Application.AddMessageFilter(this);
			if(sectors.Count+loose.Count+extra.Count+objects.Count>0) Isolate(sectors);
			else
			{
				General.Interface.DisplayStatus(StatusType.Action,"ISO: drag a box over rooms, or click inside one. Esc cancels.");
				General.Interface.RedrawDisplay();
			}
		}

		private void Isolate(HashSet<Sector> scope)
		{
			hidden.Clear();
			foreach(var s in General.Map.Map.Sectors) if(!scope.Contains(s)) hidden.Add(s.FixedIndex);
			baseZ=scope.Count==0?0:scope.Min(s=>s.FloorHeight);
			Active=true; camera.Orient(45,35.26438968);
			Frame();
			General.Interface.DisplayStatus(StatusType.Action,"ISO   Middle drag orbits   ·   Shift + middle pans   ·   Scroll zooms   ·   Ctrl+Shift+I returns");
		}

		internal void RevealBuild(IEnumerable<Sector> rooms)
		{
			if(CellsActive) StopCells();
			bool changed=false;
			foreach(var s in rooms) changed|=hidden.Remove(s.FixedIndex);
			if(changed) Frame();
		}

		private void Frame()
		{
			var sectors=General.Map.Map.Sectors.Where(Visible).ToList();
			var points=sectors.SelectMany(s=>s.Sidedefs).SelectMany(sd=>new[]{sd.Line.Start.Position,sd.Line.End.Position})
				.Concat(extra.Where(l=>!l.IsDisposed).SelectMany(l=>new[]{l.Start.Position,l.End.Position}))
				.Concat(loose.Where(v=>!v.IsDisposed).Select(v=>v.Position))
				.Concat(objects.Where(t=>!t.IsDisposed).Select(t=>(Vector2D)t.Position)).ToList();
			if(points.Count==0) {close();return;}
			camera.X=(points.Min(p=>p.x)+points.Max(p=>p.x))*0.5;
			camera.Y=(points.Min(p=>p.y)+points.Max(p=>p.y))*0.5;
			double top=sectors.Count==0?baseZ:sectors.Max(s=>s.CeilHeight);
			camera.Z=(top+baseZ)/2;
			camera.Width=display.ClientSize.Width; camera.Height=display.ClientSize.Height;
			double span=Math.Max(96,points.Max(p=>(p-new Vector2D(camera.X,camera.Y)).GetLength())*2);
			camera.Zoom=Math.Max(0.002,Math.Min(8,Math.Min((camera.Width-100)/span,(camera.Height-110)/(span+Math.Abs(top-baseZ)))));
			Sync();
		}

		private void Sync()
		{
			if(stopped || Mode==null) return;
			Mode.CenterOnCoordinates(new Vector2D(camera.X,camera.Y),(float)camera.Zoom);
			UpdateCursor();
		}

		internal void Stop(bool restore)
		{
			stopped=true; StopCells();
			Application.RemoveMessageFilter(this);
			General.Interface.OnEditFormValuesChanged-=PreviewEdit;
			imageTimer.Dispose();
			if(gesture!=Gesture.None && !display.IsDisposed) display.Capture=false;
			foreach(var label in labels) label.Dispose();
			if(restore && Mode!=null && General.Map!=null)
			{
				if(renderer.StartOverlay(true)) renderer.Finish();
				Mode.CenterOnCoordinates(original,originalScale);
				var p=display.PointToClient(Cursor.Position);
				if(display.ClientRectangle.Contains(p)) Mode.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,p.X,p.Y,0));
				General.Interface.DisplayReady();
			}
		}

		private bool Visible(Sector s) { return s!=null && !s.IsDisposed && !hidden.Contains(s.FixedIndex); }
		private bool Visible(Linedef l) { return !l.IsDisposed && (extra.Contains(l) || (l.Front!=null && Visible(l.Front.Sector)) || (l.Back!=null && Visible(l.Back.Sector))); }

		private void BoxSelect(Point start,Point end)
		{
			var a=renderer.DisplayToMap(new Vector2D(start.X,start.Y));
			var b=renderer.DisplayToMap(new Vector2D(end.X,end.Y));
			var set=new HashSet<Sector>();
			if(Math.Abs(start.X-end.X)+Math.Abs(start.Y-end.Y)<6)
			{
				var s=General.Map.Map.GetSectorByCoordinates(b);
				if(s!=null) set.Add(s);
			}
			else
			{
				double x=Math.Min(a.x,b.x),y=Math.Min(a.y,b.y),r=Math.Max(a.x,b.x),t=Math.Max(a.y,b.y);
				var area=new ExtrusionBox(x,y,Math.Max(x+0.001,r),y,0,Math.Max(0.001,t-y));
				foreach(var s in General.Map.Map.Sectors)
					if(s.Intersect((a+b)*0.5) || s.Sidedefs.Any(sd=>{
						var p=sd.Line.Start.Position; var q=sd.Line.End.Position;
						return area.Blocked(p.x,p.y,q.x,q.y,false,false);
					})) set.Add(s);
			}
			if(set.Count==0) {General.Interface.DisplayStatus(StatusType.Warning,"No room in that area. Drag again or press Esc."); General.Interface.RedrawDisplay();}
			else Isolate(set);
		}

		private Point NativePoint(Point p,out double height,out bool hit)
		{
			var pos=Pick(p,out height,out hit);
			var screen=renderer.MapToDisplay(pos);
			return new Point((int)Math.Round(screen.x),(int)Math.Round(screen.y));
		}

		internal MouseEventArgs MapMove(MouseEventArgs e)
		{
			double z; bool hit;
			var native=NativePoint(e.Location,out z,out hit);
			return new MouseEventArgs(e.Button,e.Clicks,native.X,native.Y,e.Delta);
		}

		internal void TrimSelection()
		{
			if(Mode==null || Mode.Attributes.Volatile || General.Map==null || rendering) return;
			var map=General.Map.Map;
			bool refresh=false;
			if(Mode is SectorsMode)
				foreach(var s in map.GetSelectedSectors(true)) if(!Visible(s)) {s.Selected=false;refresh=true;}
			if(Mode is VerticesMode)
				foreach(var v in map.GetSelectedVertices(true)) if(!loose.Contains(v) && !v.Linedefs.Any(Visible)) {v.Selected=false;refresh=true;}
			if(Mode is LinedefsMode)
				foreach(var l in map.GetSelectedLinedefs(true)) if(!Visible(l)) {l.Selected=false;refresh=true;}
			if(Mode is ThingsMode)
				foreach(var t in map.GetSelectedThings(true)) if(!shownThings.Contains(t)) {t.Selected=false;refresh=true;}
			if(refresh) General.Interface.RedrawDisplay();
		}

		private readonly Timer imageTimer=new Timer { Interval=100 };
		private int loadFrames;
		private void PreviewEdit(object sender,EventArgs args) { RequestFrame(); }
		private bool framePending;
		internal void RequestFrame()
		{
			if(framePending || stopped || !display.IsHandleCreated || display.IsDisposed) return;
			framePending=true;
			display.BeginInvoke(new MethodInvoker(delegate {
				framePending=false;
				if(!stopped && !display.IsDisposed && Active && Mode!=null && General.Map!=null && !rendering)
					renderer.Present();
			}));
		}

		private void UpdateCursor()
		{
			if(Mode==null || stopped || !Active || dragging) return;
			var p=display.PointToClient(Cursor.Position);
			if(!display.ClientRectangle.Contains(p)) return;
			double h; bool hit; var native=NativePoint(p,out h,out hit);
			Mode.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,native.X,native.Y,0));
		}

		private void StartGesture(Gesture g,Point p,int up)
		{
			anchor=previous=p; gesture=g; release=up; display.Capture=true;
		}

		private void MoveGesture(Point p)
		{
			int dx=p.X-previous.X,dy=p.Y-previous.Y;
			previous=p;
			switch(gesture)
			{
				case Gesture.Orbit: camera.Orient(camera.Yaw+dx*0.45,camera.Tilt+dy*0.32); break;
				case Gesture.Pan: camera.Pan(dx,dy); break;
				case Gesture.Zoom: camera.Magnify(camera.Width/2,camera.Height/2,camera.Z,Math.Exp(-dy*0.012)); break;
			}
			renderer.Present();
		}

		internal bool IsHidden(object h)
		{
			if(h is Sector) return !Visible((Sector)h);
			if(h is Linedef) return !Visible((Linedef)h);
			if(h is Vertex) return !loose.Contains((Vertex)h) && !((Vertex)h).Linedefs.Any(Visible);
			if(h is Thing) return !shownThings.Contains((Thing)h);
			return false;
		}

		public bool PreFilterMessage(ref Message m)
		{
			if(stopped || display.IsDisposed || !display.IsHandleCreated || Mode==null) return false;
			const int Move=0x200,Left=0x201,LeftUp=0x202,Right=0x204,RightUp=0x205,Middle=0x207,MiddleUp=0x208,Wheel=0x20A;
			int msg=m.Msg;
			if(cellMode && !(Mode is SectorsMode)) StopCells();
			if(msg==0x100 && CellsActive && display.FindForm()==Form.ActiveForm && display.ContainsFocus &&
				CellKey((Keys)m.WParam.ToInt32())) return true;
			if(m.HWnd!=display.Handle && !(msg==Wheel && display.ContainsFocus)) return false;
			if((msg==0x100 || msg==0x104) && Active && !dragging && Control.ModifierKeys==Keys.Alt)
			{
				var key=(Keys)m.WParam.ToInt32();
				if(key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down)
				{
					camera.Orient(camera.Yaw+(key==Keys.Left?-15:key==Keys.Right?15:0),camera.Tilt+(key==Keys.Up?5:key==Keys.Down?-5:0));
					Sync(); return true;
				}
			}
			if(msg==0x100 && (Keys)m.WParam.ToInt32()==Keys.Escape && !Mode.Attributes.Volatile && !dragging)
			{
				close(); return true;
			}
			if(msg==ignoreUp && ignoreUp!=0) {ignoreUp=0;return true;}
			if(msg==0x215) {gesture=Gesture.None; dragging=false; painting=false;return false;}
			if(msg<Move || msg>Wheel) return false;
			long bits=m.LParam.ToInt64();
			var p=new Point((short)bits,(short)(bits>>16));
			if(msg==Wheel) p=display.PointToClient(p);
			mouse=p;
			if(gesture!=Gesture.None)
			{
				if(msg==Move) MoveGesture(p);
				if(msg==release)
				{
					var last=gesture; gesture=Gesture.None; display.Capture=false;
					if(last==Gesture.Box) BoxSelect(anchor,p); else Sync();
				}
				return true;
			}
			if(!Active)
			{
				if(msg==Left) {StartGesture(Gesture.Box,p,LeftUp);return true;}
				if(msg==Right) {close();return true;}
				return false;
			}
			if(msg==Wheel)
			{
				if(CellsActive && display.ClientRectangle.Contains(p) && CellMouse(msg,p,m.WParam.ToInt64())) return true;
				if(Control.ModifierKeys!=Keys.None || dragging || !display.ClientRectangle.Contains(p)) return false;
				double z; bool picked; Pick(p,out z,out picked);
				camera.Magnify(p.X,p.Y,z,Math.Pow(1.2,(short)(m.WParam.ToInt64()>>16)/120.0));
				Sync(); return true;
			}
			if(!dragging && !painting && msg==Middle)
			{
				StartGesture((Control.ModifierKeys&Keys.Shift)!=0?Gesture.Pan:Gesture.Orbit,p,MiddleUp);return true;
			}
			if(!dragging && !painting && msg==Left && p.X>camera.Width-78 && p.Y>=54 && p.Y<294)
			{
				int row=(p.Y-54)/40;
				if(row==5) {ignoreUp=LeftUp; ToggleCells();} else if(row==4) { ignoreUp=LeftUp; roofs=!roofs; Sync(); } else if(row==3) { ignoreUp=LeftUp; camera.Orient(45,35.26438968); Frame(); }
				else StartGesture(row==0?Gesture.Pan:row==1?Gesture.Zoom:Gesture.Orbit,p,LeftUp);
				return true;
			}
			if(CellsActive && CellMouse(msg,p,m.WParam.ToInt64())) return true;
			if(msg==Move)
			{
				if((m.WParam.ToInt64()&3)==0) dragging=false;
				return false;
			}
			double height; bool hit;
			Pick(p,out height,out hit);
			if(msg==Right && Control.ModifierKeys==Keys.Alt && !dragging && !Mode.Attributes.Volatile && target.HasValue)
			{
				var face=target.Value;
				display.BeginInvoke(new MethodInvoker(delegate { PaintFace(face); }));
				return true;
			}
			if(msg==Right && !hit && !Mode.Attributes.Volatile && !dragging && Control.ModifierKeys==Keys.None)
			{
				StartGesture(Gesture.Pan,p,RightUp);return true;
			}
			if(msg==Left || msg==Right)
			{
				if(!dragging)
				{
					UpdateCursor();
					if(IsHidden(Mode.HighlightedObject)) { ignoreUp=msg==Left?LeftUp:RightUp; General.Interface.DisplayStatus(StatusType.Warning,"Outside the isolated selection.");return true; }
					lockedZ=height; dragging=true;
				}
			}
			if(msg==LeftUp || msg==RightUp) dragging=false;

			return false;
		}
	}
}
