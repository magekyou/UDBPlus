using System;
using System.Globalization;
using System.Linq;

namespace CodeImp.DoomBuilder.BuilderModes
{
	// The command and numeric controls both produce the same validated BlockPlan.
	internal sealed class BlockRecipe
	{
		internal BuildKind Kind;
		internal int Width,Depth,Rise,Count;
		internal static BlockRecipe Parse(string command,int wall)
		{
			var words=command.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
			BuildKind kind;
			if(words.Length<3 || words.Length>4 || !Enum.TryParse(words[0],true,out kind) ||
				!string.Equals(kind.ToString(),words[0],StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(BuildKind),kind))
				throw new ArgumentException("Use a type, width, depth and optional rise or count. Example: lift 112 320 128");
			var r=new BlockRecipe { Kind=kind,Width=words[1].ToLowerInvariant()=="full"?wall:Number(words[1],32,Math.Max(wall,4096)),
				Depth=Number(words[2],16,8192),Rise=128,Count=3 };
			if(kind==BuildKind.Resize && r.Width!=wall) throw new ArgumentException("Use resize full followed by the depth.");
			if(words.Length==4)
			{
				if(kind==BuildKind.Chain || kind==BuildKind.Hub) r.Count=Number(words[3],2,12);
				else if(kind==BuildKind.Lift || kind==BuildKind.Stairs || kind==BuildKind.Balcony) r.Rise=Number(words[3],-1024,1024);
				else throw new ArgumentException("This construction takes only width and depth.");
			}
			return r;
		}
		private static int Number(string word,int min,int max)
		{
			int value;
			if(!int.TryParse(word,NumberStyles.Integer,CultureInfo.InvariantCulture,out value) || value<min || value>max)
				throw new ArgumentException("Expected a whole number from "+min+" to "+max+".");
			return value;
		}
		public static string Check(string text,int wall)
		{
			var r=Parse(text,wall);
			return BlockPlan.Check(r.Kind.ToString(),r.Width,r.Depth,r.Rise,r.Count,wall);
		}
	}
}
