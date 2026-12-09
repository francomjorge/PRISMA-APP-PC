using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace Prisma.Effects;

// One instance per capture worker. Precomputed spatial fields; no per-pixel trig at runtime.
// CPU reference source, intentionally goes through existing JPEG path for comparable testing.
public sealed class ProceduralSource
{
    readonly int w,h;
    readonly float[] a,b,c,d;
    readonly byte[] row;
    public ProceduralSource(int width=320,int height=240)
    {
        if(width<1||height<1||width>1920||height>1080)throw new ArgumentOutOfRangeException();
        w=width;h=height;int n=w*h;a=new float[n];b=new float[n];c=new float[n];d=new float[n];row=new byte[w*3];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            float u=(2f*x-w)/h,v=(2f*y-h)/h;
            float radius=MathF.Sqrt(u*u+v*v),angle=MathF.Atan2(v,u);
            float p=16*radius+5*MathF.Sin(angle*5+radius*3),q=9*u+8*MathF.Sin(v*5)+3*MathF.Cos(angle*3);
            int i=y*w+x;a[i]=MathF.Sin(p);b[i]=MathF.Cos(p);c[i]=MathF.Sin(q);d[i]=MathF.Cos(q);
        }
    }
    public byte[] Frame(double seconds)
    {
        float t=(float)(seconds%10000),s=MathF.Sin(t*1.7f),k=MathF.Cos(t*1.7f),u=MathF.Sin(t*.81f),v=MathF.Cos(t*.81f);
        using var bitmap=new Bitmap(w,h,PixelFormat.Format24bppRgb);
        var bits=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
        try{
            for(int y=0;y<h;y++){
                for(int x=0;x<w;x++){
                    int i=y*w+x,j=x*3;
                    float p=a[i]*k+b[i]*s,q=c[i]*v+d[i]*u;
                    float ridge=1-Math.Abs(p*q);ridge*=ridge;ridge*=ridge;
                    row[j]=Byte(.15f+.47f*ridge+.18f*q);
                    row[j+1]=Byte(.2f+.45f*ridge+.25f*p);
                    row[j+2]=Byte(.18f+.42f*ridge+.24f*p*q);
                }
                Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);
            }
        }finally{bitmap.UnlockBits(bits);}
        using var ms=new MemoryStream();bitmap.Save(ms,ImageFormat.Jpeg);return ms.ToArray();
    }
    static byte Byte(float x)=>(byte)(255*Math.Clamp(x,0,1));
    public static void SelfTest()
    {
        var s=new ProceduralSource(64,48);var a=s.Frame(0);var b=s.Frame(.5);
        if(a.SequenceEqual(b)||!a.SequenceEqual(s.Frame(0)))throw new Exception("Synthetic source temporal/deterministic test");
        using var image=Images.Decode(a);if(image.Width!=64||image.Height!=48)throw new Exception("Synthetic size");
    }
}
