using System;
using CodeImp.DoomBuilder.Data;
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
			internal float U,V;
		}
		private struct Surface
		{
			internal Node A,B,C;
			internal int Color;
			internal double Depth;
			internal Sector Room;
			internal Sidedef Side;
			internal Part Kind;
			internal ImageData Image;
			internal bool Wall {get {return Side!=null;}}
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
			target=null;
			if(Mode is DrawGeometryMode && BuilderPlug.Me.WorkFloor.HasValue)
			{
				height=BuilderPlug.Me.WorkFloor.Value; hit=true;
				return V(camera.Unproject(p.X,p.Y,height));
			}
			if(!dragging) grab=PointF.Empty;
			Node actor;
			if(!dragging && Mode is ThingsMode && PickSprite(p,out actor))
			{
				grab=new PointF(p.X-actor.Screen.X,p.Y-actor.Screen.Y);
				height=actor.Z; hit=true; return actor.XY;
			}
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
					nearest=d; target=f;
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
						target=null;limit=dist;hit=true;result=a.XY+(b.XY-a.XY)*t;height=a.Z+(b.Z-a.Z)*t;
					}
				}
				double radius=81;
				IEnumerable<Node> candidates=Mode is ThingsMode?actors.Values.AsEnumerable():handles.Values.AsEnumerable();
				if(Mode is ThingsMode || Mode is VerticesMode || Mode is LinedefsMode)
				foreach(var n in candidates)
				{
					double dx=n.Screen.X-p.X,dy=n.Screen.Y-p.Y,dist=dx*dx+dy*dy;
					if(dist>=radius) continue;
					target=null;radius=dist; result=n.XY; height=n.Z; hit=true;
				}
				if(hit) return result;
			}
			return V(camera.Unproject(p.X-grab.X,p.Y-grab.Y,height));
		}

		private enum Part { Floor, Ceiling, Upper, Middle, Lower }
		private bool roofs;
		private Surface? target;
		private static string Material(Sector s,Sidedef side,Part part)
		{
			switch(part)
			{
				case Part.Floor:return s.FloorTexture;
				case Part.Ceiling:return s.CeilTexture;
				case Part.Upper:return side.HighTexture;
				case Part.Lower:return side.LowTexture;
				default:return side.MiddleTexture;
			}
		}

		private void PaintFace(Surface f)
		{
			if(stopped || f.Room.IsDisposed || (f.Side!=null && f.Side.IsDisposed)) return;
			string old=Material(f.Room,f.Side,f.Kind);
			string name=f.Wall?General.Interface.BrowseTexture(display,old):General.Interface.BrowseFlat(display,old);
			if(stopped || string.IsNullOrEmpty(name) || name==old || f.Room.IsDisposed || (f.Side!=null && f.Side.IsDisposed)) return;
			General.Map.UndoRedo.CreateUndo("Change ISO "+f.Kind+" texture");
			switch(f.Kind)
			{
				case Part.Floor:f.Room.SetFloorTexture(name);break;
				case Part.Ceiling:f.Room.SetCeilTexture(name);break;
				case Part.Upper:f.Side.SetTextureHigh(name);break;
				case Part.Lower:f.Side.SetTextureLow(name);break;
				default:f.Side.SetTextureMid(name);break;
			}
			General.Map.Map.Update();
			General.Map.Data.UpdateUsedTextures();
			General.Map.IsChanged=true;
			General.Interface.RefreshInfo();
			General.Interface.RedrawDisplay();
		}

		private void Triangle(Node a,Node b,Node c,PixelColor shade,Sector room,Sidedef side,Part kind,ImageData image)
		{
			faces.Add(new Surface {A=a,B=b,C=c,Color=shade.ToInt(),Room=room,Side=side,Kind=kind,Image=image,
				Depth=(a.Depth+b.Depth+c.Depth)/3});
		}
		private static Node UV(Node n,double u,double v,ImageData image)
		{
			n.U=(float)(u/(image==null || image.ScaledWidth<=0?64:image.ScaledWidth));
			n.V=(float)(v/(image==null || image.ScaledHeight<=0?64:image.ScaledHeight));
			return n;
		}
		private void Wall(Sidedef side,Part kind,Node a,Node b,double topA,double topB,PixelColor shade)
		{
			if(topA<=a.Z && topB<=b.Z) return;
			var s=side.Sector;
			string name=Material(s,side,kind);
			var image=string.IsNullOrEmpty(name)||name=="-"?null:General.Map.Data.GetTextureImage(name);
			if(image==null) shade=RGB(255,102,45);
			var c=Make(b.XY,Math.Max(topB,b.Z));var d=Make(a.XY,Math.Max(topA,a.Z));
			var line=side.Line;
			double reference=s.CeilHeight;
			if(kind==Part.Upper && !line.IsFlagSet(General.Map.Config.UpperUnpeggedFlag)) reference=side.Other.Sector.CeilHeight;
			if(kind==Part.Lower && !line.IsFlagSet(General.Map.Config.LowerUnpeggedFlag)) reference=side.Other.Sector.FloorHeight;
			if(kind==Part.Middle && line.IsFlagSet(General.Map.Config.LowerUnpeggedFlag)) reference=s.FloorHeight;
			double x=side.OffsetX,y=side.OffsetY+reference;
			a=UV(a,x,y-a.Z,image); b=UV(b,x+line.Length,y-b.Z,image);
			c=UV(c,x+line.Length,y-c.Z,image); d=UV(d,x,y-d.Z,image);
			Triangle(a,b,c,shade,s,side,kind,image); Triangle(a,c,d,shade,s,side,kind,image);
		}
		private void Emit(Node n,int color)
		{
			batch.Add(new FlatVertex {x=n.Screen.X,y=n.Screen.Y,z=1,c=color,u=n.U,v=n.V});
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
		private void Flush(ImageData image=null)
		{
			// Keep uploads bounded on very large selections.
			if(batch.Count<=60000) { if(batch.Count>0) renderer.RenderGeometry(batch.ToArray(),image,false); }
			else for(int i=0;i<batch.Count;i+=60000)
				renderer.RenderGeometry(batch.GetRange(i,Math.Min(60000,batch.Count-i)).ToArray(),image,false);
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
					if(pendingSprite || faces.Any(f=>f.Image!=null && !f.Image.IsImageLoaded))
					{
						if(loadFrames<50) imageTimer.Start();
					}
					else { imageTimer.Stop(); loadFrames=0; }
					DrawScene();
					DrawCells();
					DrawControls();
					DrawFloorGuide();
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
			sprites.Clear(); pictured.Clear(); pendingSprite=false; faces.Clear(); handles.Clear(); shownThings.Clear(); outlines.Clear(); actors.Clear(); batch.Clear();
			var highlighted=Mode.HighlightedObject;
			var sectors=General.Map.Map.Sectors.Where(Visible).ToList();
			foreach(var s in sectors)
			{
				var floor=Sector.GetFloorPlane(s); var ceiling=Sector.GetCeilingPlane(s);
				int light=Math.Max(64,Math.Min(255,s.Brightness+32));
				var fill=s==highlighted?RGB(168,216,255):s.Selected?RGB(124,255,201):RGB(light,light,light);
				if(s.Triangles!=null)
				{
					var tri=s.Triangles.Vertices;
					var plane=roofs?ceiling:floor;
					var kind=roofs?Part.Ceiling:Part.Floor;
					var image=General.Map.Data.GetFlatImage(Material(s,null,kind));
					for(int i=0;i+2<tri.Count;i+=3)
					{
						var p=tri[i];var q=tri[i+1];var r=tri[i+2];
						Triangle(UV(Make(p,plane.GetZ(p)),p.x,-p.y,image),UV(Make(q,plane.GetZ(q)),q.x,-q.y,image),
							UV(Make(r,plane.GetZ(r)),r.x,-r.y,image),fill,s,null,kind,image);
					}
				}
				foreach(var side in s.Sidedefs)
				{
					var l=side.Line;
					var va=side.IsFront?l.Start:l.End;var vb=side.IsFront?l.End:l.Start;
					var a=Make(va.Position,floor.GetZ(va.Position));var b=Make(vb.Position,floor.GetZ(vb.Position));
					double za=ceiling.GetZ(a.XY),zb=ceiling.GetZ(b.XY);
					var oa=roofs?Make(a.XY,za):a;var ob=roofs?Make(b.XY,zb):b;
					Handle(va,oa);Handle(vb,ob);
					outlines.Add(Tuple.Create(oa,ob,l));
					if(roofs || b.Screen.X<=a.Screen.X || camera.Tilt>=89.99) continue;
					int brightness=a.Depth<b.Depth?light:light*9/10;
					var shade=l==highlighted?RGB(255,204,120):l.Selected?RGB(124,255,201):RGB(brightness,brightness,brightness);
					if(side.Other==null)
					{
						Wall(side,Part.Middle,a,b,za,zb,shade);
						continue;
					}
					var other=side.Other.Sector;
					var low=Sector.GetFloorPlane(other); var high=Sector.GetCeilingPlane(other);
					double la=Math.Min(za,low.GetZ(a.XY)),lb=Math.Min(zb,low.GetZ(b.XY));
					if(!other.HasSkyFloor) Wall(side,Part.Lower,a,b,la,lb,shade);
					var ua=Make(a.XY,IsoCamera.UpperBase(a.Z,za,la,high.GetZ(a.XY)));
					var ub=Make(b.XY,IsoCamera.UpperBase(b.Z,zb,lb,high.GetZ(b.XY)));
					if(!other.HasSkyCeiling) Wall(side,Part.Upper,ua,ub,za,zb,shade);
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
				AddActor(t,sector,at);
			}
		}

				private sealed class Billboard
		{
			internal Thing Thing;
			internal Node Origin;
			internal ImageData Image;
			internal RectangleF Bounds;
			internal bool Mirror,Flip;
			internal int Color;
			internal List<RectangleF> Mask;
		}

		private readonly List<Billboard> sprites=new List<Billboard>();
		private readonly HashSet<Thing> pictured=new HashSet<Thing>();
		private readonly Dictionary<ImageData,List<RectangleF>> masks=new Dictionary<ImageData,List<RectangleF>>();
		private bool pendingSprite;
		private PointF grab;

		// The classic overlay draws opaque triangles. Cache the visible runs instead
		// of drawing a rectangular background over the room around each sprite.
		private List<RectangleF> Mask(ImageData image)
		{
			List<RectangleF> mask;
			if(masks.TryGetValue(image,out mask)) return mask;
			mask=new List<RectangleF>();
			int w=image.GetAlphaTestWidth(),h=image.GetAlphaTestHeight();
			if(w<=0 || h<=0) return mask;
			for(int y=0;y<h;y++)
			{
				int x=0;
				while(x<w)
				{
					while(x<w && !image.AlphaTestPixel(x,y)) x++;
					int left=x;
					while(x<w && image.AlphaTestPixel(x,y)) x++;
					if(x>left) mask.Add(RectangleF.FromLTRB((float)left/w,(float)y/h,(float)x/w,(float)(y+1)/h));
				}
			}
			masks[image]=mask;
			return mask;
		}

		private void AddActor(Thing t,Sector sector,Vector2D at)
		{
			var info=General.Map.Data.GetThingInfo(t.Type);
			double z=(sector==null?baseZ:Sector.GetFloorPlane(sector).GetZ(at))+t.Position.z;
			if(info.AbsoluteZ) z=t.Position.z;
			else if(info.Hangs && sector!=null) z=Sector.GetCeilingPlane(sector).GetZ(at)-info.Height-t.Position.z;
			var origin=actors[t]=Make(at,z);
			if(roofs || info.SpriteFrame==null || info.SpriteFrame.Length==0) return;
			var frame=info.SpriteFrame[IsoCamera.SpriteIndex(camera.Yaw,t.AngleDoom,info.SpriteFrame.Length)];
			if(string.IsNullOrEmpty(frame.Sprite)) return;
			var image=General.Map.Data.GetSpriteImage(frame.Sprite);
			if(image==null || image.LoadFailed) return;
			if(!image.IsImageLoaded) { pendingSprite=true; return; }
			double sx=camera.Zoom*info.SpriteScale.Width*t.ScaleX,sy=camera.Zoom*info.SpriteScale.Height*t.ScaleY;
			double w=Math.Abs(sx)*image.ScaledWidth,h=Math.Abs(sy)*image.ScaledHeight;
			if(w<1 || h<1) return;
			double ox=image.OffsetX==int.MinValue?w/2:image.OffsetX*image.Scale.x*Math.Abs(sx);
			double oy=image.OffsetY==int.MinValue?h:image.OffsetY*image.Scale.y*Math.Abs(sy);
			var rect=new RectangleF((float)(origin.Screen.X-ox),(float)(origin.Screen.Y-oy),(float)w,(float)h);
			if(!rect.IntersectsWith(new RectangleF(0,0,camera.Width,camera.Height))) return;
			var mask=Mask(image);
			if(mask.Count==0) return;
			int light=info.Bright || sector==null?255:Math.Max(64,Math.Min(255,sector.Brightness+32));
			sprites.Add(new Billboard {Thing=t,Origin=origin,Image=image,Bounds=rect,Mask=mask,
				Mirror=frame.Mirror^(sx<0),Flip=sy<0,Color=RGB(light,light,light).ToInt()});
			pictured.Add(t);
		}

		private static Node Corner(Billboard b,float u,float v)
		{
			return new Node {U=u,V=v,Screen=new PointF(b.Bounds.Left+(b.Mirror?1-u:u)*b.Bounds.Width,
				b.Bounds.Top+(b.Flip?1-v:v)*b.Bounds.Height)};
		}

		private void DrawSprites()
		{
			Flush();
			sprites.Sort((a,b)=>b.Origin.Depth.CompareTo(a.Origin.Depth));
			ImageData image=null;
			foreach(var sprite in sprites)
			{
				if(image!=sprite.Image || batch.Count>=60000) {Flush(image);image=sprite.Image;}
				int color=sprite.Color;
				foreach(var r in sprite.Mask)
				{
					var a=Corner(sprite,r.Left,r.Top);var b=Corner(sprite,r.Right,r.Top);
					var c=Corner(sprite,r.Right,r.Bottom);var d=Corner(sprite,r.Left,r.Bottom);
					Emit(a,color);Emit(b,color);Emit(c,color);Emit(a,color);Emit(c,color);Emit(d,color);
				}
			}
			Flush(image);
		}

		private bool PickSprite(Point p,out Node origin)
		{
			for(int i=sprites.Count-1;i>=0;i--)
			{
				var b=sprites[i]; var r=b.Bounds;
				if(b.Thing.IsDisposed || !r.Contains(p.X,p.Y)) continue;
				float u=(p.X-r.Left)/r.Width,v=(p.Y-r.Top)/r.Height;
				if(!b.Mask.Any(run=>run.Contains(b.Mirror?1-u:u,b.Flip?1-v:v))) continue;
				origin=b.Origin;
				return true;
			}
			origin=new Node(); return false;
		}

		private void DrawScene()
		{
			var highlight=Mode.HighlightedObject;
			double step=Math.Max(0.125,General.Map.Grid.GridSizeF);
			while(step*camera.Zoom<(CellsActive?3:15)) step*=2;
			double gridZ=BuilderPlug.Me.WorkFloor??baseZ;
			var focus=camera.Unproject(camera.Width/2,camera.Height/2,gridZ);
			double reach=(camera.Width+camera.Height)*2/camera.Zoom;
			var grid=RGB(26,38,52);
			if(!BuilderPlug.Me.WorkFloor.HasValue || CellsActive || (General.Map.Grid.GridRotate==0 && General.Map.Grid.GridOriginX==0 && General.Map.Grid.GridOriginY==0))
			{
				// Suppress the old grid when it would compete with a shifted or rotated plane.
				double start=Math.Floor((focus.X-reach)/step)*step;
				for(double x=start;x<focus.X+reach;x+=step)
					Stroke(camera.Project(x,focus.Y-reach,gridZ),camera.Project(x,focus.Y+reach,gridZ),1,grid);
				start=Math.Floor((focus.Y-reach)/step)*step;
				for(double y=start;y<focus.Y+reach;y+=step)
					Stroke(camera.Project(focus.X-reach,y,gridZ),camera.Project(focus.X+reach,y,gridZ),1,grid);
			}
			faces.Sort((a,b)=>b.Depth.CompareTo(a.Depth));
			Flush();
			ImageData current=null;
			foreach(var f in faces)
			{
				if(current!=f.Image) { Flush(current); current=f.Image; }
				Emit(f.A,f.Color); Emit(f.B,f.Color); Emit(f.C,f.Color);
				if(!f.Wall && (CellsActive || (!BuilderPlug.Me.WorkFloor.HasValue && (Mode is DrawGeometryMode || Mode is VerticesMode || Mode is DragGeometryMode))))
				{
					Flush(current); FloorGrid(f,step); Flush();
				}
			}
			Flush(current);

			if(BuilderPlug.Me.EditingRooms!=null)
			foreach(var side in BuilderPlug.Me.EditingBoundary())
			{
				var plane=roofs?Sector.GetCeilingPlane(side.Sector):Sector.GetFloorPlane(side.Sector);
				var startPoint=side.Line.Start.Position;var endPoint=side.Line.End.Position;
				Stroke(camera.Project(startPoint.x,startPoint.y,plane.GetZ(startPoint)),
					camera.Project(endPoint.x,endPoint.y,plane.GetZ(endPoint)),5f,BuilderPlug.BuildOutline);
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
			DrawWorkPlane();
			DrawSprites();
			foreach(var pair in actors)
			{
				var t=pair.Key; var n=pair.Value;
				if(pictured.Contains(t) && t!=highlight && !t.Selected) continue;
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
					double workZ=BuilderPlug.Me.WorkFloor??(Visible(floor)?floor.FloorHeight:baseZ);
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
			Text(w/2,7,(CellsActive?"CELLS   "+cells.Count+" selected":Mode.Attributes.DisplayName)+"     /     "+Math.Round(camera.Yaw)+"° orbit     "+Math.Round(camera.Tilt)+"° elevation     /     Grid "+General.Map.Grid.GridSizeF,White);
			string[] tools=CellsActive?new[]{"PAN","ZOOM","ORBIT","FIT",roofs?"FLOOR":"CEIL","CELLS","+8","-8","CUT"}:
				new[]{"PAN","ZOOM","ORBIT","FIT",roofs?"FLOOR":"CEIL","CELLS"};
			for(int i=0;i<tools.Length;i++)
			{
				bool hover=mouse.X>w-78 && mouse.Y>=54+i*40 && mouse.Y<94+i*40;
				Panel(w-78,54+i*40,74,37,hover?RGB(47,93,97):RGB(30,49,65));
				Text(w-41,63+i*40,tools[i],i==2 || (i==5 && CellsActive)?Mint:White);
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
				if(target.HasValue && target.Value.Wall && !target.Value.Side.IsDisposed && !dragging)
				{
					var f=target.Value;
					detail=f.Kind+"   "+Material(f.Room,f.Side,f.Kind)+"    /    Alt + RMB   Texture";
				}
				if(CellsActive)
				{
					var room=hoverCell.HasValue?Room(hoverCell.Value):null;
					detail=room==null?"Paint squares on a surface":stepSize+" x "+stepSize+"    Floor "+room.FloorHeight+"    Ceiling "+room.CeilHeight;
				}
				if(detail.Length>0 && (CellsActive || !IsHidden(item)))
				{
					Panel(12,h-68,354,31,Ink);
					Text(189,h-62,detail,Gold);
				}
			}
			Panel(0,h-30,w,30,Ink);
			Text(w/2,h-26,CellsActive?"LMB paint   RMB erase   PgUp/Dn height   Shift ceiling   Arrows shift   Ctrl+Arrows move   Enter cut   Esc clear":w>850?"Middle drag   Orbit      ·      Shift + middle   Pan      ·      Wheel   Zoom      ·      V   L   S   T   Tools      ·      Alt + RMB   Texture":"Middle drag   Orbit     ·     Wheel   Zoom     ·     Alt + RMB   Texture",Muted);
		}
	}
}
