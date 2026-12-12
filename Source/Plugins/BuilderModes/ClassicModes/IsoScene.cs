using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Rendering;

namespace CodeImp.DoomBuilder.BuilderModes
{
	internal sealed partial class IsoSession
	{
		private struct Node
		{
			internal Vector2D XY;
			internal double Z,Depth;
			internal PointF Screen;
		}
		private struct Surface
		{
			internal Node A,B,C;
			internal int Color;
			internal double Depth;
			internal bool Wall;
		}
		private readonly List<Surface> faces=new List<Surface>();
		private readonly List<FlatVertex> batch=new List<FlatVertex>();
		private readonly HashSet<Thing> shownThings=new HashSet<Thing>();
		private readonly List<TextLabel> labels=new List<TextLabel>();
		private readonly Dictionary<Vertex,Node> handles=new Dictionary<Vertex,Node>();
		private readonly Dictionary<Thing,Node> actors=new Dictionary<Thing,Node>();
		private int labelIndex;
		private static readonly PixelColor Ink=RGB(16,23,34), Muted=RGB(151,176,198), White=RGB(231,243,248),
			Mint=RGB(87,232,199), Gold=RGB(255,190,83), Coral=RGB(255,113,105), Sky=RGB(133,187,247);
		private static PixelColor RGB(int r,int g,int b) {return new PixelColor(255,(byte)r,(byte)g,(byte)b);}
		private static Vector2D V(PointF p) {return new Vector2D(p.X,p.Y);}
		private Node Make(Vector2D xy,double z)
		{
			return new Node {XY=xy,Z=z,Screen=camera.Project(xy.x,xy.y,z),Depth=camera.Depth(xy.x,xy.y,z)};
		}

		private Vector2D Pick(Point p,out double height,out bool hit)
		{
			height=dragging?lockedZ:baseZ; hit=false;
			if(Mode is EditSelectionMode) {height=baseZ;hit=true;return V(camera.Unproject(p.X,p.Y,baseZ));}
			if(!dragging)
			{
				double nearest=double.MaxValue;
				Vector2D result=new Vector2D();
				foreach(var f in faces)
				{
					double u,v;
					if(!IsoCamera.Barycentric(p,f.A.Screen,f.B.Screen,f.C.Screen,out u,out v)) continue;
					double w=1-u-v,d=w*f.A.Depth+u*f.B.Depth+v*f.C.Depth;
					if(d>=nearest) continue;
					nearest=d;
					result=f.A.XY*w+f.B.XY*u+f.C.XY*v;
					height=w*f.A.Z+u*f.B.Z+v*f.C.Z;
					hit=true;
				}
				// Hit handles before faces. Use the same projected positions as the drawing pass.
				if(Mode is LinedefsMode || Mode is VerticesMode)
				{
					double limit=36;
					foreach(var edge in outlines)
					{
						var a=edge.Item1;var b=edge.Item2;
						double dx=b.Screen.X-a.Screen.X,dy=b.Screen.Y-a.Screen.Y;
						double len=dx*dx+dy*dy;
						if(len<0.0001) continue;
						double t=Math.Max(0,Math.Min(1,((p.X-a.Screen.X)*dx+(p.Y-a.Screen.Y)*dy)/len));
						double ex=p.X-a.Screen.X-t*dx,ey=p.Y-a.Screen.Y-t*dy;
						double dist=ex*ex+ey*ey;
						if(dist>=limit) continue;
						limit=dist;hit=true;result=a.XY+(b.XY-a.XY)*t;height=a.Z+(b.Z-a.Z)*t;
					}
				}
				double radius=81;
				IEnumerable<Node> candidates=Mode is ThingsMode?actors.Values.AsEnumerable():handles.Values.AsEnumerable();
				if(Mode is ThingsMode || Mode is VerticesMode || Mode is LinedefsMode)
				foreach(var n in candidates)
				{
					double dx=n.Screen.X-p.X,dy=n.Screen.Y-p.Y,dist=dx*dx+dy*dy;
					if(dist>=radius) continue;
					radius=dist; result=n.XY; height=n.Z; hit=true;
				}
				if(hit) return result;
			}
			return V(camera.Unproject(p.X,p.Y,height));
		}

		private void Triangle(Node a,Node b,Node c,PixelColor shade,bool wall=false)
		{
			faces.Add(new Surface {A=a,B=b,C=c,Color=shade.ToInt(),Wall=wall,Depth=(a.Depth+b.Depth+c.Depth)/3});
		}
		private void Emit(PointF p,int c) {batch.Add(new FlatVertex {x=p.X,y=p.Y,z=1,c=c});}
		private void Stroke(PointF a,PointF b,float width,PixelColor color)
		{
			float x=b.X-a.X,y=b.Y-a.Y;
			double len=Math.Sqrt(x*x+y*y);
			if(len<0.01 || double.IsNaN(len)) return;
			float dx=(float)(-y*width/(2*len)),dy=(float)(x*width/(2*len));
			var p=new PointF(a.X+dx,a.Y+dy); var q=new PointF(b.X+dx,b.Y+dy);
			var r=new PointF(b.X-dx,b.Y-dy); var s=new PointF(a.X-dx,a.Y-dy);
			int c=color.ToInt();
			Emit(p,c);Emit(q,c);Emit(r,c);Emit(p,c);Emit(r,c);Emit(s,c);
		}
		private void Dot(PointF p,float size,PixelColor c)
		{
			Stroke(new PointF(p.X-size,p.Y),new PointF(p.X+size,p.Y),2*size,c);
		}
		private void Flush()
		{
			// Keep uploads bounded on very large selections.
			if(batch.Count<=60000) { if(batch.Count>0) renderer.RenderGeometry(batch.ToArray(),null,false); }
			else for(int i=0;i<batch.Count;i+=60000)
				renderer.RenderGeometry(batch.GetRange(i,Math.Min(60000,batch.Count-i)).ToArray(),null,false);
			batch.Clear();
		}
		private void Text(double x,double y,string value,PixelColor color)
		{
			if(labelIndex==labels.Count) labels.Add(new TextLabel {TransformCoords=false,DrawBackground=false});
			var label=labels[labelIndex++];
			label.Text=value; label.Location=new Vector2D(x,y); label.Color=color;
			renderer.RenderText((ITextLabel)label);
		}
		private void Panel(float x,float y,float w,float h,PixelColor color)
		{
			renderer.RenderRectangleFilled(new RectangleF(x,y,w,h),color,false);
		}

		internal void Render()
		{
			if(rendering || stopped || Mode==null || display.ClientSize.Width<4 || display.ClientSize.Height<4) return;
			rendering=true;
			try
			{
				camera.Width=display.ClientSize.Width; camera.Height=display.ClientSize.Height;
				labelIndex=0;
				if(!renderer.StartOverlay(true)) return;
				try
				{
					if(!Active)
					{
						Panel(0,0,camera.Width,36,Ink);
						Text(camera.Width/2,8,"ISO    /    Drag a box around rooms or click a floor     ·     Esc cancels",Mint);
						if(gesture==Gesture.Box)
							renderer.RenderRectangle(new RectangleF(Math.Min(anchor.X,mouse.X),Math.Min(anchor.Y,mouse.Y),
								Math.Abs(anchor.X-mouse.X),Math.Abs(anchor.Y-mouse.Y)),2,Mint,false);
						return;
					}
					Panel(0,0,camera.Width,camera.Height,Ink);
					BuildScene();
					DrawScene();
					DrawControls();
				}
				finally {renderer.Finish();}
			}
			finally {rendering=false;}
		}

		private readonly List<Tuple<Node,Node,Linedef>> outlines=new List<Tuple<Node,Node,Linedef>>();
		private void Handle(Vertex vertex,Node node)
		{
			Node old;
			if(!handles.TryGetValue(vertex,out old) || old.Z<node.Z) handles[vertex]=node;
		}
		private void BuildScene()
		{
			faces.Clear(); handles.Clear(); shownThings.Clear(); outlines.Clear(); actors.Clear(); batch.Clear();
			var highlighted=Mode.HighlightedObject;
			var sectors=General.Map.Map.Sectors.Where(Visible).ToList();
			foreach(var s in sectors)
			{
				var floor=Sector.GetFloorPlane(s); var ceiling=Sector.GetCeilingPlane(s);
				int light=Math.Max(0,Math.Min(255,s.Brightness))/6;
				var fill=s==highlighted?RGB(79,130,153):s.Selected?RGB(49,110,107):RGB(29+light,46+light,65+light);
				if(s.Triangles!=null)
				{
					var tri=s.Triangles.Vertices;
					for(int i=0;i+2<tri.Count;i+=3)
						Triangle(Make(tri[i],floor.GetZ(tri[i])),Make(tri[i+1],floor.GetZ(tri[i+1])),Make(tri[i+2],floor.GetZ(tri[i+2])),fill);
				}
				foreach(var side in s.Sidedefs)
				{
					var l=side.Line;
					var va=side.IsFront?l.Start:l.End;var vb=side.IsFront?l.End:l.Start;
					var a=Make(va.Position,floor.GetZ(va.Position));var b=Make(vb.Position,floor.GetZ(vb.Position));
					Handle(va,a);Handle(vb,b);
					outlines.Add(Tuple.Create(a,b,l));
					// Remove camera-facing outer walls so the nearest rooms stay accessible.
					if(b.Screen.X<=a.Screen.X || camera.Tilt>=89.99) continue;
					double za=ceiling.GetZ(va.Position),zb=ceiling.GetZ(vb.Position);
					if(side.Other!=null && Visible(side.Other.Sector))
					{
						var adjacent=Sector.GetFloorPlane(side.Other.Sector);
						za=Math.Min(za,adjacent.GetZ(va.Position)); zb=Math.Min(zb,adjacent.GetZ(vb.Position));
					}
					if(za<=a.Z && zb<=b.Z) continue;
					var c=Make(vb.Position,Math.Max(zb,b.Z));var d=Make(va.Position,Math.Max(za,a.Z));
					var shade=l==highlighted?RGB(170,122,69):l.Selected?RGB(44,115,106):
						(a.Depth<b.Depth?RGB(48,66,86):RGB(40,54,72));
					Triangle(a,b,c,shade,true); Triangle(a,c,d,shade,true);
				}
			}
			foreach(var l in extra.Where(l=>!l.IsDisposed && l.Front==null && l.Back==null))
			{
				var a=Make(l.Start.Position,baseZ);var b=Make(l.End.Position,baseZ);
				outlines.Add(Tuple.Create(a,b,l)); Handle(l.Start,a); Handle(l.End,b);
			}
			foreach(var v in loose.Where(v=>!v.IsDisposed && !handles.ContainsKey(v))) Handle(v,Make(v.Position,baseZ));
			foreach(var t in General.Map.ThingsFilter.VisibleThings)
			{
				if(t.IsDisposed) continue;
				Vector2D at=t.Position;
				var sector=sectors.FirstOrDefault(s=>s.BBox.Contains((float)at.x,(float)at.y) && s.Intersect(at));
				if(sector==null && !objects.Contains(t)) continue;
				shownThings.Add(t);
				actors[t]=Make(at,(sector==null?baseZ:Sector.GetFloorPlane(sector).GetZ(at))+t.Position.z);
			}
		}

		private void DrawScene()
		{
			var highlight=Mode.HighlightedObject;
			double step=Math.Max(0.125,General.Map.Grid.GridSizeF);
			while(step*camera.Zoom<15) step*=2;
			var focus=camera.Unproject(camera.Width/2,camera.Height/2,baseZ);
			double reach=(camera.Width+camera.Height)*2/camera.Zoom;
			var grid=RGB(26,38,52);
			// Background reference grid on the lowest work plane.
			double start=Math.Floor((focus.X-reach)/step)*step;
			for(double x=start;x<focus.X+reach;x+=step)
				Stroke(camera.Project(x,focus.Y-reach,baseZ),camera.Project(x,focus.Y+reach,baseZ),1,grid);
			start=Math.Floor((focus.Y-reach)/step)*step;
			for(double y=start;y<focus.Y+reach;y+=step)
				Stroke(camera.Project(focus.X-reach,y,baseZ),camera.Project(focus.X+reach,y,baseZ),1,grid);
			faces.Sort((a,b)=>b.Depth.CompareTo(a.Depth));
			foreach(var f in faces)
			{
				Emit(f.A.Screen,f.Color); Emit(f.B.Screen,f.Color); Emit(f.C.Screen,f.Color);
				if(!f.Wall) FloorGrid(f,step);
			}
			foreach(var outline in outlines)
			{
				var l=outline.Item3;
				var color=l==highlight?Gold:l.Selected?Mint:l.Action!=0?Coral:l.Back==null?White:Muted;
				Stroke(outline.Item1.Screen,outline.Item2.Screen,l==highlight?3:l.Selected?2:1.4f,color);
				if(Mode is LinedefsMode && l.Length*camera.Zoom>28 && outline.Item1.XY==l.Start.Position)
				{
					var d=l.End.Position-l.Start.Position;
					var mid=(l.Start.Position+l.End.Position)*0.5;
					var tip=mid+new Vector2D(d.y,-d.x)*(9/(camera.Zoom*l.Length));
					double z=(outline.Item1.Z+outline.Item2.Z)*0.5;
					Stroke(camera.Project(mid.x,mid.y,z),camera.Project(tip.x,tip.y,z),1.5f,color);
				}
			}
			foreach(var pair in actors)
			{
				var t=pair.Key; var n=pair.Value;
				var color=t==highlight?Gold:t.Selected?Mint:t.Type==1?White:Coral;
				double r=Math.Max(4/camera.Zoom,Math.Min(96,t.Size));
				var prev=camera.Project(n.XY.x+r,n.XY.y,n.Z);
				for(int i=1;i<=16;i++)
				{
					double a=i*Math.PI/8;
					var next=camera.Project(n.XY.x+r*Math.Cos(a),n.XY.y+r*Math.Sin(a),n.Z);
					Stroke(prev,next,1.6f,color);prev=next;
				}
				double direction=t.AngleDoom*Math.PI/180;
				Stroke(n.Screen,camera.Project(n.XY.x+1.25*r*Math.Cos(direction),n.XY.y+1.25*r*Math.Sin(direction),n.Z),2,color);
				Dot(n.Screen,2,color);
			}
			if(Mode is VerticesMode || Mode is LinedefsMode || Mode is DrawGeometryMode || Mode is DragGeometryMode)
			foreach(var pair in handles)
			{
				var v=pair.Key;
				var p=pair.Value.Screen;
				float r=v==highlight?5:Mode is VerticesMode?3.5f:2;
				Dot(p,r+1,Ink); Dot(p,r,v==highlight?Gold:v.Selected?Mint:White);
			}
			if(Mode.IsSelecting)
			{
				var rect=Mode.SelectionRect;
				var a=camera.Project(rect.Left,rect.Top,lockedZ); var b=camera.Project(rect.Right,rect.Top,lockedZ);
				var c=camera.Project(rect.Right,rect.Bottom,lockedZ); var d=camera.Project(rect.Left,rect.Bottom,lockedZ);
				Stroke(a,b,2,Mint); Stroke(b,c,2,Mint); Stroke(c,d,2,Mint); Stroke(d,a,2,Mint);
			}
			var transform=Mode as EditSelectionMode;
			if(transform!=null && transform.OrbitCorners!=null && transform.OrbitCorners.Length==4)
			{
				var corners=transform.OrbitCorners;
				for(int i=0;i<4;i++)
				{
					var a=corners[i]; var b=corners[(i+1)%4];
					var p=camera.Project(a.x,a.y,baseZ); var q=camera.Project(b.x,b.y,baseZ);
					Stroke(p,q,2,Mint); Dot(p,5,Gold);
					Dot(new PointF((p.X+q.X)/2,(p.Y+q.Y)/2),5,Mint);
				}
			}
			var drawing=Mode as DrawGeometryMode;
			if(drawing!=null && Mode.MouseMapPos.IsFinite())
			{
				var gridMode=drawing as DrawGridMode;
				var paths=gridMode==null?null:gridMode.OrbitGrid;
				if(paths==null) paths=new List<Vector2D[]> {drawing.OrbitPreview()};
				foreach(var path in paths)
				{
					var floor=path.Length==0?null:General.Map.Map.GetSectorByCoordinates(path[0]);
					double workZ=Visible(floor)?floor.FloorHeight:baseZ;
					for(int i=0;i<path.Length;i++)
					{
						var p=camera.Project(path[i].x,path[i].y,workZ);
						if(i!=0) Stroke(camera.Project(path[i-1].x,path[i-1].y,workZ),p,2,Gold);
						Dot(p,3,Gold);
					}
				}
			}
			Flush();
		}

		private static void Cut(Node a,Node b,bool x,double value,ref PointF first,ref PointF last,ref int count)
		{
			double i=x?a.XY.x:a.XY.y,j=x?b.XY.x:b.XY.y;
			if((i<=value)==(j<=value)) return;
			double f=(value-i)/(j-i);
			var p=new PointF((float)(a.Screen.X+(b.Screen.X-a.Screen.X)*f),(float)(a.Screen.Y+(b.Screen.Y-a.Screen.Y)*f));
			if(count++==0) first=p; else last=p;
		}
		private void FloorGrid(Surface f,double step)
		{
			if(General.Map.Grid.GridRotate!=0) return;
			for(int axis=0;axis<2;axis++)
			{
				bool x=axis==0;
				double a=x?f.A.XY.x:f.A.XY.y,b=x?f.B.XY.x:f.B.XY.y,c=x?f.C.XY.x:f.C.XY.y;
				double start=Math.Min(a,Math.Min(b,c)),end=Math.Max(a,Math.Max(b,c));
				double origin=x?General.Map.Grid.GridOriginX:General.Map.Grid.GridOriginY;
				while((end-start)/step>256) step*=2;
				for(double v=origin+Math.Ceiling((start-origin)/step)*step;v<end;v+=step)
				{
					PointF p=PointF.Empty,q=PointF.Empty; int n=0;
					Cut(f.A,f.B,x,v,ref p,ref q,ref n);Cut(f.B,f.C,x,v,ref p,ref q,ref n);Cut(f.C,f.A,x,v,ref p,ref q,ref n);
					if(n==2) Stroke(p,q,0.8f,RGB(56,77,91));
				}
			}
		}

		private void DrawControls()
		{
			int w=camera.Width,h=camera.Height;
			Panel(0,0,w,36,Ink);
			Text(56,7,"ISO",Mint);
			Text(w/2,7,Mode.Attributes.DisplayName+"     /     "+Math.Round(camera.Yaw)+"° orbit     "+Math.Round(camera.Tilt)+"° elevation     /     Grid "+General.Map.Grid.GridSizeF,White);
			string[] tools={"PAN","ZOOM","ORBIT","FIT"};
			for(int i=0;i<4;i++)
			{
				bool hover=mouse.X>w-78 && mouse.Y>=54+i*40 && mouse.Y<94+i*40;
				Panel(w-78,54+i*40,74,37,hover?RGB(47,93,97):RGB(30,49,65));
				Text(w-41,63+i*40,tools[i],i==2?Mint:White);
			}
			if(w>550 && h>300)
			{
				var origin=new PointF(57,102);
				var north=camera.Project(camera.X,camera.Y+32/camera.Zoom,camera.Z);
				var east=camera.Project(camera.X+32/camera.Zoom,camera.Y,camera.Z);
				north=new PointF(origin.X+north.X-w*0.5f,origin.Y+north.Y-h*0.5f);
				east=new PointF(origin.X+east.X-w*0.5f,origin.Y+east.Y-h*0.5f);
				Stroke(origin,north,2,Mint);Stroke(origin,east,2,Sky);Dot(origin,3,White);Flush();
				Text(north.X,north.Y-17,"N",Mint);Text(east.X,east.Y-17,"E",Sky);
				var item=Mode.HighlightedObject;
				string detail="";
				if(item is Vertex) {var v=(Vertex)item; detail="Vertex "+v.Index+"    X "+Math.Round(v.Position.x,2)+"    Y "+Math.Round(v.Position.y,2);}
				if(item is Linedef) {var l=(Linedef)item; detail="Line "+l.Index+"    "+Math.Round(l.Length,1)+" u    /    Ctrl+Shift+B   Build";}
				if(item is Sector) {var s=(Sector)item; detail="Sector "+s.Index+"    Floor "+s.FloorHeight+"    Ceiling "+s.CeilHeight;}
				if(item is Thing) {var t=(Thing)item; detail="Thing "+t.Index+"    Type "+t.Type;}
				if(detail.Length>0 && !IsHidden(item))
				{
					Panel(12,h-68,354,31,Ink);
					Text(189,h-62,detail,Gold);
				}
			}
			Panel(0,h-30,w,30,Ink);
			Text(w/2,h-26,w>850?"Middle drag   Orbit      ·      Shift + middle   Pan      ·      Wheel   Zoom      ·      V   L   S   T   Tools      ·      Ctrl+Shift+I   Return":"Middle drag   Orbit     ·     Wheel   Zoom     ·     Ctrl+Shift+I   Return",Muted);
		}
	}
}
