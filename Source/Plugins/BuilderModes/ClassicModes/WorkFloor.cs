using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	// Stitching can replace either side of a line, including the stationary neighbor.
	internal sealed class BoundaryRepair
	{
		private readonly Dictionary<Sidedef,Sidedef> before=new Dictionary<Sidedef,Sidedef>();
		private readonly Dictionary<Sidedef,Sector> owners=new Dictionary<Sidedef,Sector>();
		private readonly HashSet<Linedef> moved=new HashSet<Linedef>();
		internal BoundaryRepair(IEnumerable<Linedef> lines)
		{
			foreach(var side in General.Map.Map.Sidedefs) {before[side]=side.Other;owners[side]=side.Sector;}
			foreach(var l in lines) if(!l.IsDisposed) moved.Add(l);
		}
		internal void Finish()
		{
			var changed=new List<Sidedef>();
			foreach(var side in General.Map.Map.Sidedefs)
			{
				Sidedef neighbor;
				if(moved.Contains(side.Line) || !before.TryGetValue(side,out neighbor) || neighbor!=side.Other || owners[side]!=side.Sector || (neighbor!=null && (!owners.ContainsKey(neighbor) || owners[neighbor]!=neighbor.Sector)))
					changed.Add(side);
			}
			Fill(changed);
		}
		internal static void Fill(IEnumerable<Sidedef> boundaries)
		{
			var options=General.Map.Options;
			bool changed=false;
			foreach(var side in boundaries.Distinct())
			{
				if(side==null || side.IsDisposed) continue;
				if(side.MiddleRequired())
				{
					if(side.LongMiddleTexture!=MapSet.EmptyLongName) continue;
					string name=ExposedWalls.Middle();
					if(name!=null) {side.SetTextureMid(name);changed=true;}
					continue;
				}
				if(side.LongHighTexture==MapSet.EmptyLongName && side.HighRequired())
				{
					string name=ExposedWalls.Choose(side.HighTexture,true,options.OverrideTopTexture,options.DefaultTopTexture,ExposedWalls.Middle());
					if(name!=null) {side.SetTextureHigh(name);changed=true;}
				}
				if(side.LongLowTexture==MapSet.EmptyLongName && side.LowRequired())
				{
					string name=ExposedWalls.Choose(side.LowTexture,true,options.OverrideBottomTexture,options.DefaultBottomTexture,ExposedWalls.Middle());
					if(name!=null) {side.SetTextureLow(name);changed=true;}
				}
			}
			if(changed) General.Map.Data.UpdateUsedTextures();
		}
	}

	public partial class BuilderPlug
	{
		private ToolStripButton floorButton;
		internal int? WorkFloor {get; private set;}
		internal Vector2D FloorAnchor {get; private set;}

		private void InitFloor()
		{
			floorButton=new ToolStripButton("Z auto") {DisplayStyle=ToolStripItemDisplayStyle.Text,
				ToolTipText="Drawing floor from last click. Click here to return to automatic heights."};
			floorButton.Click+=(s,e)=>{ResetFloor();if(InOrbit) iso.RequestFrame();General.Interface.FocusDisplay();};
			General.Interface.AddButton(floorButton,ToolbarSection.Views);
		}

		private void ResetFloor()
		{
			WorkFloor=null;
			if(floorButton!=null) floorButton.Text="Z auto";
		}

		internal void PickFloor(object item,Vector2D at)
		{
			if(item==null || OutsideOrbit(item)) return;
			var room=item as Sector;
			var vertex=item as Vertex;
			var line=item as Linedef;
			if(vertex!=null) at=vertex.Position;
			if(room==null)
			{
				var edges=vertex!=null?vertex.Linedefs.AsEnumerable():new[]{line};
				var choices=edges.Where(l=>l!=null && !l.IsDisposed)
					.SelectMany(l=>new[]{l.Front,l.Back}).Where(s=>s!=null && !s.IsDisposed && !OutsideOrbit(s.Sector))
					.Select(s=>s.Sector).Distinct().ToList();
				if(choices.Count==0) return;
				if(InOrbit) room=iso.ClosestFloor(choices,at);
				else
				{
					var under=General.Map.Map.GetSectorByCoordinates(at);
					room=choices.Contains(under)?under:choices[0];
				}
			}
			if(room==null || room.IsDisposed) return;
			if(line!=null) at=line.NearestOnLine(at);
			double z=Sector.GetFloorPlane(room).GetZ(at);
			if(double.IsNaN(z) || z<short.MinValue || Math.Round(z)>=short.MaxValue) return;
			WorkFloor=(int)Math.Round(z);
			FloorAnchor=at;
			floorButton.Text="Z "+WorkFloor.Value.ToString("+0;-0;0");
			if(InOrbit) iso.RequestFrame();
		}

		public static int NewCeiling(int floor,int ceiling,int next,bool fixedCeiling)
		{
			if(fixedCeiling && ceiling>next) return ceiling;
			return (int)Math.Min(short.MaxValue,(long)next+Math.Max(1L,(long)ceiling-floor));
		}

		internal void SetDrawingHeight(Sector s)
		{
			if(!WorkFloor.HasValue) return;
			int z=WorkFloor.Value;
			s.CeilHeight=NewCeiling(s.FloorHeight,s.CeilHeight,z,General.Map.Options.OverrideCeilingHeight);
			s.FloorHeight=z;
		}

		internal bool DrawAtFloor(IList<DrawnVertex> points,bool useOverrides,bool align)
		{
			var map=General.Map.Map;
			var old=WorkFloor.HasValue?new HashSet<Sector>(map.Sectors):null;
			if(!Tools.DrawLines(points,useOverrides,align)) return false;
			if(old!=null)
			{
				bool closed=points.Count>2 && points[0].pos==points[points.Count-1].pos;
				var made=map.Sectors.Where(s=>!old.Contains(s) && (closed || s.Marked || points.Count>2 && s.Sidedefs.Any(sd=>sd.Other==null && sd.Line.Marked))).ToList();
				foreach(var room in made) SetDrawingHeight(room);
				BoundaryRepair.Fill(made.SelectMany(s=>s.Sidedefs).SelectMany(sd=>new[]{sd,sd.Other}));
			}
			return true;
		}
	}

	internal sealed partial class IsoSession
	{
		internal Sector ClosestFloor(List<Sector> choices,Vector2D at)
		{
			double z=lockedZ;
			if(target.HasValue && target.Value.Wall && choices.Contains(target.Value.Room))
				return target.Value.Room;
			return choices.OrderBy(s=>Math.Abs((roofs?Sector.GetCeilingPlane(s):Sector.GetFloorPlane(s)).GetZ(at)-z)).First();
		}

		private void DrawFloorGuide()
		{
			var plugin=BuilderPlug.Me;
			if(!plugin.WorkFloor.HasValue || camera.Height<280) return;
			int z=plugin.WorkFloor.Value;
			var at=plugin.FloorAnchor;
			var p=camera.Project(at.x,at.y,z);
			float x=24,y=camera.Height*0.52f;
			int low=Math.Min(0,z),high=Math.Max(0,z);
			foreach(var s in General.Map.Map.Sectors)
			{
				low=Math.Min(low,s.FloorHeight);
				high=Math.Max(high,s.CeilHeight);
			}
			double span=Math.Max(1.0,(double)high-low);
			float mark=y+43-(float)((z-low)*86/span);
			float zero=y+43-(float)((0-low)*86/span);
			Panel(9,y-51,28,102,Ink);
			Stroke(new PointF(x,y-43),new PointF(x,y+43),2,Muted);
			Stroke(new PointF(x-5,zero),new PointF(x+5,zero),2,White);
			Stroke(new PointF(x-10,mark),new PointF(x+10,mark),3,Mint);
			Panel(38,mark-11,88,23,Ink);
			Text(82,mark-9,"Z "+z.ToString("+0;-0;0"),Mint);
			if(!CellsActive && p.X>38 && p.X<camera.Width-38 && p.Y>46 && p.Y<camera.Height-46)
			{
				Stroke(new PointF(p.X-26,p.Y),new PointF(p.X+26,p.Y),4,Ink);
				Stroke(new PointF(p.X-26,p.Y),new PointF(p.X+26,p.Y),2,Mint);
				Dot(p,3,Mint);
			}
			Flush();
		}
	}
}
