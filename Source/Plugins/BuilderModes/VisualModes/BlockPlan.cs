using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace CodeImp.DoomBuilder.BuilderModes
{
	internal enum BuildKind { Room, Door, Stairs, Lift, Chain, Loop, Hub, Resize, Balcony }
	internal enum CellKind { Room, Passage, Door, Lift, Step, Landing }

	internal sealed class BlockCell
	{
		internal Rectangle Bounds;
		internal int Floor;
		internal CellKind Type;
	}

	// Coordinates are local map units, measured along the target wall and out from it.
	internal sealed class BlockPlan
	{
		internal sealed class Edge
		{
			internal Point A, B;
			internal int Front, Back = -1;
		}
		internal readonly List<BlockCell> Cells = new List<BlockCell>();
		internal readonly List<Edge> Edges = new List<Edge>();
		internal readonly int Width, Depth;
		internal readonly BuildKind Kind;
		internal readonly int Rise, EntryWidth, EntryX, Neck;
		internal bool HasDoor { get { return Kind==BuildKind.Door || (Kind==BuildKind.Loop && Neck>0); } }
		internal bool Moving { get { return HasDoor || Kind == BuildKind.Lift || Kind == BuildKind.Balcony; } }

		private void Add(int x, int y, int w, int d, CellKind type = CellKind.Room, int floor = 0)
		{
			if(w < 8 || d < 8) throw new ArgumentException("Increase the width or depth.");
			var rect = new Rectangle(x,y,w,d);
			if(x < 0 || y < 0 || rect.Right > Width || rect.Bottom > Depth || Cells.Any(c => c.Bounds.IntersectsWith(rect)))
				throw new ArgumentException("Invalid room arrangement.");
			Cells.Add(new BlockCell { Bounds = rect, Type = type, Floor = floor });
		}

		internal BlockPlan(BuildKind kind, int w, int d, int rise, int count, int wallWidth = 0)
		{
			Kind = kind; Width = w; Depth = d; Rise = rise;
			EntryWidth = wallWidth>0 ? Math.Min(w,wallWidth) : w;
			EntryX = (w-EntryWidth)/2;
			if(EntryWidth<w)
			{
				if(kind!=BuildKind.Room && kind!=BuildKind.Chain && kind!=BuildKind.Loop && kind!=BuildKind.Hub)
					throw new ArgumentException("Choose full width or less for this attachment.");
				if(w-EntryWidth<32 || EntryWidth<48) throw new ArgumentException("For a wider layout add at least 32 units and use an entrance at least 48 wide.");
				Neck=32;
				d-=Neck;
			}
			if(w < 32 || d < 16 || count < 2 || count > 12) throw new ArgumentException("Check the dimensions.");
			int gap = 16, door = Math.Min(96,w-16);
			switch(kind)
			{
				case BuildKind.Resize:
				case BuildKind.Room:
					Add(0,0,w,d); break;
				case BuildKind.Door:
					if(w < 48 || d < 96) throw new ArgumentException("Door needs 48 width and 96 depth.");
					Add(0,0,w,16,CellKind.Door);
					Add(0,16,w,d-16); break;
				case BuildKind.Balcony:
					if(w<256 || d<224 || rise<32) throw new ArgumentException("Open balcony needs width 256, depth 224 and rise 32 or greater.");
					int ledge=(w-112)/2;
					Add(ledge,0,112,112,CellKind.Lift,rise);
					Add(0,0,ledge,112,CellKind.Landing,rise);
					Add(ledge+112,0,w-ledge-112,112,CellKind.Landing,rise);
					Add(0,112,w,d-112,CellKind.Landing,rise);
					break;
				case BuildKind.Lift:
					if(w < 64 || d < 160 || rise < 8) throw new ArgumentException("Lift needs 64 width, 160 depth and a positive rise.");
					int platform = Math.Min(d-64,Math.Max(96,w));
					Add(0,0,w,platform,CellKind.Lift,rise);
					Add(0,platform,w,d-platform,CellKind.Landing,rise); break;
				case BuildKind.Stairs:
					int steps = (Math.Abs(rise)+15)/16;
					if(w < 48 || steps < 1 || d < steps*24+48)
						throw new ArgumentException("Stairs need width 48, nonzero rise and depth of at least " + (steps*24+48) + ".");
					int tread = (d-48)/steps;
					for(int i=0;i<steps;i++) Add(0,i*tread,w,tread,CellKind.Step,(int)Math.Round((i+1.0)*rise/steps));
					Add(0,steps*tread,w,d-steps*tread,CellKind.Landing,rise); break;
				case BuildKind.Chain:
					int length = (d-gap*(count-1))/count;
					if(w < 96 || length < 80) throw new ArgumentException("Chain needs width 96 and depth " + (count*96-16) + " or more.");
					for(int i=0;i<count;i++)
					{
						int start=i*(length+gap);
						Add(0,start,w,i==count-1 ? d-start : length);
						if(i+1<count) Add((w-door)/2,start+length,door,gap,CellKind.Passage);
					}
					break;
				case BuildKind.Loop:
					if(w < 256 || d < 256) throw new ArgumentException("Three-room loop needs at least 256 × 256.");
					int x=(w-gap)/2, y=(d-gap)/2;
					Add(0,0,w,y);
					Add(0,y+gap,x,d-y-gap);
					Add(x+gap,y+gap,w-x-gap,d-y-gap);
					Add((x-80)/2,y,80,gap,CellKind.Passage);
					Add(x+gap+(w-x-gap-80)/2,y,80,gap,CellKind.Passage);
					Add(x,y+gap+(d-y-gap-80)/2,gap,80,CellKind.Passage);
					break;
				case BuildKind.Hub:
					int bay = (w-(count-1)*gap)/count;
					if(bay < 96 || d < 224) throw new ArgumentException("Hub needs width " + (112*count-16) + " and depth 224 or more.");
					Add(0,0,w,96);
					for(int i=0;i<count;i++)
					{
						int start=i*(bay+gap);
						Add(start+(bay-64)/2,96,64,gap,CellKind.Passage);
						Add(start,112,i==count-1 ? w-start : bay,d-112);
					}
					break;
			}
			if(Neck>0)
			{
				foreach(var c in Cells) { var rect=c.Bounds; rect.Offset(0,Neck); c.Bounds=rect; }
				Add(EntryX,0,EntryWidth,Neck,HasDoor ? CellKind.Door : CellKind.Passage);
			}
			BuildEdges();
		}

		// Split only at actual junctions. Clockwise edges put the new sector on the right.
		private void BuildEdges()
		{
			var corners = Cells.Select(c => new[] { c.Bounds.Location, new Point(c.Bounds.Left,c.Bounds.Bottom),
				new Point(c.Bounds.Right,c.Bounds.Bottom), new Point(c.Bounds.Right,c.Bounds.Top) }).ToArray();
			var all = corners.SelectMany(p=>p).Distinct().ToArray();
			for(int index=0;index<corners.Length;index++)
			for(int j=0;j<4;j++)
			{
				Point a=corners[index][j], b=corners[index][(j+1)%4];
				var cuts=all.Where(p => p.X>=Math.Min(a.X,b.X) && p.X<=Math.Max(a.X,b.X) &&
					p.Y>=Math.Min(a.Y,b.Y) && p.Y<=Math.Max(a.Y,b.Y)).OrderBy(p=>Math.Abs(p.X-a.X)+Math.Abs(p.Y-a.Y)).ToArray();
				for(int k=1;k<cuts.Length;k++)
				{
					Point u=cuts[k-1],v=cuts[k];
					var shared=Edges.Find(e=>e.A==v && e.B==u);
					if(shared==null) Edges.Add(new Edge { A=u,B=v,Front=index });
					else
					{
						shared.Back=index;
						// Call from the landing or far room, facing the moving sector.
						if(Cells[shared.Front].Type==CellKind.Lift || Cells[shared.Front].Type==CellKind.Door)
						{
							shared.A=u; shared.B=v; shared.Back=shared.Front; shared.Front=index;
						}
					}
				}
			}
		}

		public static string Check(string name, int width, int depth, int rise, int count, int wallWidth)
		{
			var p=new BlockPlan((BuildKind)Enum.Parse(typeof(BuildKind),name),width,depth,rise,count,wallWidth);
			var seen=new HashSet<int>{0};
			for(int i=0;i<p.Cells.Count;i++)
			foreach(var e in p.Edges.Where(e=>e.Back>=0))
			{
				if(seen.Contains(e.Front)) seen.Add(e.Back);
				if(seen.Contains(e.Back)) seen.Add(e.Front);
				if(Math.Abs(p.Cells[e.Front].Floor-p.Cells[e.Back].Floor)>16) throw new Exception("Unreachable step");
			}
			if(seen.Count!=p.Cells.Count || p.Edges.Count(e=>e.A.Y==0 && e.B.Y==0)!=(p.Kind==BuildKind.Balcony?3:1)) throw new Exception("Disconnected block");
			return p.Cells.Count + "/" + p.Edges.Count(e=>e.Back>=0);
		}
	}
}
