using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using Prisma.Camera;
using Prisma.DreamNet;
using Prisma.Effects;

namespace Prisma.Desktop;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Contains("--self-test")){
            var file=Path.Combine(AppContext.BaseDirectory,"self-test.json");
            try{var result=SelfTest().GetAwaiter().GetResult();File.WriteAllText(file,JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));return 0;}
            catch(Exception e){File.WriteAllText(file,JsonSerializer.Serialize(new{pass=false,error=e.ToString()}));return 1;}
        }
        ApplicationConfiguration.Initialize();
        if(args.Contains("--self-test-workspace")){
            var directory=Path.Combine(Path.GetTempPath(),"prisma-test-"+Guid.NewGuid().ToString("N"));
            using var form=new WorkspaceForm(Path.Combine(directory,"devices.json"));
            int code=1;
            form.Shown+=async(_,_)=>{
                try{var report=await form.ProbeWorkspace();File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"self-test-workspace.json"),JsonSerializer.Serialize(report));code=0;}
                catch(Exception ex){File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"self-test-workspace.json"),JsonSerializer.Serialize(new{pass=false,error=ex.ToString()}));}
                form.Close();
            };
            Application.Run(form);return code;
        }
        if(args.Contains("--self-test-ui")){
            using var form=new MainForm();
            int code=1;
            form.Shown+=async(_,_)=>{
                object report;
                try{report=await form.ProbeUi();code=0;}catch(Exception ex){report=new{pass=false,error=ex.ToString()};}
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"self-test-ui.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));form.Close();
            };
            Application.Run(form);return code;
        }
        Application.Run(new WorkspaceForm());
        return 0;
    }

    static async Task<object> SelfTest()
    {
        var tests=new List<object>();
        Endpoint.SelfTest();
        Images.SamplingSelfTest();
        TemporalStability.SelfTest();MotionAlignment.SelfTest();SubpixelAlignment.SelfTest();RegionalAlignment.SelfTest();AdaptiveTemporal.SelfTest();PhaseScale.SelfTest();
        AdaptiveFluid.SelfTest();
        ResourceBus.SelfTest();
        CompositionView.SelfTest();
        AdaptiveDetail.SelfTest();
        StructureLock.SelfTest();
        GuidedDetail.SelfTest();
        MotifDetail.SelfTest();
        ProceduralSource.SelfTest();
        foreach(var name in new[]{"pandas","four","eyeballs","eyeballs-native2","eyeballs-native2-core","eyeballs-native2-encoder","candy","rain-princess"}){
            var path=Path.Combine(AppContext.BaseDirectory,"models",name+".onnx");
            int tw=name=="eyeballs"?512:name.StartsWith("eyeballs-native2")||name=="candy"||name=="rain-princess"?256:32,th=tw*3/4;
            using var engine=new Engine(path,tw,th,false);
            var rng=new Random(123);var input=Enumerable.Range(0,tw*th*3).Select(_=>(float)rng.NextDouble()).ToArray();
            var c=engine.Info.Controls.Select(x=>x.Min+.37f*(x.Max-x.Min)).ToArray();
            var r=engine.Run(input,c);
            using var b=Images.FromTensor(r.pixels,tw,th);
            var back=Images.ToTensor(b,tw,th);
            if(r.pixels.Length!=input.Length||r.pixels.Any(v=>!float.IsFinite(v))||back.Length!=input.Length||r.pixels.Min()<-.001||r.pixels.Max()>1.001)throw new Exception("Salida inválida: "+name);
            tests.Add(new{model=name,ms=r.milliseconds,range=new[]{r.pixels.Min(),r.pixels.Max()},pass=true});
            if(name=="eyeballs"){
                using var phaseEngine=new Engine(path,256,192,false);
                var phase=PhaseScale.Run(input,512,384,2,p=>phaseEngine.Run(p,c));
                if(phase.pixels.Length!=input.Length||phase.pixels.Any(v=>!float.IsFinite(v)||v<-.001f||v>1.001f))throw new Exception("Scale HD neural output");
                tests.Add(new{model="eyeballs-scale-hd",ms=phase.milliseconds,range=new[]{phase.pixels.Min(),phase.pixels.Max()},pass=true});
                using var jointEngine=new Engine(Path.Combine(AppContext.BaseDirectory,"models","eyeballs-shared2.onnx"),512,384,false);
                var joint=jointEngine.Run(input,c);
                if(joint.pixels.Length!=input.Length||joint.pixels.Any(v=>!float.IsFinite(v)||v<-.001f||v>1.001f))throw new Exception("Shared phase HD output");
                tests.Add(new{model="eyeballs-shared2",ms=joint.milliseconds,range=new[]{joint.pixels.Min(),joint.pixels.Max()},pass=true});
                using var coupledEngine=new Engine(Path.Combine(AppContext.BaseDirectory,"models","eyeballs-coupled2.onnx"),512,384,false);
                var coupled=coupledEngine.Run(input,c);
                if(coupled.pixels.Length!=input.Length||coupled.pixels.Any(v=>!float.IsFinite(v)||v<-.001f||v>1.001f))throw new Exception("Coupled phase HD output");
                tests.Add(new{model="eyeballs-coupled2",ms=coupled.milliseconds,range=new[]{coupled.pixels.Min(),coupled.pixels.Max()},pass=true});
            }
        }
        // Multipart reader: two valid JPEGs over a local fragmented connection.
        using var picture=new Bitmap(16,16);using(var g=Graphics.FromImage(picture))g.Clear(Color.Orange);
        using var mem=new MemoryStream();picture.Save(mem,ImageFormat.Jpeg);byte[] jpeg=mem.ToArray();
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        int port=((IPEndPoint)listener.LocalEndpoint).Port;
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server=Task.Run(async()=>{
            using var peer=await listener.AcceptTcpClientAsync(cts.Token);using var s=peer.GetStream();
            var buf=new byte[1];var header=new StringBuilder();
            while(!header.ToString().EndsWith("\r\n\r\n")){if(await s.ReadAsync(buf,cts.Token)==0)throw new IOException();header.Append((char)buf[0]);if(header.Length>16384)throw new IOException();}
            await s.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary=prismatest\r\nConnection: close\r\n\r\n"),cts.Token);
            for(int i=0;i<2;i++){
                var h=Encoding.ASCII.GetBytes("--prismatest\r\nContent-Type: image/jpeg\r\nContent-Length: "+jpeg.Length+"\r\n\r\n");
                await s.WriteAsync(h,cts.Token);await s.WriteAsync(jpeg.AsMemory(0,7),cts.Token);await s.WriteAsync(jpeg.AsMemory(7),cts.Token);await s.WriteAsync(Encoding.ASCII.GetBytes("\r\n"),cts.Token);
            }
            await s.WriteAsync(Encoding.ASCII.GetBytes("--prismatest--\r\n"),cts.Token);
        },cts.Token);
        int frames=0;using(var camera=new MjpegClient())await foreach(var b in camera.Frames(new Uri($"http://127.0.0.1:{port}/stream"),cts.Token)){if(!b.SequenceEqual(jpeg))throw new IOException("JPEG alterado");frames++;}
        await server;if(frames!=2)throw new IOException("MJPEG self-test: "+frames);
        return new{build="DESKTOP06-R25",pass=true,models=tests,mjpegFrames=frames};
    }
}

internal sealed record Frame(byte[] Jpeg,long Sequence,long ReceivedAt);
internal sealed record Result(float[] Pixels,int Width,int Height,string Key,double InferenceMs,double TotalMs,long FrameId,long ReceivedAt,long CompletedAt,double Delta,float Min,float Max,double PrepMs,float Motion,double DetailMs,double UpscaleMs,double MotifMs,float TemporalMotion,float TemporalWeight,double TemporalMs,float MotionX,float MotionY,float EffectiveTemporal);
internal sealed record Options(string Model,int Width,int Height,bool Dml,bool AutoFallback,bool Effect,int Rate,float Mix,float Feedback,float Zoom,float[] Controls,int Reset,bool Adaptive,float Detail,int OutputWidth,int OutputHeight,float Refine,float Motif,bool HighQuality,float Temporal,bool AlignMotion,bool Subpixel,bool Regional,bool AdaptiveHistory,int PhaseFactor,bool SharedPhase,bool CoupledPhase)
{
    public string EngineModel=>SharedPhase?Model+(CoupledPhase?"-coupled2":"-shared2"):Model;
    public int EngineFactor=>SharedPhase?1:PhaseFactor;
    public string SessionKey=>$"{EngineModel}|{Width}x{Height}|{Dml}|{AutoFallback}|phase{PhaseFactor}";
    public string Key=>SessionKey+"|"+string.Join(",",Controls.Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))+"|"+Feedback.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+Zoom.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+Reset+"|"+Detail.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+OutputWidth+"x"+OutputHeight+"|"+Refine.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+Motif.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+HighQuality+"|"+Temporal.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+AlignMotion+"|"+Subpixel+"|"+Regional+"|"+AdaptiveHistory;
}
internal sealed class MainForm:Form
{
    readonly string modelDir=Path.Combine(AppContext.BaseDirectory,"models");
    readonly TextBox address=new(){Text="192.168.4.1",Width=240};
    readonly Button connect=new(){Text="CONECTAR",AutoSize=true},fullscreen=new(){Text="FULLSCREEN · F11",AutoSize=true},reset=new(){Text="RECALCULAR",AutoSize=true},save=new(){Text="EXPORTAR LOG",AutoSize=true};
    readonly ComboBox model=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=110},backend=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=120},size=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=75},mode=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=100};
    readonly NumericUpDown rate=new(){Minimum=0,Maximum=30,Value=3,Width=55},mix=new(){Minimum=0,Maximum=100,Value=100,Width=55},feedback=new(){Minimum=0,Maximum=75,Value=24,Width=55},zoom=new(){Minimum=98,Maximum=104,Value=102,Width=55};
    readonly CheckBox adaptiveHistory=new(){Text="Historia temporal adaptativa",Checked=false,AutoSize=true};
    readonly CheckBox regional=new(){Text="Movimiento por regiones (experimental)",Checked=false,AutoSize=true};
    readonly CheckBox subpixel=new(){Text="Movimiento subpíxel (experimental)",Checked=false,AutoSize=true};
    readonly CheckBox alignMotion=new(){Text="Compensar movimiento temporal",Checked=false,AutoSize=true};
    readonly CheckBox hdPresentation=new(){Text="Presentación HD · bordes protegidos",Checked=true,AutoSize=true};
    readonly CheckBox highQuality=new(){Text="Muestreo HD bicúbico",Checked=true,AutoSize=true};
    readonly CheckBox coupledPhase=new(){Text="Scale Lock · coherencia de motivos (experimental)",Checked=false,AutoSize=true};
    readonly CheckBox sharedPhase=new(){Text="Scale Lock · fases coherentes x2",Checked=true,AutoSize=true};
    readonly CheckBox legacyLock=new(){Text="Scale Lock clásico 128 (comparación)",Checked=false,AutoSize=true};
    readonly CheckBox scaleLock=new(){Text="Scale Lock HD · referencia 256",Checked=false,AutoSize=true};
    readonly NumericUpDown temporal=new(){Minimum=0,Maximum=75,Value=0,Width=55};
    readonly NumericUpDown motif=new(){Minimum=0,Maximum=100,Value=0,Width=55};
    readonly NumericUpDown refine=new(){Minimum=0,Maximum=100,Value=0,Width=55};
    readonly NumericUpDown detail=new(){Minimum=0,Maximum=100,Value=0,Width=55};
    readonly Button demo=new(){Text="DEMO LOCAL",AutoSize=true};
    double sourceMs;
    readonly FlowLayoutPanel controls=new(){AutoSize=true,WrapContents=false,FlowDirection=FlowDirection.TopDown,Width=270},bar=new(){AutoSize=true,Dock=DockStyle.Fill,WrapContents=true};
    readonly FlowLayoutPanel sidebar=new(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(12)};
    readonly TableLayoutPanel layout=new(){Dock=DockStyle.Fill,ColumnCount=2,RowCount=4,Padding=new Padding(10)};
    readonly Button startEffect=new(){Text="INICIAR DNET",AutoSize=true},debugButton=new(){Text="DIAGNÓSTICO · F2",AutoSize=true},copyDebug=new(){Text="COPIAR",AutoSize=true};
    readonly Panel diagnosticPanel=new(){Dock=DockStyle.Fill,Visible=false,Padding=new Padding(8)};
    readonly TextBox diagnostics=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Font=new Font("Consolas",10),BorderStyle=BorderStyle.None,WordWrap=false};
    readonly Label stage=new(){AutoSize=true,MaximumSize=new Size(270,0),Font=new Font("Segoe UI",10,FontStyle.Bold)};
    readonly Label headline=new(){Text="P R I S M A   /   P S Y C H O",AutoSize=true,Font=new Font("Segoe UI",16,FontStyle.Bold),Margin=new Padding(8,4,18,4)};
    readonly System.Collections.Concurrent.ConcurrentQueue<string> events=new();
    volatile string phase="IDLE",provider="—",failureDetail="",resolvedEndpoint="—";
    long stageAt=Stopwatch.GetTimestamp(),receivedBytes,shownResults,skippedPreview,skippedInference;
    double loadMs;
    bool debugVisible;
    long lastBytes;
    double kbps;
    readonly System.Diagnostics.Process self=System.Diagnostics.Process.GetCurrentProcess();
    TimeSpan lastCpu;
    double cpuPct;
    int previewW,previewH;
    static readonly Color Surface=Color.FromArgb(28,30,36),Ink=Color.FromArgb(224,229,239),Accent=Color.FromArgb(118,229,201);
    void Event(string s){events.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff")+"  "+s);while(events.Count>100)events.TryDequeue(out _);}
    void Phase(string name,string detail){phase=name;engineState=detail;Interlocked.Exchange(ref stageAt,Stopwatch.GetTimestamp());Event(name+" · "+detail);}
    void Failure(string where,Exception e){lastError=where+": "+e.Message;failureDetail=e.ToString();Event(lastError);}
    static void Style(Control c){c.Font=new Font("Segoe UI",10);c.ForeColor=Ink;c.BackColor=Surface;if(c is Button b){b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.FromArgb(65,74,84);b.Padding=new Padding(8,4,8,4);b.MinimumSize=new Size(0,34);}if(c is TextBox t)t.BorderStyle=BorderStyle.FixedSingle;}
    readonly Label status=new(){AutoSize=true,Dock=DockStyle.Fill,Padding=new Padding(8),ForeColor=Color.FromArgb(203,194,161)};
    readonly View canvas=new(){Dock=DockStyle.Fill};
    readonly System.Windows.Forms.Timer timer=new(){Interval=33};
    readonly List<(ControlSpec Spec,NumericUpDown Input)> modelControls=[];
    Options? opts;
    Frame? latest;
    Result? result;
    CancellationTokenSource? stop;
    Task? capture,processing;
    volatile string streamState="Desconectado",engineState="Sin motor",lastError="";
    long streamConnections,streamRetries;
    long rxCount,inferCount,shownFrame=-1,shownResult=-1,lastRx,lastInf,lastPaint;
    string shownKey="";
    int resetId;
    bool closing,full,initializing=true;
    FormWindowState oldState;
    Rectangle oldBounds;
    readonly Stopwatch clock=Stopwatch.StartNew();
    long lastStats;
    double rxFps,infFps,paintFps,decodeMs;
    readonly List<object> samples=[];
    internal event Action? FullscreenRequested;
    internal void AttachResources(ResourceBus bus,string id){canvas.LiveChanged=b=>bus.Publish(id+"/original",b);canvas.DreamChanged=b=>bus.Publish(id+"/processed",b);}
    internal string SourceAddress => address.Text;
    internal void ConfigureSource(string value){address.Text=value;}
    internal void SessionDebug()=>ToggleDebug();
    internal async Task StopSession(){closing=true;timer.Stop();await Disconnect();timer.Dispose();self.Dispose();}
    public MainForm()
    {
        Text="PRISMA PSYCHO CAM · DESKTOP06-R25";
        BackColor=Color.FromArgb(13,15,19);ForeColor=Ink;Font=new Font("Segoe UI",10);
        MinimumSize=new Size(780,450);Size=new Size(1180,780);StartPosition=FormStartPosition.CenterScreen;KeyPreview=true;
        model.Items.AddRange(new object[]{"eyeballs","eyeballs-native2","eyeballs-native2-core","eyeballs-native2-encoder","four","pandas","candy","rain-princess"});model.SelectedIndex=0;
        backend.Items.AddRange(new object[]{"Auto (GPU/CPU)","DirectML","CPU"});backend.SelectedIndex=0;backend.Width=250;
        size.Items.AddRange(new object[]{"64","96","128","160","192","256","320","384","512","640","768","1024"});size.SelectedItem="512";
        mode.Items.AddRange(new object[]{"ORIGINAL","DNET","AFX"});mode.SelectedIndex=0;
        void Heading(string text){sidebar.Controls.Add(new Label{Text=text,AutoSize=true,ForeColor=Accent,Font=new Font("Segoe UI",10,FontStyle.Bold),Margin=new Padding(3,14,0,6)});}
        void Add(string text,Control c){sidebar.Controls.Add(new Label{Text=text,AutoSize=true,Margin=new Padding(3,6,0,2)});Style(c);c.Width=250;sidebar.Controls.Add(c);}
        bar.BackColor=Surface;bar.Controls.Add(new BrandMark{Width=66,Height=38,Margin=new Padding(4,2,0,0)});bar.Controls.Add(headline);Style(address);address.Width=260;address.PlaceholderText="IP, nombre o URL";bar.Controls.Add(address);
        foreach(var b in new[]{connect,demo,fullscreen,debugButton}){Style(b);bar.Controls.Add(b);}
        Heading("01   MOTOR");Add("Modo visual",mode);Add("Modelo neuronal",model);Add("Backend de inferencia",backend);Add("Resolución neuronal / salida (px)",size);sidebar.Controls.Add(highQuality);sidebar.Controls.Add(hdPresentation);sidebar.Controls.Add(scaleLock);sidebar.Controls.Add(sharedPhase);sidebar.Controls.Add(coupledPhase);sidebar.Controls.Add(legacyLock);Add("Scale Lock · Refinamiento %",refine);Add("Nitidez de motivos %",motif);
        Style(startEffect);startEffect.BackColor=Color.FromArgb(24,90,79);startEffect.Width=250;sidebar.Controls.Add(startEffect);sidebar.Controls.Add(stage);
        Heading("02   COMPOSICIÓN");Add("Inferencias/s · 0 HOLD",rate);Add("Mezcla %",mix);Add("Feedback %",feedback);Add("Estabilidad temporal %",temporal);sidebar.Controls.Add(alignMotion);sidebar.Controls.Add(subpixel);sidebar.Controls.Add(regional);sidebar.Controls.Add(adaptiveHistory);Add("Zoom %",zoom);Add("Detalle de imagen %",detail);Style(reset);sidebar.Controls.Add(reset);
        Heading("03   CONTROLES DEL MODELO");sidebar.Controls.Add(controls);Heading("04   SESIÓN");Style(save);sidebar.Controls.Add(save);
        sidebar.BackColor=Surface;controls.Padding=new Padding(0);bar.Padding=new Padding(6);status.ForeColor=Accent;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,304));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
        layout.Controls.Add(bar,0,0);layout.SetColumnSpan(bar,2);layout.Controls.Add(canvas,0,1);layout.Controls.Add(sidebar,1,1);layout.Controls.Add(status,0,2);layout.SetColumnSpan(status,2);
        diagnostics.BackColor=Color.FromArgb(10,12,15);diagnostics.ForeColor=Accent;Style(copyDebug);copyDebug.Dock=DockStyle.Right;copyDebug.Width=100;
        diagnosticPanel.BackColor=Surface;diagnosticPanel.Controls.Add(diagnostics);diagnosticPanel.Controls.Add(copyDebug);layout.Controls.Add(diagnosticPanel,0,3);layout.SetColumnSpan(diagnosticPanel,2);Controls.Add(layout);
        debugButton.Click+=(_,_)=>ToggleDebug();copyDebug.Click+=(_,_)=>{if(diagnostics.Text.Length>0)Clipboard.SetText(diagnostics.Text);};
        startEffect.Click+=(_,_)=>{resetId++;mode.SelectedItem="DNET";Publish();Event("DNET solicitado manualmente");};
        model.SelectedIndexChanged+=(_,_)=>{LoadControls();Publish();};
        foreach(var c in new[]{backend,size,mode})c.SelectedIndexChanged+=(_,_)=>{if(c==mode)resetId++;Publish();};
        alignMotion.CheckedChanged+=(_,_)=>Publish();subpixel.CheckedChanged+=(_,_)=>Publish();regional.CheckedChanged+=(_,_)=>Publish();adaptiveHistory.CheckedChanged+=(_,_)=>Publish();
        scaleLock.CheckedChanged+=(_,_)=>Publish();legacyLock.CheckedChanged+=(_,_)=>Publish();sharedPhase.CheckedChanged+=(_,_)=>Publish();coupledPhase.CheckedChanged+=(_,_)=>Publish();
        highQuality.CheckedChanged+=(_,_)=>Publish();
        hdPresentation.CheckedChanged+=(_,_)=>{canvas.HdPresentation=hdPresentation.Checked;canvas.Invalidate();};
        foreach(var n in new[]{rate,mix,feedback,zoom,detail,refine,motif,temporal})n.ValueChanged+=(_,_)=>Publish();
        connect.Click+=async(_,_)=>{connect.Enabled=false;try{if(stop!=null)await Disconnect();else Connect();}catch(Exception e){Failure("Dirección/conexión",e);MessageBox.Show(this,e.Message,"Conexión",MessageBoxButtons.OK,MessageBoxIcon.Warning);}finally{connect.Enabled=true;}};
        demo.Click+=async(_,_)=>{if(stop!=null)return;demo.Enabled=false;try{StartDemo();}catch(Exception e){Failure("Demo",e);demo.Enabled=true;}await Task.CompletedTask;};
        fullscreen.Click+=(_,_)=>ToggleFull();canvas.DoubleClick+=(_,_)=>ToggleFull();
        reset.Click+=(_,_)=>{resetId++;Publish();};
        save.Click+=(_,_)=>Save();
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.F11){ToggleFull();e.Handled=true;}else if(e.KeyCode==Keys.F2){ToggleDebug();e.Handled=true;}else if(e.KeyCode==Keys.Escape&&full){ToggleFull();e.Handled=true;}};
        timer.Tick+=(_,_)=>Tick();
        LoadControls();initializing=false;Publish();lastCpu=self.TotalProcessorTime;timer.Start();
        FormClosing+=(_,_)=>{closing=true;timer.Stop();stop?.Cancel();};
    }
    // Exercise the actual processing task, result mailbox and WinForms presentation with
    // a deterministic JPEG. Does not require a device or claim DirectML hardware validation.
    internal async Task<object> ProbeUi()
    {
        using var picture=new Bitmap(160,120);
        using(var g=Graphics.FromImage(picture)){
            g.Clear(Color.FromArgb(54,91,123));
            for(int y=0;y<120;y+=12)for(int x=0;x<160;x+=16)
                using(var brush=new SolidBrush(Color.FromArgb((x*3+y)%256,(x+y*2)%256,(x*2+y*3)%256)))g.FillRectangle(brush,x,y,12,9);
            g.FillEllipse(Brushes.White,35,20,65,70);
        }
        using var ms=new MemoryStream();picture.Save(ms,ImageFormat.Jpeg);
        stop=new CancellationTokenSource();
        var ct=stop.Token;
        backend.SelectedItem="CPU";model.SelectedItem="eyeballs";size.SelectedItem="96";rate.Value=0;feedback.Value=0;mix.Value=100;
        Volatile.Write(ref latest,new Frame(ms.ToArray(),Interlocked.Increment(ref rxCount),Stopwatch.GetTimestamp()));
        var frameDeadline=Stopwatch.StartNew();
        while((!canvas.IsHandleCreated||shownFrame<0)&&frameDeadline.Elapsed.TotalSeconds<10){await Task.Delay(50);}
        if(!canvas.IsHandleCreated||shownFrame<0)throw new Exception("Original frame not delivered: handle="+canvas.IsHandleCreated+"; frame="+shownFrame+"; error="+lastError);
        using var original=new Bitmap(canvas.Width,canvas.Height);canvas.DrawToBitmap(original,canvas.ClientRectangle);
        startEffect.PerformClick();processing=Task.Run(()=>Process(ct));
        var deadline=Stopwatch.GetTimestamp();
        while(shownResults==0&&Stopwatch.GetElapsedTime(deadline).TotalSeconds<45){if(phase=="ERROR")throw new Exception(lastError+"\n"+failureDetail);await Task.Delay(50);}
        if(shownResults==0||!canvas.HasDream)throw new Exception("No neural output reached view: "+phase+" "+lastError);
        using var output=new Bitmap(canvas.Width,canvas.Height);canvas.DrawToBitmap(output,canvas.ClientRectangle);
        double delta=0;int n=0;
        for(int y=0;y<output.Height;y+=7)for(int x=0;x<output.Width;x+=7){
            var a=original.GetPixel(x,y);var b=output.GetPixel(x,y);
            delta+=Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);n+=3;
        }
        delta/=Math.Max(1,n);
        if(delta<1)throw new Exception("Rendered pixels did not change: "+delta);
        var r=Volatile.Read(ref result)??throw new Exception("No result");
        ToggleDebug();await Task.Delay(1100);
        if(!diagnostics.Text.Contains("mean RGB delta")||!diagnostics.Text.Contains("CPU"))throw new Exception("Live diagnostics missing");
        using var screen=new Bitmap(ClientSize.Width,ClientSize.Height);
        DrawToBitmap(screen,ClientRectangle);screen.Save(Path.Combine(AppContext.BaseDirectory,"self-test-ui.png"),ImageFormat.Png);
        long beforeAfx=shownResults;
        mode.SelectedItem="AFX";
        var afxDeadline=Stopwatch.StartNew();
        while(shownResults<=beforeAfx&&afxDeadline.Elapsed.TotalSeconds<30){if(phase=="ERROR")throw new Exception(lastError);await Task.Delay(50);}
        if(!canvas.Adaptive||!canvas.HasDream||shownResults<=beforeAfx)throw new Exception("AFX output not delivered");
        long beforeDetail=shownResults;detail.Value=70;
        var detailDeadline=Stopwatch.StartNew();
        while(shownResults<=beforeDetail&&detailDeadline.Elapsed.TotalSeconds<30){if(phase=="ERROR")throw new Exception(lastError);await Task.Delay(50);}
        var detailResult=Volatile.Read(ref result);
        if(shownResults<=beforeDetail||detailResult==null||detailResult.DetailMs<=0)throw new Exception("Detail output not delivered");
        // DNET locked: same non-adaptive compositor, 128 inference, 256 output.
        long beforeLocked=shownResults;
        mode.SelectedItem="DNET";legacyLock.Checked=true;scaleLock.Checked=true;size.SelectedItem="256";detail.Value=0;refine.Value=0;motif.Value=0;
        var locked=Volatile.Read(ref opts)??throw new Exception("Missing locked settings");
        if(locked.Width!=128||locked.OutputWidth!=256||locked.Adaptive||canvas.Adaptive)throw new Exception("DNET lock configuration");
        var lockDeadline=Stopwatch.StartNew();
        while(lockDeadline.Elapsed.TotalSeconds<45){
            var candidate=Volatile.Read(ref result);
            if(shownResults>beforeLocked&&candidate?.Key==locked.Key&&candidate.Width==256&&candidate.Height==192&&shownKey==locked.Key)break;
            if(phase=="ERROR")throw new Exception(lastError);
            await Task.Delay(50);
        }
        var lockedResult=Volatile.Read(ref result);
        if(shownResults<=beforeLocked||lockedResult?.Key!=locked.Key||lockedResult.Width!=256||lockedResult.Height!=192||shownKey!=locked.Key)throw new Exception("DNET locked output not delivered");
        scaleLock.Checked=false;legacyLock.Checked=false;
        var unlocked=Volatile.Read(ref opts)??throw new Exception("Missing unlocked settings");
        if(unlocked.Width!=256||unlocked.OutputWidth!=256||unlocked.Adaptive)throw new Exception("DNET bypass configuration");
        size.SelectedItem="512";
        var hd=Volatile.Read(ref opts)??throw new Exception("Missing HD settings");
        if(!hd.HighQuality||hd.Width!=512||hd.Height!=384||hd.OutputWidth!=512||hd.OutputHeight!=384||hd.Adaptive)throw new Exception("Native HD configuration");
        var hdDeadline=Stopwatch.StartNew();
        while(hdDeadline.Elapsed.TotalSeconds<90){
            var candidate=Volatile.Read(ref result);
            if(candidate?.Key==hd.Key&&candidate.Width==512&&candidate.Height==384&&shownKey==hd.Key)break;
            if(phase=="ERROR")throw new Exception(lastError);
            await Task.Delay(50);
        }
        var hdResult=Volatile.Read(ref result);
        if(hdResult?.Key!=hd.Key||hdResult.Width!=512||hdResult.Height!=384||shownKey!=hd.Key)throw new Exception("Native HD output not delivered");
        scaleLock.Checked=true;
        var phaseHd=Volatile.Read(ref opts)??throw new Exception("Missing Scale HD settings");
        if(phaseHd.Width!=512||phaseHd.Height!=384||phaseHd.OutputWidth!=512||phaseHd.PhaseFactor!=2||!phaseHd.SharedPhase)throw new Exception("Scale HD configuration");
        var phaseDeadline=Stopwatch.StartNew();
        while(phaseDeadline.Elapsed.TotalSeconds<90){
            var candidate=Volatile.Read(ref result);
            if(candidate?.Key==phaseHd.Key&&candidate.Width==512&&candidate.Height==384&&shownKey==phaseHd.Key)break;
            if(phase=="ERROR")throw new Exception(lastError);
            await Task.Delay(50);
        }
        var phaseResult=Volatile.Read(ref result);
        if(phaseResult?.Key!=phaseHd.Key||shownKey!=phaseHd.Key||phaseResult.Width!=512||phaseResult.Height!=384)throw new Exception("Scale HD output not delivered");
        coupledPhase.Checked=true;
        var coupledHd=Volatile.Read(ref opts)??throw new Exception("Missing coupled settings");
        if(!coupledHd.CoupledPhase||coupledHd.EngineModel!="eyeballs-coupled2"||coupledHd.Width!=512||coupledHd.Height!=384)throw new Exception("Coupled HD configuration");
        var coupledDeadline=Stopwatch.StartNew();
        while(coupledDeadline.Elapsed.TotalSeconds<90){
            var candidate=Volatile.Read(ref result);
            if(candidate?.Key==coupledHd.Key&&candidate.Width==512&&candidate.Height==384&&shownKey==coupledHd.Key)break;
            if(phase=="ERROR")throw new Exception(lastError);
            await Task.Delay(50);
        }
        var coupledResult=Volatile.Read(ref result);
        if(coupledResult?.Key!=coupledHd.Key||shownKey!=coupledHd.Key||coupledResult.Width!=512||coupledResult.Height!=384)throw new Exception("Coupled HD output not delivered");
        coupledPhase.Checked=false;scaleLock.Checked=false;
        await Disconnect();
        long beforeDemo=rxCount;StartDemo();var demoDeadline=Stopwatch.StartNew();
        while(rxCount<beforeDemo+3&&demoDeadline.Elapsed.TotalSeconds<10)await Task.Delay(50);
        if(rxCount<beforeDemo+3)throw new Exception("Demo source not delivered");
        await Disconnect();
        return new{pass=true,backend="CPU",uiPixelDelta=delta,neuralDelta=r.Delta,afxOutput=true,detailOutput=true,dnetScaleLock=true,nativeHdOutput=true,demoFrames=rxCount-beforeDemo,inferences=inferCount,applied=shownResults};
    }
    void LoadControls()
    {
        controls.SuspendLayout();foreach(Control c in controls.Controls.Cast<Control>().ToArray())c.Dispose();controls.Controls.Clear();modelControls.Clear();
        try{
            var m=ModelInfo.Read(Path.Combine(modelDir,model.Text+".onnx"));
            foreach(var spec in m.Controls){
                var value=new NumericUpDown{DecimalPlaces=2,Increment=.05m,Minimum=(decimal)spec.Min,Maximum=(decimal)spec.Max,Value=Math.Clamp((decimal)spec.Default,(decimal)spec.Min,(decimal)spec.Max),Width=64};
                controls.Controls.Add(new Label{Text=spec.Label,AutoSize=true,MaximumSize=new Size(250,0),Margin=new Padding(3,7,2,0)});Style(value);value.Width=250;controls.Controls.Add(value);modelControls.Add((spec,value));value.ValueChanged+=(_,_)=>Publish();
            }
        }catch(Exception e){lastError=e.Message;}
        controls.ResumeLayout();
    }
    void Publish()
    {
        if(initializing)return;
        int ow=int.Parse(size.Text);int oh=Math.Max(64,(int)Math.Round(ow*.75/8)*8);
        bool legacy=scaleLock.Checked&&legacyLock.Checked&&mode.Text!="ORIGINAL";
        int w=legacy?Math.Min(128,ow):ow;int h=legacy?Math.Max(64,(int)Math.Round(w*.75/8)*8):oh;
        int phaseFactor=PhaseScale.Factor(model.Text,w,h,scaleLock.Checked&&!legacy&&mode.Text!="ORIGINAL");
        var o=new Options(model.Text,w,h,backend.Text!="CPU",backend.Text=="Auto (GPU/CPU)",mode.Text!="ORIGINAL",(int)rate.Value,(float)mix.Value/100,(float)feedback.Value/100,(float)zoom.Value/100,modelControls.Select(x=>(float)x.Input.Value).ToArray(),resetId,mode.Text=="AFX",(mode.Text=="AFX"||(mode.Text=="DNET"&&scaleLock.Checked))?(float)detail.Value/100:0,ow,oh,w<ow?(float)refine.Value/100:0,(mode.Text=="AFX"||(mode.Text=="DNET"&&scaleLock.Checked))?(float)motif.Value/100:0,highQuality.Checked,(float)temporal.Value/100,alignMotion.Checked,subpixel.Checked,regional.Checked,adaptiveHistory.Checked,phaseFactor,sharedPhase.Checked&&phaseFactor==2,sharedPhase.Checked&&phaseFactor==2&&coupledPhase.Checked);
        Volatile.Write(ref opts,o);canvas.Effect=o.Effect;canvas.Adaptive=mode.Text=="AFX";timer.Interval=canvas.Adaptive?16:33;canvas.Mix=o.Mix;canvas.HdPresentation=hdPresentation.Checked;canvas.Invalidate();
    }
    void Connect()
    {
        var uri=Endpoint.Parse(address.Text);
        Interlocked.Exchange(ref streamConnections,0);Interlocked.Exchange(ref streamRetries,0);
        Volatile.Write(ref latest,null);Volatile.Write(ref result,null);shownFrame=shownResult=-1;shownKey="";previewW=previewH=0;canvas.Clear();lastError=failureDetail="";provider="—";streamState="Conectando…";Phase("WAIT_FRAME","Esperando primer JPEG");resolvedEndpoint=uri.ToString();Event("Conexión "+uri);
        stop=new CancellationTokenSource();var ct=stop.Token;
        connect.Text="DESCONECTAR";address.Enabled=false;demo.Enabled=false;sourceMs=0;
        capture=Task.Run(()=>Capture(uri,ct));processing=Task.Run(()=>Process(ct));
    }
    void StartDemo()
    {
        Volatile.Write(ref latest,null);Volatile.Write(ref result,null);shownFrame=shownResult=-1;shownKey="";previewW=previewH=0;canvas.Clear();
        lastError=failureDetail="";provider="—";resolvedEndpoint="local:procedural";streamState="DEMO LOCAL";sourceMs=0;
        stop=new CancellationTokenSource();var ct=stop.Token;
        connect.Text="DESCONECTAR";address.Enabled=false;demo.Enabled=false;
        capture=Task.Run(()=>CaptureDemo(ct));processing=Task.Run(()=>Process(ct));
    }
    async Task CaptureDemo(CancellationToken ct)
    {
        try{
            var generator=new ProceduralSource();var time=Stopwatch.StartNew();
            using var pacing=new PeriodicTimer(TimeSpan.FromMilliseconds(1000.0/30));
            do{
                long t=Stopwatch.GetTimestamp();
                var jpeg=generator.Frame(time.Elapsed.TotalSeconds);
                Volatile.Write(ref sourceMs,Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                var n=Interlocked.Increment(ref rxCount);Interlocked.Add(ref receivedBytes,jpeg.Length);
                Volatile.Write(ref latest,new Frame(jpeg,n,Stopwatch.GetTimestamp()));
            }while(await pacing.WaitForNextTickAsync(ct));
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception e){streamState="DEMO interrumpido";Failure("Demo",e);}
    }
    async Task Disconnect()
    {
        var s=stop;if(s is null)return;s.Cancel();try{await Task.WhenAll(capture??Task.CompletedTask,processing??Task.CompletedTask);}catch(OperationCanceledException){}finally{s.Dispose();stop=null;capture=processing=null;connect.Text="CONECTAR";address.Enabled=true;demo.Enabled=true;streamState="Desconectado";Volatile.Write(ref latest,null);Volatile.Write(ref result,null);canvas.Clear();Phase("IDLE","Detenido");}
    }
    async Task Capture(Uri uri,CancellationToken ct)
    {
        int consecutiveFailures=0;
        while(!ct.IsCancellationRequested){
            try{
                using var c=new MjpegClient();
                bool first=true;
                await foreach(var jpeg in c.Frames(uri,ct)){
                    if(first){
                        first=false;consecutiveFailures=0;
                        if(Interlocked.Increment(ref streamConnections)>1)Event("MJPEG recuperado · "+uri);
                    }
                    var n=Interlocked.Increment(ref rxCount);Interlocked.Add(ref receivedBytes,jpeg.Length);
                    Volatile.Write(ref latest,new Frame(jpeg,n,Stopwatch.GetTimestamp()));
                    streamState="MJPEG conectado";
                }
                if(ct.IsCancellationRequested)return;
                throw new EndOfStreamException("El appliance cerró el stream.");
            }catch(OperationCanceledException)when(ct.IsCancellationRequested){return;}
            catch(Exception e){
                if(ct.IsCancellationRequested)return;
                Interlocked.Increment(ref streamRetries);consecutiveFailures=Math.Min(consecutiveFailures+1,5);
                int delay=1<<Math.Min(consecutiveFailures-1,3);
                streamState=$"MJPEG interrumpido · reintento en {delay}s";
                Failure("MJPEG",e);
                // Keep last visible frame; reconnect without recreating the inference session.
                try{await Task.Delay(TimeSpan.FromSeconds(delay),ct);}catch(OperationCanceledException)when(ct.IsCancellationRequested){return;}
                streamState="Reconectando MJPEG…";
            }
        }
    }
    async Task Process(CancellationToken ct)
    {
        Engine? engine=null;string sessionKey="",lastKey="",failedKey="";long lastSeq=-1;float[]? previous=null,previousSource=null;long previousRun=0;float[]? temporalPrior=null,temporalSource=null;long temporalAt=0;
        try{
            while(!ct.IsCancellationRequested){
                var o=Volatile.Read(ref opts);var f=Volatile.Read(ref latest);
                if(o?.Effect==true&&f is null&&phase!="WAIT_FRAME")Phase("WAIT_FRAME","DNET solicitado · esperando JPEG");
                if(o is null||f is null||!o.Effect){if(o?.Effect==false){if(phase!="ORIGINAL")Phase("ORIGINAL","ORIGINAL · sin inferencia");previous=null;temporalPrior=temporalSource=null;lastKey="";failedKey="";}await Task.Delay(20,ct);continue;}
                string key=o.Key;bool changed=key!=lastKey;
                if(failedKey==key){await Task.Delay(100,ct);continue;}
                if(!changed&&(o.Rate==0||f.Sequence==lastSeq||Stopwatch.GetElapsedTime(previousRun).TotalMilliseconds<1000.0/o.Rate)){await Task.Delay(10,ct);continue;}
                try{
                    if(engine is null||sessionKey!=o.SessionKey){
                        engine?.Dispose();engine=null;provider="—";Phase("LOAD_MODEL",o.EngineModel+" "+(o.Width/o.PhaseFactor)+"×"+(o.Height/o.PhaseFactor)+" · fases "+(o.PhaseFactor*o.PhaseFactor)+" · "+(o.Dml?"DirectML":"CPU"));
                        long t=Stopwatch.GetTimestamp();string file=Path.Combine(modelDir,o.EngineModel+".onnx");
                        try{engine=new Engine(file,o.Width/o.EngineFactor,o.Height/o.EngineFactor,o.Dml);}
                        catch(Exception e)when(o.Dml&&o.AutoFallback){Failure("Inicialización DirectML",e);Phase("CPU_FALLBACK","DirectML falló · probando CPU");engine=new Engine(file,o.Width/o.EngineFactor,o.Height/o.EngineFactor,false);}
                        loadMs=Stopwatch.GetElapsedTime(t).TotalMilliseconds;provider=engine.Provider;sessionKey=o.SessionKey;changed=true;Event("Modelo listo · "+provider+" · "+loadMs.ToString("F1")+" ms");
                    }
                    if(changed){previous=null;previousSource=null;temporalPrior=temporalSource=null;lastError=provider=="CPU"&&o.Dml?lastError:"";if(lastError.Length==0)failureDetail="";}
                    if(changed||lastSeq<0)Phase("PREPROCESS","Preparando tensor RGB");
                    previousRun=Stopwatch.GetTimestamp();var begin=previousRun;
                    using var b=Images.Decode(f.Jpeg);var a=Images.ToTensor(b,o.Width,o.Height,o.HighQuality);var original=previous!=null&&previous.Length==a.Length&&o.Feedback>0?(float[])a.Clone():a;Images.Feedback(a,previous,o.Width,o.Height,o.Feedback,o.Zoom);
                    double prep=Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
                    phase="RUN";engineState="Inferencia en "+provider;Interlocked.Exchange(ref stageAt,Stopwatch.GetTimestamp());
                    (float[] pixels,double milliseconds) r;
                    try{r=PhaseScale.Run(a,o.Width,o.Height,o.EngineFactor,p=>engine.Run(p,o.Controls),ct);}
                    catch(Exception e)when(o.AutoFallback&&engine.Provider.StartsWith("DirectML")){Failure("Ejecución DirectML",e);engine.Dispose();engine=null;Phase("CPU_FALLBACK","DirectML falló durante Run · CPU");engine=new Engine(Path.Combine(modelDir,o.EngineModel+".onnx"),o.Width/o.EngineFactor,o.Height/o.EngineFactor,false);provider=engine.Provider;r=PhaseScale.Run(a,o.Width,o.Height,o.EngineFactor,p=>engine.Run(p,o.Controls),ct);}
                    float motion=o.Adaptive&&previousSource!=null?AdaptiveFluid.Difference(previousSource,original):0;
                    previousSource=o.Adaptive?original:null;
                    previous=r.pixels;
                    long detailStart=Stopwatch.GetTimestamp();
                    var output=o.Detail>0?AdaptiveDetail.Apply(original,r.pixels,o.Width,o.Height,o.Detail):r.pixels;
                    double detailMs=o.Detail>0?Stopwatch.GetElapsedTime(detailStart).TotalMilliseconds:0;
                    long temporalStart=Stopwatch.GetTimestamp();
                    if(temporalAt!=0&&Stopwatch.GetElapsedTime(temporalAt,f.ReceivedAt).TotalMilliseconds>1500)temporalPrior=temporalSource=null;
                    double intervalMs=temporalAt==0?0:Stopwatch.GetElapsedTime(temporalAt,f.ReceivedAt).TotalMilliseconds;
                    float effectiveTemporal=AdaptiveTemporal.Strength(o.Temporal,intervalMs,original,temporalSource,o.AdaptiveHistory);
                    var stabilized=RegionalAlignment.Apply(output,temporalPrior,original,temporalSource,o.Width,o.Height,effectiveTemporal,o.AlignMotion,o.Subpixel,o.Regional);
                    output=stabilized.Pixels;temporalPrior=o.Temporal>0?output:null;temporalSource=o.Temporal>0?original:null;temporalAt=f.ReceivedAt;
                    double temporalMs=o.Temporal>0?Stopwatch.GetElapsedTime(temporalStart).TotalMilliseconds:0;
                    double delta=0;float mn=1,mx=0;for(int i=0;i<output.Length;i++){float v=output[i];delta+=Math.Abs(v-original[i]);mn=Math.Min(mn,v);mx=Math.Max(mx,v);}delta=255*delta/r.pixels.Length;
                    if(lastSeq>=0)Interlocked.Add(ref skippedInference,Math.Max(0,f.Sequence-lastSeq-1));
                    long upscaleStart=Stopwatch.GetTimestamp();
                    if(o.Refine>0&&o.OutputWidth>o.Width){
                        var high=Images.ToTensor(b,o.OutputWidth,o.OutputHeight,o.HighQuality);
                        output=GuidedDetail.Apply(output,high,original,o.Width,o.Height,o.OutputWidth,o.OutputHeight,o.Refine);
                    }else output=StructureLock.Resize(output,o.Width,o.Height,o.OutputWidth,o.OutputHeight);
                    double upscaleMs=o.OutputWidth!=o.Width?Stopwatch.GetElapsedTime(upscaleStart).TotalMilliseconds:0;
                    long motifStart=Stopwatch.GetTimestamp();
                    if(o.Motif>0)output=MotifDetail.Apply(output,o.OutputWidth,o.OutputHeight,o.Motif);
                    double motifMs=o.Motif>0?Stopwatch.GetElapsedTime(motifStart).TotalMilliseconds:0;
                    Volatile.Write(ref result,new Result(output,o.OutputWidth,o.OutputHeight,key,r.milliseconds,Stopwatch.GetElapsedTime(begin).TotalMilliseconds,f.Sequence,f.ReceivedAt,Stopwatch.GetTimestamp(),delta,mn,mx,prep,motion,detailMs,upscaleMs,motifMs,stabilized.Motion,stabilized.Weight,temporalMs,stabilized.X,stabilized.Y,effectiveTemporal));
                    if(changed||lastSeq<0)Event("Salida neuronal válida · delta "+delta.ToString("F2")+" /255 · "+r.milliseconds.ToString("F1")+" ms");
                    engineState=provider+" · salida válida";phase="OUTPUT";Interlocked.Exchange(ref stageAt,Stopwatch.GetTimestamp());
                    Interlocked.Increment(ref inferCount);lastSeq=f.Sequence;lastKey=key;failedKey="";
                }catch(Exception e){Failure(phase,e);Phase("ERROR","DNET falló · "+lastError);failedKey=key;engine?.Dispose();engine=null;previous=null;temporalPrior=temporalSource=null;}
                await Task.Yield();
            }
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}finally{engine?.Dispose();}
    }
    void Tick()
    {
        if(closing)return;
        var f=Volatile.Read(ref latest);var o=Volatile.Read(ref opts);var r=Volatile.Read(ref result);
        try{
            if(f!=null&&f.Sequence!=shownFrame){var t=Stopwatch.GetTimestamp();var bitmap=Images.Decode(f.Jpeg);previewW=bitmap.Width;previewH=bitmap.Height;canvas.SetLive(bitmap);if(shownFrame>=0)skippedPreview+=Math.Max(0,f.Sequence-shownFrame-1);decodeMs=Stopwatch.GetElapsedTime(t).TotalMilliseconds;shownFrame=f.Sequence;}
            if(o?.Effect==true&&r!=null&&r.Key==o.Key){
                if(shownResult!=r.FrameId||shownKey!=r.Key){canvas.SetDream(Images.FromTensor(r.Pixels,r.Width,r.Height),r.Motion);shownResult=r.FrameId;shownKey=r.Key;shownResults++;if(shownResults==1)Event("Primera salida neuronal enviada al visor");}
            }else if(canvas.HasDream){canvas.SetDream(null);shownResult=-1;shownKey="";}
        }catch(Exception e){Failure("Presentación",e);}
        if(canvas.Visible&&canvas.NeedsTransitionPaint)canvas.Invalidate();
        if(clock.ElapsedMilliseconds-lastStats>=1000){
            double dt=(clock.ElapsedMilliseconds-lastStats)/1000.0;lastStats=clock.ElapsedMilliseconds;
            long rx=Interlocked.Read(ref rxCount),inf=Interlocked.Read(ref inferCount),paint=canvas.PaintCount;
            rxFps=(rx-lastRx)/dt;infFps=(inf-lastInf)/dt;paintFps=(paint-lastPaint)/dt;lastRx=rx;lastInf=inf;lastPaint=paint;
            long bytes=Interlocked.Read(ref receivedBytes);kbps=(bytes-lastBytes)*8/dt/1000;lastBytes=bytes;
            self.Refresh();var cpu=self.TotalProcessorTime;cpuPct=(cpu-lastCpu).TotalMilliseconds/(dt*1000*Environment.ProcessorCount)*100;lastCpu=cpu;
            stage.Text=phase+"\n"+engineState;stage.ForeColor=phase=="ERROR"?Color.Salmon:Accent;
            status.Text=$"RX {rxFps:F1}  ·  DNET {infFps:F1}  ·  VISOR {paintFps:F1} FPS    |    {streamState}    |    {phase}";
            if(debugVisible){int sel=diagnostics.SelectionStart;diagnostics.Text=DebugText(o,f,r);diagnostics.SelectionStart=Math.Min(sel,diagnostics.TextLength);}
            samples.Add(new{utc=DateTime.UtcNow,sourceWidth=previewW,sourceHeight=previewH,jpegBytes=f?.Jpeg.Length,outputWidth=r?.Width,outputHeight=r?.Height,viewportWidth=canvas.ClientSize.Width,viewportHeight=canvas.ClientSize.Height,hdPresentation=canvas.HdPresentation,rxFps,infFps,paintFps,paintMs=canvas.LastPaintMs,detailMs=r?.DetailMs,upscaleMs=r?.UpscaleMs,motifMs=r?.MotifMs,temporalMs=r?.TemporalMs,effectiveTemporal=r?.EffectiveTemporal,temporalMotion=r?.TemporalMotion,temporalWeight=r?.TemporalWeight,motionX=r?.MotionX,motionY=r?.MotionY,sourceMs=Volatile.Read(ref sourceMs),afx=canvas.Adaptive,motion=canvas.Motion,transition=canvas.NeedsTransitionPaint,decodeMs,kbps,cpuPct,workingSetMiB=self.WorkingSet64/1048576.0,loadMs,phase,provider,shownResults,skippedPreview,skippedInference,runMs=r?.InferenceMs,totalMs=r?.TotalMs,prepMs=r?.PrepMs,delta=r?.Delta,streamState,engineState,lastError,settings=o});
            if(samples.Count>600)samples.RemoveAt(0);
        }
    }
    void ToggleFull()
    {
        if(FullscreenRequested!=null){FullscreenRequested();return;}
        if(!full){oldBounds=Bounds;oldState=WindowState;WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;Bounds=Screen.FromControl(this).Bounds;TopMost=true;bar.Visible=sidebar.Visible=status.Visible=diagnosticPanel.Visible=false;layout.ColumnStyles[1].Width=0;layout.RowStyles[3].Height=0;layout.Padding=new Padding(0);full=true;}
        else{TopMost=false;FormBorderStyle=FormBorderStyle.Sizable;Bounds=oldBounds;WindowState=oldState;bar.Visible=sidebar.Visible=status.Visible=true;layout.ColumnStyles[1].Width=304;layout.Padding=new Padding(10);full=false;diagnosticPanel.Visible=debugVisible;layout.RowStyles[3].Height=debugVisible?240:0;}
        canvas.Focus();
    }
    void ToggleDebug()
    {
        debugVisible=!debugVisible;if(full)ToggleFull();diagnosticPanel.Visible=debugVisible;layout.RowStyles[3].Height=debugVisible?240:0;
        if(debugVisible)diagnostics.Text=DebugText(Volatile.Read(ref opts),Volatile.Read(ref latest),Volatile.Read(ref result));
    }
    string DebugText(Options? o,Frame? f,Result? r)
    {
        var age=f==null?-1:Stopwatch.GetElapsedTime(f.ReceivedAt).TotalMilliseconds;
        var dreamAge=r==null?-1:Stopwatch.GetElapsedTime(r.CompletedAt).TotalMilliseconds;
        var latency=r==null?-1:Stopwatch.GetElapsedTime(r.ReceivedAt,r.CompletedAt).TotalMilliseconds;
        return $"PRISMA DESKTOP06-R25 | {DateTime.Now:HH:mm:ss} | {phase} ({Stopwatch.GetElapsedTime(Interlocked.Read(ref stageAt)).TotalSeconds:F1}s)\r\n"+
          $"SOURCE {resolvedEndpoint} | {previewW}x{previewH} | {streamState} | {kbps:F0} kbps | connections {Interlocked.Read(ref streamConnections)} / retries {Interlocked.Read(ref streamRetries)}\r\n"+
          $"RX {rxFps:F1} fps ({rxCount}) | INFERENCE {infFps:F1} fps ({inferCount}) | PAINT {paintFps:F1} fps | OUT applied {shownResults}\r\n"+
          $"MODEL {o?.Model} | {o?.Width}x{o?.Height} | OUT {o?.OutputWidth}x{o?.OutputHeight} | {provider} | mode {(o?.Effect==true?(o.Adaptive?"AFX":o.OutputWidth>o.Width?"DNET + SCALE LOCK CLÁSICO":o.PhaseFactor>1?"DNET + SCALE LOCK HD":"DNET"):"ORIGINAL")} | controls {string.Join(", ",o?.Controls??Array.Empty<float>())}\r\n"+
          $"SCALE HD shared normalization {o?.SharedPhase??false} · latent coupling {o?.CoupledPhase??false} · factor {o?.PhaseFactor??1} · fases {(o?.PhaseFactor??1)*(o?.PhaseFactor??1)} · retícula por fase {(o?.Width??0)/(o?.PhaseFactor??1)}x{(o?.Height??0)/(o?.PhaseFactor??1)} · salida neuronal {o?.Width}x{o?.Height}\r\n"+
          $"VIEW {canvas.ClientSize.Width}x{canvas.ClientSize.Height} | actual output {r?.Width??0}x{r?.Height??0} | JPEG bytes {f?.Jpeg.Length??0} | HD presentation {(canvas.HdPresentation?"ON":"OFF")} | HD input {(o?.HighQuality==true?"ON":"OFF")}\r\n"+
          $"LOAD {loadMs:F1} ms | JPEG {decodeMs:F1} ms | PREP {r?.PrepMs??0:F1} ms | RUN {r?.InferenceMs??0:F1} ms | TOTAL {r?.TotalMs??0:F1} ms\r\n"+
          $"FRAME AGE {age:F0} ms | DREAM AGE {dreamAge:F0} ms | LOCAL LATENCY {latency:F0} ms | skipped preview {skippedPreview} / inference {skippedInference}\r\n"+
          $"RESULT range [{r?.Min??0:F4}, {r?.Max??0:F4}] | mean RGB delta {r?.Delta??0:F2}/255 | cached result {(canvas.HasDream?"YES":"NO")} | mix {o?.Mix??0:P0}\r\n"+
           $"AFX {(canvas.Adaptive?"ON":"OFF")} | motion {canvas.Motion:F2} | detail {r?.DetailMs??0:F2} ms | upscale {r?.UpscaleMs??0:F2} ms | motif {r?.MotifMs??0:F2} ms | source {Volatile.Read(ref sourceMs):F2} ms | timer {timer.Interval} ms | paint {canvas.LastPaintMs:F2} ms | transition {canvas.NeedsTransitionPaint}\r\n"+
          $"TEMPORAL {o?.Temporal??0:P0} | motion {r?.TemporalMotion??0:F4} | effective weight {r?.TemporalWeight??0:P0} | align {o?.AlignMotion??false} subpixel {o?.Subpixel??false} regional {o?.Regional??false} adaptive {o?.AdaptiveHistory??false} requested/effective {o?.Temporal??0:P0}/{r?.EffectiveTemporal??0:P0} shift {r?.MotionX??0:F1},{r?.MotionY??0:F1} px | {r?.TemporalMs??0:F2} ms\r\n"+
          $"PROCESS CPU {cpuPct:F1}% | RAM {self.WorkingSet64/1048576.0:F0} MiB | GDI+ compositor | GPU duration/utilization not measured\r\n"+
          $"ERROR {lastError}\r\n{failureDetail}\r\n--- EVENTS ---\r\n"+string.Join("\r\n",events.ToArray().Reverse().Take(15));
    }
    void Save()
    {
        using var d=new SaveFileDialog{Filter="JSON|*.json",FileName="PRISMA-DESKTOP06-R25.json"};
        if(d.ShowDialog(this)==DialogResult.OK)try{File.WriteAllText(d.FileName,JsonSerializer.Serialize(new{build="DESKTOP06-R25",rxCount,inferCount,paintCount=canvas.PaintCount,streamState,engineState,lastError,failureDetail,phase,provider,events=events.ToArray(),diagnosticText=DebugText(Volatile.Read(ref opts),Volatile.Read(ref latest),Volatile.Read(ref result)),samples},new JsonSerializerOptions{WriteIndented=true}));}catch(Exception e){lastError=e.Message;}
    }
}
internal sealed class View:Control
{
    Bitmap? live,dream,prior;
    internal Action<Bitmap?>? LiveChanged,DreamChanged;
    readonly AdaptiveFluid fluid=new();
    bool adaptive;
    public bool Adaptive{get=>adaptive;set{if(adaptive==value)return;adaptive=value;prior?.Dispose();prior=null;fluid.Begin(0);}}
    public bool NeedsTransitionPaint=>Adaptive&&prior!=null;
    public float Motion=>fluid.Motion;
    public double LastPaintMs{get;private set;}
    public bool Effect{get;set;}
    public bool HdPresentation{get;set;}=true;
    public float Mix{get;set;}=1;
    public long PaintCount{get;private set;}
    public bool HasDream=>dream!=null;
    public View(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.Black;}
    public void SetLive(Bitmap? b){LiveChanged?.Invoke(b);live?.Dispose();live=b;Invalidate();}
    public void SetDream(Bitmap? b,float motion=0){
        DreamChanged?.Invoke(b);
        prior?.Dispose();prior=null;
        fluid.Begin(b==null?0:motion);
        if(Adaptive&&b!=null&&dream!=null&&fluid.Motion<.65f&&b.Size==dream.Size)prior=dream;
        else dream?.Dispose();
        dream=b;Invalidate();
    }
    public void Clear(){SetLive(null);SetDream(null);}
    protected override void OnPaint(PaintEventArgs e)
    {
        long started=Stopwatch.GetTimestamp();
        try{
        base.OnPaint(e);PaintCount++;if(live==null||Width<1||Height<1)return;
        if(prior!=null&&(!Adaptive||fluid.Progress>=1||Mix<=0)){prior.Dispose();prior=null;}
        float aspect=Effect&&dream!=null?(float)dream.Width/dream.Height:(float)live.Width/live.Height;
        float w=Math.Min(Width,Height*aspect),h=w/aspect;var rect=new RectangleF((Width-w)/2,(Height-h)/2,w,h);
        e.Graphics.InterpolationMode=Effect&&dream!=null&&dream.Width>=320?InterpolationMode.HighQualityBicubic:InterpolationMode.HighQualityBilinear;
        if(HdPresentation){
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode=PixelOffsetMode.Half;
            using var edges=new ImageAttributes();edges.SetWrapMode(WrapMode.TileFlipXY);
            var crop=Images.Crop(live.Size,aspect);
            e.Graphics.DrawImage(live,Rectangle.Round(rect),crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,edges);
        }else e.Graphics.DrawImage(live,rect,Images.Crop(live.Size,aspect),GraphicsUnit.Pixel);
        if(Effect&&dream!=null&&Mix>0){
            float alpha=Adaptive?Mix*(1-.35f*fluid.Motion):Mix;
            if(Adaptive&&prior!=null){
                float t=fluid.Progress;
                if(t>=1){prior.Dispose();prior=null;}
                else{DrawOverlay(prior,AdaptiveFluid.PriorOpacity(alpha,t));alpha=alpha*t;}
            }
            DrawOverlay(dream,alpha);
            void DrawOverlay(Bitmap image,float opacity){
                using var attr=new ImageAttributes();if(HdPresentation)attr.SetWrapMode(WrapMode.TileFlipXY);attr.SetColorMatrix(new ColorMatrix{Matrix33=opacity});
                e.Graphics.DrawImage(image,Rectangle.Round(rect),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
            }
        }
        }finally{LastPaintMs=Stopwatch.GetElapsedTime(started).TotalMilliseconds;}
    }
    protected override void Dispose(bool disposing){if(disposing){LiveChanged?.Invoke(null);DreamChanged?.Invoke(null);LiveChanged=DreamChanged=null;live?.Dispose();dream?.Dispose();prior?.Dispose();}base.Dispose(disposing);}
}

internal static class Endpoint
{
    // A bare single-label machine name uses mDNS. Explicit FQDN, IP and full HTTP
    // stream URLs are preserved. Windows resolves .local; IP remains the fallback.
    public static Uri Parse(string value)
    {
        string s=value.Trim();
        if(s.Length==0)throw new ArgumentException("Ingresá la IP o el nombre que aparece en el appliance.");
        if(s.Contains("://")){
            if(!Uri.TryCreate(s,UriKind.Absolute,out var full)||full.Scheme!="http"||full.UserInfo.Length>0||full.Host.Length==0)throw new ArgumentException("URL HTTP inválida.");
            if(full.AbsolutePath=="/"||full.AbsolutePath==""){
                var b=new UriBuilder(full);if(full.IsDefaultPort)b.Port=81;b.Path="/stream";return b.Uri;
            }
            return full;
        }
        if(IPAddress.TryParse(s,out var ip)){
            if(ip.AddressFamily!=AddressFamily.InterNetwork)throw new ArgumentException("Usá la IPv4 que muestra el appliance.");
            return new UriBuilder("http",s,81,"/stream").Uri;
        }
        if(s.Contains('/')||s.Contains(' ')||s.Contains('@')||s.Contains('?')||s.Contains('#'))throw new ArgumentException("Nombre o IP inválidos.");
        if(!Uri.TryCreate("http://"+s,UriKind.Absolute,out var host)||host.Host.Length==0||host.UserInfo.Length>0)throw new ArgumentException("Nombre o IP inválidos.");
        if(Uri.CheckHostName(host.Host)==UriHostNameType.Unknown)throw new ArgumentException("Hostname inválido.");
        string name=host.Host;if(!name.Contains('.')&&Uri.CheckHostName(name)==UriHostNameType.Dns)name+=".local";
        return new UriBuilder("http",name,host.IsDefaultPort?81:host.Port,"/stream").Uri;
    }
    public static void SelfTest()
    {
        foreach(var (input,expected) in new[]{
            ("192.168.1.72","http://192.168.1.72:81/stream"),
            ("psycho-aabbcc","http://psycho-aabbcc.local:81/stream"),
            ("psycho-aabbcc.local","http://psycho-aabbcc.local:81/stream"),
            ("http://psycho-aabbcc.local","http://psycho-aabbcc.local:81/stream"),
            ("http://192.168.4.1:81/stream","http://192.168.4.1:81/stream")
        })if(Parse(input).AbsoluteUri!=expected)throw new Exception("Endpoint normalization: "+input);
    }
}
internal sealed class BrandMark:Control
{
    public BrandMark(){DoubleBuffered=true;BackColor=Color.FromArgb(24,29,35);}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        // Same geometric eye, proportions and subdued palette as the appliance lid.
        g.ScaleTransform(Width/338f,Height/238f);
        using var dark=new SolidBrush(Color.FromArgb(24,29,35));
        using var hills=new SolidBrush(Color.FromArgb(43,59,61));
        using var halo=new SolidBrush(Color.FromArgb(60,68,71));
        using var white=new SolidBrush(Color.FromArgb(152,169,164));
        using var iris=new SolidBrush(Color.FromArgb(76,120,118));
        using var pupil=new SolidBrush(Color.FromArgb(16,21,25));
        g.FillRectangle(dark,0,0,338,238);
        g.FillPolygon(hills,new PointF[]{new(0,58),new(17,45),new(145,132),new(232,151),new(338,39),new(338,238),new(0,238)});
        g.FillEllipse(halo,97,27,186,187);
        using var eye=new GraphicsPath();eye.AddBezier(60,121,149,42,232,42,320,121);eye.AddBezier(320,121,230,199,149,199,60,121);eye.CloseFigure();g.FillPath(white,eye);
        g.FillEllipse(iris,138,68,104,105);g.FillEllipse(pupil,166,97,48,48);
    }
}
