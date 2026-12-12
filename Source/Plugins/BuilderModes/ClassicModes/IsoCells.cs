using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	// Coordinates are grid indices. Coalesce adjacent cells only within the same room.
	internal static class CellPlan
	{
		public static int Index(double coordinate,double origin,double step)
		{
			return (int)Math.Floor((coordinate-origin)/step);
		}

		internal static IEnumerable<Rectangle> Pack(IEnumerable<Point> points)
		{
			var left=new HashSet<Point>(points);
			foreach(var p in left.OrderBy(q=>q.Y).ThenBy(q=>q.X).ToArray())
			{
				if(!left.Contains(p)) continue;
				int w=1,h=1;
				while(left.Contains(new Point(p.X+w,p.Y))) w++;
				while(Enumerable.Range(0,w).All(i=>left.Contains(new Point(p.X+i,p.Y+h)))) h++;
				for(int i=0;i<w;i++) for(int j=0;j<h;j++) left.Remove(new Point(p.X+i,p.Y+j));
				yield return new Rectangle(p.X,p.Y,w,h);
			}
		}

		public static int Check()
		{
			for(int mask=1;mask<512;mask++)
			{
				var original=new HashSet<Point>();
				for(int i=0;i<9;i++) if((mask&(1<<i))!=0) original.Add(new Point(i%3-1,i/3-1));
				var pending=new HashSet<Point>(original);
				foreach(var rect in Pack(original))
					for(int x=rect.Left;x<rect.Right;x++) for(int y=rect.Top;y<rect.Bottom;y++)
						if(!pending.Remove(new Point(x,y))) throw new Exception("Overlapping cell rectangles");
				if(pending.Count!=0) throw new Exception("Skipped cells");
			}
			return 511;
		}
	}

	public partial class SectorsMode
	{
		internal void RefreshCells()
		{
			CreateBlockmap();
			determinedsectorthings=new System.Collections.Concurrent.ConcurrentDictionary<Thing,bool>();
			SetupLabels();
			UpdateEffectLabels();
			UpdateOverlaySurfaces();
			UpdateSelectionInfo();
		}
	}

	internal sealed partial class IsoSession
	{
		private readonly HashSet<Point> cells=new HashSet<Point>();
		private bool cellMode,painting,erase;
		private Point? hoverCell;
		private Point? previousCell;
		private double stepSize,originX,originY;
		private bool CellsActive { get {return cellMode && Active && Mode is SectorsMode;} }

		private void StopCells()
		{
			cellMode=false; cells.Clear(); hoverCell=null;
			if(painting) {painting=false; display.Capture=false;}
		}

		private void ToggleCells()
		{
			if(cellMode) StopCells();
			else if(!Mode.Attributes.Volatile)
			{
				if(!(Mode is SectorsMode) && !General.Editing.ChangeMode(new SectorsMode())) return;
				cellMode=true;
				CheckGrid();
			}
			General.Interface.FocusDisplay();
			RequestFrame();
		}

		private bool CheckGrid()
		{
			var g=General.Map.Grid;
			if(g.GridRotate!=0 || g.GridSizeF<=0)
			{
				StopCells();
				General.Interface.DisplayStatus(StatusType.Warning,"CELLS needs an unrotated grid.");
				return false;
			}
			if(stepSize!=g.GridSizeF || originX!=g.GridOriginX || originY!=g.GridOriginY)
			{
				cells.Clear(); hoverCell=null;
				stepSize=g.GridSizeF; originX=g.GridOriginX; originY=g.GridOriginY;
			}
			return true;
		}

		private Vector2D At(double x,double y) {return new Vector2D(originX+x*stepSize,originY+y*stepSize);}
		private Sector Room(Point p)
		{
			var room=General.Map.Map.GetSectorByCoordinates(At(p.X+0.5,p.Y+0.5));
			return Visible(room)?room:null;
		}

		private void PointCell(Point p)
		{
			double z;bool hit;
			var at=Pick(p,out z,out hit);
			previousCell=painting?hoverCell:null;hoverCell=null;
			if(hit && target.HasValue && !target.Value.Wall)
				hoverCell=new Point(CellPlan.Index(at.x,originX,stepSize),CellPlan.Index(at.y,originY,stepSize));
			if(painting && hoverCell.HasValue)
			{
				var end=hoverCell.Value;
				var start=previousCell??end;
				int distance=Math.Max(1,Math.Max(Math.Abs(end.X-start.X),Math.Abs(end.Y-start.Y)));
				if(distance>128) {start=end;distance=1;}
				for(int i=1;i<=distance;i++)
				{
					var q=new Point(start.X+(int)Math.Round((end.X-start.X)*(double)i/distance),
						start.Y+(int)Math.Round((end.Y-start.Y)*(double)i/distance));
					if(erase) cells.Remove(q); else if(Room(q)!=null) cells.Add(q);
				}
			}
			RequestFrame();
		}

		private void DrawCells()
		{
			if(!CellsActive || !CheckGrid()) return;
			foreach(var p in cells) OutlineCell(p,false);
			if(hoverCell.HasValue) OutlineCell(hoverCell.Value,true);
			Flush();
		}

		private void OutlineCell(Point p,bool hover)
		{
			var s=Room(p); if(s==null) return;
			var plane=roofs?Sector.GetCeilingPlane(s):Sector.GetFloorPlane(s);
			var corners=new[]{At(p.X,p.Y),At(p.X,p.Y+1),At(p.X+1,p.Y+1),At(p.X+1,p.Y)};
			var screen=corners.Select(v=>camera.Project(v.x,v.y,plane.GetZ(v))).ToArray();
			for(int i=0;i<4;i++) Stroke(screen[i],screen[(i+1)%4],hover?3:2,hover?Gold:Mint);
			if(!hover) Dot(new PointF((screen[0].X+screen[2].X)/2,(screen[0].Y+screen[2].Y)/2),2,Mint);
		}

		private bool CellKey(Keys key)
		{
			if(!CellsActive || !CheckGrid()) return false;
			var mods=Control.ModifierKeys;
			if(key==Keys.Delete || key==Keys.Back)
			{
				cells.Clear(); RequestFrame(); return true;
			}
			if(key==Keys.Escape)
			{
				if(cells.Count>0) cells.Clear(); else StopCells();
				RequestFrame();return true;
			}
			if(painting) return false;
			if(key==Keys.Enter) {ApplyCells(0,0,0);return true;}
			if(key==Keys.PageUp || key==Keys.PageDown)
			{
				ApplyCells(key==Keys.PageUp?8:-8,0,0); return true;
			}
			if(mods!=Keys.None && mods!=Keys.Control) return false;
			int x=key==Keys.Left?-1:key==Keys.Right?1:0;
			int y=key==Keys.Down?-1:key==Keys.Up?1:0;
			if(x==0 && y==0) return false;
			if(mods==Keys.Control) ApplyCells(0,x,y);
			else
			{
				var next=cells.Select(p=>new Point(p.X+x,p.Y+y)).ToArray();
				if(next.All(p=>Room(p)!=null)) {cells.Clear();cells.UnionWith(next);}
				RequestFrame();
			}
			return true;
		}

		private bool CellMouse(int msg,Point p,long bits)
		{
			if(!CellsActive || !CheckGrid()) return false;
			if(msg==0x201 && p.X>camera.Width-78 && p.Y>=294 && p.Y<414 && !painting)
			{
				int row=(p.Y-294)/40;
				ignoreUp=0x202;
				ApplyCells(row==0?8:row==1?-8:0,0,0);
				return true;
			}
			if(msg==0x20A && Control.ModifierKeys!=Keys.None)
			{
				ApplyCells((short)(bits>>16)>0?8:-8,0,0);return true;
			}
			if(msg==0x201 || msg==0x204 || msg==0x203 || msg==0x206)
			{
				erase=msg==0x204 || msg==0x206;
				hoverCell=null;previousCell=null; painting=true;display.Capture=true;
				PointCell(p);return true;
			}
			if(msg==0x202 || msg==0x205)
			{
				painting=false;display.Capture=false;return true;
			}
			if(msg==0x200) {PointCell(p);return true;}
			return false;
		}

		private static bool Inside(Sector room,Vector2D min,Vector2D max)
		{
			foreach(var side in room.Sidedefs)
			foreach(var p in new[]{side.Line.Start.Position,side.Line.End.Position})
				if(p.x<min.x-0.0001 || p.x>max.x+0.0001 || p.y<min.y-0.0001 || p.y>max.y+0.0001) return false;
			return true;
		}

		// A boundary may coincide with a cell edge, but must not cross its interior.
		private static bool Crosses(Linedef line,Vector2D min,Vector2D max)
		{
			double lo=0,hi=1;
			var a=line.Start.Position;var d=line.End.Position-a;
			for(int i=0;i<2;i++)
			{
				double start=i==0?a.x:a.y, delta=i==0?d.x:d.y;
				double l=(i==0?min.x:min.y)+0.0001,r=(i==0?max.x:max.y)-0.0001;
				if(Math.Abs(delta)<1e-10) {if(start<l || start>r) return false;continue;}
				double t=(l-start)/delta,u=(r-start)/delta;
				lo=Math.Max(lo,Math.Min(t,u));hi=Math.Min(hi,Math.Max(t,u));
				if(lo>hi) return false;
			}
			return true;
		}

		private static void Require(bool valid,string reason)
		{
			if(!valid) throw new InvalidOperationException(reason);
		}

		private Sector Cut(Rectangle rect)
		{
			var min=At(rect.Left,rect.Top);var max=At(rect.Right,rect.Bottom);
			var room=Room(rect.Location);
			Require(room!=null,"Select complete cells inside visible rooms.");
			if(!Inside(room,min,max))
			{
				var path=new List<DrawnVertex>();
				foreach(var v in new[]{min,At(rect.Left,rect.Bottom),max,At(rect.Right,rect.Top),min})
					path.Add(new DrawnVertex {pos=v,stitch=true,stitchline=true});
				Require(Tools.DrawLines(path,false,false),"The editor could not stitch this cut.");
				General.Map.Map.Update();
				room=Room(rect.Location);
				Require(room!=null && Inside(room,min,max),"Cut did not isolate the cells. Check nearby walls and grid size.");
			}
			return room;
		}

		private static void SwapSurface(Sector a,Sector b)
		{
			int floor=a.FloorHeight,ceil=a.CeilHeight,light=a.Brightness;
			string flat=a.FloorTexture,top=a.CeilTexture;
			a.FloorHeight=b.FloorHeight;a.CeilHeight=b.CeilHeight;a.Brightness=b.Brightness;
			a.SetFloorTexture(b.FloorTexture);a.SetCeilTexture(b.CeilTexture);
			b.FloorHeight=floor;b.CeilHeight=ceil;b.Brightness=light;
			b.SetFloorTexture(flat);b.SetCeilTexture(top);
		}

		private void ApplyCells(int delta,int dx,int dy)
		{
			if(!CellsActive || !CheckGrid() || painting) return;
			bool move=dx!=0 || dy!=0;
			bool ceiling=(Control.ModifierKeys&Keys.Shift)!=0 || (roofs && Control.ModifierKeys==Keys.None);
			bool undo=false;
			var map=General.Map.Map;
			var mode=(SectorsMode)Mode;
			try
			{
				Require(cells.Count>0,"Paint cells with the left mouse button first.");
				var next=new HashSet<Point>(cells.Select(p=>new Point(p.X+dx,p.Y+dy)));
				var all=cells.Union(next).ToArray();
				var groups=all.GroupBy(Room).ToList();
				var rectangles=new List<Rectangle>();
				foreach(var group in groups)
				{
					var s=group.Key;
					Require(s!=null,"Keep the footprint inside visible rooms.");
					Require(s.FloorSlope.GetLengthSq()==0 && s.CeilSlope.GetLengthSq()==0 &&
						!s.Sidedefs.Any(sd=>!double.IsNaN(sd.Line.Start.ZFloor) || !double.IsNaN(sd.Line.Start.ZCeiling)),
						"Use flat sectors for cell edits.");
					if(move) rectangles.AddRange(group.Select(p=>new Rectangle(p.X,p.Y,1,1)));
					else rectangles.AddRange(CellPlan.Pack(group));
				}
				foreach(var r in rectangles)
				{
					var min=At(r.Left,r.Top);var max=At(r.Right,r.Bottom);
					int precision=General.Map.FormatInterface.VertexDecimals;
					Require(new[]{min.x,min.y,max.x,max.y}.All(v=>Math.Abs(v-Math.Round(v,precision))<0.000001),
						"This grid needs more precision than the map format supports.");
					Require(!Room(r.Location).Sidedefs.Any(sd=>Crosses(sd.Line,min,max)),"A wall crosses this patch. Use a smaller grid or split the selection.");
				}
				var history=move?null:PlacementHistory.Begin("Grid cells");
				General.Map.UndoRedo.CreateUndo(move?"Move cell surfaces":delta==0?"Cut grid cells":"Adjust cell height");
				undo=true;
				map.ClearAllSelected();
				foreach(var rect in rectangles) Cut(rect);
				var rooms=all.ToDictionary(p=>p,p=>Room(p));
				Require(rooms.Values.All(s=>s!=null),"A cell is outside the cut.");
				foreach(var r in rectangles)
				{
					var room=rooms[r.Location];
					Require(Inside(room,At(r.Left,r.Top),At(r.Right,r.Bottom)) &&
						rooms.Where(k=>r.Contains(k.Key)).All(k=>k.Value==room),"A sector crosses the cut.");
				}
				var walls=new ExposedWalls(rooms.Values.Distinct());
				if(move)
				{
					// Move the leading edge first, so overlapping rows shift only once.
					foreach(var p in cells.OrderByDescending(q=>q.X*dx+q.Y*dy))
						SwapSurface(rooms[p],rooms[new Point(p.X+dx,p.Y+dy)]);
				}
				else if(delta!=0)
				{
					foreach(var s in rooms.Values.Distinct())
					{
						int h=(ceiling?s.CeilHeight:s.FloorHeight)+delta;
						Require(h>=short.MinValue && h<=short.MaxValue && (ceiling?h>=s.FloorHeight:h<=s.CeilHeight),
							"Keep the floor below or level with the ceiling.");
						if(ceiling) s.CeilHeight=h; else s.FloorHeight=h;
					}
				}
				walls.Apply();
				map.Update();
				map.ClearAllSelected();
				foreach(var p in next) rooms[p].Selected=true;
				General.Map.Data.UpdateUsedTextures();
				General.Map.IsChanged=true;
				cells.Clear();cells.UnionWith(next);
				if(history!=null) history.Commit(next.Select(p=>rooms[p]));
				undo=false;
				if(delta==0 && !move) StopCells();
				General.Interface.DisplayStatus(StatusType.Action,"Edited "+next.Count+" grid cells.");
			}
			catch(Exception ex)
			{
				if(undo) { General.Map.UndoRedo.WithdrawUndo();map.Update(); }
				General.Interface.DisplayStatus(StatusType.Warning,ex.Message);
				if(!undo) return;
			}
			if(!stopped && Mode==mode)
			{
				mode.RefreshCells();
				General.Interface.RedrawDisplay();
			}
		}
	}
}
