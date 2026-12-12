using System;
using System.Collections.Generic;
using CodeImp.DoomBuilder.Actions;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.VisualModes;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	public partial class BaseVisualMode
	{
		[BeginAction("extrudewall")]
		private void ExtrudeWall()
		{
			var wall = target.picked as VisualGeometry;
			var side = wall == null ? null : wall.Sidedef;
			if(side == null || side.IsDisposed || !side.IsFront || side.Other != null ||
				side.Line.Action != 0 || side.Line.Tag != 0 || side.Sector.Tag != 0 || side.Sector.Effect != 0)
			{
				General.Interface.DisplayStatus(StatusType.Warning, "Aim at a plain one-sided wall in an untagged sector.");
				return;
			}

			var map = General.Map.Map;
			var line = side.Line;
			var a = line.Start.Position;
			var b = line.End.Position;
			var v = b - a;
			if(v.GetLength() < 32 || (v.x != 0 && v.y != 0))
			{
				General.Interface.DisplayStatus(StatusType.Warning, "Use a horizontal or vertical wall at least 32 units wide.");
				return;
			}

			// The front sector is to the right of the directed linedef.
			int depth = Math.Max(32, General.Map.Grid.GridSize * 4);
			var delta = new Vector2D(-Math.Sign(v.y) * depth, Math.Sign(v.x) * depth);
			var cfg = General.Map.Config;
			var points = new List<DrawnVertex>();
			foreach(var p in new[] { a, a + delta, b + delta, b })
			{
				if(p.x < cfg.LeftBoundary || p.x > cfg.RightBoundary || p.y < cfg.BottomBoundary || p.y > cfg.TopBoundary)
				{
					General.Interface.DisplayStatus(StatusType.Warning, "Extension exceeds map boundaries.");
					return;
				}
				points.Add(new DrawnVertex { pos = p, stitch = true, stitchline = true });
			}

			var box = new ExtrusionBox(a.x, a.y, b.x + delta.x, b.y + delta.y);
			foreach(var other in map.Linedefs)
			{
				if(other == line) continue;
				var p = other.Start.Position;
				var q = other.End.Position;
				if(box.Blocked(p.x,p.y,q.x,q.y,other.Start == line.Start || other.Start == line.End,
					other.End == line.Start || other.End == line.End))
				{
					General.Interface.DisplayStatus(StatusType.Warning, "Existing geometry blocks this extension. Reduce the grid size.");
					return;
				}
			}

			ClearSelection();
			int count = map.Sectors.Count;
			int lines = map.Linedefs.Count;
			General.Map.UndoRedo.CreateUndo("Extrude wall " + depth + " units");
			if(!Tools.DrawLines(points, false, false) || map.Sectors.Count != count + 1 ||
				map.Linedefs.Count != lines + 3 || side.IsDisposed || side.Other == null || side.Other.Sector == side.Sector)
			{
				General.Map.UndoRedo.WithdrawUndo();
				ResourcesReloaded();
				General.Interface.DisplayStatus(StatusType.Warning, "Could not attach a room. Drawing reverted.");
				return;
			}
			var room = side.Other.Sector;
			room.FloorHeight = side.Sector.FloorHeight;
			room.CeilHeight = side.Sector.CeilHeight;
			room.Brightness = side.Sector.Brightness;
			room.SetFloorTexture(side.Sector.FloorTexture);
			room.SetCeilTexture(side.Sector.CeilTexture);
			side.SetTextureMid("-");
			side.Other.SetTextureMid("-");
			line.ApplySidedFlags();
			map.ClearAllSelected();
			map.Update();
			General.Map.Data.UpdateUsedTextures();
			General.Map.IsChanged = true;
			ResourcesReloaded();
			General.Interface.DisplayStatus(StatusType.Action, "Extended wall by " + depth + " units.");
		}
	}

	// Clip a segment against the closed footprint. Only the two shared corners may touch.
	internal struct ExtrusionBox
	{
		private readonly double left, right, bottom, top;
		public ExtrusionBox(double x, double y, double u, double v)
		{
			left = Math.Min(x,u); right = Math.Max(x,u);
			bottom = Math.Min(y,v); top = Math.Max(y,v);
		}

		private static bool Clip(double p, double d, double min, double max, ref double enter, ref double exit)
		{
			if(d == 0) return p >= min && p <= max;
			double a = (min-p)/d, b = (max-p)/d;
			enter = Math.Max(enter, Math.Min(a,b));
			exit = Math.Min(exit, Math.Max(a,b));
			return enter <= exit;
		}

		public bool Blocked(double x, double y, double u, double v, bool sharedStart, bool sharedEnd)
		{
			double enter = 0, exit = 1;
			if(!Clip(x,u-x,left,right,ref enter,ref exit) || !Clip(y,v-y,bottom,top,ref enter,ref exit)) return false;
			return !(sharedStart && exit == 0 || sharedEnd && enter == 1);
		}
	}
}
