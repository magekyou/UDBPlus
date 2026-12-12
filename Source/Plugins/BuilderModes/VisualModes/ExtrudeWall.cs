using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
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
		private void ExtrudeWall() { BuildFromWall(false); }

		[BeginAction("blockoutwall")]
		private void BlockoutWall() { BuildFromWall(true); }

		private BlockPlan lastBlock;

		[BeginAction("repeatblock")]
		private void RepeatBlock()
		{
			if(lastBlock==null) { General.Interface.DisplayStatus(StatusType.Warning,"Build from a wall first."); return; }
			BuildFromWall(false,lastBlock);
		}

		private void BuildFromWall(bool options,BlockPlan repeat=null)
		{
			var wall=target.picked as VisualGeometry;
			var side=wall==null ? null : wall.Sidedef;
			WallCommands.Run(side,GetHitPosition(),options,repeat,ref lastBlock,ClearSelection,ResourcesReloaded);
		}
	}

	public partial class LinedefsMode
	{
		private BlockPlan lastWall;
		[BeginAction("blockoutwall")]
		private void OrbitBuild() { BuildLine(true,null); }
		[BeginAction("extrudewall")]
		private void OrbitExtend() { BuildLine(false,null); }
		[BeginAction("repeatblock")]
		private void OrbitRepeat()
		{
			if(lastWall!=null) BuildLine(false,lastWall);
			else General.Interface.DisplayStatus(StatusType.Warning,"Build from a line first.");
		}
		private void BuildLine(bool options,BlockPlan repeat)
		{
			var line=highlighted;
			if(line==null || line.IsDisposed || BuilderPlug.Me.OutsideOrbit(line))
			{
				General.Interface.DisplayStatus(StatusType.Warning,"Hover a one-sided linedef first."); return;
			}
			WallCommands.Run(line.Front,MouseMapPos,options,repeat,ref lastWall,General.Map.Map.ClearAllSelected,OnScriptRunEnd);
		}
	}

	internal static class WallCommands
	{
		internal static void Run(Sidedef side,Vector2D position,bool options,BlockPlan repeat,ref BlockPlan lastBlock,
			System.Action clear,System.Action refresh)
		{
			if(side==null || side.IsDisposed || !side.IsFront || side.Other!=null || side.Line.Action!=0 ||
				side.Line.Tags.Any(t=>t!=0) || side.Sector.Tags.Any(t=>t!=0) || side.Sector.Effect!=0 ||
				side.Sector.FloorSlope.GetLengthSq()>0 || side.Sector.CeilSlope.GetLengthSq()>0 ||
				side.Sector.Sidedefs.Any(s=>!double.IsNaN(s.Line.Start.ZFloor) || !double.IsNaN(s.Line.Start.ZCeiling)) ||
				side.Line.Length<32 || side.Sector.CeilHeight-side.Sector.FloorHeight<64)
			{
				General.Interface.DisplayStatus(StatusType.Warning,"Aim at a plain exterior wall at least 32 wide with 64 headroom in a flat untagged sector.");
				return;
			}
			var builder=new WallBuilder(side,position);
			BlockPlan plan;
			string command=null;
			int grid=Math.Max(1,General.Map.Grid.GridSize);
			if(repeat!=null)
			{
				if(repeat.EntryWidth>builder.Width || (repeat.Kind==BuildKind.Resize && repeat.Width!=builder.Width))
				{
					General.Interface.DisplayStatus(StatusType.Warning,"Choose a wider wall or adjust the dimensions with Build from Wall.");
					return;
				}
				plan=repeat;
			}
			else if(options)
			{
				using(var window=new BlockWindow(builder.Width,grid,side.Sector.CeilHeight-side.Sector.FloorHeight,builder.Validate))
				{
					if(window.ShowDialog(General.Interface)!=System.Windows.Forms.DialogResult.OK) return;
					plan=window.Plan; command=window.Command;
				}
			}
			else plan=new BlockPlan(BuildKind.Room,builder.Width,Math.Min(8192,Math.Max(32,grid*4)),0,3);
			if(plan==null || side.IsDisposed) return;
			string problem=builder.Validate(plan);
			if(problem!=null) { General.Interface.DisplayStatus(StatusType.Warning,problem); return; }
			clear();

			var history=plan.Kind==BuildKind.Resize?null:PlacementHistory.Begin(plan.Kind.ToString());
			General.Map.UndoRedo.CreateUndo("UDBPlus "+plan.Kind);
			try
			{
				builder.Apply(plan);
				General.Map.Map.ClearAllSelected();
				General.Map.Map.Update();
				General.Map.Data.UpdateUsedTextures();
				General.Map.IsChanged=true;
				if(history!=null) history.Commit();
			}
			catch(Exception ex)
			{
				General.Map.UndoRedo.WithdrawUndo();

				refresh();
				General.Interface.DisplayStatus(StatusType.Warning,"Construction reverted. "+ex.Message);
				return;
			}
			refresh();
			lastBlock=plan;
			if(command!=null) BlockWindow.Remember(command);
			General.Interface.DisplayStatus(StatusType.Action,plan.Kind+" built, "+plan.Depth+" units deep.");
		}
	}

	internal sealed class WallBuilder
	{
		private readonly Sidedef side;
		private readonly Sector source;
		private readonly Linedef wall;
		private readonly Vector2D origin, axis, normal;
		private readonly double length, aim;
		private readonly string texture;
		internal readonly int Width;
		private Vector2D a,b,offset;
		private int tag;
		private readonly Dictionary<Point,Vector2D> positions=new Dictionary<Point,Vector2D>();

		internal WallBuilder(Sidedef side,Vector2D hit)
		{
			this.side=side; source=side.Sector; wall=side.Line;
			origin=wall.Start.Position;
			length=wall.Length; Width=(int)Math.Round(length);
			axis=(wall.End.Position-origin)*(1.0/length);
			normal=new Vector2D(-axis.y,axis.x);
			var v=hit-origin;
			aim=hit.IsFinite()? v.x*axis.x+v.y*axis.y : length/2;
			texture=side.MiddleTexture=="-"?General.Map.Options.DefaultWallTexture:side.MiddleTexture;
		}

		private static Vector2D Round(Vector2D p)
		{
			int digits=General.Map.FormatInterface.VertexDecimals;
			return new Vector2D(Math.Round(p.x,digits),Math.Round(p.y,digits));
		}

		internal string Validate(BlockPlan plan)
		{
			var cfg=General.Map.Config;
			var map=General.Map.Map;
			var format=General.Map.FormatInterface;
			int splits=plan.EntryWidth==Width?0:2;
			bool balcony=plan.Kind==BuildKind.Balcony;
			if(balcony && source.CeilHeight-source.FloorHeight<plan.Rise+96 &&
				source.Sidedefs.Any(s=>s.Other!=null)) return "Raise the source ceiling first to avoid changing neighboring openings.";
			if(plan.Kind!=BuildKind.Resize && (map.Sectors.Count>format.MaxSectors-plan.Cells.Count ||
				map.Linedefs.Count>format.MaxLinedefs-(plan.Edges.Count-1+splits) ||
				map.Sidedefs.Count>format.MaxSidedefs-(plan.Edges.Count+plan.Edges.Count(e=>e.Back>=0)+splits) ||
				map.Vertices.Count>format.MaxVertices-(plan.Edges.SelectMany(e=>new[]{e.A,e.B}).Distinct().Count()-2+splits)))
				return "Construction exceeds map format limits.";
			if(plan.Moving)
			{
				bool lift=plan.Kind==BuildKind.Lift || balcony;
				int action=lift?62:12;
				if(!General.Map.UDMF || !cfg.LinedefActions.ContainsKey(action) ||
					!string.Equals(cfg.LinedefActions[action].Id,lift?"Plat_DownWaitUpStay":"Door_Raise",StringComparison.OrdinalIgnoreCase))
					return "Select a ZDoom-compatible UDMF configuration for doors and lifts.";
				tag=General.Map.Map.GetNewTag();
				if(tag<=0) return "No free sector tag.";
			}
			if(plan.Kind==BuildKind.Stairs && source.CeilHeight-source.FloorHeight<72) return "Stairs require at least 72 units of headroom.";
			if(source.CeilHeight+Math.Max(0,plan.Rise)>32767 || source.FloorHeight+Math.Min(0,plan.Rise)<-32768)
				return "Elevation outside the supported height range.";
			if(plan.Kind==BuildKind.Resize)
			{
				foreach(var vertex in new[]{wall.Start,wall.End})
				{
					if(vertex.Linedefs.Count!=2) return "Push needs two plain, unbranched corners.";
					var neighbor=vertex.Linedefs.First(l=>l!=wall);
					var vec=neighbor.End.Position-neighbor.Start.Position;
					if(neighbor.Back!=null || neighbor.Action!=0 || Math.Abs(vec.x*axis.x+vec.y*axis.y)>0.001)
						return "Push needs perpendicular, one-sided return walls.";
				}
			}
			a=origin; b=wall.End.Position;
			if(plan.EntryWidth!=Width)
			{
				if(length-plan.EntryWidth<16) return "Leave at least 8 units on each side or select full width.";
				double start=Math.Max(8,Math.Min(length-plan.EntryWidth-8,aim-plan.EntryWidth/2.0));
				a=Round(origin+axis*start); b=Round(origin+axis*(start+plan.EntryWidth));
				if(Math.Abs((a.x-origin.x)*axis.y-(a.y-origin.y)*axis.x)>0.001 ||
					Math.Abs((b.x-origin.x)*axis.y-(b.y-origin.y)*axis.x)>0.001)
					return "This format cannot split at that angle. Choose full width.";
			}
			offset=Round(normal*plan.Depth);
			positions.Clear();
			foreach(var point in plan.Edges.SelectMany(e=>new[]{e.A,e.B}).Distinct())
			{
				var pos=Round(a+(b-a)*((point.X-plan.EntryX)/(double)plan.EntryWidth)+offset*(point.Y/(double)plan.Depth));
				if(pos.x<cfg.LeftBoundary || pos.x>cfg.RightBoundary || pos.y<cfg.BottomBoundary || pos.y>cfg.TopBoundary)
					return "The footprint extends outside map boundaries.";
				if(balcony && point.Y==0 && Math.Abs((pos.x-origin.x)*axis.y-(pos.y-origin.y)*axis.x)>0.001)
					return "Use a grid-aligned wall for a balcony in this format.";
				positions.Add(point,pos);
			}
			var box=new ExtrusionBox(a.x,a.y,b.x,b.y,offset.x,offset.y);
			ExtrusionBox? wide=null;
			if(plan.Neck>0)
			{
				var left=positions[new Point(0,plan.Neck)];
				var right=positions[new Point(plan.Width,plan.Neck)];
				var extension=normal*(plan.Depth-plan.Neck+1);
				wide=new ExtrusionBox(left.x,left.y,right.x,right.y,extension.x,extension.y);
			}
			foreach(var other in General.Map.Map.Linedefs)
			{
				if(other==wall) continue;
				var p=other.Start.Position; var q=other.End.Position;
				if((wide.HasValue && wide.Value.Blocked(p.x,p.y,q.x,q.y,false,false)) || box.Blocked(p.x,p.y,q.x,q.y,other.Start==wall.Start || other.Start==wall.End,
					other.End==wall.Start || other.End==wall.End)) return "Existing geometry blocks the footprint. Reduce depth or width.";
			}
			return null;
		}

		private static T Need<T>(T value) where T:class
		{
			if(value==null) throw new InvalidOperationException("Map element limit reached.");
			return value;
		}

		internal void Apply(BlockPlan plan)
		{
			var map=General.Map.Map;
			if(plan.Kind==BuildKind.Resize)
			{
				wall.Start.Move(Round(a+offset)); wall.End.Move(Round(b+offset)); return;
			}
			var entrance=wall;
			if(plan.EntryWidth!=Width)
			{
				Need(wall.Split(Need(map.CreateVertex(b))));
				entrance=Need(wall.Split(Need(map.CreateVertex(a))));
			}
			var vertices=new Dictionary<Point,Vertex>();
			var openings=new Dictionary<int,Linedef>();
			var segment=entrance;
			openings[plan.EntryX]=segment;
			vertices[new Point(plan.EntryX,0)]=entrance.Start;
			vertices[new Point(plan.EntryX+plan.EntryWidth,0)]=entrance.End;
			foreach(var p in positions.Keys.Where(p=>p.Y==0 && p.X>plan.EntryX && p.X<plan.EntryX+plan.EntryWidth).OrderBy(p=>p.X))
			{
				var cut=Need(map.CreateVertex(positions[p]));
				segment=Need(segment.Split(cut));
				vertices[p]=cut;
				openings[p.X]=segment;
			}
			foreach(var item in positions)
			{
				var p=item.Key;
				if(p.Y!=0) vertices[p]=Need(map.CreateVertex(item.Value));
			}
			if(plan.Kind==BuildKind.Balcony) source.CeilHeight=Math.Max(source.CeilHeight,source.FloorHeight+plan.Rise+96);
			var rooms=new List<Sector>();
			foreach(var c in plan.Cells)
			{
				var room=Need(map.CreateSector());
				room.FloorHeight=source.FloorHeight+c.Floor;
				room.CeilHeight=c.Type==CellKind.Door?room.FloorHeight:plan.Kind==BuildKind.Balcony?source.CeilHeight:source.CeilHeight+c.Floor;
				if(plan.Kind==BuildKind.Room || plan.Kind==BuildKind.Chain || plan.Kind==BuildKind.Hub)
					BuilderPlug.Me.SetDrawingHeight(room);
				room.SetFloorTexture(source.FloorTexture); room.SetCeilTexture(source.CeilTexture);
				room.Brightness=source.Brightness;
				if(c.Type==CellKind.Lift || c.Type==CellKind.Door) room.Tag=tag;
				rooms.Add(room);
			}
			foreach(var edge in plan.Edges)
			{
				bool entry=edge.A.Y==0 && edge.B.Y==0;
				var line=entry?openings[Math.Min(edge.A.X,edge.B.X)]:Need(map.CreateLinedef(vertices[edge.A],vertices[edge.B]));
				var front=entry?line.Front:Need(map.CreateSidedef(line,true,rooms[edge.Front]));
				int back=entry?edge.Front:edge.Back;
				if(back<0)
				{
					front.SetTextureMid(texture);
					if(plan.Cells[edge.Front].Type==CellKind.Lift) SetUse(line,true);
				}
				else
				{
					var far=Need(map.CreateSidedef(line,false,rooms[back]));
					front.SetTextureMid("-"); far.SetTextureMid("-");
					if(front.Sector.FloorHeight<far.Sector.FloorHeight) front.SetTextureLow(texture);
					if(front.Sector.FloorHeight>far.Sector.FloorHeight) far.SetTextureLow(texture);
					if(front.Sector.CeilHeight>far.Sector.CeilHeight) front.SetTextureHigh(texture);
					if(front.Sector.CeilHeight<far.Sector.CeilHeight) far.SetTextureHigh(texture);
					if(plan.Cells[back].Type==CellKind.Lift)
					{
						front.SetTextureLow(texture);
						SetUse(line,true);
					}
					if(plan.Cells[back].Type==CellKind.Door) SetUse(line,false);
				}
				line.ApplySidedFlags();
			}
		}

		private void SetUse(Linedef line,bool lift)
		{
			line.Action=lift?62:12;
			line.Args[0]=tag; line.Args[1]=16; line.Args[2]=lift?105:150;
			line.SetFlag("playeruse",true);
			line.SetFlag("repeatspecial",true);
		}
	}

	// Clip a segment against the closed footprint. Only the two shared corners may touch.
	internal struct ExtrusionBox
	{
		private readonly double ax, ay, vx, vy, dx, dy, area;
		public ExtrusionBox(double x, double y, double u, double v, double offsetX, double offsetY)
		{
			ax = x; ay = y; vx = u-x; vy = v-y;
			dx = offsetX; dy = offsetY;
			area = vx*dy - vy*dx;
			if(area <= 0) throw new ArgumentException("Expected outward extrusion");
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
			// Express both endpoints in the wall/offset basis. Rounded offsets can skew the footprint.
			double s = (x-ax)*dy - (y-ay)*dx;
			double t = vx*(y-ay) - vy*(x-ax);
			double endS = (u-ax)*dy - (v-ay)*dx;
			double endT = vx*(v-ay) - vy*(u-ax);
			if(!Clip(s,endS-s,0,area,ref enter,ref exit) || !Clip(t,endT-t,0,area,ref enter,ref exit)) return false;
			return !(sharedStart && exit == 0 || sharedEnd && enter == 1);
		}
	}
}
