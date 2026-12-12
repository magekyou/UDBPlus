using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CodeImp.DoomBuilder.Actions;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Types;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	// Ordered, reproducible vertex list. Wing vertices translate as one rigid group.
	internal static class ArenaOutline
	{
		internal static List<Point> Points(ArenaPlan arena,bool wing)
		{
			var result=new List<Point>(arena.Rim);
			if(!wing) return result;
			foreach(var plan in new[]{new BlockPlan(BuildKind.Balcony,320,ArenaPlan.DeckDepth,128,3,320),
				new BlockPlan(BuildKind.Loop,ArenaPlan.WingWidth,ArenaPlan.WingDepth,0,3,320)})
			{
				int start=arena.West+(plan.Kind==BuildKind.Loop?ArenaPlan.DeckDepth:0);
				foreach(var edge in plan.Edges)
				foreach(var p in new[]{edge.A,edge.B})
				{
					var v=new Point(-start-p.Y,p.X-plan.Width/2);
					if(!result.Contains(v)) result.Add(v);
				}
			}
			return result;
		}

		public static int Verify(int oldRadius,int nextRadius,int sides)
		{
			var a=new ArenaPlan(oldRadius*2,sides,0,0,0,0,true);
			var b=new ArenaPlan(nextRadius*2,sides,0,0,0,0,true);
			var first=Points(a,true); var second=Points(b,true);
			if(first.Distinct().Count()!=first.Count || second.Distinct().Count()!=first.Count || first.Count!=second.Count)
				throw new Exception("Vertex mismatch");
			for(int i=0;i<first.Count;i++)
			{
				if(i>0 && i<sides-1) continue;
				if(first[i].X-second[i].X!=b.West-a.West || first[i].Y!=second[i].Y)
					throw new Exception("Wing dimensions changed");
			}
			return first.Count;
		}
	}

	public partial class SectorsMode
	{
		[BeginAction("resizearena")]
		private void ResizeArena()
		{
			var sector=highlighted;
			if(sector==null || sector.IsDisposed || !General.Map.UDMF || !sector.Fields.ContainsKey("user_udbp_radius"))
			{
				General.Interface.DisplayStatus(StatusType.Warning,"Point inside a UDBPlus arena stamped in UDMF.");
				return;
			}
			int radius=sector.Fields.GetValue("user_udbp_radius",0);
			int sides=sector.Fields.GetValue("user_udbp_sides",0);
			bool wing=sector.Fields.GetValue("user_udbp_wing",0)==1;
			var center=new Vector2D(sector.Fields.GetValue("user_udbp_x",0),sector.Fields.GetValue("user_udbp_y",0));
			if(radius<(wing?384:128) || radius>4096 || sides<(wing?12:4) || sides>128)
			{
				General.Interface.DisplayStatus(StatusType.Warning,"Invalid stamp dimensions."); return;
			}
			using(var dialog=new Form {Text="UDBPlus    /    Resize arena",ClientSize=new Size(416,172),
				StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
				MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false})
			{
				var label=new Label {Text="New diameter (map units)"}; label.SetBounds(18,20,190,24);
				var size=new NumericUpDown {Minimum=wing?768:256,Maximum=8192,Increment=64,Value=radius*2};
				size.SetBounds(227,18,163,30);
				var info=new Label(); info.SetBounds(18,58,375,53);
				var ok=new Button {Text="Resize",DialogResult=DialogResult.OK}; ok.SetBounds(304,122,90,31);
				var cancel=new Button {Text="Cancel",DialogResult=DialogResult.Cancel}; cancel.SetBounds(204,122,90,31);
				dialog.Controls.AddRange(new Control[]{label,size,info,ok,cancel}); dialog.AcceptButton=ok; dialog.CancelButton=cancel;
				System.Action refresh=()=>{
					int next=(int)size.Value/2;
					ok.Enabled=next!=radius && (int)size.Value%2==0;
					info.Text=!ok.Enabled?"Choose a different even diameter.":
						"Reposition actors with the rim."+(wing?" Move the lift, balcony and rooms together.":"")+" One undo step.";
				};
				size.ValueChanged+=(s,e)=>refresh(); refresh();
				if(dialog.ShowDialog(General.Interface)!=DialogResult.OK || !ok.Enabled) return;
				try { ApplyArenaResize(sector,center,radius,(int)size.Value/2,sides,wing); }
				catch(InvalidOperationException ex) {General.Interface.DisplayStatus(StatusType.Warning,ex.Message);}
			}
		}

		private void ApplyArenaResize(Sector sector,Vector2D center,int radius,int next,int sides,bool wing)
		{
			var original=new ArenaPlan(radius*2,sides,0,0,0,0,wing);
			var revised=new ArenaPlan(next*2,sides,0,0,0,0,wing);
			var from=ArenaOutline.Points(original,wing);
			var to=ArenaOutline.Points(revised,wing);
			var map=General.Map.Map;
			var cfg=General.Map.Config;
			var group=new HashSet<Vertex>();
			var pending=new Queue<Vertex>();
			foreach(var sd in sector.Sidedefs) pending.Enqueue(sd.Line.Start);
			while(pending.Count>0)
			{
				var v=pending.Dequeue();
				if(!group.Add(v)) continue;
				if(group.Count>from.Count) break;
				foreach(var l in v.Linedefs) pending.Enqueue(l.Start==v?l.End:l.Start);
			}
			const string changed="The stamp outline has changed. Linked resizing was cancelled.";
			if(group.Count!=from.Count || to.Count!=from.Count || sector.Sidedefs.Count!=sides+(wing?2:0))
				throw new InvalidOperationException(changed);
			var moves=new Dictionary<Vertex,Vector2D>();
			for(int i=0;i<from.Count;i++)
			{
				var expected=center+new Vector2D(from[i].X,from[i].Y);
				var v=group.FirstOrDefault(vertex=>vertex.Position==expected);
				if(v==null || moves.ContainsKey(v)) throw new InvalidOperationException(changed);
				var destination=center+new Vector2D(to[i].X,to[i].Y);
				if(destination.x<cfg.LeftBoundary || destination.x>cfg.RightBoundary || destination.y<cfg.BottomBoundary || destination.y>cfg.TopBoundary)
					throw new InvalidOperationException("Outside map boundaries.");
				moves.Add(v,destination);
			}
			var lines=new HashSet<Linedef>(group.SelectMany(v=>v.Linedefs));
			var sectors=new HashSet<Sector>();
			foreach(var line in lines)
			{
				if(line.Front!=null) sectors.Add(line.Front.Sector);
				if(line.Back!=null) sectors.Add(line.Back.Sector);
			}
			if(sectors.Count!=(wing?12:1) || sectors.Any(s=>s.Sidedefs.Any(sd=>!lines.Contains(sd.Line))))
				throw new InvalidOperationException(changed);
			double extent=Math.Max(radius,next)+2;
			double left=center.x-(wing?Math.Max(original.West,revised.West)+ArenaPlan.DeckDepth+ArenaPlan.WingDepth+2:extent);
			var area=new ExtrusionBox(left,center.y-extent,center.x+extent,center.y-extent,0,2*extent);
			foreach(var l in map.Linedefs)
				if(!lines.Contains(l) && area.Blocked(l.Start.Position.x,l.Start.Position.y,l.End.Position.x,l.End.Position.y,false,false))
					throw new InvalidOperationException("Another structure is inside the resize area.");
			var actors=new Dictionary<Thing,Vector2D>();
			foreach(var t in map.Things)
			{
				Vector2D pos=t.Position;
				if(sector.Intersect(pos))
				{
					var scaled=(pos-center)*(next/(double)radius);
					var dest=new Vector2D(Math.Round(scaled.x),Math.Round(scaled.y));
					for(int i=0;i<sides;i++)
					{
						var a=revised.Rim[i]; var b=revised.Rim[(i+1)%sides];
						double dx=b.X-a.X,dy=b.Y-a.Y;
						if((dest.x-a.X)*dy-(dest.y-a.Y)*dx<t.Size*(Math.Abs(dx)+Math.Abs(dy)))
							throw new InvalidOperationException("An actor would overlap the rim.");
					}
					if(actors.Any(pair=>Math.Abs(pair.Value.x-center.x-dest.x)<t.Size+pair.Key.Size &&
						Math.Abs(pair.Value.y-center.y-dest.y)<t.Size+pair.Key.Size))
						throw new InvalidOperationException("Actors would overlap. Increase the diameter.");
					actors.Add(t,center+dest);
				}
				else if(wing && sectors.Any(s=>s!=sector && s.Intersect(pos)))
					actors.Add(t,pos+new Vector2D(original.West-revised.West,0));
				else if(pos.x>=left-t.Size && pos.x<=center.x+extent+t.Size && Math.Abs(pos.y-center.y)<=extent+t.Size)
					throw new InvalidOperationException("An unrelated thing is in the resize area.");
			}
			General.Map.UndoRedo.CreateUndo("Resize UDBPlus arena");
			try
			{
				foreach(var pair in moves) pair.Key.Move(pair.Value);
				foreach(var pair in actors) pair.Key.Move(pair.Value);
				sector.Fields.BeforeFieldsChange();
				sector.Fields["user_udbp_radius"]=new UniValue(UniversalType.Integer,next);
				map.Update(); General.Map.ThingsFilter.Update(); General.Map.IsChanged=true;
			}
			catch(Exception ex)
			{
				General.Map.UndoRedo.WithdrawUndo();
				throw new InvalidOperationException("Resize reverted. "+ex.Message);
			}
			CreateBlockmap(); SetupLabels(); UpdateEffectLabels(); UpdateSelectedLabels();
			UpdateOverlay(); UpdateOverlaySurfaces(); General.Interface.RedrawDisplay();
			General.Interface.DisplayStatus(StatusType.Action,"Arena diameter "+next*2+" units.");
		}
	}
}
