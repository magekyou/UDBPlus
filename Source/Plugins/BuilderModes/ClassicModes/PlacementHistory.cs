using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using CodeImp.DoomBuilder.Config;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.BuilderModes
{
	// Private sidecar records use map coordinates, never sector/line indices.
	// Store the properties UDB exposes through Update, including arbitrary UDMF fields.
	internal static class RoomImage
	{
		internal static string Digest(byte[] bytes)
		{
			using(var hash=SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(bytes));
		}

		internal static int Count(BinaryReader r,int limit)
		{
			int n=r.ReadInt32();
			if(n<0 || n>limit) throw new InvalidDataException("Invalid placement record.");
			return n;
		}

		private static void WriteFlags(BinaryWriter w,Dictionary<string,bool> flags)
		{
			var keys=flags.Where(p=>p.Value).Select(p=>p.Key).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
			w.Write(keys.Length);
			foreach(var key in keys) w.Write(key);
		}
		private static Dictionary<string,bool> Flags(BinaryReader r)
		{
			var flags=new Dictionary<string,bool>();
			for(int n=Count(r,65536);n>0;n--) flags.Add(r.ReadString(),true);
			return flags;
		}
		private static void Numbers(BinaryWriter w,IEnumerable<int> values)
		{
			var nums=values.ToArray();w.Write(nums.Length);foreach(int n in nums) w.Write(n);
		}
		private static List<int> Numbers(BinaryReader r)
		{
			var ns=new List<int>();
			for(int n=Count(r,65536);n>0;n--) ns.Add(r.ReadInt32());
			return ns;
		}
		private static void Props(BinaryWriter w,MapElement e)
		{
			w.Write(e.Fields.Count);
			foreach(var p in e.Fields.OrderBy(k=>k.Key,StringComparer.Ordinal))
			{
				w.Write(p.Key);w.Write(p.Value.Type);
				var value=p.Value.Value;
				if(value is int) {w.Write((byte)0);w.Write((int)value);}
				else if(value is double) {w.Write((byte)1);w.Write((double)value);}
				else if(value is bool) {w.Write((byte)2);w.Write((bool)value);}
				else {w.Write((byte)3);w.Write((string)value);}
			}
		}
		private static void Props(BinaryReader r,MapElement e)
		{
			if(e!=null) {e.Fields.BeforeFieldsChange();e.Fields.Clear();}
			for(int n=Count(r,65536);n>0;n--)
			{
				string key=r.ReadString();int type=r.ReadInt32();object value;
				switch(r.ReadByte())
				{
					case 0:value=r.ReadInt32();break;
					case 1:value=r.ReadDouble();break;
					case 2:value=r.ReadBoolean();break;
					case 3:value=r.ReadString();break;
					default:throw new InvalidDataException();
				}
				if(e!=null) e.Fields[key]=new UniValue(type,value);
			}
		}
		private static void Plane(BinaryWriter w,double offset,Vector3D normal)
		{
			w.Write(offset);w.Write(normal.x);w.Write(normal.y);w.Write(normal.z);
		}
		private static Vector3D Normal(BinaryReader r){return new Vector3D(r.ReadDouble(),r.ReadDouble(),r.ReadDouble());}
		private static void Position(BinaryWriter w,Vertex v)
		{
			w.Write(v.Position.x==0?0:v.Position.x);w.Write(v.Position.y==0?0:v.Position.y);
		}
		private static void Corner(BinaryWriter w,Vertex v)
		{
			Position(w,v);w.Write(v.ZFloor);w.Write(v.ZCeiling);Props(w,v);
		}
		private static IEnumerable<Sidedef> Ordered(Sector s)
		{
			return s.Sidedefs.OrderBy(sd=>sd.Line.Start.Position.x).ThenBy(sd=>sd.Line.Start.Position.y)
				.ThenBy(sd=>sd.Line.End.Position.x).ThenBy(sd=>sd.Line.End.Position.y).ThenBy(sd=>sd.IsFront);
		}
		internal static string Shape(Sector s)
		{
			using(var stream=new MemoryStream())
			using(var w=new BinaryWriter(stream))
			{
				foreach(var sd in Ordered(s))
				{
					Position(w,sd.Line.Start);Position(w,sd.Line.End);w.Write(sd.IsFront);w.Write(sd.Other!=null);
				}
				return Digest(stream.ToArray());
			}
		}
		internal static byte[] Capture(Sector s,HashSet<Sector> omit=null)
		{
			using(var stream=new MemoryStream())
			using(var w=new BinaryWriter(stream))
			{
				w.Write(s.FloorHeight);w.Write(s.CeilHeight);w.Write(s.FloorTexture);w.Write(s.CeilTexture);
				w.Write(s.Effect);WriteFlags(w,s.GetFlags());Numbers(w,s.Tags);w.Write(s.Brightness);
				Plane(w,s.FloorSlopeOffset,s.FloorSlope);Plane(w,s.CeilSlopeOffset,s.CeilSlope);Props(w,s);
				var sides=Ordered(s).Where(sd=>omit==null || sd.Other==null || !omit.Contains(sd.Other.Sector)).ToArray();
				w.Write(sides.Length);
				foreach(var sd in sides)
				{
					var l=sd.Line;Corner(w,l.Start);Corner(w,l.End);
					WriteFlags(w,l.GetFlags());w.Write(l.RawFlags);w.Write(l.Activate);Numbers(w,l.Tags);
					w.Write(l.Action);Numbers(w,l.Args);Props(w,l);
					w.Write(sd.IsFront);w.Write(sd.Other!=null);
					w.Write(sd.OffsetX);w.Write(sd.OffsetY);w.Write(sd.HighTexture);
					w.Write(sd.MiddleTexture);w.Write(sd.LowTexture);WriteFlags(w,sd.GetFlags());Props(w,sd);
				}
				return stream.ToArray();
			}
		}

		private static Vertex Corner(BinaryReader r,Dictionary<Vector2D,Vertex> vertices)
		{
			var at=new Vector2D(r.ReadDouble(),r.ReadDouble());
			double floor=r.ReadDouble(),ceiling=r.ReadDouble();
			Vertex v;
			if(!vertices.TryGetValue(at,out v))
			{
				v=General.Map.Map.CreateVertex(at);
				if(v==null) throw new InvalidOperationException("Vertex limit.");
				v.ZFloor=floor;v.ZCeiling=ceiling;Props(r,v);
				vertices.Add(at,v);
			}
			else Props(r,null);
			return v;
		}

		internal static Sector Restore(byte[] data,Dictionary<Vector2D,Vertex> vertices)
		{
			var map=General.Map.Map;
			using(var r=new BinaryReader(new MemoryStream(data,false)))
			{
				var room=map.CreateSector();
				if(room==null) throw new InvalidOperationException("Sector limit.");
				room.Update(r.ReadInt32(),r.ReadInt32(),r.ReadString(),r.ReadString(),r.ReadInt32(),Flags(r),
					Numbers(r),r.ReadInt32(),r.ReadDouble(),Normal(r),r.ReadDouble(),Normal(r));
				Props(r,room);
				for(int n=Count(r,1000000);n>0;n--)
				{
					var a=Corner(r,vertices);var b=Corner(r,vertices);
					var flags=Flags(r);var raw=r.ReadUInt16();var activate=r.ReadInt32();var tags=Numbers(r);
					var action=r.ReadInt32();var args=Numbers(r);
					var l=a.Linedefs.FirstOrDefault(e=>e.Start==a && e.End==b);
					if(l==null)
					{
						if(a.Linedefs.Any(e=>e.Start==b && e.End==a)) throw new InvalidOperationException("A boundary was reversed.");
						l=map.CreateLinedef(a,b);
						if(l==null) throw new InvalidOperationException("Linedef limit.");
						l.Update(flags,raw,activate,tags,action,args.ToArray());Props(r,l);
					}
					else Props(r,null);
					bool front=r.ReadBoolean();r.ReadBoolean();
					if((front?l.Front:l.Back)!=null) throw new InvalidOperationException("A wall is already occupied.");
					var side=map.CreateSidedef(l,front,room);
					if(side==null) throw new InvalidOperationException("Sidedef limit.");
					side.Update(r.ReadInt32(),r.ReadInt32(),r.ReadString(),r.ReadString(),r.ReadString(),Flags(r));
					Props(r,side);
				}
				if(r.BaseStream.Position!=data.Length) throw new InvalidDataException();
				return room;
			}
		}
	}

	internal sealed class Placement
	{
		// A freestanding island cut out of a single room needs no rebuild of
		// its host. Verify that nothing new is attached to the removable vertices.
		internal bool Island;
		internal readonly List<string> Actors=new List<string>();
		internal static string ActorKey(Thing t)
		{
			return string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0}:{1:R},{2:R},{3:R}",t.Type,t.Position.x,t.Position.y,t.Position.z);
		}
		internal HashSet<Thing> FindActors()
		{
			var expected=new HashSet<string>(Actors);
			return new HashSet<Thing>(General.Map.Map.Things.Where(t=>expected.Contains(ActorKey(t)))
				.GroupBy(ActorKey).Where(g=>g.Count()==1).Select(g=>g.First()));
		}
		private Sector IslandHost(Dictionary<string,Sector> live)
		{
			if(!Island || Built.Any(key=>!live.ContainsKey(key) || live[key]==null)) return null;
			var selected=new HashSet<Sector>(Built.Select(k=>live[k]));
			var edges=selected.SelectMany(s=>s.Sidedefs).ToList();
			if(edges.Any(sd=>sd.Other==null)) return null;
			var hosts=edges.Select(sd=>sd.Other.Sector).Where(s=>!selected.Contains(s)).Distinct().ToList();
			if(hosts.Count!=1) return null;
			var remove=new HashSet<Linedef>(edges.Select(sd=>sd.Line));
			if(!hosts[0].Sidedefs.Any(sd=>!remove.Contains(sd.Line))) return null;
			foreach(var l in remove)
				if(l.Start.Linedefs.Any(x=>!remove.Contains(x)) || l.End.Linedefs.Any(x=>!remove.Contains(x))) return null;
			return hosts[0];
		}
		internal string Name;
		internal readonly Dictionary<string,byte[]> Before=new Dictionary<string,byte[]>();
		internal readonly Dictionary<string,string> After=new Dictionary<string,string>();
		internal readonly HashSet<string> Built=new HashSet<string>();
		internal long Size {get{return Before.Values.Sum(b=>(long)b.Length)+After.Count*160L+Actors.Count*128L;}}
		public override string ToString(){return Name+"    ·    "+Built.Count+" sector"+(Built.Count==1?"":"s");}

		internal void Write(BinaryWriter w)
		{
			w.Write(Name);w.Write(Island);w.Write(Actors.Count);foreach(string key in Actors) w.Write(key);
			w.Write(Before.Count);
			foreach(var pair in Before){w.Write(pair.Key);w.Write(pair.Value.Length);w.Write(pair.Value);}
			w.Write(After.Count);
			foreach(var pair in After){w.Write(pair.Key);w.Write(pair.Value);w.Write(Built.Contains(pair.Key));}
		}
		internal static Placement Read(BinaryReader r)
		{
			var p=new Placement{Name=r.ReadString(),Island=r.ReadBoolean()};
			for(int n=RoomImage.Count(r,100000);n>0;n--) p.Actors.Add(r.ReadString());
			for(int n=RoomImage.Count(r,100000);n>0;n--)
			{
				string key=r.ReadString();int length=RoomImage.Count(r,PlacementHistory.Budget);
				if(length>r.BaseStream.Length-r.BaseStream.Position) throw new InvalidDataException();
				p.Before.Add(key,r.ReadBytes(length));
			}
			for(int n=RoomImage.Count(r,100000);n>0;n--)
			{
				string key=r.ReadString();p.After.Add(key,r.ReadString());
				if(r.ReadBoolean()) p.Built.Add(key);
			}
			if(p.Built.Count==0) throw new InvalidDataException();
			return p;
		}

		internal bool Matches(Dictionary<string,Sector> live)
		{
			if(Island) return IslandHost(live)!=null;
			foreach(var pair in After)
			{
				Sector s;
				if(!live.TryGetValue(pair.Key,out s) || s==null) return false;
				// The build is captured live at lift time, so its own properties may change.
				if(!Built.Contains(pair.Key) && RoomImage.Digest(RoomImage.Capture(s))!=pair.Value) return false;
			}
			return true;
		}

		internal void Restore(Dictionary<string,Sector> live,Thing[] carried)
		{
			if(!Matches(live)) throw new InvalidOperationException("Surroundings changed. No history applied.");
			var map=General.Map.Map;
			var affected=After.Keys.Where(k=>!Island || Built.Contains(k)).Select(k=>live[k]).ToList();
			var edges=affected.SelectMany(s=>s.Sidedefs).Select(sd=>sd.Line).Distinct().ToArray();
			map.ClearAllSelected();
			General.Map.UndoRedo.CreateUndo("Restore placement footprint");
			try
			{
				map.BeginAddRemove();
				try
				{
					foreach(var t in carried) if(!t.IsDisposed) t.Dispose();
					foreach(var room in affected) if(!room.IsDisposed) room.Dispose();
					foreach(var edge in edges)
						if(!edge.IsDisposed && (Island || (edge.Front==null && edge.Back==null))) edge.Dispose();
					var vertices=new Dictionary<Vector2D,Vertex>();
					foreach(var v in map.Vertices) if(!vertices.ContainsKey(v.Position)) vertices.Add(v.Position,v);
					var rebuilt=new List<Sector>();
					if(!Island) foreach(var pair in Before)
					{
						var s=RoomImage.Restore(pair.Value,vertices);
						if(RoomImage.Shape(s)!=pair.Key) throw new InvalidDataException("Room boundary mismatch.");
						rebuilt.Add(s);
					}
					foreach(var s in rebuilt)
						if(!RoomImage.Capture(s).SequenceEqual(Before[RoomImage.Shape(s)]))
							throw new InvalidDataException("A shared edge no longer matches its history.");
					if(edges.Any(l=>!l.IsDisposed && l.Front==null)) throw new InvalidOperationException("Unresolved wall.");
				}
				finally {map.EndAddRemove();}
				map.Update();
				foreach(var t in map.Things) if(t.Sector==null || t.Sector.IsDisposed) t.DetermineSector();
				General.Map.Data.UpdateUsedTextures();General.Map.ThingsFilter.Update();
				General.Map.Renderer2D.UpdateExtraFloorFlag();
				General.Map.IsChanged=true;
			}
			catch
			{
				General.Map.UndoRedo.WithdrawUndo();map.Update();throw;
			}
		}
	}

	internal sealed class PlacementHistory
	{
		internal const int Budget=32*1024*1024;
		private static readonly List<Placement> entries=new List<Placement>();
		private readonly Dictionary<Sector,byte[]> original=new Dictionary<Sector,byte[]>();
		private readonly Dictionary<Sector,string> shape=new Dictionary<Sector,string>();
		private readonly HashSet<Sector> moving=new HashSet<Sector>();
		private readonly HashSet<Thing> previousThings;
		private readonly string name;
		private readonly MapSet map;
		internal static bool Enabled=true;
		internal static PlacementHistory PendingPaste;
		internal static IEnumerable<Placement> Entries {get{return entries;}}
		private PlacementHistory(string label,IEnumerable<Sector> source)
		{
			name=label;map=General.Map.Map;previousThings=new HashSet<Thing>(map.Things);
			if(source!=null) moving.UnionWith(source);
			long used=0;
			foreach(var s in map.Sectors)
			{
				if(moving.Contains(s)) continue;
				var bytes=RoomImage.Capture(s);used+=bytes.Length;
				if(used>Budget) throw new InvalidOperationException("Placement capture exceeds the history memory limit.");
				original.Add(s,bytes);shape.Add(s,RoomImage.Shape(s));
			}
		}

		private static void Warn(Exception e)
		{
			General.Interface.DisplayStatus(StatusType.Warning,"Placement history: "+e.GetBaseException().Message);
		}

		internal static PlacementHistory Begin(string name,IEnumerable<Sector> moved=null)
		{
			if(!Enabled || General.Map==null) return null;
			try
			{
				if(moved!=null)
				{
					var set=new HashSet<Sector>(moved);
					// Never synthesize an empty source behind an already attached drag.
					if(set.Count==0 || set.Any(s=>s.Sidedefs.Any(sd=>sd.Other!=null && !set.Contains(sd.Other.Sector)))) return null;
					moved=set;
				}
				return new PlacementHistory(name,moved);
			}
			catch(Exception e){Warn(e);return null;}
		}

		internal void Commit(IEnumerable<Sector> explicitBuild=null)
		{
			if(General.Map==null || General.Map.Map!=map) return;
			try
			{
				var targets=explicitBuild==null?null:new HashSet<Sector>(explicitBuild);
				var p=new Placement{Name=name};
				var placedRooms=new HashSet<Sector>();
				foreach(var s in map.Sectors)
				{
					byte[] old;
					bool added=!original.TryGetValue(s,out old);
					bool build=targets==null?added:targets.Contains(s);
					var bytes=RoomImage.Capture(s);
					if(!added && bytes.SequenceEqual(old)) continue;
					var key=RoomImage.Shape(s);
					if(!added) p.Before.Add(shape[s],old);
					p.After.Add(key,RoomImage.Digest(bytes));
					if(build) {p.Built.Add(key);placedRooms.Add(s);}
				}
				// A swallowed room has no surviving boundary to validate on a later lift.
				// Do not replay an unguarded deletion over subsequent construction.
				if(original.Keys.Any(s=>s.IsDisposed)) return;
				if(explicitBuild!=null && !p.Built.Any(k=>!p.Before.ContainsKey(k))) return;
				if(p.Before.Count==1 && p.After.Count==p.Built.Count+1)
				{
					var built=placedRooms;
					var hosts=built.SelectMany(s=>s.Sidedefs).Where(sd=>sd.Other!=null && !built.Contains(sd.Other.Sector))
						.Select(sd=>sd.Other.Sector).Distinct().ToList();
					p.Island=hosts.Count==1 && built.All(s=>s.Sidedefs.All(sd=>sd.Other!=null)) &&
						RoomImage.Capture(hosts[0],built).SequenceEqual(p.Before.Values.First());
				}
				foreach(var t in map.Things)
					if(!previousThings.Contains(t)) p.Actors.Add(Placement.ActorKey(t));
				if(p.Built.Count==0 || p.Size>Budget) return;
				entries.Insert(0,p);
				while(entries.Count>128 || entries.Sum(e=>e.Size)>Budget) entries.RemoveAt(entries.Count-1);
			}
			catch(Exception e){Warn(e);}
		}

		internal static Dictionary<string,Sector> Live()
		{
			var result=new Dictionary<string,Sector>();
			foreach(var s in General.Map.Map.Sectors)
			{
				var key=RoomImage.Shape(s);
				result[key]=result.ContainsKey(key)?null:s;
			}
			return result;
		}

		internal static Placement Find(IEnumerable<Sector> selected)
		{
			if(!Enabled) return null;
			var keys=new HashSet<string>(selected.Select(RoomImage.Shape));
			return entries.FirstOrDefault(p=>p.Built.SetEquals(keys));
		}

		internal static void Clear(){entries.Clear();PendingPaste=null;}
		private static string FileName()
		{
			var file=General.Map.FilePathName;
			if(string.IsNullOrEmpty(file)) return null;
			string level=General.Map.Options.LevelName;
			if(string.IsNullOrEmpty(level) || level.IndexOfAny(Path.GetInvalidFileNameChars())>=0) return null;
			return file+"."+level+".udbplus";
		}

		internal static byte[] Encode(IEnumerable<Placement> records,string format)
		{
			using(var stream=new MemoryStream())
			using(var w=new BinaryWriter(stream))
			{
				w.Write("UDBPlus.Placement.1");w.Write(format);
				w.Write(records.Count());
				foreach(var p in records) p.Write(w);
				w.Flush();
				w.Write(RoomImage.Digest(stream.ToArray()));
				return stream.ToArray();
			}
		}
		internal static List<Placement> Decode(byte[] bytes,string format)
		{
			using(var r=new BinaryReader(new MemoryStream(bytes,false)))
			{
				if(r.ReadString()!="UDBPlus.Placement.1" || r.ReadString()!=format) throw new InvalidDataException("Incompatible history.");
				var result=new List<Placement>();
				for(int n=RoomImage.Count(r,128);n>0;n--) result.Add(Placement.Read(r));
				var hash=RoomImage.Digest(bytes.Take((int)r.BaseStream.Position).ToArray());
				if(r.ReadString()!=hash || r.BaseStream.Position!=bytes.Length) throw new InvalidDataException("History checksum failed.");
				return result;
			}
		}

		private static string Format(){return General.Map.FormatInterface.GetType().Name+"/"+General.Map.Options.LevelName;}
		internal static void Load()
		{
			Clear();
			try
			{
				string path=FileName();
				if(path==null || !File.Exists(path)) return;
				if(new FileInfo(path).Length>Budget+1048576) throw new InvalidDataException("History file too large.");
				entries.AddRange(Decode(File.ReadAllBytes(path),Format()));
			}
			catch(Exception e){Warn(e);}
		}
		internal static void Save()
		{
			if(General.Map==null || General.Map.IsChanged || entries.Count==0) return;
			try
			{
				string path=FileName();
				if(path==null) return;
				string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
				File.WriteAllBytes(temp,Encode(entries,Format()));
				if(File.Exists(path)) File.Replace(temp,path,path+".previous");
				else File.Move(temp,path);
			}
			catch(Exception e){Warn(e);}
		}
	}

	public partial class BuilderPlug
	{
		public override bool OnPasteBegin(PasteOptions options,bool result)
		{
			PlacementHistory.PendingPaste=result?PlacementHistory.Begin("Paste / build"):null;
			return base.OnPasteBegin(options,result);
		}
		public override void OnMapSaveEnd(SavePurpose purpose)
		{
			base.OnMapSaveEnd(purpose);
			if(purpose==SavePurpose.Normal || purpose==SavePurpose.AsNewFile || purpose==SavePurpose.IntoFile)
				PlacementHistory.Save();
		}
	}
}
