using System;
using System.Collections.Generic;
using System.Drawing;

namespace CodeImp.DoomBuilder.BuilderModes
{
	// Integer coordinates give identical footprints in binary maps and UDMF.
	internal sealed class ArenaPlan
	{
		internal readonly List<Point> Rim=new List<Point>();
		internal readonly List<Point> Actors=new List<Point>();
		internal readonly int Radius, Lane, ActorRadius, West;
		internal const int HalfDeck=160, DeckDepth=240, WingWidth=640, WingDepth=512;
		internal ArenaPlan(int diameter,int sides,int count,int lane,int radius,int seed,bool wing=false)
		{
			Radius=diameter/2; Lane=lane; ActorRadius=radius;
			if(Radius<128 || sides<4 || sides>128 || count<0 || count>256 || lane<0 || radius<0)
				throw new ArgumentException("Invalid arena parameters.");
			if(wing && (Radius<384 || sides<12)) throw new ArgumentException("Use diameter 768 or more and 12 or more sides for the wing.");
			West=(int)Math.Round(Math.Sqrt(Math.Max(0,Radius*Radius-HalfDeck*HalfDeck)));
			double arc=Math.PI-Math.Atan2(HalfDeck,West);
			for(int i=0;i<sides;i++)
			{
				double angle=wing?arc*(1.0-2.0*i/(sides-1)):(0.5-i)*2*Math.PI/sides;
				if(wing && (i==0 || i==sides-1)) { Rim.Add(new Point(-West,i==0?HalfDeck:-HalfDeck)); continue; }
				Rim.Add(new Point((int)Math.Round(Radius*Math.Cos(angle)),(int)Math.Round(Radius*Math.Sin(angle))));
			}
			if(count==0) return;
			// Conservative circle around each square actor, plus rounding clearance.
			double limit=(wing?Math.Min(West,Radius*Math.Cos(arc/(sides-1))):Radius*Math.Cos(Math.PI/sides))-lane-Math.Sqrt(2)*radius-3;
			if(limit<=0) throw new ArgumentException("Increase diameter or reduce the lane.");
			var random=new Random(seed);
			double phase=random.NextDouble()*2*Math.PI;
			for(int i=0;i<4096 && Actors.Count<count;i++)
			{
				double angle=phase+i*2.399963229728653;
				double distance=limit*Math.Sqrt(1.0-(i%count+0.5)/count);
				if(i>=count) distance=limit*Math.Sqrt(random.NextDouble());
				var p=new Point((int)Math.Round(distance*Math.Cos(angle)),(int)Math.Round(distance*Math.Sin(angle)));
				if(Math.Abs(p.X)<radius+32 && Math.Abs(p.Y)<radius+32) continue;
				if(Actors.Exists(q=>Math.Abs(p.X-q.X)<2*radius+8 && Math.Abs(p.Y-q.Y)<2*radius+8)) continue;
				Actors.Add(p);
			}
			if(Actors.Count<count) throw new ArgumentException("Only "+Actors.Count+" fit. Increase diameter or reduce count.");
		}

		public static int Verify(int diameter,int sides,int count,int lane,int radius,int seed,bool wing=false)
		{
			var plan=new ArenaPlan(diameter,sides,count,lane,radius,seed,wing);
			for(int i=0;i<sides;i++)
			{
				var a=plan.Rim[i]; var b=plan.Rim[(i+1)%sides];
				double x=b.X-a.X,y=b.Y-a.Y;
				foreach(var p in plan.Actors)
					if(((p.X-a.X)*y-(p.Y-a.Y)*x)/Math.Sqrt(x*x+y*y)<lane+radius)
						throw new Exception("Occupied movement lane");
			}
			for(int i=0;i<plan.Actors.Count;i++)
			for(int j=0;j<i;j++)
				if(Math.Abs(plan.Actors[i].X-plan.Actors[j].X)<radius*2 && Math.Abs(plan.Actors[i].Y-plan.Actors[j].Y)<radius*2)
					throw new Exception("Overlapping actors");
			return plan.Actors.Count;
		}
	}
}
