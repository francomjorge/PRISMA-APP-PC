using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Prisma.Desktop;

// UI-owned editor and reference CPU compositor. Layer index 0 is topmost.
internal sealed class CompositionView:UserControl
{
    internal sealed class Layer(string id,string name)
    {
        public string Id=id,Name=name;
        public int Opacity=100;
        public bool Visible=true;
        public LayerBlend Blend=LayerBlend.Normal;
        public override string ToString()=>$"{(Visible?"●":"○")} {Name} · {Opacity}% · {Blend}";
    }
    readonly ResourceBus bus;
    readonly List<Layer> layers=new();
    readonly ListBox list=new(){Dock=DockStyle.Fill};
    readonly ComboBox sources=new(){Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,DisplayMember="Label"};
    readonly TrackBar opacity=new(){Minimum=0,Maximum=100,Value=100,TickFrequency=25,Dock=DockStyle.Top};
    readonly ComboBox blend=new(){Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly CheckBox visible=new(){Text="Visible",Checked=true,Dock=DockStyle.Top};
    readonly Label stats=new(){Dock=DockStyle.Bottom,Height=32,ForeColor=Color.Gainsboro};
    readonly Preview preview;
    readonly System.Windows.Forms.Timer timer=new(){Interval=33};
    readonly Stopwatch clock=Stopwatch.StartNew();
    long lastRevision=-1,lastStats,lastPaints;
    bool syncing;
    public CompositionView(ResourceBus registry)
    {
        bus=registry;Dock=DockStyle.Fill;BackColor=Color.FromArgb(24,29,35);
        preview=new Preview(bus,layers){Dock=DockStyle.Fill};
        var side=new TableLayoutPanel{Dock=DockStyle.Right,Width=300,RowCount=8,ColumnCount=1,Padding=new Padding(8),BackColor=Color.FromArgb(38,43,50)};
        side.RowStyles.Add(new RowStyle(SizeType.Absolute,28));side.RowStyles.Add(new RowStyle(SizeType.Absolute,30));side.RowStyles.Add(new RowStyle(SizeType.Absolute,36));side.RowStyles.Add(new RowStyle(SizeType.Percent,100));side.RowStyles.Add(new RowStyle(SizeType.Absolute,36));side.RowStyles.Add(new RowStyle(SizeType.Absolute,52));side.RowStyles.Add(new RowStyle(SizeType.Absolute,30));side.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
        side.Controls.Add(new Label{Text="RECURSOS / CAPAS",ForeColor=Color.White,Dock=DockStyle.Fill},0,0);side.Controls.Add(sources,0,1);
        var add=new Button{Text="+ Agregar capa",Dock=DockStyle.Fill};side.Controls.Add(add,0,2);side.Controls.Add(list,0,3);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
        Button B(string text,Action action){var b=new Button{Text=text,AutoSize=true};b.Click+=(_,_)=>action();actions.Controls.Add(b);return b;}
        B("↑",()=>Move(-1));B("↓",()=>Move(1));B("Eliminar",Remove);
        side.Controls.Add(actions,0,4);side.Controls.Add(opacity,0,5);side.Controls.Add(visible,0,6);visible.ForeColor=Color.White;blend.DataSource=Enum.GetValues<LayerBlend>();side.Controls.Add(blend,0,7);
        Controls.Add(preview);Controls.Add(side);Controls.Add(stats);
        add.Click+=(_,_)=>{if(sources.SelectedItem is ResourceBus.Source src)AddLayer(src.Id,src.Label);};
        list.SelectedIndexChanged+=(_,_)=>Sync();
        opacity.ValueChanged+=(_,_)=>{if(!syncing&&Selected is {} l){l.Opacity=opacity.Value;RefreshList(list.SelectedIndex);}};
        visible.CheckedChanged+=(_,_)=>{if(!syncing&&Selected is {} l){l.Visible=visible.Checked;RefreshList(list.SelectedIndex);}};
        blend.SelectedIndexChanged+=(_,_)=>{if(!syncing&&Selected is {} l&&blend.SelectedItem is LayerBlend mode){l.Blend=mode;RefreshList(list.SelectedIndex);}};
        timer.Tick+=(_,_)=>Tick();timer.Start();
    }
    Layer? Selected=>list.SelectedIndex>=0&&list.SelectedIndex<layers.Count?layers[list.SelectedIndex]:null;
    void Sync(){syncing=true;try{opacity.Enabled=visible.Enabled=blend.Enabled=Selected!=null;if(Selected is {} l){opacity.Value=l.Opacity;visible.Checked=l.Visible;blend.SelectedItem=l.Blend;}}finally{syncing=false;}}
    void RefreshList(int index){syncing=true;list.BeginUpdate();try{list.Items.Clear();foreach(var l in layers)list.Items.Add(l);if(index>=0&&index<layers.Count)list.SelectedIndex=index;}finally{list.EndUpdate();syncing=false;}Sync();preview.Invalidate();}
    internal void AddLayer(string id,string name){layers.Insert(0,new Layer(id,name));RefreshList(0);}
    void Move(int delta){int i=list.SelectedIndex,j=i+delta;if(i<0||j<0||j>=layers.Count)return;(layers[i],layers[j])=(layers[j],layers[i]);RefreshList(j);}
    void Remove(){int i=list.SelectedIndex;if(i<0)return;layers.RemoveAt(i);RefreshList(Math.Min(i,layers.Count-1));}
    void Tick()
    {
        if(!Visible)return;
        if(lastRevision!=bus.Revision){
            lastRevision=bus.Revision;
            var next=bus.Sources();
            var old=sources.Items.Cast<ResourceBus.Source>().ToArray();
            if(!old.SequenceEqual(next)){
                string? id=(sources.SelectedItem as ResourceBus.Source)?.Id;
                sources.BeginUpdate();try{sources.Items.Clear();sources.Items.AddRange(next);int index=Array.FindIndex(next,x=>x.Id==id);if(next.Length>0)sources.SelectedIndex=Math.Max(0,index);}finally{sources.EndUpdate();}
            }
            if(layers.Count>0)preview.Invalidate();
        }
        long now=clock.ElapsedMilliseconds;
        if(now-lastStats>=1000){double fps=(preview.Paints-lastPaints)*1000.0/(now-lastStats);lastPaints=preview.Paints;lastStats=now;stats.Text=$"CPU / GDI+ · {layers.Count} capas · {fps:F1} paints/s · {preview.LastMs:F2} ms · {preview.Offline} sin señal";}
    }
    internal static void SelfTest()
    {
        CompositionBlend.SelfTest();
        var bus=new ResourceBus();bus.Register("a","A");bus.Register("b","B");
        using var a=new Bitmap(8,8);using(var g=Graphics.FromImage(a))g.Clear(Color.Red);
        using var b=new Bitmap(8,8);using(var g=Graphics.FromImage(b))g.Clear(Color.Blue);
        bus.Publish("a",a);bus.Publish("b",b);
        using var target=new Bitmap(8,8);
        var stack=new List<Layer>{new("b","B"){Opacity=50},new("a","A")};
        using(var g=Graphics.FromImage(target))DrawLayers(bus,stack,g,new RectangleF(0,0,8,8));
        var p=target.GetPixel(4,4);if(p.R<110||p.R>145||p.B<110||p.B>145)throw new Exception("Layer blending");
        stack[0].Blend=LayerBlend.Add;stack[0].Opacity=100;
        using(var g=Graphics.FromImage(target))DrawLayers(bus,stack,g,new RectangleF(0,0,8,8));
        var add=target.GetPixel(4,4);if(add.R<250||add.B<250)throw new Exception("Advanced layer blending");
        stack[0].Visible=false;using(var g=Graphics.FromImage(target))DrawLayers(bus,stack,g,new RectangleF(0,0,8,8));
        if(target.GetPixel(4,4).R<250)throw new Exception("Layer visibility");
        bus.Remove("a");using(var g=Graphics.FromImage(target))if(DrawLayers(bus,stack,g,new RectangleF(0,0,8,8))!=1)throw new Exception("Offline layer");
    }
    static int DrawLayers(ResourceBus bus,List<Layer> layers,Graphics g,RectangleF bounds)
    {
        g.Clear(Color.Black);int offline=0;
        if(bounds.Width<1||bounds.Height<1)return 0;
        if(!layers.Any(l=>l.Visible&&l.Blend!=LayerBlend.Normal)){
            for(int i=layers.Count-1;i>=0;i--){var l=layers[i];if(l.Visible&&!bus.Draw(l.Id,g,bounds,l.Opacity/100f))offline++;}
            return offline;
        }
        int w=Math.Max(1,(int)Math.Ceiling(bounds.Width)),h=Math.Max(1,(int)Math.Ceiling(bounds.Height));
        var area=new RectangleF(0,0,w,h);
        using var dst=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var src=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using(var dg=Graphics.FromImage(dst))dg.Clear(Color.Black);
        for(int i=layers.Count-1;i>=0;i--){
            var l=layers[i];if(!l.Visible)continue;
            if(l.Blend==LayerBlend.Normal){
                using var dg=Graphics.FromImage(dst);dg.InterpolationMode=InterpolationMode.HighQualityBilinear;
                if(!bus.Draw(l.Id,dg,area,l.Opacity/100f))offline++;
            }else{
                bool online;
                using(var sg=Graphics.FromImage(src)){
                    sg.Clear(Color.Transparent);sg.InterpolationMode=InterpolationMode.HighQualityBilinear;
                    online=bus.Draw(l.Id,sg,area,1);
                }
                if(!online){offline++;continue;}
                if(l.Opacity>0)CompositionBlend.Blend(dst,src,l.Blend,l.Opacity/100f);
            }
        }
        g.DrawImage(dst,bounds);
        return offline;
    }
    protected override void Dispose(bool disposing){if(disposing){timer.Stop();timer.Dispose();}base.Dispose(disposing);}
    sealed class Preview(ResourceBus bus,List<Layer> layers):Control
    {
        public long Paints{get;private set;}
        public double LastMs{get;private set;}
        public int Offline{get;private set;}
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.Black;}
        protected override void OnPaint(PaintEventArgs e){long t=Stopwatch.GetTimestamp();base.OnPaint(e);Paints++;e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;Offline=DrawLayers(bus,layers,e.Graphics,ClientRectangle);LastMs=Stopwatch.GetElapsedTime(t).TotalMilliseconds;}
    }
}
