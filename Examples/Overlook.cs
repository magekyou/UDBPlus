using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace CodeImp.DoomBuilder.BuilderModes
{
	public class Overlook
	{
		private readonly List<Point> verts=new List<Point>();
		private readonly List<string> sides=new List<string>(), lines=new List<string>(), sectors=new List<string>();
		private readonly HashSet<string> seen=new HashSet<string>();
		private readonly ArenaPlan arena=new ArenaPlan(1152,32,20,128,20,1,true);
		private int Vertex(Point p)
		{
			if(!verts.Contains(p)) verts.Add(p);
			return verts.IndexOf(p);
		}
		private int Side(int sector,string tex)
		{
			sides.Add("sidedef { sector = "+sector+"; "+tex+" }");
			return sides.Count-1;
		}
		private void Line(Point a,Point b,int front,int back)
		{
			int u=Vertex(a), v=Vertex(b);
			if(u==v || !seen.Add(Math.Min(u,v)+"-"+Math.Max(u,v))) throw new Exception("Repeated line");
			bool door=back==11, lift=back==1;
			string fmt=back<0?"texturemiddle = \"STARTAN3\";":door?"texturetop = \"BIGDOOR2\";":
				lift || front==0?"texturebottom = \"SUPPORT2\";":"";
			string s="linedef { v1 = "+u+"; v2 = "+v+"; sidefront = "+Side(front,fmt)+"; ";
			s+=back<0?"blocking = true; ":"sideback = "+Side(back,"")+"; twosided = true; ";
			if(lift || door) s+="playeruse = true; repeatspecial = true; arg1 = 16; "+
				(lift?"special = 62; arg0 = 1; arg2 = 105; ":"special = 12; arg0 = 2; arg2 = 150; ");
			lines.Add(s+"}");
		}
		private void Part(BlockPlan p,int source,int origin)
		{
			int first=sectors.Count;
			foreach(var c in p.Cells)
			{
				string id=c.Type==CellKind.Lift?"id = 1; ":c.Type==CellKind.Door?"id = 2; ":"";
				sectors.Add("sector { "+id+"heightfloor = 128; heightceiling = "+(c.Type==CellKind.Door?128:256)+
					"; lightlevel = 192; texturefloor = \"FLOOR4_8\"; textureceiling = \"CEIL3_5\"; }");
			}
			Func<Point,Point> world=pt=>new Point(-origin-pt.Y,pt.X-p.Width/2);
			foreach(var e in p.Edges)
			{
				if(e.A.Y==0 && e.B.Y==0) Line(world(e.B),world(e.A),source,e.Front+first);
				else if(p.Kind!=BuildKind.Balcony || e.A.Y!=p.Depth || e.B.Y!=p.Depth)
					Line(world(e.A),world(e.B),e.Front+first,e.Back<0?-1:e.Back+first);
			}
		}
		private void Save(string path)
		{
			sectors.Add("sector { heightfloor = 0; heightceiling = 256; lightlevel = 176; texturefloor = \"FLOOR0_1\"; textureceiling = \"CEIL3_5\"; user_udbp_radius = 576; user_udbp_sides = 32; user_udbp_wing = 1; user_udbp_x = 0; user_udbp_y = 0; }");
			for(int i=1;i<arena.Rim.Count;i++) Line(arena.Rim[i-1],arena.Rim[i],0,-1);
			Part(new BlockPlan(BuildKind.Balcony,320,240,128,3,320),0,arena.West);
			Part(new BlockPlan(BuildKind.Loop,640,512,0,3,320),4,arena.West+240);
			var text=new StringBuilder("namespace = \"ZDoom\";\n");
			foreach(var p in verts) text.AppendLine("vertex { x = "+p.X+".0; y = "+p.Y+".0; }");
			foreach(var s in sectors.Concat(sides).Concat(lines)) text.AppendLine(s);
			string flags=" skill1 = true; skill2 = true; skill3 = true; skill4 = true; skill5 = true; single = true; coop = true; dm = true; }";
			text.AppendLine("thing { x = 0.0; y = 0.0; type = 1; angle = 180;"+flags);
			foreach(var p in arena.Actors) text.AppendLine("thing { x = "+p.X+".0; y = "+p.Y+".0; type = 3001; angle = "+((int)Math.Round(Math.Atan2(-p.Y,-p.X)*180/Math.PI+360)%360)+";"+flags);
			byte[] data=Encoding.ASCII.GetBytes(text.ToString());
			using(var writer=new BinaryWriter(File.Create(path)))
			{
				writer.Write(Encoding.ASCII.GetBytes("PWAD")); writer.Write(3); writer.Write(12+data.Length); writer.Write(data);
				foreach(var name in new[]{"MAP01","TEXTMAP","ENDMAP"})
				{
					writer.Write(name=="ENDMAP"?12+data.Length:12); writer.Write(name=="TEXTMAP"?data.Length:0);
					writer.Write(Encoding.ASCII.GetBytes(name.PadRight(8,'\0')));
				}
			}
		}
		public static void Generate(string path) { new Overlook().Save(path); }
	}
}
