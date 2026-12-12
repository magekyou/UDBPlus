using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CodeImp.DoomBuilder.Actions;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	public partial class SectorsMode
	{
		[BeginAction("arenastamp")]
		private void ArenaStamp()
		{
			if(!mousemappos.IsFinite()) return;
			var cursor=General.Interface.SnapToGrid?General.Map.Grid.SnappedToGrid(mousemappos):mousemappos;
			var center=new Vector2D(Math.Round(cursor.x),Math.Round(cursor.y));
			General.Settings.FindDefaultDrawSettings();
			using(var dialog=new ArenaWindow(center))
			{
				if(dialog.ShowDialog(General.Interface)!=DialogResult.OK || dialog.Plan==null) return;
				var map=General.Map.Map;
				General.Map.UndoRedo.CreateUndo("Stamp arena");
				try
				{
					var sector=map.CreateSector();
					if(sector==null) throw new InvalidOperationException("No sector slots.");
					sector.FloorHeight=General.Settings.DefaultFloorHeight;
					sector.CeilHeight=General.Settings.DefaultCeilingHeight;
					sector.Brightness=General.Settings.DefaultBrightness;
					sector.SetFloorTexture(General.Settings.DefaultFloorTexture);
					sector.SetCeilTexture(General.Settings.DefaultCeilingTexture);
					var vertices=dialog.Plan.Rim.Select(p=>map.CreateVertex(center+new Vector2D(p.X,p.Y))).ToArray();
					if(vertices.Any(v=>v==null)) throw new InvalidOperationException("Vertex limit reached.");
					for(int i=0;i<vertices.Length;i++)
					{
						var line=map.CreateLinedef(vertices[i],vertices[(i+1)%vertices.Length]);
						if(line==null) throw new InvalidOperationException("Line limit reached.");
						var side=map.CreateSidedef(line,true,sector);
						if(side==null) throw new InvalidOperationException("Side limit reached.");
						side.SetTextureMid(General.Settings.DefaultTexture);
						line.ApplySidedFlags();
					}
					foreach(var p in dialog.Plan.Actors)
						AddArenaThing(center+new Vector2D(p.X,p.Y),dialog.ActorType,(int)Math.Round(Math.Atan2(-p.Y,-p.X)*180/Math.PI+360)%360);
					if(dialog.Start) AddArenaThing(center,1,0);
					map.Update();
					General.Map.ThingsFilter.Update();
					General.Map.Data.UpdateUsedTextures();
					General.Map.IsChanged=true;
				}
				catch(Exception ex)
				{
					General.Map.UndoRedo.WithdrawUndo();
					General.Interface.DisplayStatus(StatusType.Warning,"Arena reverted. "+ex.Message);
					return;
				}
				CreateBlockmap(); SetupLabels(); UpdateEffectLabels(); UpdateSelectedLabels();
				UpdateOverlay(); UpdateOverlaySurfaces(); General.Interface.RedrawDisplay();
				General.Interface.DisplayStatus(StatusType.Action,"Arena created with "+dialog.Plan.Actors.Count+" actors.");
			}
		}

		private static void AddArenaThing(Vector2D position,int type,int angle)
		{
			var t=General.Map.Map.CreateThing();
			if(t==null) throw new InvalidOperationException("Thing limit reached.");
			General.Settings.ApplyDefaultThingSettings(t);
			t.Type=type; t.Move(position); t.Rotate(angle); t.UpdateConfiguration();
		}
	}

	internal sealed class ArenaWindow : Form
	{
		private readonly NumericUpDown diameter,sides,count,actor,lane,seed;
		private readonly Panel preview=new Panel();
		private readonly Label status=new Label();
		private readonly Button build=new Button();
		private readonly CheckBox player=new CheckBox();
		private readonly Vector2D center;
		internal ArenaPlan Plan;
		internal bool Start {get {return player.Checked;}}
		internal int ActorType {get {return (int)actor.Value;}}
		internal ArenaWindow(Vector2D pos)
		{
			center=pos; Text="UDBPlus    /    Arena stamp";
			FormBorderStyle=FormBorderStyle.FixedDialog; ShowInTaskbar=false;
			StartPosition=FormStartPosition.CenterParent; MinimizeBox=false; MaximizeBox=false;
			Font=new Font("Segoe UI",10); ClientSize=new Size(698,484);
			BackColor=Color.FromArgb(23,36,50); ForeColor=Color.White;
			diameter=Field("Diameter",16,256,8192,1152,64);
			sides=Field("Sides",73,4,128,32,4);
			count=Field("Actor count",130,0,256,20,1);
			actor=Field("Thing type",187,1,65535,3001,1);
			lane=Field("Clear perimeter",244,0,2048,128,16);
			seed=Field("Layout seed",301,0,99999,1,1);
			player.Text="Add player 1 at center"; player.SetBounds(18,360,203,30);
			player.Enabled=General.Map.Data.GetThingInfoEx(1)!=null && !General.Map.Map.Things.Any(t=>t.Type==1);
			player.Checked=player.Enabled; Controls.Add(player);
			preview.SetBounds(218,18,462,370); preview.BackColor=Color.FromArgb(13,23,33); Controls.Add(preview);
			status.SetBounds(18,408,456,66); Controls.Add(status);
			build.SetBounds(584,416,94,38); build.Text="Stamp"; build.ForeColor=Color.Black;
			build.FlatStyle=FlatStyle.Flat; build.BackColor=Color.Aquamarine; build.DialogResult=DialogResult.OK;
			var cancel=new Button {Text="Cancel",DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
			cancel.SetBounds(482,416,94,38); Controls.Add(build); Controls.Add(cancel);
			AcceptButton=build; CancelButton=cancel;
			foreach(var n in new[]{diameter,sides,count,actor,lane,seed}) n.ValueChanged+=(s,e)=>RefreshPlan();
			player.CheckedChanged+=(s,e)=>RefreshPlan();
			preview.Paint+=PaintArena; RefreshPlan();
		}
		private NumericUpDown Field(string title,int y,int min,int max,int value,int step)
		{
			var label=new Label {Text=title,ForeColor=Color.Aquamarine};
			label.SetBounds(18,y,182,23); Controls.Add(label);
			var n=new NumericUpDown {Minimum=min,Maximum=max,Increment=step,Value=value};
			n.SetBounds(18,y+22,180,26); Controls.Add(n); return n;
		}
		private void RefreshPlan()
		{
			Plan=null;
			try
			{
				var info=General.Map.Data.GetThingInfoEx(ActorType);
				if(count.Value>0 && (info==null || ActorType==1)) throw new ArgumentException("Choose a known non-player thing type, or set count to zero.");
				int height=General.Settings.DefaultCeilingHeight-General.Settings.DefaultFloorHeight;
				if(height<64 || (count.Value>0 && height<info.Height)) throw new ArgumentException("Increase default sector headroom.");
				int r=count.Value==0?0:Math.Max(1,(int)Math.Ceiling(info.Radius));
				Plan=new ArenaPlan((int)diameter.Value,(int)sides.Value,(int)count.Value,(int)lane.Value,r,(int)seed.Value);
				var cfg=General.Map.Config; var map=General.Map.Map;
				var limits=General.Map.FormatInterface;
				int n=Plan.Rim.Count;
				if(map.Sectors.Count>=limits.MaxSectors || map.Vertices.Count>limits.MaxVertices-n ||
					map.Linedefs.Count>limits.MaxLinedefs-n || map.Sidedefs.Count>limits.MaxSidedefs-n ||
					map.Things.Count>limits.MaxThings-Plan.Actors.Count-(Start?1:0))
					throw new ArgumentException("Arena exceeds map format limits.");
				int buffer=Plan.Radius+2;
				if(center.x-buffer<cfg.LeftBoundary || center.x+buffer>cfg.RightBoundary ||
					center.y-buffer<cfg.BottomBoundary || center.y+buffer>cfg.TopBoundary)
					throw new ArgumentException("Outside map boundaries.");
				if(map.GetSectorByCoordinates(center)!=null || map.Linedefs.Any(l=>l.DistanceTo(center,true)<buffer) ||
					map.Things.Any(t=>(((Vector2D)t.Position)-center).GetLength()<buffer+2*t.Size))
					throw new ArgumentException("Stamp in empty space. The footprint overlaps the map.");
				status.ForeColor=Color.Aquamarine;
				status.Text="Center "+center.x+", "+center.y+"   /   "+(count.Value==0?"Empty":count.Value+" × "+info.Title)+
					"\r\nGreen band reserves initial movement space.";
				build.Enabled=true;
			}
			catch(ArgumentException ex) {status.ForeColor=Color.Orange; status.Text=ex.Message; build.Enabled=false;}
			preview.Invalidate();
		}
		private void PaintArena(object sender,PaintEventArgs e)
		{
			if(Plan==null) return;
			var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
			float scale=166f/Plan.Radius;
			g.TranslateTransform(231,185);
			var rim=Plan.Rim.Select(p=>new PointF(p.X*scale,-p.Y*scale)).ToArray();
			using(var band=new SolidBrush(Color.FromArgb(35,81,74))) g.FillPolygon(band,rim);
			float inner=Math.Max(0,1f-(float)(Plan.Lane/(Plan.Radius*Math.Cos(Math.PI/Plan.Rim.Count))));
			if(inner>0) using(var floor=new SolidBrush(Color.FromArgb(22,49,48)))
				g.FillPolygon(floor,rim.Select(p=>new PointF(p.X*inner,p.Y*inner)).ToArray());
			g.DrawPolygon(build.Enabled?Pens.Aquamarine:Pens.Orange,rim);
			float r=Math.Max(2,Plan.ActorRadius*scale);
			foreach(var p in Plan.Actors) g.FillEllipse(Brushes.Orange,p.X*scale-r,-p.Y*scale-r,2*r,2*r);
			if(Start) g.FillPolygon(Brushes.White,new[]{new Point(8,0),new Point(-5,5),new Point(-5,-5)});
		}
	}
}
