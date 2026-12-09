using System.Drawing;
namespace Prisma.Desktop;

// Transitional CPU resource bus. All calls on creating UI thread. Bitmaps are borrowed,
// never owned or disposed by the bus. Providers must clear references before disposal.
// Consumers may draw synchronously only, never cache a bitmap or use it on another thread.
internal sealed class ResourceBus
{
    internal sealed record Source(string Id,string Label);
    sealed class Slot(string label){public string Label=label;public Bitmap? Bitmap;}
    readonly Dictionary<string,Slot> slots=new();
    readonly int owner=Environment.CurrentManagedThreadId;
    public long Revision{get;private set;}
    void Check(){if(Environment.CurrentManagedThreadId!=owner)throw new InvalidOperationException("ResourceBus UI thread required");}
    public void Register(string id,string label){Check();slots.Add(id,new Slot(label));Revision++;}
    public void Publish(string id,Bitmap? bitmap)
    {
        Check();if(!slots.TryGetValue(id,out var slot))return;
        if(ReferenceEquals(slot.Bitmap,bitmap))return;
        slot.Bitmap=bitmap;Revision++;
    }
    public void Remove(string id){Check();if(slots.Remove(id))Revision++;}
    public Source[] Sources(){Check();return slots.Select(p=>new Source(p.Key,p.Value.Label)).ToArray();}
    public bool Draw(string id,Graphics g,RectangleF target,float alpha)
    {
        Check();if(!slots.TryGetValue(id,out var slot)||slot.Bitmap is not {} b)return false;
        if(alpha<=0)return true;
        float scale=Math.Min(target.Width/b.Width,target.Height/b.Height);
        var rect=new RectangleF(target.X+(target.Width-b.Width*scale)/2,target.Y+(target.Height-b.Height*scale)/2,b.Width*scale,b.Height*scale);
        if(alpha>=.999f)g.DrawImage(b,rect);
        else{
            using var attr=new System.Drawing.Imaging.ImageAttributes();
            attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix{Matrix33=Math.Clamp(alpha,0,1)});
            g.DrawImage(b,Rectangle.Round(rect),0,0,b.Width,b.Height,GraphicsUnit.Pixel,attr);
        }
        return true;
    }
    public static void SelfTest()
    {
        var bus=new ResourceBus();bus.Register("a","A");bus.Register("b","B");
        using var src=new Bitmap(8,8);using(var g=Graphics.FromImage(src))g.Clear(Color.Red);
        using var dest=new Bitmap(8,8);using var dg=Graphics.FromImage(dest);
        long rev=bus.Revision;bus.Publish("a",src);if(bus.Revision!=rev+1)throw new Exception("Publish revision");
        bus.Publish("a",src);if(bus.Revision!=rev+1)throw new Exception("Duplicate publication");
        if(!bus.Draw("a",dg,new RectangleF(0,0,8,8),1)||bus.Draw("b",dg,new RectangleF(0,0,8,8),1)||dest.GetPixel(4,4).R<250)throw new Exception("Resource isolation");
        bus.Publish("a",null);if(bus.Draw("a",dg,new RectangleF(0,0,8,8),1))throw new Exception("Offline source");
        bus.Remove("a");if(bus.Sources().Length!=1)throw new Exception("Removal");
    }
}
