using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows.Forms;
using CodeImp.DoomBuilder.Controls;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Config;
using CodeImp.DoomBuilder.Editing;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	public partial class BuilderPlug
	{
		private BuildShelf shelf;
		private Docker buildDocker;
		private ToolStripButton buildsButton;
		private void InitBuilds()
		{
			shelf=new BuildShelf();
			buildDocker=new Docker("builds","Builds",shelf);
			buildsButton=new ToolStripButton("Builds") { DisplayStyle=ToolStripItemDisplayStyle.Text };
			buildsButton.Click+=(s,e)=>{if(General.Map!=null) General.Interface.SelectDocker(buildDocker);};
			General.Interface.AddButton(buildsButton,ToolbarSection.Views);
		}
	}

	// The R4350 SDK exposes prefab insertion but keeps the active manager and
	// native prefab writer internal. Resolve them only when a build is requested.
	internal static class NativeBuild
	{
		private const BindingFlags Private=BindingFlags.NonPublic;
		internal static MethodInfo Writer {get{return typeof(CopyPasteManager).GetMethod("MakePrefab",Private|BindingFlags.Static);}}
		internal static PropertyInfo Manager {get{return typeof(General).Assembly.GetType("CodeImp.DoomBuilder.MapManager").GetProperty("CopyPaste",Private|BindingFlags.Instance);}}
		internal static bool Capturing {get;private set;}
		internal static byte[] Capture()
		{
			Capturing=true;
			try { return CaptureSelection(); }
			finally { Capturing=false; }
		}
		private static byte[] CaptureSelection()
		{
			using(var data=(MemoryStream)Writer.Invoke(null,null))
			{
				if(data==null || data.Length==0) throw new InvalidOperationException("UDB could not copy this selection.");
				return data.ToArray();
			}
		}
		internal static void Insert(byte[] bytes)
		{
			var manager=(CopyPasteManager)Manager.GetValue(General.Map,null);
			using(var data=new MemoryStream(bytes,false))
				manager.InsertPrefabStream(data,new PasteOptions {ChangeTags=PasteOptions.TAGS_RENUMBER});
		}
	}

	internal sealed class SavedBuild
	{
		internal string FileName,Title;
		internal int Count;
		internal PointF[] Lines;
		internal HashSet<Sector> Source;
		internal HashSet<Thing> Things;
		public override string ToString(){return Title+"   ·   "+Count;}
		internal static SavedBuild Read(string file,out byte[] bytes,bool load)
		{
			using(var r=new BinaryReader(File.OpenRead(file)))
			{
				if(r.ReadInt32()!=0x55444231) throw new InvalidDataException();
				var item=new SavedBuild {FileName=file,Title=r.ReadString(),Count=r.ReadInt32()};
				int n=r.ReadInt32();
				if(n<2 || n%2!=0 || n>2000000 || n*8L>r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException();
				item.Lines=new PointF[n];
				for(int i=0;i<n;i++) item.Lines[i]=new PointF(r.ReadSingle(),r.ReadSingle());
				int length=r.ReadInt32();
				if(length<1 || length!=r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException();
				bytes=load?r.ReadBytes(length):null;
				return item;
			}
		}
		internal void Write(byte[] bytes)
		{
			string temp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
			using(var w=new BinaryWriter(File.Create(temp)))
			{
				w.Write(0x55444231);w.Write(Title);w.Write(Count);w.Write(Lines.Length);
				foreach(var p in Lines) {w.Write(p.X);w.Write(p.Y);}
				w.Write(bytes.Length);w.Write(bytes);
			}
			if(File.Exists(FileName)) File.Replace(temp,FileName,FileName+".previous");
			else File.Move(temp,FileName);
		}
	}

	internal sealed class BuildShelf : UserControl
	{
		private readonly ListBox list=new ListBox{Dock=DockStyle.Fill,IntegralHeight=false,HorizontalScrollbar=true};
		private readonly TextBox title=new TextBox{Dock=DockStyle.Fill,MaxLength=64};
		private readonly Panel preview=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(21,33,47)};
		private readonly Label note=new Label{Dock=DockStyle.Fill,AutoEllipsis=true};
		private SavedBuild Current {get{return list.SelectedItem as SavedBuild;}}
		private SavedBuild recent;
		private UndoSnapshot ticket;
		private byte[] placed;
		private string folder;

		internal BuildShelf()
		{
			Dock=DockStyle.Fill;AutoScroll=true;
			var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=10,Padding=new Padding(5),MinimumSize=new Size(192,436)};
			layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
			for(int i=0;i<10;i++) layout.RowStyles.Add(i==1?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,i==0?24:i==2?110:i==3?29:i==9?66:33));
			AddWide(layout,new Label {Text="SAVED BUILDS",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0);
			AddWide(layout,list,1);AddWide(layout,preview,2);AddWide(layout,title,3);
			AddButton(layout,"Save new",0,4,()=>Save(null,Selected()));
			AddButton(layout,"Update",1,4,()=>Save(RequireItem(),Selected()));
			AddButton(layout,"+ Sectors",0,5,()=>Modify(true));
			AddButton(layout,"− Sectors",1,5,()=>Modify(false));
			AddButton(layout,"Select source",0,6,()=>SelectSource(RequireItem()));
			AddButton(layout,"Remove",1,6,Remove);
			AddButton(layout,"Place copy",0,7,()=>Place(RequireItem(),false));
			AddButton(layout,"Move last",1,7,()=>Place(RequireItem(),true));
			var lift=new Button {Text="Lift selected sectors",Dock=DockStyle.Fill};
			lift.Click+=(s,e)=>Run(Lift);
			AddWide(layout,lift,8);AddWide(layout,note,9);Controls.Add(layout);
			list.SelectedIndexChanged+=(s,e)=>{ title.Text=Current==null?"":Current.Title;preview.Invalidate(); };
			list.DoubleClick+=(s,e)=>Run(()=>Place(RequireItem(),false));
			preview.Paint+=PaintPreview;
		}

		private static void AddWide(TableLayoutPanel table,Control control,int row)
		{
			table.Controls.Add(control,0,row);table.SetColumnSpan(control,2);
		}
		private void AddButton(TableLayoutPanel table,string text,int col,int row,System.Action action)
		{
			var button=new Button {Text=text,Dock=DockStyle.Fill};
			button.Click+=(s,e)=>Run(action);table.Controls.Add(button,col,row);
		}
		private void Run(System.Action action)
		{
			try
			{
				if(General.Map==null || !(General.Editing.Mode is BaseClassicMode) || General.Editing.Mode.Attributes.Volatile)
					throw new InvalidOperationException("Finish the current tool and return to 2D or ISO.");
				action();
				General.Interface.FocusDisplay();
			}
			catch(Exception e)
			{
				note.Text=e.GetBaseException().Message;
				General.Interface.DisplayStatus(StatusType.Warning,note.Text);
			}
		}
		internal void ClearMap()
		{
			ticket=null;recent=null;placed=null;list.Items.Clear();title.Clear();preview.Invalidate();
		}
		internal void Open()
		{
			ClearMap();
			try
			{
				var app=new DirectoryInfo(General.AppPath);
				var root=app.Parent;
				if(root!=null && root.Name=="GIT_Build") root=root.Parent;
				folder=Path.Combine(root!=null && File.Exists(Path.Combine(root.FullName,"Start-UDBPlus.cmd"))?root.FullName:app.FullName,"Builds");
				int bad=0;
				if(Directory.Exists(folder))
				foreach(var file in Directory.GetFiles(folder,"*.udbbuild").OrderByDescending(f=>File.GetLastWriteTimeUtc(f)))
				{
					try {byte[] unused;list.Items.Add(SavedBuild.Read(file,out unused,false));}
					catch(IOException){bad++;}
					catch(InvalidDataException){bad++;}
				}
				if(list.Items.Count>0) list.SelectedIndex=0;
				note.Text=bad>0?"Skipped "+bad+" unreadable builds.":"Select rooms in Sectors Mode. Name your build and click Save new.";
			}
			catch(Exception e){note.Text=e.Message;}
		}
		private void PaintPreview(object sender,PaintEventArgs e)
		{
			var item=Current;
			if(item==null || preview.Width<20 || preview.Height<20) return;
			var pts=item.Lines;
			float x=pts.Min(p=>p.X),y=pts.Min(p=>p.Y),w=pts.Max(p=>p.X)-x,h=pts.Max(p=>p.Y)-y;
			float scale=Math.Min((preview.Width-18)/Math.Max(1,w),(preview.Height-18)/Math.Max(1,h));
			e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
			using(var pen=new Pen(Color.FromArgb(90,226,204),1.5f))
			for(int i=0;i<pts.Length;i+=2)
			{
				var a=pts[i];var b=pts[i+1];
				float cx=preview.Width/2f,cy=preview.Height/2f;
				e.Graphics.DrawLine(pen,cx+(a.X-x-w/2)*scale,cy-(a.Y-y-h/2)*scale,cx+(b.X-x-w/2)*scale,cy-(b.Y-y-h/2)*scale);
			}
		}

		private SavedBuild RequireItem()
		{
			if(Current==null) throw new InvalidOperationException("Choose a saved build first.");
			return Current;
		}
		private static HashSet<Sector> Selected()
		{
			if(!(General.Editing.Mode is SectorsMode)) throw new InvalidOperationException("Press S and select the sectors to capture.");
			var selected=new HashSet<Sector>(General.Map.Map.GetSelectedSectors(true));
			if(selected.Count==0) throw new InvalidOperationException("Select at least one sector.");
			return selected;
		}
		private static bool Linked(SavedBuild item)
		{
			return item.Source!=null && item.Source.All(s=>!s.IsDisposed && s.Map==General.Map.Map);
		}
		private void SelectSource(SavedBuild item)
		{
			if(!Linked(item)) throw new InvalidOperationException("Source unavailable. Place a copy or select rooms and use Update to relink.");
			if(item.Source.Any(s=>BuilderPlug.Me.OutsideOrbit(s))) throw new InvalidOperationException("Exit ISO first to reach the whole build.");
			if(!(General.Editing.Mode is SectorsMode)) General.Editing.ChangeMode(new SectorsMode());
			var mode=General.Editing.Mode as SectorsMode;
			if(mode==null) return;
			SetSelection(item.Source);
			if(item.Things!=null) foreach(var t in item.Things) if(!t.IsDisposed && t.Map==General.Map.Map) t.Selected=true;
			mode.RefreshCells();General.Interface.RedrawDisplay();
			note.Text="Source selected. Change your selection and click Update to replace this snapshot.";
		}

		private static void SetSelection(IEnumerable<Sector> rooms)
		{
			var map=General.Map.Map;
			map.ClearAllSelected();
			foreach(var s in rooms)
			{
				s.Selected=true;
				foreach(var side in s.Sidedefs) side.Line.Selected=true;
			}
		}

		private void Modify(bool add)
		{
			var item=RequireItem();
			if(!Linked(item)) throw new InvalidOperationException("Select the complete build and use Update to link this map first.");
			var rooms=new HashSet<Sector>(item.Source);
			if(add) rooms.UnionWith(Selected()); else rooms.ExceptWith(Selected());
			if(rooms.Count==0) throw new InvalidOperationException("Keep one sector or use Remove.");
			Save(item,rooms,true);
		}

		private SavedBuild Save(SavedBuild previous,HashSet<Sector> rooms,bool retainThings=false)
		{
			if(rooms.Any(s=>s.IsDisposed || BuilderPlug.Me.OutsideOrbit(s))) throw new InvalidOperationException("Select visible rooms only.");
			Directory.CreateDirectory(folder);
			var map=General.Map.Map;
			var item=new SavedBuild{Source=rooms,Count=rooms.Count,
				Title=title.Text.Trim(),FileName=previous==null?Path.Combine(folder,Guid.NewGuid().ToString("N")+".udbbuild"):previous.FileName};
			if(item.Title.Length==0 || (previous==null && Current!=null && item.Title==Current.Title))
				item.Title="Build "+(list.Items.Count+1);
			var lines=rooms.SelectMany(s=>s.Sidedefs).Select(s=>s.Line).Distinct().ToArray();
			item.Lines=lines.SelectMany(l=>new[]{l.Start.Position,l.End.Position}).Select(p=>new PointF((float)p.x,(float)p.y)).ToArray();
			if(item.Lines.Length<2) throw new InvalidOperationException("This selection has no walls.");
			var oldRooms=map.GetSelectedSectors(true).ToArray();
			var oldLines=map.GetSelectedLinedefs(true).ToArray();
			var oldVertices=map.GetSelectedVertices(true).ToArray();
			var oldThings=map.GetSelectedThings(true).ToArray();
			byte[] bytes;
			try
			{
				SetSelection(rooms);
				item.Things=new HashSet<Thing>();
				var candidates=retainThings && previous.Things!=null?oldThings.Union(previous.Things):oldThings.AsEnumerable();
				foreach(var t in candidates.Where(t=>!t.IsDisposed && t.Map==map))
					if(rooms.Any(s=>s.Intersect(t.Position))) {t.Selected=true;item.Things.Add(t);}
				bytes=NativeBuild.Capture();
			}
			finally
			{
				map.ClearAllSelected();
				foreach(var s in oldRooms) s.Selected=true;
				foreach(var l in oldLines) l.Selected=true;
				foreach(var v in oldVertices) v.Selected=true;
				foreach(var t in oldThings) t.Selected=true;
			}
			item.Write(bytes);
			if(previous==null) list.Items.Insert(0,item);
			else list.Items[list.Items.IndexOf(previous)]=item;
			list.SelectedItem=item;title.Text=item.Title;preview.Invalidate();
			note.Text="Saved "+item.Count+" sectors. Placed copies stay independent.";
			return item;
		}

		private void Remove()
		{
			var item=RequireItem();
			if(MessageBox.Show(this,"Remove "+item.Title+" from Builds? The map stays unchanged.","Builds",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
			File.Move(item.FileName,item.FileName+"."+Guid.NewGuid().ToString("N")+".removed");
			list.Items.Remove(item);
			if(list.Items.Count>0) list.SelectedIndex=0;
			preview.Invalidate();note.Text="Removed from library.";
		}

		private void Place(SavedBuild item,bool reposition)
		{
			byte[] bytes;
			if(reposition)
			{
				if(item!=recent || ticket==null || General.Map.UndoRedo.NextUndo!=ticket)
					throw new InvalidOperationException("Move last works immediately after placement. For a later move, select intact sectors and use Lift.");
				if(MessageBox.Show(this,"Undo the latest placement and place it again? Cancelling the new placement leaves the saved build in the library only.","Move last",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
				bytes=placed;
				General.Map.UndoRedo.PerformUndo();
				if(General.Map.UndoRedo.NextUndo==ticket) throw new InvalidOperationException("UDB could not undo the placement.");
			}
			else SavedBuild.Read(item.FileName,out bytes,true);
			var before=General.Map.UndoRedo.NextUndo;
			General.Interface.FocusDisplay();
			NativeBuild.Insert(bytes);
			var edit=General.Editing.Mode as EditSelectionMode;
			if(edit==null || !edit.Pasting || General.Map.UndoRedo.NextUndo==before)
				throw new InvalidOperationException("Placement did not start. Your saved copy is in Builds.");
			recent=item;ticket=General.Map.UndoRedo.NextUndo;placed=bytes;
			note.Text="Position the copy and confirm. Move last reopens the latest placement before other edits.";
		}

		// Keep the selected footprint separate from the neighbors that happen to
		// touch it. Only an explicitly chosen host can participate in the merge.
		internal static List<Sector> FillCandidates(HashSet<Sector> rooms,List<Sidedef> edges)
		{
			var neighbors=edges.Where(sd=>sd.Other!=null).GroupBy(sd=>sd.Other.Sector);
			return neighbors.Where(group=>
				group.Key.Sidedefs.Any(sd=>sd.Other==null || !rooms.Contains(sd.Other.Sector)) &&
				!group.Any(sd=>sd.Line.Action!=0 || sd.Line.Tags.Any(t=>t!=0)))
				.OrderByDescending(group=>group.Sum(sd=>sd.Line.Length))
				.ThenBy(group=>group.Key.Index).Select(group=>group.Key).ToList();
		}

		private bool ChooseFootprint(int count,int neighbors,bool enclosed,List<Sector> hosts,bool triggers,out Sector host)
		{
			host=null;
			using(var dialog=new Form {Text="Lift selected sectors",StartPosition=FormStartPosition.CenterParent,
				FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
				ShowInTaskbar=false,ClientSize=new Size(484,228),AutoScaleMode=AutoScaleMode.Font})
			{
				var header=new Label {Left=16,Top=15,Width=450,Height=38,
					Text="Moving "+count+" sector"+(count==1?"":"s")+" beside "+neighbors+" neighboring sector"+(neighbors==1?"":"s")+".\r\nWhat should happen to the old footprint?"};
				var choices=new ComboBox {Left=16,Top=55,Width=450,DropDownStyle=ComboBoxStyle.DropDownList};
				choices.Items.Add("Leave empty and close the exposed walls");
				foreach(var s in hosts)
					choices.Items.Add("Extend sector "+s.Index+"    /    Floor "+s.FloorHeight+"    Ceiling "+s.CeilHeight+"    /    "+s.FloorTexture);
				var detail=new Label {Left=16,Top=89,Width=452,Height=47};
				choices.SelectedIndexChanged+=(sender,args)=>{
					detail.Text=choices.SelectedIndex==0
						?"No surrounding rooms will be joined. The old footprint becomes empty space."
						:"Only the chosen room expands. Its heights, textures, tags and effects extend into the footprint.";
					if(triggers) detail.Text+=" Check triggers after placement.";
				};
				choices.SelectedIndex=enclosed && hosts.Count>0?1:0;
				var noteLabel=new Label {Left=16,Top=138,Width=452,Height=42,
					Text="A snapshot is saved first. If you cancel placement, undo once to restore the original."};
				var ok=new Button {Text="Lift",Left=270,Top=186,Width=94,Height=28,DialogResult=DialogResult.OK};
				var cancel=new Button {Text="Cancel",Left=372,Top=186,Width=94,Height=28,DialogResult=DialogResult.Cancel};
				dialog.Controls.AddRange(new Control[]{header,choices,detail,noteLabel,ok,cancel});
				dialog.AcceptButton=ok;dialog.CancelButton=cancel;
				if(dialog.ShowDialog(this)!=DialogResult.OK) return false;
				if(choices.SelectedIndex>0) host=hosts[choices.SelectedIndex-1];
				return true;
			}
		}

		private void Lift()
		{
			var rooms=Selected();
			if(rooms.Any(s=>s.IsDisposed)) throw new InvalidOperationException("Reselect the build before lifting.");
			var connected=new HashSet<Sector>();
			var queue=new Queue<Sector>();
			queue.Enqueue(rooms.First());
			while(queue.Count>0)
			{
				var room=queue.Dequeue();
				if(!connected.Add(room)) continue;
				foreach(var side in room.Sidedefs)
					if(side.Other!=null && rooms.Contains(side.Other.Sector) && !connected.Contains(side.Other.Sector)) queue.Enqueue(side.Other.Sector);
			}
			if(connected.Count!=rooms.Count) throw new InvalidOperationException("Lift one connected group at a time.");
			var mode=(SectorsMode)General.Editing.Mode;
			var boundary=rooms.SelectMany(s=>s.Sidedefs).Where(sd=>sd.Other==null || !rooms.Contains(sd.Other.Sector)).ToList();
			if(boundary.Count==0) throw new InvalidOperationException("The selected sectors have no outer boundary.");
			bool enclosed=boundary.All(sd=>sd.Other!=null);
			int neighbors=boundary.Where(sd=>sd.Other!=null).Select(sd=>sd.Other.Sector).Distinct().Count();
			bool triggers=rooms.SelectMany(s=>s.Sidedefs).Any(sd=>sd.Line.Action!=0 || sd.Line.Tags.Any(t=>t!=0));
			var hosts=FillCandidates(rooms,boundary);
			Sector host;
			if(!ChooseFootprint(rooms.Count,neighbors,enclosed,hosts,triggers,out host)) return;
			var things=General.Map.Map.GetSelectedThings(true).Where(t=>rooms.Any(s=>s.Intersect(t.Position))).ToArray();
			var item=Save(null,rooms);
			if(host!=null)
			{
				// Capture the surviving lines before UDB disposes the merged sides.
				var seams=boundary.Where(sd=>sd.Other==null || sd.Other.Sector!=host).Select(sd=>sd.Line).Distinct().ToArray();
				SetSelection(new[]{host}.Concat(rooms));
				mode.MergeSectors();
				BoundaryRepair.Fill(seams.Where(l=>!l.IsDisposed).SelectMany(l=>new[]{l.Front,l.Back}));
			}
			else
			{
				SetSelection(rooms);
				mode.DeleteItem();
			}
			foreach(var thing in things) if(!thing.IsDisposed) thing.Dispose();
			General.Map.Map.Update();
			General.Map.ThingsFilter.Update();
			item.Source=null;item.Things=null;
			Place(item,false);
		}
	}
}
