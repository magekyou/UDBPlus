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

		// A sparse overlay stays visible across textured surfaces. Clip each line
		// before generating dashes so cost depends on the viewport, not map size.
		private static readonly CodeImp.DoomBuilder.Rendering.PixelColor PlaneInk=RGB(86,221,244);
		private string planeReadout;

		private void GuideLine(PointF p,PointF q,bool strong)
		{
			double len=Math.Sqrt((q.X-p.X)*(q.X-p.X)+(q.Y-p.Y)*(q.Y-p.Y));
			if(len<0.0001) return;
			double x=(q.X-p.X)/len,y=(q.Y-p.Y)/len;
			double lo=double.NegativeInfinity,hi=double.PositiveInfinity;
			if(!ClipGuide(p.X,x,0,camera.Width,ref lo,ref hi) ||
			   !ClipGuide(p.Y,y,36,camera.Height-30,ref lo,ref hi)) return;
			double pitch=strong?23:21;
			for(double d=lo;d<hi;d+=pitch)
			{
				double end=Math.Min(hi,d+(strong?17:5));
				var a=new PointF((float)(p.X+d*x),(float)(p.Y+d*y));
				var b=new PointF((float)(p.X+end*x),(float)(p.Y+end*y));
				if(strong) Stroke(a,b,3.6f,Ink);
				Stroke(a,b,strong?1.9f:1.1f,strong?PlaneInk:RGB(64,156,183));
			}
		}

		private static bool ClipGuide(double pos,double dir,double min,double max,ref double lo,ref double hi)
		{
			if(Math.Abs(dir)<1e-8) return pos>=min && pos<=max;
			double a=(min-pos)/dir,b=(max-pos)/dir;
			lo=Math.Max(lo,Math.Min(a,b));hi=Math.Min(hi,Math.Max(a,b));
			return lo<hi;
		}

		private void PlaneGrid(Vector2D origin,Vector2D focus,Vector2D normal,Vector2D along,double step,int z)
		{
			var center=V(camera.Unproject(camera.Width/2,camera.Height/2,z));
			double offset=Vector2D.DotProduct(center-origin,normal);
			double radius=0;
			foreach(int x in new[]{0,camera.Width}) foreach(int y in new[]{0,camera.Height})
				radius=Math.Max(radius,Math.Abs(Vector2D.DotProduct(V(camera.Unproject(x,y,z))-center,normal)));
			double scale=camera.Zoom*Math.Sin(camera.Tilt*Math.PI/180);
			while(step*scale<56) step*=2;
			double start=Math.Ceiling((offset-radius)/step)*step;
			double cursor=Vector2D.DotProduct(focus-origin,normal);
			for(double v=start;v<=offset+radius;v+=step)
			{
				if(Math.Abs(v-cursor)*scale<8) continue;
				var a=center+normal*(v-offset);var b=a+along*(256/camera.Zoom);
				GuideLine(camera.Project(a.x,a.y,z),camera.Project(b.x,b.y,z),false);
			}
			var tip=focus+along*(256/camera.Zoom);
			GuideLine(camera.Project(focus.x,focus.y,z),camera.Project(tip.x,tip.y,z),true);
		}

		// Intersect the actual wall triangles with the drawing elevation, including slopes.
		private void TraceWall(Surface f,int z)
		{
			double low=Math.Min(f.A.Z,Math.Min(f.B.Z,f.C.Z)),high=Math.Max(f.A.Z,Math.Max(f.B.Z,f.C.Z));
			if(z<low || z>high || high-low<0.0001) return;
			PointF a=PointF.Empty,b=PointF.Empty;int count=0;
			Slice(f.A,f.B,z,ref a,ref b,ref count);
			Slice(f.B,f.C,z,ref a,ref b,ref count);
			Slice(f.C,f.A,z,ref a,ref b,ref count);
			if(count<2) return;
			Stroke(a,b,4,Ink);Stroke(a,b,2.2f,Mint);
		}

		private static void Slice(Node a,Node b,int z,ref PointF first,ref PointF last,ref int count)
		{
			if(a.Z==b.Z || z<Math.Min(a.Z,b.Z) || z>Math.Max(a.Z,b.Z)) return;
			double t=(z-a.Z)/(b.Z-a.Z);
			var p=new PointF((float)(a.Screen.X+t*(b.Screen.X-a.Screen.X)),(float)(a.Screen.Y+t*(b.Screen.Y-a.Screen.Y)));
			if(count==0) {first=p; count=1;}
			else if(p!=first) {last=p;count=2;}
		}

		private void DrawWorkPlane()
		{
			planeReadout=null;
			var plugin=BuilderPlug.Me;
			if(!plugin.WorkFloor.HasValue || CellsActive || camera.Height<180) return;
			int z=plugin.WorkFloor.Value;
			var g=General.Map.Grid;
			var origin=new Vector2D(g.GridOriginX,g.GridOriginY);
			var u=new Vector2D(1,0).GetRotated(g.GridRotate);
			var v=new Vector2D(-u.y,u.x);
			var focus=plugin.FloorAnchor;
			if(mouse.X>0 && mouse.X<camera.Width-78 && mouse.Y>36 && mouse.Y<camera.Height-30)
			{
				focus=V(camera.Unproject(mouse.X,mouse.Y,z));
				if(General.Interface.SnapToGrid) focus=g.SnappedToGrid(focus);
			}
			double step=Math.Max(0.125,g.GridSizeF);
			PlaneGrid(origin,focus,u,v,step,z);
			PlaneGrid(origin,focus,v,u,step,z);
			foreach(var face in faces) if(face.Wall) TraceWall(face,z);
			var cursor=camera.Project(focus.x,focus.y,z);
			Dot(cursor,5,Ink);Dot(cursor,3,PlaneInk);

			double nearest=double.MaxValue;
			foreach(var dir in new[]{u,v,u*(-1),v*(-1)})
			{
				double distance=double.MaxValue,floor=0;
				foreach(var edge in outlines)
				{
					var a=edge.Item1;var b=edge.Item2;
					var start=a.XY-focus;var end=b.XY-focus;
					double t,d;
					if(!IsoCamera.GuideHit(start.x,start.y,end.x,end.y,dir.x,dir.y,out t,out d) || d>=distance) continue;
					var xy=focus+dir*d;
					var side=edge.Item3;
					var sd=a.XY==side.Start.Position?side.Front:side.Back;
					if(sd==null || sd.IsDisposed) continue;
					// On a shared edge, compare against the room the ray is entering.
					if(sd.Other!=null && Visible(sd.Other.Sector) &&
						(end.x-start.x)*dir.y-(end.y-start.y)*dir.x>0) continue;
					distance=d;
					floor=Sector.GetFloorPlane(sd.Sector).GetZ(xy);
				}
				if(distance==double.MaxValue) continue;
				var hit=focus+dir*distance;
				var p=camera.Project(hit.x,hit.y,z);var foot=camera.Project(hit.x,hit.y,floor);
				if(p.X<0 || p.X>camera.Width || p.Y<36 || p.Y>camera.Height-30) continue;
				double delta=z-floor;
				bool level=Math.Abs(delta)<0.01;
				var color=level?Mint:Gold;
				if(!level)
				{
					Stroke(p,foot,3,Ink);Stroke(p,foot,1.5f,Gold);
					Dot(foot,4,Ink);Dot(foot,2,Gold);
				}
				Dot(p,5,Ink);Dot(p,3,color);
				if(distance>=nearest) continue;
				nearest=distance;
				planeReadout="Z "+z+"    /    Nearest edge floor "+Math.Round(floor,1)+"    /    "+
					(level?"Level":Math.Abs(delta).ToString("0.#")+(delta>0?" above":" below"));
			}
			Flush();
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
			if(planeReadout!=null && camera.Width>655)
			{
				Panel(camera.Width/2-173,38,346,25,Ink);
				Text(camera.Width/2,41,planeReadout,PlaneInk);
			}
			if(!CellsActive && p.X>38 && p.X<camera.Width-38 && p.Y>46 && p.Y<camera.Height-46)
			{
				Stroke(new PointF(p.X-12,p.Y),new PointF(p.X+12,p.Y),4,Ink);
				Stroke(new PointF(p.X-12,p.Y),new PointF(p.X+12,p.Y),2,Mint);
				Dot(p,3,Mint);
			}
			Flush();
		}
	}
}
