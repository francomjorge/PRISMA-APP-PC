using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;

namespace Prisma.Desktop;

// UI-thread owner of embedded camera sessions. No inference or transport logic here.
internal sealed class WorkspaceForm : Form
{
    readonly TabControl tabs = new(){Dock=DockStyle.Fill};
    readonly FlowLayoutPanel toolbar = new(){Dock=DockStyle.Top,AutoSize=true};
    readonly TextBox name = new(){Width=160,PlaceholderText="Nombre"};
    readonly TextBox endpoint = new(){Width=240,PlaceholderText="IP, hostname o URL"};
    readonly Label status = new(){AutoSize=true};
    readonly Dictionary<TabPage,MainForm> sessions = new();
    readonly Dictionary<TabPage,DeviceEntry> entries = new();
    readonly string store;
    readonly ResourceBus bus=new();
    readonly Dictionary<TabPage,string> resourceIds=new();
    readonly TabPage composition=new("Composición");
    readonly CompositionView compositionView;
    bool shuttingDown,allowClose,full,transition;
    Rectangle oldBounds;
    FormWindowState oldState;
    internal sealed record DeviceEntry(string Name,string Endpoint);
    public WorkspaceForm(string? registryPath=null)
    {
        store=registryPath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PRISMA","devices.json");
        Text="PRISMA · DESKTOP06"; Size=new Size(1280,850); MinimumSize=new Size(850,500); KeyPreview=true;
        BackColor=Color.FromArgb(24,29,35); ForeColor=Color.White;
        var add=new Button{Text="+ Appliance",AutoSize=true};
        var close=new Button{Text="Cerrar pestaña",AutoSize=true};
        toolbar.Controls.AddRange(new Control[]{name,endpoint,add,close,status});
        Controls.Add(tabs); Controls.Add(toolbar);
        composition.BackColor=Color.FromArgb(24,29,35);
        compositionView=new CompositionView(bus);composition.Controls.Add(compositionView);
        tabs.TabPages.Add(composition);
        add.Click+=(_,_)=>{try{AddDevice(name.Text,endpoint.Text);Persist();}catch(Exception e){status.Text=e.Message;}};
        close.Click+=async(_,_)=>{if(tabs.SelectedTab is {} p&&sessions.ContainsKey(p))try{await RemoveDevice(p);Persist();}catch(Exception e){status.Text=e.Message;}};
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.F11&&tabs.SelectedTab!=null){ToggleFull();e.Handled=true;}else if(e.KeyCode==Keys.Escape&&full){ToggleFull();e.Handled=true;}else if(e.KeyCode==Keys.F2&&tabs.SelectedTab is {} p&&sessions.TryGetValue(p,out var session)){session.SessionDebug();e.Handled=true;}};
        FormClosing+=async(_,e)=>{if(allowClose)return;e.Cancel=true;if(shuttingDown||transition)return;shuttingDown=true;Enabled=false;try{Persist();foreach(var session in sessions.Values)await session.StopSession();}finally{allowClose=true;Close();}};
        try{if(File.Exists(store))foreach(var d in JsonSerializer.Deserialize<DeviceEntry[]>(File.ReadAllText(store))??Array.Empty<DeviceEntry>())AddDevice(d.Name,d.Endpoint);}
        catch(Exception e){status.Text="Registro: "+e.Message;}
    }
    internal TabPage AddDevice(string label,string source)
    {
        if(shuttingDown||transition)throw new InvalidOperationException("Sesión ocupada");
        var uri=Endpoint.Parse(source).AbsoluteUri;
        foreach(var pair in entries)if(string.Equals(Endpoint.Parse(pair.Value.Endpoint).AbsoluteUri,uri,StringComparison.OrdinalIgnoreCase)){tabs.SelectedTab=pair.Key;return pair.Key;}
        var entry=new DeviceEntry(string.IsNullOrWhiteSpace(label)?new Uri(uri).Host:label.Trim(),uri);
        var page=new TabPage(entry.Name);
        var session=new MainForm{TopLevel=false,FormBorderStyle=FormBorderStyle.None,Dock=DockStyle.Fill};
        session.ConfigureSource(uri);session.FullscreenRequested+=ToggleFull;
        sessions.Add(page,session);entries.Add(page,entry);
        string id=Guid.NewGuid().ToString("N");resourceIds.Add(page,id);
        bus.Register(id+"/original",entry.Name+" · Original");bus.Register(id+"/processed",entry.Name+" · Procesado");session.AttachResources(bus,id);
        page.Controls.Add(session);tabs.TabPages.Add(page);session.Show();tabs.SelectedTab=page;
        return page;
    }
    internal async Task RemoveDevice(TabPage page)
    {
        if(transition||shuttingDown||!sessions.TryGetValue(page,out var session))return;
        transition=true;toolbar.Enabled=false;
        try{if(full)ToggleFull();await session.StopSession();string id=resourceIds[page];bus.Remove(id+"/original");bus.Remove(id+"/processed");resourceIds.Remove(page);sessions.Remove(page);entries.Remove(page);tabs.TabPages.Remove(page);page.Dispose();}
        finally{transition=false;toolbar.Enabled=true;}
    }
    internal void Persist()
    {
        try{
            var data=entries.Select(p=>p.Value with{Endpoint=Endpoint.Parse(sessions[p.Key].SourceAddress).AbsoluteUri}).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(store)!);
            File.WriteAllText(store+".tmp",JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(store+".tmp",store,true);
        }catch(Exception e){status.Text="No se guardó registro: "+e.Message;}
    }
    void ToggleFull()
    {
        if(!full){oldBounds=Bounds;oldState=WindowState;WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;Bounds=Screen.FromControl(this).Bounds;toolbar.Visible=false;tabs.Appearance=TabAppearance.FlatButtons;tabs.ItemSize=new Size(0,1);tabs.SizeMode=TabSizeMode.Fixed;full=true;}
        else{FormBorderStyle=FormBorderStyle.Sizable;Bounds=oldBounds;WindowState=oldState;toolbar.Visible=true;tabs.Appearance=TabAppearance.Normal;tabs.SizeMode=TabSizeMode.Normal;tabs.ItemSize=Size.Empty;full=false;}
    }
    internal async Task<object> ProbeWorkspace()
    {
        var a=AddDevice("A","127.0.0.1");var b=AddDevice("B","127.0.0.2");
        if(a==b||sessions[a]==sessions[b]||AddDevice("duplicate","127.0.0.1")!=a)throw new Exception("Tab identity failure");
        if(sessions[a].SourceAddress==sessions[b].SourceAddress)throw new Exception("Source isolation failure");
        if(bus.Sources().Length!=4)throw new Exception("Resource registration");
        compositionView.AddLayer(resourceIds[a]+"/original","A");compositionView.AddLayer(resourceIds[b]+"/processed","B");
        Persist();if(!File.Exists(store))throw new Exception("Registry missing");
        await RemoveDevice(a);if(!sessions.ContainsKey(b)||sessions.Count!=1||bus.Sources().Length!=2)throw new Exception("Close isolation failure");
        Persist();return new{pass=true,remaining=sessions.Count};
    }
}
