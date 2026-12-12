using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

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
    public List<Vertex> Vertices = new List<Vertex>();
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
    }

    public void EndAddRemove()
    {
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
        return "Passed shared wall, attached drag guard, associated Thing, nested lift, metadata, save/reopen, unrelated edits, build height, conflict, checksum and moved footprint";
    }
}
