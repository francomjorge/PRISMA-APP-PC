using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace Prisma.Desktop;
internal enum LayerBlend { Normal, Add, Screen, Multiply, Difference }
internal static class CompositionBlend
{
    internal static byte Channel(byte dst,byte src,LayerBlend mode,float alpha){
        float v=mode switch {
            LayerBlend.Add=>Math.Min(255,dst+src),
            LayerBlend.Screen=>255-(255-dst)*(255-src)/255f,
            LayerBlend.Multiply=>dst*src/255f,
            LayerBlend.Difference=>Math.Abs(dst-src),
            _=>src
        };
        return (byte)Math.Clamp((int)MathF.Round(dst+(v-dst)*alpha),0,255);
    }
    // Both surfaces are owned by the caller. Destination is opaque.
    internal static void Blend(Bitmap destination,Bitmap source,LayerBlend mode,float opacity){
        if(destination.Size!=source.Size)throw new ArgumentException("Layer dimensions");
        int w=source.Width,h=source.Height;var rect=new Rectangle(0,0,w,h);
        var d=destination.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try{
            var s=source.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                var dr=new byte[w*4];var sr=new byte[w*4];
                for(int y=0;y<h;y++){
                    IntPtr dp=IntPtr.Add(d.Scan0,y*d.Stride),sp=IntPtr.Add(s.Scan0,y*s.Stride);
                    Marshal.Copy(dp,dr,0,dr.Length);Marshal.Copy(sp,sr,0,sr.Length);
                    for(int i=0;i<dr.Length;i+=4){
                        float a=Math.Clamp(opacity,0,1)*sr[i+3]/255f;
                        if(a<=0)continue;
                        for(int c=0;c<3;c++)dr[i+c]=Channel(dr[i+c],sr[i+c],mode,a);
                        dr[i+3]=255;
                    }
                    Marshal.Copy(dr,0,dp,dr.Length);
                }
            }finally{source.UnlockBits(s);}
        }finally{destination.UnlockBits(d);}
    }
    internal static void SelfTest(){
        if(Channel(100,80,LayerBlend.Add,1)!=180||Channel(100,80,LayerBlend.Screen,1)!=149||Channel(100,80,LayerBlend.Multiply,1)!=31||Channel(100,80,LayerBlend.Difference,1)!=20||Channel(100,80,LayerBlend.Add,.5f)!=140)throw new Exception("Blend channel arithmetic");
        using var d=new Bitmap(4,4,PixelFormat.Format32bppArgb);
        using var s=new Bitmap(4,4,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(d))g.Clear(Color.FromArgb(255,100,100,100));
        s.SetPixel(1,1,Color.FromArgb(128,80,80,80));
        Blend(d,s,LayerBlend.Add,1);
        if(d.GetPixel(1,1).R!=140||d.GetPixel(0,0).R!=100)throw new Exception("Blend alpha");
    }
}
