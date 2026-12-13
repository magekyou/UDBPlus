using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Drawing;

class Vector3D
{
    public double x, y, z;
    public Vector3D(double a, double b, double c)
    {
        x = a;
        y = b;
        z = c;
    }
}

struct Vector2D
{
    public double x, y;
    public Vector2D(double a, double b)
    {
        x = a;
        y = b;
    }
}

class UniValue
{
    public object Value;
    public int Type;
    public UniValue(int t, object v)
    {
        Type = t;
        Value = v;
    }
}

class Fields : Dictionary<string, UniValue>
{
    public void BeforeFieldsChange()
    {
    }
}

class MapElement
{
    public MapSet Map => General.Map.Map;
    public Fields Fields = new Fields();
    public Dictionary<string, bool> Flags = new Dictionary<string, bool>();
    public Dictionary<string, bool> GetFlags()
    {
        return Flags;
    }

    public bool IsDisposed { get; set; }
}

class Sector : MapElement
{
    public List<Sidedef> Sidedefs = new List<Sidedef>();
    public int FloorHeight = 0, CeilHeight = 128, Effect = 0, Brightness = 160;
    public List<int> Tags = new List<int>
    {
        0
    };
    public string FloorTexture = "F", CeilTexture = "C";
    public double FloorSlopeOffset = double.NaN, CeilSlopeOffset = double.NaN;
    public Vector3D FloorSlope = new Vector3D(0, 0, 0), CeilSlope = new Vector3D(0, 0, 0);
    public void Dispose()
    {
        IsDisposed = true;
        foreach (var sd in Sidedefs)
        {
            if (sd.IsFront)
                sd.Line.Front = null;
            else
                sd.Line.Back = null;
        }

        General.Map.Map.Sectors.Remove(this);
    }

    public void Update(int a, int b, string f, string c, int e, Dictionary<string, bool> fl, List<int> tags, int light, double off, Vector3D floor, double offset, Vector3D ceil)
    {
        FloorHeight = a;
        CeilHeight = b;
        FloorTexture = f;
        CeilTexture = c;
        Effect = e;
        Flags = fl;
        Tags = tags;
        Brightness = light;
        FloorSlopeOffset = off;
        FloorSlope = floor;
        CeilSlopeOffset = offset;
        CeilSlope = ceil;
    }
}

class Vertex : MapElement
{
    public Vector2D Position;
    public double ZFloor = double.NaN, ZCeiling = double.NaN;
    public List<Linedef> Linedefs = new List<Linedef>();
}

class Linedef : MapElement
{
    public Vertex Start, End;
    public Sidedef Front, Back;
    public int Action = 0, Activate = 0;
    public ushort RawFlags = 0;
    public int[] Args = new int[5];
    public List<int> Tags = new List<int>
    {
        0
    };
    public void Update(Dictionary<string, bool> flags, ushort raw, int activate, List<int> tags, int action, int[] args)
    {
        Flags = flags;
        RawFlags = raw;
        Activate = activate;
        Tags = tags;
        Action = action;
        Args = args;
    }

    public void Dispose()
    {
        IsDisposed = true;
        if (Front != null)
            Front.Sector.Sidedefs.Remove(Front);
        if (Back != null)
            Back.Sector.Sidedefs.Remove(Back);
        foreach (var v in new[]
        {
            Start,
            End
        }

        )
        {
            v.Linedefs.Remove(this);
            if (v.Linedefs.Count == 0)
                General.Map.Map.Vertices.Remove(v);
        }
    }
}

class Sidedef : MapElement
{
    public Sector Sector;
    public bool IsFront;
    public Linedef Line;
    public Sidedef Other => IsFront ? Line.Back : Line.Front;

    public int OffsetX = 0, OffsetY = 0;
    public string HighTexture = "-", MiddleTexture = "BRICK", LowTexture = "-";
    public void Update(int x, int y, string a, string b, string c, Dictionary<string, bool> f)
    {
        OffsetX = x;
        OffsetY = y;
        HighTexture = a;
        MiddleTexture = b;
        LowTexture = c;
        Flags = f;
    }
}

class Thing : MapElement
{
    public int Type => 1;
    public Vector3D Position => new Vector3D(1, 2, 3);
    public Sector Sector { get; set; }

    public void Dispose()
    {
        IsDisposed = true;
    }

    public void DetermineSector()
    {
    }
}

class MapSet
{
    // Match UDB's MapElementCollection during BeginAddRemove. The editor
    // permits count and indexed access but throws on foreach.
    public sealed class VertexList : List<Vertex>
    {
        public int Locks;
        public new List<Vertex>.Enumerator GetEnumerator()
        {
            if (Locks != 0) throw new NotSupportedException("This array is locked for modification and cannot currently be enumerated.");
            return base.GetEnumerator();
        }
    }
    public VertexList Vertices = new VertexList();
    public Vertex GetVertexByIndex(int index) => Vertices[index];
    public List<Sector> Sectors = new List<Sector>();
    public List<Thing> Things = new List<Thing>();
    public Sector CreateSector()
    {
        var s = new Sector();
        Sectors.Add(s);
        return s;
    }

    public Vertex CreateVertex(Vector2D v)
    {
        var x = new Vertex
        {
            Position = v
        };
        Vertices.Add(x);
        return x;
    }

    public Linedef CreateLinedef(Vertex a, Vertex b)
    {
        var l = new Linedef
        {
            Start = a,
            End = b
        };
        a.Linedefs.Add(l);
        b.Linedefs.Add(l);
        return l;
    }

    public Sidedef CreateSidedef(Linedef l, bool front, Sector s)
    {
        var sd = new Sidedef
        {
            Line = l,
            IsFront = front,
            Sector = s
        };
        if (front)
            l.Front = sd;
        else
            l.Back = sd;
        s.Sidedefs.Add(sd);
        return sd;
    }

    public void ClearAllSelected()
    {
    }

    public void BeginAddRemove()
    {
        Vertices.Locks++;
    }

    public void EndAddRemove()
    {
        if (--Vertices.Locks < 0) throw new Exception("Unbalanced map unlock");
    }

    public void Update()
    {
    }
}

enum StatusType
{
    Warning
}

class Runtime
{
    public MapSet Map = new MapSet();
    public Runtime Interface => this;
    public Runtime UndoRedo => this;
    public Runtime Data => this;
    public Runtime Renderer2D => this;
    public Runtime Options => this;
    public Runtime ThingsFilter => this;
    public string FilePathName { get; set; }
    public string LevelName => "MAP01";
    public Runtime FormatInterface => this;
    public bool IsChanged { get; set; }

    public void DisplayStatus(StatusType t, string m)
    {
        throw new Exception(m);
    }

    public void Update()
    {
    }

    public void CreateUndo(string text)
    {
    }

    public void WithdrawUndo()
    {
    }

    public void UpdateExtraFloorFlag()
    {
    }

    public void UpdateUsedTextures()
    {
    }
}

class General
{
    public static Runtime Map = new Runtime();
    public static Runtime Interface => Map;
}

public class PlacementTest
{
    static MapSet map => General.Map.Map;

    static Sector Room(int x, int y, int w, Sector host = null)
    {
        var s = map.CreateSector();
        var v = new[]
        {
            x,
            y,
            x,
            y + w,
            x + w,
            y + w,
            x + w,
            y
        };
        var vs = Enumerable.Range(0, 4).Select(i => map.CreateVertex(new Vector2D(v[2 * i], v[2 * i + 1]))).ToArray();
        for (int i = 0; i < 4; i++)
        {
            var l = map.CreateLinedef(vs[i], vs[(i + 1) % 4]);
            map.CreateSidedef(l, true, s);
            if (host != null)
                map.CreateSidedef(l, false, host);
        }

        return s;
    }

    static void Need(bool yes, string name)
    {
        if (!yes)
            throw new Exception(name);
    }

    static void EraseRoom(Sector s)
    {
        var edges = s.Sidedefs.Select(sd => sd.Line).ToArray();
        s.Dispose();
        foreach (var l in edges) l.Dispose();
    }

    static void BuildCopies(string file)
    {
        PlacementHistory.Clear();
        var source = Room(6000, 0, 512);
        var original = new SavedBuild { Title = "Build 11" };
        var originalRooms = new HashSet<Sector> { source };
        for (int i = 0; i < 6; i++) originalRooms.Add(Room(6016 + 64 * i, 32, 24, source));
        original.Track(originalRooms);
        var host = Room(8000, 0, 1024);
        var prior = RoomImage.Capture(host);
        var paste = PlacementHistory.Begin("Paste / build");
        var copy = Room(8100, 120, 512, host);
        for (int i = 0; i < 6; i++) Room(8116 + 64 * i, 152, 24, copy);
        paste.Commit(paste.InsertedRooms(), true);
        var entry = new SavedBuild { Title = "Build 12", FileName = file + ".udbbuild" };
        entry.Track(paste.Result);
        Need(!entry.Editing && !entry.Detached && entry.Resolve(), "placed copy starts finished");
        var stopped = new SavedBuild { Title = "Finished" };
        stopped.Track(new HashSet<Sector>(paste.Result));
        var unlinked = new SavedBuild { Title = "Detached", FileName = file + ".detached" };
        unlinked.Track(new HashSet<Sector>(paste.Result));
        unlinked.Unlink();
        try
        {
            unlinked.Write(new byte[] { 2, 3, 4 });
            byte[] payload;
            unlinked = SavedBuild.Read(unlinked.FileName, out payload, true);
            Need(unlinked.Detached && !unlinked.Resolve() && payload.SequenceEqual(new byte[] { 2, 3, 4 }), "detach persists without losing prefab");
        }
        finally { File.Delete(file + ".detached"); }
        entry.Editing = true;
        PlacementHistory.Extend = (edit, before, bounds, added) =>
        {
            Need(!stopped.Extend(edit, before, bounds, added), "finished build cannot absorb a drawing");
            Need(!unlinked.Extend(edit, before, bounds, added), "detached build cannot absorb a drawing");
            entry.Extend(edit, before, bounds, added);
        };
        for (int i = 0; i < 3; i++)
        {
            var draw = PlacementHistory.Begin("Draw sector");
            var ellipse = map.CreateSector();
            var ring = Enumerable.Range(0, 8).Select(j => map.CreateVertex(new Vector2D(
                8200 + i * 140 + Math.Round(42 * Math.Cos(j * Math.PI / 4)),
                300 - Math.Round(28 * Math.Sin(j * Math.PI / 4))))).ToArray();
            for (int j = 0; j < ring.Length; j++)
            {
                var line = map.CreateLinedef(ring[j], ring[(j + 1) % 8]);
                map.CreateSidedef(line, true, ellipse);
                map.CreateSidedef(line, false, copy);
            }
            draw.Commit();
        }
        entry.Editing = false;
        Need(stopped.Count == 7 && entry.Count == 10, "only the editing build grew");
        var afterFinish = PlacementHistory.Begin("Draw sector");
        var later = Room(8450, 450, 24, copy);
        afterFinish.Commit();
        Need(!entry.Source.Contains(later) && entry.Count == 10, "finish stops subsequent cuts");
        EraseRoom(later);
        var other = PlacementHistory.Begin("Draw sector");
        var external = Room(9800, 0, 64);
        other.Commit();
        PlacementHistory.Extend = null;
        Need(entry.Count == 10 && entry.Source.Contains(copy) && !entry.Source.Contains(external), "copy membership");
        Need(original.Count == 7 && original.Source.Contains(source) && !original.Source.Overlaps(entry.Source), "original independent");
        var legacy = new SavedBuild { Count = 10, Lines = entry.Lines };
        Need(legacy.Resolve() && legacy.Source.SetEquals(entry.Source), "legacy select by complete outline");
        try
        {
            entry.Write(new byte[] { 1, 2, 3 });
            byte[] bytes;
            var restored = SavedBuild.Read(entry.FileName, out bytes, true);
            Need(!restored.Editing && restored.Resolve() && restored.Source.SetEquals(entry.Source), "select in map after reload");
            Need(bytes.Length == 3 && restored.Title == "Build 12", "build data");
            General.Map.IsChanged = false;
            PlacementHistory.Save();
            PlacementHistory.Load();
            var group = PlacementHistory.Find(restored.Source);
            Need(group != null && group.Built.Count == 10 && group.Name == entry.Title, "one placement after three edits");
            group.Restore(PlacementHistory.Live(), new Thing[0]);
            Need(!source.IsDisposed && !external.IsDisposed && copy.IsDisposed, "lift just the copy");
            Need(RoomImage.Capture(host).SequenceEqual(prior), "host before ellipses");
        }
        finally { File.Delete(entry.FileName); }
        PlacementHistory.Clear();
    }
    static void DestructivePaste()
    {
        PlacementHistory.Clear();
        var host = Room(3000, 0, 512);
        var left = Room(3100, 100, 64, host);
        var right = Room(3200, 100, 64, host);
        left.FloorHeight = 32;
        right.CeilHeight = 96;
        left.Sidedefs[0].Line.Action = 17;
        right.Sidedefs[2].HighTexture = "STONE";
        var originals = new[] {host, left, right}.ToDictionary(RoomImage.Shape, s => RoomImage.Capture(s));
        var before = PlacementHistory.Begin("Replace two rooms");
        var inserted = Room(3080, 80, 224);
        var targets = before.InsertedRooms();
        EraseRoom(left);
        EraseRoom(right);
        EraseRoom(inserted);
        var result = Room(3080, 80, 224, host);
        before.Commit(targets, true);
        var record = PlacementHistory.Find(new[] {result});
        Need(record != null && record.Before.Count == 3 && record.Built.Count == 1, "remember erased rooms and recognize rebuilt paste");
        General.Map.IsChanged = false;
        PlacementHistory.Save();
        PlacementHistory.Load();
        record = PlacementHistory.Find(new[] {result});
        Need(record != null && record.ErasedBounds != null && record.Matches(PlacementHistory.Live()), "reload destructive paste");
        var intrusion = Room(3110, 110, 8);
        Need(!record.Matches(PlacementHistory.Live()), "reject later construction inside erased footprint");
        EraseRoom(intrusion);
        var untouched = Room(4000, 0, 16);
        result.FloorHeight = 24;
        record.Restore(PlacementHistory.Live(), new Thing[0]);
        var live = PlacementHistory.Live();
        foreach (var pair in originals)
            Need(live.ContainsKey(pair.Key) && RoomImage.Capture(live[pair.Key]).SequenceEqual(pair.Value), "exact pre-paste geometry");
        Need(!untouched.IsDisposed && result.IsDisposed, "leave later work alone");
        PlacementHistory.Clear();
    }
    static Placement Sample(string name, byte[] payload)
    {
        var key = RoomImage.Digest(Encoding.UTF8.GetBytes(name));
        var p = new Placement { Name = name };
        p.Before.Add(key, payload);
        p.Built.Add(key);
        p.After.Add(key, key);
        return p;
    }

    static void BudgetChecks(string file)
    {
        PlacementHistory.Clear();
        Need(PlacementHistory.Limit == 2048 && PlacementHistory.RamMB == 512 &&
            PlacementHistory.DiskMB * PlacementHistory.MiB == 4294967296L, "default budgets");
        string path = file + ".MAP01.udbplus";
        var random = new Random(47);
        var data = new byte[680000];
        random.NextBytes(data);
        PlacementHistory.Configure(2048, 1, 4096);
        var big = Room(1800, 0, 256);
        big.Fields.Add("large", new UniValue(3, new string('a', 2 * 1024 * 1024)));
        var spill = PlacementHistory.Begin("large capture");
        var child = Room(1840, 40, 64, big);
        spill.Commit();
        var patch = PlacementHistory.Find(new[] { child });
        Need(patch != null && patch.Before.Values.Single().Length > PlacementHistory.MiB, "capture spill");
        PlacementHistory.Clear();
        var old = Sample("old", data);
        File.WriteAllBytes(path, PlacementHistory.Encode(new[] { old }, General.Map.FormatInterface.GetType().Name + "/MAP01"));
        PlacementHistory.Load();
        Need(PlacementHistory.Expand(PlacementHistory.Entries.Single()).Name == "old", "legacy load");
        PlacementHistory.Configure(2048, 1, 4096);
        PlacementHistory.Remember(Sample("new", data));
        Need(PlacementHistory.CachedBytes > 0 && PlacementHistory.CachedBytes <= PlacementHistory.MiB, "spill budget");
        Need(PlacementHistory.Expand(PlacementHistory.Entries.Last()).Before.Values.First().SequenceEqual(data), "spill read");
        PlacementHistory.Save();
        Need(new FileInfo(path).Length == PlacementHistory.DiskBytes, "archive accounting");
        PlacementHistory.Load();
        Need(PlacementHistory.CachedBytes == 0 && PlacementHistory.Entries.Count() == 2, "lazy index");
        Need(PlacementHistory.Expand(PlacementHistory.Entries.Last()).Before.Values.First().SequenceEqual(data), "disk read");
        PlacementHistory.Configure(2048, 1, 1);
        Need(PlacementHistory.Entries.Single().Name == "new", "oldest first eviction");
        PlacementHistory.Save();
        PlacementHistory.Load();
        Need(PlacementHistory.Entries.Single().Name == "new", "trim persisted");
        PlacementHistory.Configure(2048, 512, 4096);
        PlacementHistory.Remember(Sample("large", new byte[33 * 1024 * 1024]));
        Need(PlacementHistory.DiskBytes < 4 * PlacementHistory.MiB, "compressed large record "+PlacementHistory.DiskBytes);
        PlacementHistory.Save();
        PlacementHistory.Load();
        Need(PlacementHistory.Expand(PlacementHistory.Entries.First()).Before.Values.First().Length == 33 * 1024 * 1024, "large restore");
        PlacementHistory.Clear();
        for (int i = 1; i <= 2049; i++) PlacementHistory.Remember(Sample("Room " + i, new byte[32]));
        Need(PlacementHistory.Entries.Count() == 2048 && PlacementHistory.Entries.Last().Name == "Room 2", "count limit");
        PlacementHistory.Save();
        PlacementHistory.Load();
        Need(PlacementHistory.Entries.Count() == 2048, "large index");
        using (var f = File.Open(path, FileMode.Open, FileAccess.ReadWrite))
        {
            f.Seek(-1, SeekOrigin.End);
            int b = f.ReadByte();
            f.Seek(-1, SeekOrigin.End);
            f.WriteByte((byte)(b ^ 1));
        }
        bool rejected = false;
        try { PlacementHistory.Expand(PlacementHistory.Entries.Last()); }
        catch (InvalidDataException) { rejected = true; }
        Need(rejected, "corrupt disk record");
        PlacementHistory.Clear();
    }
    public static string Run(string file)
    {
        General.Map.FilePathName = file;
        var host = Room(0, 0, 512);
        var neighbor = Room(900, 0, 256);
        host.Sidedefs[0].Line.Action = 14;
        host.Sidedefs[0].Line.Args[1] = 23;
        host.Sidedefs[2].Flags.Add("lightabsolute", true);
        host.Sidedefs[1].OffsetX = 56;
        host.Tags = new List<int>
        {
            34,
            56
        };
        host.Fields.Add("rotationfloor", new UniValue(1, 15.6));
        host.Sidedefs[0].Line.Start.Fields.Add("test", new UniValue(3, "test"));
        var original = RoomImage.Capture(host);
        var capture = PlacementHistory.Begin("insertion");
        var stairs = Room(32, 32, 64, host);
        map.Things.Add(new Thing());
        capture.Commit();
        var p = PlacementHistory.Find(new[] { stairs });
        Need(p != null && p.Before.Count == 1 && p.After.Count == 2, "local patch");
        PlacementHistory.Save();
        PlacementHistory.Clear();
        PlacementHistory.Load();
        p = PlacementHistory.Find(new[] { stairs });
        Need(p != null && p.FindActors().Count == 1, "reloaded");
        neighbor.CeilHeight = 512;
        stairs.FloorHeight = 72;
        var live = PlacementHistory.Live();
        Need(p.Matches(live), "outside and build changes");
        Need(p.Island, "island");
        host.Brightness = 72;
        Need(p.Matches(live), "host change retained");
        host.Brightness = 160;
        var another = Room(160, 160, 96, host);
        Need(p.Matches(PlacementHistory.Live()), "second insertion into same room");
        another.Dispose();
        foreach (var sd in another.Sidedefs)
            sd.Line.Dispose();
        p.Restore(live, new Thing[0]);
        Need(map.Sectors.Count == 2 && map.Vertices.Count == 8 && map.Sectors.Contains(neighbor) && neighbor.CeilHeight == 512, "lift");
        Need(RoomImage.Capture(map.Sectors.First(s => s != neighbor)).SequenceEqual(original), "restore properties");
        var otherHost = map.Sectors.First(s => s != neighbor);
        var prev = RoomImage.Capture(otherHost);
        var edit = PlacementHistory.Begin("wall");
        var extension = Room(32, 32, 64, otherHost);
        otherHost.CeilHeight = 320;
        edit.Commit();
        var ext = PlacementHistory.Find(new[] { extension });
        Need(ext != null && !ext.Island, "full patch");
        otherHost.CeilHeight = 232;
        Need(!ext.Matches(PlacementHistory.Live()), "changed neighbor");
        otherHost.CeilHeight = 320;
        ext.Restore(PlacementHistory.Live(), new Thing[0]);
        Need(RoomImage.Capture(map.Sectors.First(s => s != neighbor)).SequenceEqual(prev), "full restore");
        var bytes = PlacementHistory.Encode(new[] { p }, "test");
        bytes[bytes.Length - 1] ^= 1;
        bool rejected = false;
        try
        {
            PlacementHistory.Decode(bytes, "test");
        }
        catch (InvalidDataException)
        {
            rejected = true;
        }

        Need(rejected, "checksum");
        var old = Room(-100, 0, 64);
        var move = PlacementHistory.Begin("move", new[] { old });
        foreach (var sd in old.Sidedefs)
            sd.Line.Start.Position = new Vector2D(sd.Line.Start.Position.x - 128, sd.Line.Start.Position.y);
        move.Commit();
        var moved = PlacementHistory.Find(new[] { old });
        Need(moved != null && moved.Before.Count == 0, "move");
        moved.Restore(PlacementHistory.Live(), new Thing[0]);
        Need(map.Sectors.Count == 2, "move lift");
        var wallHost = map.Sectors.First(s => s != neighbor);
        var expected = RoomImage.Capture(wallHost);
        var wallEdit = PlacementHistory.Begin("extension");
        var shared = wallHost.Sidedefs[0].Line;
        var add = map.CreateSector();
        map.CreateSidedef(shared, false, add);
        var c = map.CreateVertex(new Vector2D(-64, 0));
        var d = map.CreateVertex(new Vector2D(-64, 512));
        map.CreateSidedef(map.CreateLinedef(shared.Start, c), true, add);
        map.CreateSidedef(map.CreateLinedef(c, d), true, add);
        map.CreateSidedef(map.CreateLinedef(d, shared.End), true, add);
        var rollback = PlacementHistory.Begin("attached", new[] { add });
        Need(rollback == null, "attached drag safety");
        wallEdit.Commit();
        var wall = PlacementHistory.Find(new[] { add });
        Need(wall != null && !wall.Island, "shared wall");
        wall.Restore(PlacementHistory.Live(), new Thing[0]);
        Need(RoomImage.Capture(map.Sectors.First(s => s != neighbor)).SequenceEqual(expected), "closed original wall");
        Need(map.Vertices.Count == 8, "orphan vertices");
        General.Map.IsChanged = false;
        BuildCopies(file);
        DestructivePaste();
        General.Map.IsChanged = false;
        BudgetChecks(file);
        return "Passed editing, finish, persistent detach, independent copy, three ellipse edits, group lift, legacy selection, link reload, destructive replacement, conflict, exact room recovery, budgets, compression, spill, migration, eviction, lazy reload, large records, shared wall, attached drag guard, associated Thing, nested lift, metadata, save/reopen, unrelated edits, build height, conflict, checksum and moved footprint";
    }
}
