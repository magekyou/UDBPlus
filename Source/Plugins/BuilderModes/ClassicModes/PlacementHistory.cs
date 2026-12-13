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
		// Sections erased by destructive paste cannot be matched by their old
		// sector references. Guard the replacement area with a local topology hash.
		internal double[] ErasedBounds;
		internal string ErasedGuard;
		internal static double[] Bounds(Sector s)
		{
			var b=new[]{double.MaxValue,double.MaxValue,double.MinValue,double.MinValue};
			foreach(var sd in s.Sidedefs)
			{
				var v=sd.Line.Start.Position;var u=sd.Line.End.Position;
				b[0]=Math.Min(b[0],Math.Min(v.x,u.x));b[1]=Math.Min(b[1],Math.Min(v.y,u.y));
				b[2]=Math.Max(b[2],Math.Max(v.x,u.x));b[3]=Math.Max(b[3],Math.Max(v.y,u.y));
			}
			return b;
		}
		internal string LocalGuard(Dictionary<Sector,string> before=null,Dictionary<Sector,double[]> priorBounds=null)
		{
			var b=ErasedBounds;
			var keys=new List<string>();
			IEnumerable<Sector> scope=before==null?General.Map.Map.Sectors.AsEnumerable():before.Keys.AsEnumerable();
			foreach(var s in scope)
			{
				var r=priorBounds==null?Bounds(s):priorBounds[s];
				if(r[0]<=b[2] && r[1]<=b[3] && r[2]>=b[0] && r[3]>=b[1]) keys.Add(before==null?RoomImage.Shape(s):before[s]);
			}
			keys.Sort(StringComparer.Ordinal);
			return RoomImage.Digest(Encoding.ASCII.GetBytes(string.Concat(keys)));
		}

		internal string Name;
		internal readonly Dictionary<string,byte[]> Before=new Dictionary<string,byte[]>();
		internal readonly Dictionary<string,string> After=new Dictionary<string,string>();
		internal readonly HashSet<string> Built=new HashSet<string>();
		internal long SerializedSize()
		{
			return PlacementHistory.Slot.StringBytes(Name)+13L+Actors.Sum(k=>PlacementHistory.Slot.StringBytes(k))+
				Before.Sum(p=>PlacementHistory.Slot.StringBytes(p.Key)+4+p.Value.LongLength)+
				After.Sum(p=>PlacementHistory.Slot.StringBytes(p.Key)+PlacementHistory.Slot.StringBytes(p.Value)+1);
		}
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
				string key=r.ReadString();int length=RoomImage.Count(r,int.MaxValue);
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
			if(ErasedBounds!=null && LocalGuard()!=ErasedGuard) return false;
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
					// UDB locks collection enumeration until EndAddRemove. Index the
					// remaining vertices after disposal, before creating new geometry.
					if(!Island && Before.Count!=0)
					{
						int count=map.Vertices.Count;
						for(int i=0;i<count;i++)
						{
							var v=map.GetVertexByIndex(i);
							if(!vertices.ContainsKey(v.Position)) vertices.Add(v.Position,v);
						}
					}
					var rebuilt=new Dictionary<string,Sector>();
					if(!Island) foreach(var pair in Before)
					{
						rebuilt.Add(pair.Key,RoomImage.Restore(pair.Value,vertices));
					}
					// A two-sided wall is only complete after both rooms exist.
					foreach(var pair in rebuilt)
					{
						if(RoomImage.Shape(pair.Value)!=pair.Key) throw new InvalidDataException("Room boundary mismatch.");
						if(!RoomImage.Capture(pair.Value).SequenceEqual(Before[pair.Key]))
							throw new InvalidDataException("A shared edge no longer matches its history.");
					}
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
		// Only the small outline index stays resident. Each entry has an independent
		// deflate stream, so browsing the shelf never expands the entire archive.
		internal sealed class Slot
		{
			internal readonly Placement Index=new Placement();
			internal byte[] Cache;
			internal int Length,RawLength;
			internal long Offset;
			internal string FilePath,Hash;
			private FileStream spill;
			internal long Bytes {get{return 8L+45+4+Index.Built.Count*45L+StringBytes(Index.Name)+Length;}}
			internal static long StringBytes(string text)
			{
				int size=System.Text.Encoding.UTF8.GetByteCount(text);
				long total=size+1L;
				while(size>=128){total++;size>>=7;}
				return total;
			}
			internal static Slot Pack(Placement item)
			{
				var slot=new Slot();
				slot.Index.Name=item.Name;
				slot.Index.Built.UnionWith(item.Built);
				using(var buffer=new MemoryStream())
				{
					using(var zip=new System.IO.Compression.DeflateStream(buffer,System.IO.Compression.CompressionLevel.Fastest,true))
					using(var writer=new BinaryWriter(zip))
					{
						item.Write(writer);
						if(item.ErasedBounds!=null)
						{
							foreach(double v in item.ErasedBounds) writer.Write(v);
							writer.Write(item.ErasedGuard);
						}
					}
					slot.Cache=buffer.ToArray();
				}
				slot.Length=slot.Cache.Length;
				slot.RawLength=checked((int)item.SerializedSize()+(item.ErasedBounds==null?0:32+45));
				slot.Hash=RoomImage.Digest(slot.Cache);
				return slot;
			}
			internal void Release()
			{
				if(spill!=null) {spill.Dispose();spill=null;}
			}
			internal void Spill()
			{
				if(Cache==null) return;
				if(FilePath==null)
				{
					string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".udbplus-cache");
					spill=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
					try {spill.Write(Cache,0,Cache.Length);spill.Flush();}
					catch {Release();throw;}
					FilePath=temp;Offset=0;
				}
				Cache=null;
			}
			internal byte[] Fetch()
			{
				if(Cache!=null) return Cache;
				using(var r=new BinaryReader(spill??File.OpenRead(FilePath),System.Text.Encoding.UTF8,spill!=null))
				{
					r.BaseStream.Position=Offset;
					byte[] data=r.ReadBytes(Length);
					if(data.Length!=Length || RoomImage.Digest(data)!=Hash) throw new InvalidDataException("Placement data changed or was damaged.");
					return data;
				}
			}
			internal Placement Expand()
			{
				using(var zip=new System.IO.Compression.DeflateStream(new MemoryStream(Fetch(),false),System.IO.Compression.CompressionMode.Decompress))
				using(var raw=new MemoryStream())
				{
					byte[] block=new byte[65536];
					int n;
					while((n=zip.Read(block,0,block.Length))>0)
					{
						if(raw.Length+n>RawLength) throw new InvalidDataException("Invalid placement size.");
						raw.Write(block,0,n);
					}
					if(raw.Length!=RawLength) throw new InvalidDataException("Incomplete placement.");
					raw.Position=0;
					using(var r=new BinaryReader(raw))
					{
						var p=Placement.Read(r);
						if(raw.Length-raw.Position==77)
						{
							p.ErasedBounds=new[]{r.ReadDouble(),r.ReadDouble(),r.ReadDouble(),r.ReadDouble()};
							p.ErasedGuard=r.ReadString();
						}
						if(raw.Position!=raw.Length || p.Name!=Index.Name || !p.Built.SetEquals(Index.Built))
							throw new InvalidDataException("Placement index mismatch.");
						return p;
					}
				}
			}
			internal long Write(BinaryWriter w)
			{
				w.Write(Index.Name);w.Write(Index.Built.Count);
				foreach(string key in Index.Built) w.Write(key);
				w.Write(RawLength);w.Write(Length);w.Write(Hash);
				long start=w.BaseStream.Position;
				w.Write(Fetch());
				return start;
			}
			internal static Slot Read(BinaryReader r,string path)
			{
				var s=new Slot{FilePath=path};
				s.Index.Name=r.ReadString();
				for(int n=RoomImage.Count(r,100000);n>0;n--)
				{
					var key=r.ReadString();
					if(key.Length!=44 || !s.Index.Built.Add(key)) throw new InvalidDataException("Invalid outline key.");
				}
				s.RawLength=RoomImage.Count(r,int.MaxValue);
				s.Length=RoomImage.Count(r,int.MaxValue);
				s.Hash=r.ReadString();s.Offset=r.BaseStream.Position;
				if(s.Index.Built.Count==0 || s.Hash.Length!=44 || s.RawLength==0 || s.Length==0 ||
					s.Offset+s.Length>r.BaseStream.Length) throw new InvalidDataException("Incomplete history index.");
				r.BaseStream.Seek(s.Length,SeekOrigin.Current);
				return s;
			}
		}

		internal const int DefaultCount=2048,DefaultRam=512,DefaultDisk=4096;
		internal const long MiB=1024L*1024;
		internal static int Limit=DefaultCount,RamMB=DefaultRam,DiskMB=DefaultDisk;
		private const string Magic="UDBPlus.Placement.2";
		private static readonly List<Slot> entries=new List<Slot>();
		internal static IEnumerable<Placement> Entries {get{return entries.Select(e=>e.Index);}}
		internal static Placement Expand(Placement index){return entries.First(e=>e.Index==index).Expand();}
		internal static long CachedBytes {get{return entries.Sum(e=>e.Cache==null?0L:e.Length);}}
		private static long HeaderSize {get{return Slot.StringBytes(Magic)+Slot.StringBytes(Format())+4;}}
		internal static long DiskBytes {get{return HeaderSize+entries.Sum(e=>e.Bytes);}}
		internal static int Keep(int count,int disk)
		{
			long total=HeaderSize;int kept=0;
			foreach(var entry in entries)
			{
				total+=entry.Bytes;
				if(kept>=count || total>disk*MiB) break;
				kept++;
			}
			return kept;
		}
		internal static void Configure(int count,int ram,int disk)
		{
			count=Math.Max(1,Math.Min(100000,count));
			ram=Math.Max(1,Math.Min(65536,ram));
			disk=Math.Max(1,Math.Min(1048576,disk));
			int keep=entries.Count==0?0:Keep(count,disk);
			long remaining=ram*MiB;
			for(int i=0;i<keep;i++)
			{
				var slot=entries[i];
				if(slot.Cache==null) continue;
				if(slot.Length>remaining) slot.Spill();
				else remaining-=slot.Length;
			}
			if(keep<entries.Count) dirty=true;
			for(int i=entries.Count-1;i>=keep;i--){entries[i].Release();entries.RemoveAt(i);}
			Limit=count;RamMB=ram;DiskMB=disk;
		}
		internal static void Remember(Placement item)
		{
			var slot=Slot.Pack(item);
			if(slot.Bytes+HeaderSize>DiskMB*MiB) throw new InvalidOperationException("This placement exceeds your history disk budget.");
			entries.Insert(0,slot);
			try {Configure(Limit,RamMB,DiskMB);dirty=true;}
			catch {entries.Remove(slot);slot.Release();throw;}
		}
		private readonly Dictionary<Sector,byte[]> original=new Dictionary<Sector,byte[]>();
		private readonly Dictionary<Sector,string> shape=new Dictionary<Sector,string>();
		private readonly HashSet<Sector> moving=new HashSet<Sector>();
		private readonly HashSet<Thing> previousThings;
		private readonly string name;
		private readonly MapSet map;
		internal static bool Enabled=true;
		internal static PlacementHistory PendingPaste;

		private FileStream scratch;
		private readonly Dictionary<Sector,double[]> bounds=new Dictionary<Sector,double[]>();
		private readonly Dictionary<Sector,long> offsets=new Dictionary<Sector,long>();

		internal void ReleaseCapture()
		{
			if(scratch!=null) {scratch.Dispose();scratch=null;}
			original.Clear();shape.Clear();offsets.Clear();bounds.Clear();moving.Clear();previousThings.Clear();
		}

		private PlacementHistory(string label,IEnumerable<Sector> source)
		{
			name=label;map=General.Map.Map;previousThings=new HashSet<Thing>(map.Things);
			if(source!=null) moving.UnionWith(source);
			long remaining=RamMB*MiB-CachedBytes;
			try
			{
				foreach(var s in map.Sectors)
				{
					if(moving.Contains(s)) continue;
					var bytes=RoomImage.Capture(s);
					if(bytes.Length>remaining)
					{
						if(scratch==null) scratch=new FileStream(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".udbplus-capture"),
							FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose);
						offsets.Add(s,scratch.Position);
						var size=BitConverter.GetBytes(bytes.Length);
						scratch.Write(size,0,size.Length);
						scratch.Write(bytes,0,bytes.Length);
						original.Add(s,null);
					}
					else {remaining-=bytes.Length;original.Add(s,bytes);}
					shape.Add(s,RoomImage.Shape(s));bounds.Add(s,Placement.Bounds(s));
				}
			}
			catch {ReleaseCapture();throw;}
		}

		private byte[] ReadCapture(Sector s)
		{
			scratch.Position=offsets[s];
			using(var reader=new BinaryReader(scratch,System.Text.Encoding.UTF8,true))
			{
				int size=reader.ReadInt32();
				var data=reader.ReadBytes(size);
				if(data.Length!=size) throw new EndOfStreamException();
				return data;
			}
		}

		private static void Warn(Exception e)
		{
			General.Interface.DisplayStatus(StatusType.Warning,"Placement history: "+e.GetBaseException().Message);
		}

		internal static PlacementHistory Begin(string name,IEnumerable<Sector> moved=null)
		{
			if(General.Map==null || (!Enabled && name!="Paste / build" && (Extend==null || (name!="Draw sector" && name!="Draw grid" && name!="Grid cells")))) return null;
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

		private readonly List<Tuple<Vector2D,Vector2D>> footprint=new List<Tuple<Vector2D,Vector2D>>();
		internal HashSet<Sector> InsertedRooms()
		{
			var made=new HashSet<Sector>(map.Sectors.Where(s=>!original.ContainsKey(s)));
			// Replace can dispose the pasted sector objects. Retain their perimeter.
			foreach(var s in made)
			foreach(var sd in s.Sidedefs)
				if(sd.Other==null || !made.Contains(sd.Other.Sector))
					footprint.Add(Tuple.Create(sd.Line.Start.Position,sd.Line.End.Position));
			return made;
		}

		private bool InPaste(Sector room)
		{
			if(footprint.Count==0 || room.Sidedefs.Count==0) return false;
			// Probe inside each edge so split-off host fragments stay outside the build.
			foreach(var sd in room.Sidedefs)
			{
				var a=sd.Line.Start.Position;var b=sd.Line.End.Position;
				double dx=b.x-a.x,dy=b.y-a.y,len=Math.Sqrt(dx*dx+dy*dy);
				if(len<0.000001) return false;
				double f=(sd.IsFront?1:-1)*Math.Min(0.001,len*0.001)/len;
				double x=(a.x+b.x)*0.5+dy*f,y=(a.y+b.y)*0.5-dx*f;
				bool inside=false;
				foreach(var edge in footprint)
				{
					var p=edge.Item1;var q=edge.Item2;
					if((p.y>y)!=(q.y>y) && x<p.x+(q.x-p.x)*(y-p.y)/(q.y-p.y)) inside=!inside;
				}
				if(!inside) return false;
			}
			return true;
		}
		internal static Action<Placement,Dictionary<Sector,string>,Dictionary<Sector,double[]>,HashSet<Sector>> Extend;
		internal HashSet<Sector> Result { get; private set; }
		// Compose consecutive edits, preserving the map state from before the
		// first paste. Intermediate outlines must never become restored rooms.
		internal static bool Combine(HashSet<string> previous,Placement edit,HashSet<Sector> rooms,string title,Dictionary<Sector,string> before,Dictionary<Sector,double[]> priorBounds)
		{
			var slot=entries.FirstOrDefault(e=>e.Index.Built.SetEquals(previous));
			if(slot==null) return false;
			var root=slot.Expand();
			if(root.ErasedBounds!=null && root.LocalGuard(before,priorBounds)!=root.ErasedGuard) return false;
			var members=new HashSet<string>(rooms.Select(RoomImage.Shape));
			foreach(var pair in edit.Before)
			{
				string digest;
				if(root.After.TryGetValue(pair.Key,out digest))
				{
					if(!previous.Contains(pair.Key) && RoomImage.Digest(pair.Value)!=digest) return false;
					root.After.Remove(pair.Key);
				}
				else if(!root.Before.ContainsKey(pair.Key)) root.Before.Add(pair.Key,pair.Value);
			}
			foreach(var pair in edit.After) root.After[pair.Key]=pair.Value;
			if(!members.All(key=>root.After.ContainsKey(key))) return false;
			root.Built.Clear();root.Built.UnionWith(members);
			if(edit.ErasedBounds!=null)
			{
				if(root.ErasedBounds==null) root.ErasedBounds=edit.ErasedBounds;
				else for(int i=0;i<4;i++) root.ErasedBounds[i]=i<2?Math.Min(root.ErasedBounds[i],edit.ErasedBounds[i]):Math.Max(root.ErasedBounds[i],edit.ErasedBounds[i]);
			}
			if(root.ErasedBounds!=null) root.ErasedGuard=root.LocalGuard();
			root.Island=root.Island && edit.ErasedBounds==null && root.Before.Count==1 &&
				rooms.All(s=>s.Sidedefs.All(sd=>sd.Other!=null)) && root.After.Count==members.Count+1;
			if(!root.Matches(Live())) return false;
			edit.Name=title;edit.Island=root.Island;edit.ErasedBounds=root.ErasedBounds;edit.ErasedGuard=root.ErasedGuard;
			edit.Actors.AddRange(root.Actors);
			edit.Before.Clear();edit.After.Clear();edit.Built.Clear();
			foreach(var pair in root.Before) edit.Before.Add(pair.Key,pair.Value);
			foreach(var pair in root.After) edit.After.Add(pair.Key,pair.Value);
			edit.Built.UnionWith(members);
			return true;
		}
		internal void Commit(IEnumerable<Sector> explicitBuild=null,bool paste=false)
		{
			if(General.Map==null || General.Map.Map!=map) {ReleaseCapture();return;}
			try
			{
				var targets=explicitBuild==null?null:new HashSet<Sector>(explicitBuild);
				var p=new Placement{Name=name};
				var placedRooms=new HashSet<Sector>();
				foreach(var s in map.Sectors)
				{
					byte[] old;
					bool added=!original.TryGetValue(s,out old);
					if(!added && old==null) old=ReadCapture(s);
					bool build=targets==null?added:targets.Contains(s);
					var bytes=RoomImage.Capture(s);
					if(!added && bytes.SequenceEqual(old)) continue;
					if(paste && !build && InPaste(s)) build=true;
					var key=RoomImage.Shape(s);
					if(!added) p.Before.Add(shape[s],old);
					p.After.Add(key,RoomImage.Digest(bytes));
					if(build) {p.Built.Add(key);placedRooms.Add(s);}
				}
				// Retain the complete pre-images of sectors removed by Replace.
				foreach(var pair in original)
				{
					if(!pair.Key.IsDisposed) continue;
					p.Before.Add(shape[pair.Key],pair.Value??ReadCapture(pair.Key));
					var b=bounds[pair.Key];
					if(p.ErasedBounds==null) p.ErasedBounds=(double[])b.Clone();
					else for(int i=0;i<4;i++) p.ErasedBounds[i]=i<2?Math.Min(p.ErasedBounds[i],b[i]):Math.Max(p.ErasedBounds[i],b[i]);
				}
				if(p.ErasedBounds!=null) p.ErasedGuard=p.LocalGuard();
				if(!paste && explicitBuild!=null && !p.Built.Any(k=>!p.Before.ContainsKey(k))) return;
				if(p.ErasedBounds==null && p.Before.Count==1 && p.After.Count==p.Built.Count+1)
				{
					var built=placedRooms;
					var hosts=built.SelectMany(s=>s.Sidedefs).Where(sd=>sd.Other!=null && !built.Contains(sd.Other.Sector))
						.Select(sd=>sd.Other.Sector).Distinct().ToList();
					p.Island=hosts.Count==1 && built.All(s=>s.Sidedefs.All(sd=>sd.Other!=null)) &&
						RoomImage.Capture(hosts[0],built).SequenceEqual(p.Before.Values.First());
				}
				foreach(var t in map.Things)
					if(!previousThings.Contains(t)) p.Actors.Add(Placement.ActorKey(t));
				Result=placedRooms;
				if(!paste && Extend!=null && (name=="Draw sector" || name=="Draw grid" || name=="Grid cells"))
					Extend(p,shape,bounds,placedRooms);
				if(Enabled && p.Built.Count>0) Remember(p);
			}
			catch(Exception e){Warn(e);}
			finally {ReleaseCapture();}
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
			var found=entries.FirstOrDefault(p=>p.Index.Built.SetEquals(keys)); return found==null?null:found.Expand();
		}

		internal static void Clear(){foreach(var e in entries) e.Release();entries.Clear();if(PendingPaste!=null) PendingPaste.ReleaseCapture();PendingPaste=null;dirty=false;blocked=null;}
		private static string FileName()
		{
			var file=General.Map.FilePathName;
			if(string.IsNullOrEmpty(file)) return null;
			string level=General.Map.Options.LevelName;
			if(string.IsNullOrEmpty(level) || level.IndexOfAny(Path.GetInvalidFileNameChars())>=0) return null;
			return file+"."+level+".udbplus";
		}

		// Version 1 is retained for migration and its compatibility tests only.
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
		private static bool dirty;
		private static string blocked;
		internal static void Load()
		{
			Clear();
			string path=null;
			try
			{
				path=FileName();
				if(path==null || !File.Exists(path)) return;
				using(var r=new BinaryReader(File.OpenRead(path)))
				{
					string version=r.ReadString();
					if(version=="UDBPlus.Placement.1")
					{
						if(r.BaseStream.Length>33*MiB) throw new InvalidDataException("Invalid legacy file.");
						r.BaseStream.Position=0;
						foreach(var old in Decode(r.ReadBytes((int)r.BaseStream.Length),Format())) entries.Add(Slot.Pack(old));
						dirty=true;
					}
					else
					{
						if(version!=Magic || r.ReadString()!=Format()) throw new InvalidDataException("Incompatible history.");
						for(int n=RoomImage.Count(r,100000);n>0;n--) entries.Add(Slot.Read(r,path));
						if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("Unexpected history data.");
					}
				}
				Configure(Limit,RamMB,DiskMB);
			}
			catch(Exception e){Clear();blocked=path;Warn(e);}
		}
		internal static void Save()
		{
			if(General.Map==null || General.Map.IsChanged || (!dirty && entries.Count==0)) return;
			string temp=null;
			try
			{
				string path=FileName();
				if(path==null) return;
				if(path==blocked) throw new InvalidDataException("Preserved unreadable history. Save under a new name.");
				if(!dirty && entries.All(e=>e.FilePath==path)) return;
				temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
				var positions=new List<long>();
				using(var w=new BinaryWriter(new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)))
				{
					w.Write(Magic);w.Write(Format());w.Write(entries.Count);
					foreach(var e in entries) positions.Add(e.Write(w));
					w.Flush();
					if(w.BaseStream.Length!=DiskBytes || w.BaseStream.Length>DiskMB*MiB)
						throw new InvalidDataException("Unexpected history archive size.");
				}
				if(File.Exists(path)) File.Replace(temp,path,null);
				else File.Move(temp,path);
				temp=null;
				for(int i=0;i<entries.Count;i++)
				{
					var slot=entries[i];slot.Release();slot.FilePath=path;slot.Offset=positions[i];
				}
				dirty=false;
			}
			catch(Exception e){Warn(e);}
			finally {if(temp!=null) try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
		}

	}

	public partial class BuilderPlug
	{
		public override bool OnPasteBegin(PasteOptions options,bool result)
		{
			if(PlacementHistory.PendingPaste!=null) PlacementHistory.PendingPaste.ReleaseCapture();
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
