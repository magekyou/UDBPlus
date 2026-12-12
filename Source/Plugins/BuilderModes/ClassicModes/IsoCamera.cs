using System;
using System.Drawing;

namespace CodeImp.DoomBuilder.BuilderModes
{
	// Orthographic camera. Azimuth zero looks north, elevation 90 is the map view.
	internal sealed class IsoCamera
	{
		internal double X,Y,Z,Zoom=1,Yaw=45,Tilt=35.26438968;
		internal int Width,Height;
		private double sine,cosine,up,forward;

		internal void Orient(double yaw,double tilt)
		{
			Yaw=(yaw%360+360)%360; Tilt=Math.Max(15,Math.Min(90,tilt));
			sine=Math.Sin(Yaw*Math.PI/180); cosine=Math.Cos(Yaw*Math.PI/180);
			up=Math.Sin(Tilt*Math.PI/180); forward=Math.Cos(Tilt*Math.PI/180);
		}

		internal PointF Project(double x,double y,double z)
		{
			double a=x-X,b=y-Y;
			return new PointF((float)(Width*0.5+Zoom*(cosine*a-sine*b)),
				(float)(Height*0.5-Zoom*(up*(sine*a+cosine*b)+forward*(z-Z))));
		}

		internal double Depth(double x,double y,double z)
		{
			return forward*(sine*(x-X)+cosine*(y-Y))-up*(z-Z);
		}

		internal PointF Unproject(double px,double py,double z)
		{
			double a=(px-Width*0.5)/Zoom,b=((Height*0.5-py)/Zoom-forward*(z-Z))/up;
			return new PointF((float)(X+cosine*a+sine*b),(float)(Y-sine*a+cosine*b));
		}

		internal void Pan(double dx,double dy)
		{
			var at=Unproject(Width*0.5-dx,Height*0.5-dy,Z);
			X=at.X; Y=at.Y;
		}

		internal void Magnify(double px,double py,double z,double multiplier)
		{
			var before=Unproject(px,py,z);
			Zoom=Math.Max(0.002,Math.Min(16,Zoom*multiplier));
			var after=Unproject(px,py,z);
			X+=before.X-after.X; Y+=before.Y-after.Y;
		}

		internal static bool Barycentric(PointF p,PointF a,PointF b,PointF c,out double u,out double v)
		{
			double x=b.X-a.X, y=b.Y-a.Y, dx=c.X-a.X, dy=c.Y-a.Y;
			double d=x*dy-y*dx;
			u=v=0;
			if(Math.Abs(d)<0.00001) return false;
			u=((p.X-a.X)*dy-(p.Y-a.Y)*dx)/d;
			v=(x*(p.Y-a.Y)-y*(p.X-a.X))/d;
			return u>=-1e-6 && v>=-1e-6 && u+v<=1.000001;
		}

		public static bool GuideHit(double ax,double ay,double bx,double by,double dx,double dy,out double t,out double distance)
		{
			double cross=(bx-ax)*dy-(by-ay)*dx;
			t=distance=0;
			if(Math.Abs(cross)<1e-8) return false;
			t=(ay*dx-ax*dy)/cross;
			if(t<0 || t>1) return false;
			distance=(ax+(bx-ax)*t)*dx+(ay+(by-ay)*t)*dy;
			return distance>=0;
		}

		public static int SpriteIndex(double yaw,int angle,int frames)
		{
			if(frames!=8) return 0;
			// Camera at yaw zero faces north, looking at south-facing actors head on.
			return (int)Math.Floor(((270-yaw-angle+22.5)%360+360)%360/45);
		}

		internal static double UpperBase(double floor,double ceiling,double otherFloor,double otherCeiling)
		{
			return Math.Max(Math.Max(floor,Math.Min(ceiling,otherFloor)),otherCeiling);
		}

		public static int CheckInset()
		{
			var cam=new IsoCamera { Width=1024,Height=768,Zoom=2 };
			int count=0;
			foreach(int yaw in new[]{-45,0,45})
			foreach(int tilt in new[]{15,35,65})
			foreach(int lowered in new[]{8,32,64,96})
			{
				cam.Orient(yaw,tilt);
				double z=UpperBase(0,128,0,128-lowered);
				if(z!=128-lowered || UpperBase(0,z,0,128)<z || UpperBase(0,128,0,128)!=128)
					throw new Exception("Upper wall limits");
				var a=cam.Project(0,0,z); var b=cam.Project(128,0,z);
				var c=cam.Project(128,0,128); var d=cam.Project(0,0,128);
				foreach(int x in new[]{32,96})
				{
					double u,v;
					var p=cam.Project(x,0,z+lowered/2);
					var opening=cam.Project(x,0,z-4);
					if((!Barycentric(p,a,b,c,out u,out v) && !Barycentric(p,a,c,d,out u,out v)) ||
						Barycentric(opening,a,b,c,out u,out v) || Barycentric(opening,a,c,d,out u,out v))
						throw new Exception("Upper wall hit test");
					count++;
				}
			}
			return count;
		}

		public static int Check()
		{
			int n=0;
			var c=new IsoCamera { Width=1440,Height=900,X=-320,Y=128,Z=72 };
			foreach(int yaw in new[]{-45,0,45,90,135,180,225,270,315,360})
			foreach(double tilt in new[]{15,35.26438968,55,75,90})
			foreach(double z in new[]{-128d,0,72,224})
			{
				c.Orient(yaw,tilt); c.Zoom=1.25;
				var p=c.Project(-100,245,z);
				var at=c.Unproject(p.X,p.Y,z);
				if(Math.Abs(at.X+100)>0.002 || Math.Abs(at.Y-245)>0.002) throw new Exception("Inverse projection");
				c.Magnify(p.X,p.Y,z,1.6);
				var q=c.Project(-100,245,z);
				if(Math.Abs(q.X-p.X)>0.002 || Math.Abs(q.Y-p.Y)>0.002) throw new Exception("Zoom anchor");
				c.Pan(40,-55);
				q=c.Project(-100,245,z);
				if(Math.Abs(q.X-p.X-40)>0.002 || Math.Abs(q.Y-p.Y+55)>0.002) throw new Exception("Pan");
				double u,v;
				var a=c.Project(0,0,0); var b=c.Project(128,0,0); var d=c.Project(0,128,0);
				if(!Barycentric(c.Project(32,32,0),a,b,d,out u,out v) || Math.Abs(u-0.25)>0.001 ||
					Math.Abs(v-0.25)>0.001 || Barycentric(c.Project(128,128,0),a,b,d,out u,out v)) throw new Exception("Picking");
				n+=4; c.X=-320; c.Y=128;
			}
			return n;
		}
	}
}
