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
		[CodeImp.DoomBuilder.Actions.BeginAction("liftbuild")]
		private void LiftBuild()
		{
			if(shelf!=null && General.Map!=null) shelf.LiftFromMap();
		}
		internal HashSet<Sector> EditingRooms {get{return shelf==null?null:shelf.EditedRooms;}}
		internal void ShowEditState(string name)
		{
			if(buildsButton==null) return;
			buildsButton.Text=name==null?"Builds":"Editing "+(name.Length>20?name.Substring(0,19)+"…":name);
			buildsButton.Checked=name!=null;
		}

		private void InitBuilds()
		{
			PlacementHistory.Configure(General.Settings.ReadPluginSetting("historycount",PlacementHistory.DefaultCount),
				General.Settings.ReadPluginSetting("historyrammb",PlacementHistory.DefaultRam),
				General.Settings.ReadPluginSetting("historydiskmb",PlacementHistory.DefaultDisk));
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
		internal bool Editing {get;set;}
		internal bool Detached {get; private set;}
		internal void Unlink()
		{
			Editing=false; Detached=true;
			Source=null;Things=null;Versions.Clear();
			if(Keys==null) Keys=new HashSet<string>();
			if(ActorKeys==null) ActorKeys=new string[0];
		}
		internal string FileName,Title;
		internal int Count;
		internal PointF[] Lines;
		internal HashSet<Sector> Source;
		internal HashSet<Thing> Things;
		// Store geometry identities separately from the prefab. Native sector references
		// cease to be valid when UDB undoes or rebuilds a boundary.
		internal string Level;
		internal HashSet<string> Keys;
		internal string[] ActorKeys;
		internal readonly List<HashSet<string>> Versions=new List<HashSet<string>>();
		internal static string MapKey
		{
			get
			{
				var path=General.Map.FilePathName;
				return string.IsNullOrEmpty(path)?null:RoomImage.Digest(System.Text.Encoding.UTF8.GetBytes(
					Path.GetFullPath(path).ToUpperInvariant()+"|"+General.Map.Options.LevelName));
			}
		}
		internal static PointF[] Outline(IEnumerable<Sector> rooms)
		{
			return rooms.SelectMany(s=>s.Sidedefs).Select(s=>s.Line).Distinct()
				.SelectMany(l=>new[]{l.Start.Position,l.End.Position}).Select(p=>new PointF((float)p.x,(float)p.y)).ToArray();
		}
		internal void Track(HashSet<Sector> rooms)
		{
			if(Keys!=null && !Versions.Any(v=>v.SetEquals(Keys))) Versions.Insert(0,Keys);
			if(Versions.Count>64) Versions.RemoveAt(Versions.Count-1);
			Source=rooms;Count=rooms.Count;Lines=Outline(rooms);
			Keys=new HashSet<string>(rooms.Select(RoomImage.Shape));
			Level=MapKey;
			ActorKeys=Things==null?new string[0]:Things.Where(t=>!t.IsDisposed).Select(Placement.ActorKey).ToArray();
		}
		internal bool Extend(Placement edit,Dictionary<Sector,string> before,Dictionary<Sector,double[]> bounds,HashSet<Sector> added)
		{
			if(!Editing || Detached || Source==null || Keys==null || Source.Any(s=>!before.ContainsKey(s))) return false;
			var keys=new HashSet<string>(Source.Select(s=>before[s]));
			if(!keys.Overlaps(edit.Before.Keys)) return false;
			var next=new HashSet<Sector>(Source.Where(s=>!s.IsDisposed));
			next.UnionWith(added);
			if(next.Count==0) return false;
			if(PlacementHistory.Enabled) PlacementHistory.Combine(keys,edit,next,Title,before,bounds);
			Track(next);
			return true;
		}
		internal bool Resolve()
		{
			if(Detached) return false;
			if(Source!=null && Source.Count>0 && Source.All(s=>!s.IsDisposed && s.Map==General.Map.Map)) return true;
			if(!string.IsNullOrEmpty(Level) && Level!=MapKey) return false;
			if(Keys!=null)
			{
				var live=PlacementHistory.Live();
				var match=new[]{Keys}.Concat(Versions).FirstOrDefault(set=>set.Count>0 && set.All(k=>live.ContainsKey(k) && live[k]!=null));
				if(match==null) return false;
				Source=new HashSet<Sector>(match.Select(k=>live[k]));
				var wanted=new HashSet<string>(ActorKeys??new string[0]);
				Things=new HashSet<Thing>(General.Map.Map.Things.Where(t=>wanted.Contains(Placement.ActorKey(t)))
					.GroupBy(Placement.ActorKey).Where(g=>g.Count()==1).Select(g=>g.First()));
				return true;
			}
			// Legacy previews store absolute map endpoints. Require an exact, complete
			// edge set and sector count before linking an older build.
			if(Lines==null || Lines.Length==0) return false;
			var edges=new HashSet<Tuple<PointF,PointF>>();
			for(int i=0;i<Lines.Length;i+=2) edges.Add(Edge(Lines[i],Lines[i+1]));
			var candidates=new HashSet<Sector>();
			foreach(var s in General.Map.Map.Sectors)
			{
				if(s.Sidedefs.Count==0) continue;
				if(s.Sidedefs.All(sd=>edges.Contains(Edge(new PointF((float)sd.Line.Start.Position.x,(float)sd.Line.Start.Position.y),
					new PointF((float)sd.Line.End.Position.x,(float)sd.Line.End.Position.y))))) candidates.Add(s);
			}
			if(candidates.Count!=Count || Outline(candidates).Length!=Lines.Length) return false;
			Track(candidates);
			return true;
		}
		private static Tuple<PointF,PointF> Edge(PointF a,PointF b)
		{
			return a.X<b.X || (a.X==b.X && a.Y<=b.Y)?Tuple.Create(a,b):Tuple.Create(b,a);
		}
		public override string ToString(){return Title+"   ·   "+Count;}
		internal static SavedBuild Read(string file,out byte[] bytes,bool load)
		{
			using(var r=new BinaryReader(File.OpenRead(file)))
			{
				int version=r.ReadInt32();
				if(version!=0x55444231 && version!=0x55444232 && version!=0x55444233) throw new InvalidDataException();
				var item=new SavedBuild {FileName=file,Title=r.ReadString(),Count=r.ReadInt32()};
				int n=r.ReadInt32();
				if(n<2 || n%2!=0 || n>2000000 || n*8L>r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException();
				item.Lines=new PointF[n];
				for(int i=0;i<n;i++) item.Lines[i]=new PointF(r.ReadSingle(),r.ReadSingle());
				if(version==0x55444232 || version==0x55444233)
				{
					item.Detached=version==0x55444233;item.Level=r.ReadString();item.Keys=new HashSet<string>();
					for(int i=RoomImage.Count(r,1000000);i>0;i--) item.Keys.Add(r.ReadString());
					item.ActorKeys=new string[RoomImage.Count(r,1000000)];
					for(int i=0;i<item.ActorKeys.Length;i++) item.ActorKeys[i]=r.ReadString();
				}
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
				w.Write(Detached?0x55444233:Keys==null?0x55444231:0x55444232);w.Write(Title);w.Write(Count);w.Write(Lines.Length);
				foreach(var p in Lines) {w.Write(p.X);w.Write(p.Y);}
				if(Keys!=null)
				{
					w.Write(Level??"");w.Write(Keys.Count);foreach(var key in Keys) w.Write(key);
					w.Write(ActorKeys.Length);foreach(var key in ActorKeys) w.Write(key);
				}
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

		private readonly Label stateLabel=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
		private readonly Button startEdit=new Button {Text="Edit Build",Dock=DockStyle.Fill};
		private readonly Button finishEdit=new Button {Text="Finish Build",Dock=DockStyle.Fill};
		private readonly Button detach=new Button {Text="Detach",Dock=DockStyle.Fill};
		private readonly List<Button> outsideEdit=new List<Button>();
		private SavedBuild editing;
		internal HashSet<Sector> EditedRooms {get{return editing==null?null:editing.Source;}}

		private void RefreshState()
		{
			bool active=editing!=null;
			bool detached=Current!=null && Current.Detached;
			list.Enabled=!active;
			startEdit.Enabled=!active && Current!=null && !detached;
			finishEdit.Enabled=active;
			detach.Enabled=!active && Current!=null && !detached;
			foreach(var b in outsideEdit) b.Enabled=!active;
			stateLabel.Text=active?"EDITING   "+editing.Title:Current==null?"SAVED BUILDS":detached?"DETACHED   ·   Prefab only":"FINISHED   ·   Auto-add off";
			stateLabel.BackColor=active?Color.FromArgb(40,65,92):SystemColors.Control;
			stateLabel.ForeColor=active?Color.FromArgb(127,234,255):SystemColors.ControlText;
			BuilderPlug.Me.ShowEditState(active?editing.Title:null);
		}

		private void SetEdit(SavedBuild item)
		{
			if(editing!=null)
			{
				editing.Editing=false;
				if(item==null && General.Map!=null && !BuilderPlug.Me.InOrbit && General.Editing.Mode is BaseClassicMode)
				{
					var r=General.Map.Renderer2D;
					if(r.StartOverlay(true)) r.Finish();
				}
			}
			editing=item;
			if(editing!=null) editing.Editing=true;
			PlacementHistory.Extend=null;
			if(editing!=null) PlacementHistory.Extend=ExtendBuild;
			RefreshState();
		}

		private void BeginEdit()
		{
			var item=RequireItem();
			SelectSource(item);
			if(!(General.Editing.Mode is SectorsMode)) return;
			SetEdit(item);
			note.Text="Drawing into the outlined rooms adds sectors. Finish Build saves the prefab and stops auto-add.";
			General.Interface.RedrawDisplay();
		}

		private void EndEdit()
		{
			if(editing==null) return;
			if(!Linked(editing))
			{
				if(MessageBox.Show(this,"The original sectors are no longer intact. End editing and keep the last saved prefab? Map changes will remain.",
					"Finish Build",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
				SetEdit(null);
				note.Text="Editing ended. The saved prefab is unchanged.";
			}
			else
			{
				if(!(General.Editing.Mode is SectorsMode) && !General.Editing.ChangeMode(new SectorsMode())) return;
				BuilderPlug.Me.RevealBuild(editing.Source);
				var saved=Save(editing,new HashSet<Sector>(editing.Source),true);
				SetEdit(null);
				note.Text="Saved "+saved.Title+". New drawings stay separate.";
			}
			General.Interface.RedrawDisplay();
		}

		private void DetachBuild()
		{
			var item=RequireItem();
			if(MessageBox.Show(this,"Detach "+item.Title+"? The map geometry stays in place and the saved prefab remains available for copies.",
				"Detach build",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
			byte[] data;
			var stored=SavedBuild.Read(item.FileName,out data,true);
			if(item.Source!=null && item.Source.All(s=>!s.IsDisposed)) {stored.Keys=new HashSet<string>(item.Source.Select(RoomImage.Shape));stored.Level=SavedBuild.MapKey;}
			stored.Unlink();
			stored.Write(data);
			if(recent==item) {recent=null;ticket=null;placed=null;}
			list.Items[list.Items.IndexOf(item)]=stored;
			list.SelectedItem=stored;
			General.Map.Map.ClearAllSelected();
			if(General.Editing.Mode is SectorsMode) ((SectorsMode)General.Editing.Mode).RefreshCells();
			RefreshState();
			General.Interface.RedrawDisplay();
			note.Text="Detached. Place copy creates a new linked build. Update can relink a selection.";
		}

		private bool DetachedSelection(HashSet<Sector> selected)
		{
			if(list.Items.Cast<SavedBuild>().Any(b=>b.Source!=null && b.Source.IsSupersetOf(selected))) return false;
			var keys=selected.Select(RoomImage.Shape).ToArray();
			return list.Items.Cast<SavedBuild>().Any(b=>b.Detached && b.Keys!=null &&
				(string.IsNullOrEmpty(b.Level) || b.Level==SavedBuild.MapKey) && b.Keys.IsSupersetOf(keys));
		}

		internal BuildShelf()
		{
			Dock=DockStyle.Fill;AutoScroll=true;
			var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=13,Padding=new Padding(5),MinimumSize=new Size(210,537)};
			layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
			for(int i=0;i<13;i++) layout.RowStyles.Add(i==2?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,i==0?24:i==3?110:i==4?29:i==12?66:33));
			AddWide(layout,stateLabel,0);
			startEdit.Click+=(s,e)=>Run(BeginEdit);
			finishEdit.Click+=(s,e)=>Run(EndEdit);
			detach.Click+=(s,e)=>Run(DetachBuild);
			layout.Controls.Add(startEdit,0,1);layout.Controls.Add(finishEdit,1,1);
			AddWide(layout,list,2);AddWide(layout,preview,3);AddWide(layout,title,4);
			AddButton(layout,"Save new",0,5,()=>Save(null,Selected()),true);
			AddButton(layout,"Update",1,5,UpdateBuild);
			AddButton(layout,"+ Sectors",0,6,()=>Modify(true));
			AddButton(layout,"− Sectors",1,6,()=>Modify(false));
			AddButton(layout,"Select in map",0,7,()=>SelectSource(RequireItem()));
			layout.Controls.Add(detach,1,7);
			AddButton(layout,"Place copy",0,8,()=>Place(RequireItem(),false),true);
			AddButton(layout,"Move last",1,8,()=>Place(RequireItem(),true),true);
			var lift=new Button {Text="Lift selected sectors",Dock=DockStyle.Fill};
			lift.Click+=(s,e)=>LiftFromMap();outsideEdit.Add(lift);
			AddWide(layout,lift,9);AddButton(layout,"History",0,10,ShowHistory,true);
			var remember=new CheckBox{Text="Remember",Checked=PlacementHistory.Enabled,Dock=DockStyle.Fill};
			remember.CheckedChanged+=(a,b)=>PlacementHistory.Enabled=remember.Checked;
			layout.Controls.Add(remember,1,10);
			AddButton(layout,"History limits",0,11,HistorySettings);
			AddButton(layout,"Remove",1,11,Remove,true);
			AddWide(layout,note,12);Controls.Add(layout);
			list.SelectedIndexChanged+=(s,e)=>{
				var item=Current;
				title.Text=item==null?"":item.Title;
				RefreshState();
				preview.Invalidate();
				if(item!=null && !item.Detached && item.Keys==null && General.Map!=null && General.Editing.Mode is SectorsMode)
				{
					try {item.Resolve();}
					catch(Exception ex){note.Text=ex.GetBaseException().Message;}
				}
			};
			list.DoubleClick+=(s,e)=>Run(()=>Place(RequireItem(),false));
			preview.Paint+=PaintPreview;
		}

		private static void AddWide(TableLayoutPanel table,Control control,int row)
		{
			table.Controls.Add(control,0,row);table.SetColumnSpan(control,2);
		}
		private void AddButton(TableLayoutPanel table,string text,int col,int row,System.Action action,bool onlyWhenFinished=false)
		{
			var button=new Button {Text=text,Dock=DockStyle.Fill};
			if(onlyWhenFinished) outsideEdit.Add(button);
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
			if(editing!=null) editing.Editing=false;
			editing=null;PlacementHistory.Extend=null;RefreshState();
			ticket=null;recent=null;placed=null;list.Items.Clear();title.Clear();preview.Invalidate();
		}
		internal void Open()
		{
			ClearMap();
			try
			{
				RefreshState();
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
				RefreshLinks();
				if(list.Items.Count>0) list.SelectedIndex=0;
				note.Text=bad>0?"Skipped "+bad+" unreadable builds.":"Select rooms in Sectors Mode. Name your build and click Save new.";
			}
			catch(Exception e){note.Text=e.Message;}
		}
		internal void RefreshLinks()
		{
			if(list.Items.Count==0 || General.Map==null) return;
			var live=PlacementHistory.Live();
			var active=SavedBuild.MapKey;
			foreach(SavedBuild item in list.Items)
			{
				if(item.Detached || item.Keys==null || (!string.IsNullOrEmpty(item.Level) && item.Level!=active)) continue;
				var match=new[]{item.Keys}.Concat(item.Versions).FirstOrDefault(set=>set.Count>0 &&
					set.All(k=>live.ContainsKey(k) && live[k]!=null));
				if(match==null)
				{
					if(item.Source!=null && item.Source.Any(s=>s.IsDisposed)) item.Source=null;
					continue;
				}
				item.Source=new HashSet<Sector>(match.Select(k=>live[k]));
				var wanted=new HashSet<string>(item.ActorKeys??new string[0]);
				item.Things=new HashSet<Thing>(General.Map.Map.Things.Where(t=>wanted.Contains(Placement.ActorKey(t))).GroupBy(Placement.ActorKey).Where(g=>g.Count()==1).Select(g=>g.First()));
				item.Lines=SavedBuild.Outline(item.Source);item.Count=item.Source.Count;
			}
			list.Refresh();preview.Invalidate();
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
			return item.Resolve();
		}
		private void SelectSource(SavedBuild item)
		{
			if(item.Detached) throw new InvalidOperationException("Detached prefab. Use Place copy or Update to relink.");
			if(!Linked(item)) throw new InvalidOperationException("No exact match in this map. Use Place copy or select the full build and click Update to relink.");
			BuilderPlug.Me.RevealBuild(item.Source);
			if(!(General.Editing.Mode is SectorsMode)) General.Editing.ChangeMode(new SectorsMode());
			var mode=General.Editing.Mode as SectorsMode;
			if(mode==null) return;
			SetSelection(item.Source);
			if(item.Things!=null) foreach(var t in item.Things) if(!t.IsDisposed && t.Map==General.Map.Map) t.Selected=true;
			mode.RefreshCells();General.Interface.RedrawDisplay();
			note.Text="Selected all "+item.Source.Count+" sectors. Use + or − to change membership.";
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

		private string NextTitle()
		{
			var used=new HashSet<string>(list.Items.Cast<SavedBuild>().Select(b=>b.Title),StringComparer.OrdinalIgnoreCase);
			int n=list.Items.Count+1;
			while(used.Contains("Build "+n)) n++;
			return "Build "+n;
		}

		private void UpdateBuild()
		{
			var item=RequireItem();
			if(!Linked(item))
			{
				var chosen=Selected();
				if(MessageBox.Show(this,"This build has no matching source here. Replace it with the selected sectors and link it to this location?",
					"Relink "+item.Title,MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
				Save(item,chosen);
				return;
			}
			var rooms=new HashSet<Sector>(item.Source);
			if(General.Editing.Mode is SectorsMode)
			{
				var extra=General.Map.Map.GetSelectedSectors(true).Where(s=>!rooms.Contains(s)).ToArray();
				if(extra.Length>0)
				{
					var result=MessageBox.Show(this,"Include "+extra.Length+" other selected sectors in "+item.Title+"? No updates only its current members.",
						"Update build",MessageBoxButtons.YesNoCancel);
					if(result==DialogResult.Cancel) return;
					if(result==DialogResult.Yes) rooms.UnionWith(extra);
				}
			}
			else if(!General.Editing.ChangeMode(new SectorsMode())) return;
			SelectSource(Save(item,rooms,true));
		}

		private void ConfirmPlacement(SavedBuild parent,byte[] prefab,bool relocate,HashSet<Sector> rooms,HashSet<Thing> things)
		{
			if(rooms.Count==0) {note.Text="Placement has no surviving sectors to link.";return;}
			var item=new SavedBuild{Things=things,Title=relocate?parent.Title:NextTitle(),
				FileName=relocate?parent.FileName:Path.Combine(folder,Guid.NewGuid().ToString("N")+".udbbuild")};
			if(relocate && parent.Keys!=null) {item.Keys=parent.Keys;item.Versions.AddRange(parent.Versions);}
			item.Track(rooms);
			item.Write(prefab);
			if(relocate && list.Items.Contains(parent)) list.Items[list.Items.IndexOf(parent)]=item;
			else list.Items.Insert(0,item);
			list.SelectedItem=item;recent=item;title.Text=item.Title;preview.Invalidate();
			note.Text=item.Title+" linked to "+rooms.Count+" placed sectors. Select in map grabs this copy.";
		}

		private void ExtendBuild(Placement edit,Dictionary<Sector,string> before,Dictionary<Sector,double[]> bounds,HashSet<Sector> added)
		{
			if(added.Count==0) return;
			var item=editing;
			if(item==null || !item.Extend(edit,before,bounds,added)) return;
			list.Refresh();preview.Invalidate();
			note.Text=item.Title+" now includes "+item.Count+" sectors. Click Finish Build to save and stop.";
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
			if(previous!=null && previous!=Current) item.Title=previous.Title;
			if(item.Title.Length==0 || (previous==null && Current!=null && item.Title==Current.Title))
				item.Title=NextTitle();
			if(rooms.Count==0 || rooms.Any(s=>s.Sidedefs.Count==0)) throw new InvalidOperationException("This selection has no walls.");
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
			if(previous!=null && retainThings && previous.Keys!=null)
			{
				item.Keys=previous.Keys;
				item.Versions.AddRange(previous.Versions);
			}
			item.Track(rooms);
			item.Write(bytes);
			if(previous!=null && recent==previous) {recent=item;placed=bytes;}
			if(previous==null) list.Items.Insert(0,item);
			else list.Items[list.Items.IndexOf(previous)]=item;
			list.SelectedItem=item;title.Text=item.Title;preview.Invalidate();
			if(previous!=null && editing==previous) SetEdit(item); else RefreshState();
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

		private void Place(SavedBuild item,bool reposition,bool relocate=false)
		{
			byte[] bytes;
			if(reposition)
			{
				if(item!=recent || ticket==null || General.Map.UndoRedo.NextUndo!=ticket)
					throw new InvalidOperationException("Move last works immediately after placement. For a later move, select intact sectors and use Lift.");
				if(MessageBox.Show(this,"Undo the entire latest placement of “"+item.Title+"” and place it again? Cancelling the new placement leaves the saved build in the library only.","Move last",MessageBoxButtons.OKCancel)!=DialogResult.OK) return;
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
			edit.BuildConfirmed=(rooms,things)=>ConfirmPlacement(item,bytes,relocate || reposition,rooms,things);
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

		private bool ChooseFootprint(int count,int neighbors,bool enclosed,List<Sector> hosts,bool triggers,string restoreLabel,string reason,bool latest,out bool restore,out Sector host)
		{
			restore=false;host=null;
			using(var dialog=new Form {Text="Lift selected sectors",StartPosition=FormStartPosition.CenterParent,
				FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
				ShowInTaskbar=false,ClientSize=new Size(484,248),AutoScaleMode=AutoScaleMode.Font})
			{
				var header=new Label {Left=16,Top=15,Width=450,Height=38,
					Text="Moving "+count+" sector"+(count==1?"":"s")+" beside "+neighbors+" neighboring sector"+(neighbors==1?"":"s")+".\r\nWhat should happen to the old footprint?"};
				var choices=new ComboBox {Left=16,Top=55,Width=450,DropDownStyle=ComboBoxStyle.DropDownList};
				int offset=restoreLabel==null?0:1;
				if(offset!=0) choices.Items.Add(restoreLabel);
				choices.Items.Add("Leave empty and close the exposed walls");
				foreach(var s in hosts)
					choices.Items.Add("Extend sector "+s.Index+"    /    Floor "+s.FloorHeight+"    Ceiling "+s.CeilHeight+"    /    "+s.FloorTexture);
				var detail=new Label {Left=16,Top=89,Width=452,Height=60};
				var noteLabel=new Label {Left=16,Top=154,Width=452,Height=44};
				choices.SelectedIndexChanged+=(sender,args)=>{
					noteLabel.Text=latest && choices.SelectedIndex<offset
						?"This uses Undo on the last placement. Cancelling the new placement leaves that build in the library."
						:"A snapshot is saved first. If you cancel placement, undo once to restore the original.";
					if(choices.SelectedIndex<offset) {detail.Text=reason;return;}
					detail.Text=choices.SelectedIndex==offset
						?"No surrounding rooms will be joined. The old footprint becomes empty space."
						:"Only the chosen room expands. Its heights, textures, tags and effects extend into the footprint.";
					if(restoreLabel==null) detail.Text=reason+" "+detail.Text; if(triggers) detail.Text+=" Check triggers after placement.";
				};
				choices.SelectedIndex=offset==0 && enclosed && hosts.Count>0?1:0;
				var ok=new Button {Text="Lift",Left=270,Top=206,Width=94,Height=28,DialogResult=DialogResult.OK};
				var cancel=new Button {Text="Cancel",Left=372,Top=206,Width=94,Height=28,DialogResult=DialogResult.Cancel};
				dialog.Controls.AddRange(new Control[]{header,choices,detail,noteLabel,ok,cancel});
				dialog.AcceptButton=ok;dialog.CancelButton=cancel;
				if(dialog.ShowDialog(this)!=DialogResult.OK) return false;
				restore=choices.SelectedIndex<offset; if(choices.SelectedIndex>offset) host=hosts[choices.SelectedIndex-1-offset];
				return true;
			}
		}

		internal void LiftFromMap()
		{
			Run(()=>{
				if(editing!=null) throw new InvalidOperationException("Click Finish Build before lifting.");
				var selected=Selected();
				var linked=list.Items.Cast<SavedBuild>().Where(b=>b.Source!=null && b.Source.IsSupersetOf(selected) &&
					b.Source.All(s=>!s.IsDisposed)).OrderByDescending(b=>b==Current).ThenBy(b=>b.Count).FirstOrDefault();
				if(linked!=null && linked.Source.Count>selected.Count)
				{
					var answer=MessageBox.Show(General.Interface,"Lift all "+linked.Count+" sectors of "+linked.Title+"? Choose No for just the selected sectors.",
						"Lift build",MessageBoxButtons.YesNoCancel);
					if(answer==DialogResult.Cancel) return;
					if(answer==DialogResult.Yes) {list.SelectedItem=linked;SelectSource(linked);}
				}
				else if(PlacementHistory.Enabled && linked==null && !DetachedSelection(selected))
				{
					var keys=new HashSet<string>(selected.Select(RoomImage.Shape));
					var source=PlacementHistory.Entries.FirstOrDefault(e=>e.Built.IsSupersetOf(keys));
					if(source!=null && source.Built.Count>selected.Count && !PlacementHistory.Entries.Any(e=>e.Built.SetEquals(keys)))
					{
						var live=PlacementHistory.Live();
						if(source.Built.All(k=>live.ContainsKey(k) && live[k]!=null))
						{
							var answer=MessageBox.Show(General.Interface,"Lift all "+source.Built.Count+" sectors of this recorded build? Choose No to lift just the selection.",
								"Lift build",MessageBoxButtons.YesNoCancel);
							if(answer==DialogResult.Cancel) return;
							if(answer==DialogResult.Yes)
								SelectSource(new SavedBuild {Source=new HashSet<Sector>(source.Built.Select(k=>live[k])),Things=PlacementHistory.Expand(source).FindActors()});
						}
					}
				}
				Lift();
			});
		}

		private static NumericUpDown HistoryValue(Form form,string label,int y,int value,int max)
		{
			form.Controls.Add(new Label{Left=18,Top=y+4,Width=242,Height=23,Text=label});
			var input=new NumericUpDown{Left=268,Top=y,Width=136,Minimum=1,Maximum=max,ThousandsSeparator=true,Value=value};
			form.Controls.Add(input);
			return input;
		}
		private void HistorySettings()
		{
			using(var form=new Form {Text="Placement history settings",StartPosition=FormStartPosition.CenterParent,
				ClientSize=new Size(424,307),FormBorderStyle=FormBorderStyle.FixedDialog,AutoScaleMode=AutoScaleMode.Font,
				MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false})
			{
				var count=HistoryValue(form,"Maximum placements",18,PlacementHistory.Limit,100000);
				var ram=HistoryValue(form,"RAM cache (MB)",54,PlacementHistory.RamMB,65536);
				var disk=HistoryValue(form,"Disk per map (MB)",90,PlacementHistory.DiskMB,1048576);
				var total=PlacementHistory.Entries.Count();
				form.Controls.Add(new Label{Left=18,Top=130,Width=390,Height=44,Text=string.Format(
					"Current map   {0:N0} placements\r\n{1:N2} MB cached   /   {2:N2} MB compressed",total,
					(double)PlacementHistory.CachedBytes/PlacementHistory.MiB,(double)PlacementHistory.DiskBytes/PlacementHistory.MiB)});
				var info=new Label{Left=18,Top=180,Width=390,Height=65};
				System.Action refresh=()=>{
					int lost=total-PlacementHistory.Keep((int)count.Value,(int)disk.Value);
					info.Text=lost>0?"Applying these limits drops the oldest "+lost+" placements on this map.":
						"Older records move to disk when the cache fills. The oldest records expire at the count or disk limit. These settings apply to all maps in this editor.";
				};
				count.ValueChanged+=(s,e)=>refresh();disk.ValueChanged+=(s,e)=>refresh();refresh();
				var reset=new Button{Text="Defaults",Left=18,Top=258,Width=96,Height=30};
				reset.Click+=(s,e)=>{count.Value=PlacementHistory.DefaultCount;ram.Value=PlacementHistory.DefaultRam;disk.Value=PlacementHistory.DefaultDisk;};
				var apply=new Button{Text="Apply",Left=208,Top=258,Width=94,Height=30,DialogResult=DialogResult.OK};
				var cancel=new Button{Text="Cancel",Left=310,Top=258,Width=94,Height=30,DialogResult=DialogResult.Cancel};
				form.Controls.AddRange(new Control[]{reset,info,apply,cancel});form.AcceptButton=apply;form.CancelButton=cancel;
				if(form.ShowDialog(this)!=DialogResult.OK) return;
				int lostCount=total-PlacementHistory.Keep((int)count.Value,(int)disk.Value);
				if(lostCount>0 && MessageBox.Show(this,"Drop the oldest "+lostCount+" history records? This does not change map geometry.",
					"Reduce placement history",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK) return;
				PlacementHistory.Configure((int)count.Value,(int)ram.Value,(int)disk.Value);
				General.Settings.WritePluginSetting("historycount",PlacementHistory.Limit);
				General.Settings.WritePluginSetting("historyrammb",PlacementHistory.RamMB);
				General.Settings.WritePluginSetting("historydiskmb",PlacementHistory.DiskMB);
				note.Text="History limits updated. The archive updates on map save.";
			}
		}

		private void ShowHistory()
		{
			var live=PlacementHistory.Live();
			// The library owns membership. Keep independent edits visible only when
			// they are not already represented by a complete linked build.
			var linked=list.Items.Cast<SavedBuild>().Where(item=>item.Resolve()).ToList();
			var groups=linked.Select(item=>new HashSet<string>(item.Source.Select(RoomImage.Shape))).ToArray();
			var detached=list.Items.Cast<SavedBuild>().Where(b=>b.Detached && b.Keys!=null &&
				(string.IsNullOrEmpty(b.Level) || b.Level==SavedBuild.MapKey)).ToArray();
			var available=PlacementHistory.Entries.Where(p=>!detached.Any(b=>b.Keys.IsSupersetOf(p.Built)) &&
				p.Built.All(k=>live.ContainsKey(k) && live[k]!=null) &&
				!groups.Any(set=>set.IsSupersetOf(p.Built))).ToArray();
			if(available.Length==0 && linked.Count==0) throw new InvalidOperationException("No recorded placements with intact outlines. History starts with new edits.");
			using(var dialog=new Form {Text="Placement history",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(500,374),
				MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false})
			{
				var rows=new ListBox{Left=14,Top=14,Width=472,Height=235,IntegralHeight=false,HorizontalScrollbar=true};
				foreach(var item in linked)
				{
					var room=item.Source.First();
					rows.Items.Add(item.Title+"    /    "+item.Source.Count+" sectors    /    #"+room.Index+"    Z "+room.FloorHeight);
				}
				foreach(var record in available)
				{
					var room=live[record.Built.First()];
					rows.Items.Add(record+"    /    #"+room.Index+"    Z "+room.FloorHeight+"    "+room.FloorTexture);
				}
				var status=new Label{Left=14,Top=260,Width=470,Height=57};
				rows.SelectedIndexChanged+=(a,b)=>{
					if(rows.SelectedIndex<0) return;
					Placement p;
					int index=rows.SelectedIndex;
					try { p=index<linked.Count?PlacementHistory.Find(linked[index].Source):PlacementHistory.Expand(available[index-linked.Count]); }
					catch(Exception ex){status.Text="Cannot load placement. "+ex.Message;return;}
					if(p==null) {status.Text="Whole build linked. No exact restoration record. Lift will offer footprint choices.";return;}
					status.Text=p.Matches(live)?"Original footprint available. Select the build, then use Lift selected sectors to restore and reposition it."
						:"Surrounding geometry has changed. Automatic restoration is unavailable. You can still select the build.";
				};
				rows.SelectedIndex=0;
				var liftNow=new Button{Text="Lift build",Left=14,Top=332,Width=118,Height=28,DialogResult=DialogResult.Yes};
				var pick=new Button{Text="Select build",Left=246,Top=332,Width=118,Height=28,DialogResult=DialogResult.OK};
				var cancel=new Button{Text="Close",Left=374,Top=332,Width=112,Height=28,DialogResult=DialogResult.Cancel};
				dialog.Controls.AddRange(new Control[]{rows,status,liftNow,pick,cancel});
				dialog.AcceptButton=pick;dialog.CancelButton=cancel;
				var choice=dialog.ShowDialog(this);
				if((choice!=DialogResult.OK && choice!=DialogResult.Yes) || rows.SelectedIndex<0) return;
				if(rows.SelectedIndex<linked.Count)
				{
					list.SelectedItem=linked[rows.SelectedIndex];
					SelectSource(Current);
					if(choice==DialogResult.Yes) Lift();
					return;
				}
				var chosen=PlacementHistory.Expand(available[rows.SelectedIndex-linked.Count]);
				var selected=new HashSet<Sector>(chosen.Built.Select(k=>live[k]));
				SelectSource(new SavedBuild {Source=selected,Things=chosen.FindActors()});
				if(choice==DialogResult.Yes) Lift(); else note.Text="Selected "+chosen.Name+". Use Lift selected sectors to reposition.";
			}
		}

		private SavedBuild SaveLift(HashSet<Sector> rooms)
		{
			var linked=list.Items.Cast<SavedBuild>().OrderByDescending(x=>x==Current).FirstOrDefault(item=>item.Source!=null && item.Source.SetEquals(rooms));
			return Save(linked,rooms,linked!=null);
		}

		private void RestoreRemembered(HashSet<Sector> rooms,SectorsMode mode,Placement record,Dictionary<string,Sector> live)
		{
			foreach(var t in record.FindActors()) t.Selected=true;
			var item=SaveLift(rooms);
			try {record.Restore(live,item.Things.ToArray());}
			catch
			{
				// Rollback recreates sector objects. Resolve them by outline again
				// so that a failed lift leaves the build selected for retry.
				var restored=PlacementHistory.Live();
				if(record.Built.All(k=>restored.ContainsKey(k) && restored[k]!=null))
				{
					item.Source=new HashSet<Sector>(record.Built.Select(k=>restored[k]));
					SetSelection(item.Source);
					foreach(var t in record.FindActors()) t.Selected=true;
				}
				throw;
			}
			finally
			{
				mode.RefreshCells();
				General.Interface.RedrawDisplay();
			}
			item.Source=null;item.Things=null;
			Place(item,false,true);
		}

		private void Lift()
		{
			var rooms=Selected();
			if(rooms.Any(s=>s.IsDisposed)) throw new InvalidOperationException("Reselect the build before lifting.");
			var record=DetachedSelection(rooms)?null:PlacementHistory.Find(rooms);
			var live=record==null?null:PlacementHistory.Live();
			bool matches=record!=null && record.Matches(live);
			bool latest=!matches && recent!=null && placed!=null && ticket!=null && General.Map.UndoRedo.NextUndo==ticket;
			string label=matches?"Restore the area to before placement":latest?"Restore before last placement — "+recent.Title:null;
			string reason=matches?"Restore the original walls, sectors and heights. Lift the current build with its edits.":
				latest?"Undo the entire latest placement of "+recent.Title+" and pick up that original build, regardless of selection.":
				!PlacementHistory.Enabled?"Restore unavailable. Remember is off.":record==null?"No matching placement for this selection.":"Restore unavailable. Nearby geometry changed.";
			var components=new List<HashSet<Sector>>();
			var remaining=new HashSet<Sector>(rooms);
			while(remaining.Count>0)
			{
				var connected=new HashSet<Sector>();
				var queue=new Queue<Sector>();
				queue.Enqueue(remaining.First());
				while(queue.Count>0)
				{
					var room=queue.Dequeue();
					if(!remaining.Remove(room)) continue;
					connected.Add(room);
					foreach(var side in room.Sidedefs)
						if(side.Other!=null && remaining.Contains(side.Other.Sector)) queue.Enqueue(side.Other.Sector);
				}
				components.Add(connected);
			}
			var mode=(SectorsMode)General.Editing.Mode;
			var boundary=rooms.SelectMany(s=>s.Sidedefs).Where(sd=>sd.Other==null || !rooms.Contains(sd.Other.Sector)).ToList();
			if(boundary.Count==0) throw new InvalidOperationException("The selected sectors have no outer boundary.");
			bool enclosed=boundary.All(sd=>sd.Other!=null);
			int neighbors=boundary.Where(sd=>sd.Other!=null).Select(sd=>sd.Other.Sector).Distinct().Count();
			bool triggers=rooms.SelectMany(s=>s.Sidedefs).Any(sd=>sd.Line.Action!=0 || sd.Line.Tags.Any(t=>t!=0));
			var hosts=FillCandidates(rooms,boundary);
			// Never extend one host across unrelated detached parts.
			if(components.Count>1) hosts.RemoveAll(candidate=>components.Any(part=>
				!part.Any(s=>s.Sidedefs.Any(sd=>sd.Other!=null && sd.Other.Sector==candidate))));
			Sector host;
			bool restore;
			if(!ChooseFootprint(rooms.Count,neighbors,enclosed,hosts,triggers,label,reason,latest,out restore,out host)) return;
			if(restore)
			{
				if(matches) RestoreRemembered(rooms,mode,record,live);
				else if(latest) Place(recent,true);
				return;
			}

			var item=SaveLift(rooms);
			var things=item.Things.ToArray();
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
			Place(item,false,true);
		}
	}
}
