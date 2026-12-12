using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;

namespace CodeImp.DoomBuilder.BuilderModes
{
	internal sealed class BlockWindow : Form
	{
		private readonly ComboBox command=new ComboBox();
		private bool parsing;
		private readonly ComboBox type = new ComboBox();
		private readonly NumericUpDown width, depth, rise, count;
		private readonly Panel preview = new Panel();
		private readonly Label status = new Label();
		private readonly Button apply = new Button();
		private readonly Func<BlockPlan,string> validate;
		internal BlockPlan Plan;
		internal string Command { get { return command.Text.Trim().ToLowerInvariant(); } }
		private readonly int wall;
		private readonly int headroom;
		private static readonly Color mint=Color.FromArgb(98,230,192);
		private static readonly Color amber=Color.FromArgb(255,190,98);
		private static readonly Color sky=Color.FromArgb(138,185,255);

		internal BlockWindow(int length,int grid,int clearance,Func<BlockPlan,string> check)
		{
			wall=length; validate=check; headroom=clearance;
			Text="UDBPlus    /    Build from wall";
			Font=new Font("Segoe UI",10);
			BackColor=Color.FromArgb(23,36,50); ForeColor=Color.White;
			FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent;
			MinimizeBox=false; MaximizeBox=false; ShowInTaskbar=false;
			ClientSize=new Size(782,533);
			Caption("CONSTRUCTION",20,16);
			type.SetBounds(20,45,190,30); type.DropDownStyle=ComboBoxStyle.DropDownList;
			type.Items.AddRange(new object[]{"Room / corridor","Door + room","Stairs + landing","Lift + landing","Room chain","Three-room loop","Hub + branches","Push existing wall","Open balcony + lift"});
			type.SelectedIndex=0; Controls.Add(type);
			width=Number("Width (can exceed wall)",84,32,Math.Max(4096,wall),wall,grid);
			depth=Number("Depth",146,16,8192,Math.Max(256,grid*4),grid);
			rise=Number("Rise",208,-1024,1024,128,8);
			count=Number("Rooms / branches",270,2,12,3,1);
			var full=new Button {Text="Full wall",FlatStyle=FlatStyle.Flat};
			full.SetBounds(20,340,90,31); full.Click+=(s,e)=>width.Value=wall; Controls.Add(full);
			var narrow=new Button {Text="96 wide",FlatStyle=FlatStyle.Flat};
			narrow.SetBounds(120,340,90,31); narrow.Click+=(s,e)=>width.Value=Math.Min(wall,96); Controls.Add(narrow);
			preview.SetBounds(230,18,532,353); preview.BackColor=Color.FromArgb(13,23,33);
			preview.Paint+=PaintPlan; Controls.Add(preview);
			status.SetBounds(20,445,525,77); Controls.Add(status);
			apply.Text="Build"; apply.SetBounds(660,460,102,38); apply.BackColor=mint;
			apply.FlatStyle=FlatStyle.Flat; apply.ForeColor=Color.Black; apply.DialogResult=DialogResult.OK;
			Controls.Add(apply); AcceptButton=apply;
			var cancel=new Button {Text="Cancel",DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
			cancel.SetBounds(554,460,94,38); Controls.Add(cancel); CancelButton=cancel;
			Caption("COMMAND / RECENT",20,396);
			command.SetBounds(230,392,532,29);
			command.MaxLength=64;
			command.Items.AddRange(General.Settings.ReadPluginSetting("udbp_recent","").Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries)
				.Concat(new[]{"room full 256","door 96 128","stairs 96 320 +128","lift full 320 128","balcony full 240 128","loop 640 512","chain 192 640 4","hub 640 384 4","resize full 64"}).Distinct().Cast<object>().ToArray());
			Controls.Add(command);
			command.TextUpdate+=(s,e)=>ReadCommand(command.Text);
			command.SelectionChangeCommitted+=(s,e)=>ReadCommand(command.SelectedItem as string);
			Shown+=(s,e)=>{command.Focus(); command.SelectAll();};
			type.SelectedIndexChanged+=(s,e)=>{
				if(parsing) return;
				var k=(BuildKind)type.SelectedIndex;
				if(k==BuildKind.Loop || k==BuildKind.Hub) width.Value=wall<384 ? 512:wall;
				else if(width.Value>wall || k==BuildKind.Resize) width.Value=wall;
				if(k==BuildKind.Loop || k==BuildKind.Chain || k==BuildKind.Hub) depth.Value=Math.Max(depth.Value,512);
				RefreshPlan();
			};
			foreach(var n in new[]{width,depth,rise,count}) n.ValueChanged+=(s,e)=>RefreshPlan();
			RefreshPlan();
		}

		private void ReadCommand(string value)
		{
			if(parsing || value==null) return;
			parsing=true;
			try
			{
				var r=BlockRecipe.Parse(value,wall);
				type.SelectedIndex=(int)r.Kind;
				width.Value=r.Width; depth.Value=r.Depth; rise.Value=r.Rise; count.Value=r.Count;
				RefreshPlan(true);
			}
			catch(ArgumentException ex)
			{
				apply.Enabled=false; Plan=null; status.ForeColor=amber; status.Text=ex.Message; preview.Invalidate();
			}
			finally { parsing=false; }
		}

		internal static void Remember(string text)
		{
			var items=new[]{text}.Concat(General.Settings.ReadPluginSetting("udbp_recent","").Split('|'))
				.Where(s=>s.Length>0).Distinct().Take(8);
			General.Settings.WritePluginSetting("udbp_recent",string.Join("|",items));
		}

		private void Caption(string text,int x,int y)
		{
			var l=new Label { Text=text,ForeColor=mint }; l.SetBounds(x,y,195,23); Controls.Add(l);
		}

		private NumericUpDown Number(string label,int y,int min,int max,int value,int step)
		{
			Caption(label,20,y);
			var n=new NumericUpDown {Minimum=min,Maximum=max,Value=Math.Min(max,value),Increment=Math.Max(1,step)};
			n.SetBounds(20,y+23,190,28); Controls.Add(n); return n;
		}

		private void RefreshPlan(bool typed=false)
		{
			if(parsing && !typed) return;
			var k=(BuildKind)type.SelectedIndex;
			width.Enabled=k!=BuildKind.Resize;
			rise.Enabled=k==BuildKind.Stairs || k==BuildKind.Lift || k==BuildKind.Balcony;
			count.Enabled=k==BuildKind.Chain || k==BuildKind.Hub;
			if(!typed) command.Text=k.ToString().ToLowerInvariant()+" "+(!width.Enabled || width.Value==wall?"full":width.Value.ToString())+" "+depth.Value+
				(rise.Enabled?" "+rise.Value:count.Enabled?" "+count.Value:"");
			Plan=null;
			try
			{
				Plan=new BlockPlan(k,width.Enabled?(int)width.Value:wall,(int)depth.Value,rise.Enabled?(int)rise.Value:0,(int)count.Value,wall);
				string problem=validate(Plan);
				if(problem!=null) throw new ArgumentException(problem);
				status.ForeColor=mint;
				status.Text=(k==BuildKind.Resize ? "Move the wall outward without adding a sector." :
					Plan.Cells.Count+" sectors   /   "+Plan.Width+" × "+Plan.Depth+" units   /   "+(Plan.Neck>0?(Plan.HasDoor?"automatic entry door":"widened room"):Plan.Width==wall?"full width":"near aim point"))+
					"\r\n"+(k==BuildKind.Balcony?"Raises source ceiling if needed for the overlook.":Plan.Moving?"Repeatable Use from either approach.":"Enter to apply   ·   Esc to cancel   ·   One undo step");
				apply.Enabled=true;
			}
			catch(ArgumentException ex) { status.ForeColor=amber; status.Text=ex.Message; apply.Enabled=false; }
			preview.Invalidate();
		}

		private void PaintPlan(object sender,PaintEventArgs args)
		{
			var g=args.Graphics; var p=Plan;
			using(var text=new SolidBrush(Color.LightSteelBlue))
			{
				g.DrawString("PLAN    /    entrance below",Font,text,14,10);
				if(p==null) return;
				float scale=Math.Min(484f/p.Width,175f/p.Depth);
				float left=(preview.Width-scale*p.Width)/2;
				foreach(var c in p.Cells)
				{
					var b=c.Bounds;
					Color color=c.Type==CellKind.Lift || c.Type==CellKind.Door ? amber : c.Floor==0?mint:sky;
					using(var fill=new SolidBrush(Color.FromArgb(90,color)))
						g.FillRectangle(fill,left+b.X*scale,222-b.Bottom*scale,b.Width*scale,b.Height*scale);
				}
				using(var pen=new Pen(apply.Enabled?mint:amber,2))
				foreach(var edge in p.Edges.Where(a=>a.Back<0 && (a.A.Y!=0 || a.B.Y!=0)))
					g.DrawLine(pen,left+edge.A.X*scale,222-edge.A.Y*scale,left+edge.B.X*scale,222-edge.B.Y*scale);
				g.DrawString("SECTION    /    rise "+p.Rise+" u",Font,text,14,236);
				int min=Math.Min(0,p.Rise),max=Math.Max(0,p.Rise)+headroom;
				float z=72f/(max-min);
				foreach(var c in p.Cells)
				{
					float x=38+466f*c.Bounds.Y/p.Depth, end=38+466f*c.Bounds.Bottom/p.Depth;
					float y=338-(c.Floor-min)*z;
					using(var pen=new Pen(c.Type==CellKind.Lift?amber:sky,3)) g.DrawLine(pen,x,y,end,y);
					if(c.Type==CellKind.Door) g.FillRectangle(Brushes.Orange,x,y-headroom*z,end-x,headroom*z);
					else g.DrawLine(Pens.LightSlateGray,x,y-headroom*z,end,y-headroom*z);
					if(c.Type==CellKind.Lift) g.DrawLine(Pens.Orange,x,338,end,338);
				}
				g.DrawLine(Pens.White,12,338+min*z,38,338+min*z);
			}
		}
	}
}
