namespace Prisma.Effects;
public static class StructureLock
{
    // Planar RGB, pixel-centred bilinear reconstruction. No extra neural motifs.
    public static float[] Resize(float[] input,int w,int h,int ow,int oh)
    {
        if(w==ow&&h==oh)return input;
        var result=new float[ow*oh*3];
        var x0s=new int[ow];var x1s=new int[ow];var fractions=new float[ow];
        for(int x=0;x<ow;x++){
            float sx=Math.Clamp((x+.5f)*w/ow-.5f,0,w-1);
            x0s[x]=(int)sx;x1s[x]=Math.Min(x0s[x]+1,w-1);fractions[x]=sx-x0s[x];
        }
        for(int y=0;y<oh;y++){
            float sy=Math.Clamp((y+.5f)*h/oh-.5f,0,h-1);
            int y0=(int)sy,y1=Math.Min(y0+1,h-1);float fy=sy-y0;
            for(int x=0;x<ow;x++){
                int x0=x0s[x],x1=x1s[x];float fx=fractions[x];
                for(int c=0;c<3;c++){
                    int p=c*w*h;
                    float a=input[p+y0*w+x0]*(1-fx)+input[p+y0*w+x1]*fx;
                    float b=input[p+y1*w+x0]*(1-fx)+input[p+y1*w+x1]*fx;
                    result[c*ow*oh+y*ow+x]=a*(1-fy)+b*fy;
                }
            }
        }
        return result;
    }
    public static void SelfTest(){
        var a=new float[3*2*2];Array.Fill(a,.4f);
        var b=Resize(a,2,2,4,4);
        if(b.Length!=48||b.Any(v=>Math.Abs(v-.4f)>1e-6f))throw new Exception("Scale lock constant");
        if(!ReferenceEquals(a,Resize(a,2,2,2,2)))throw new Exception("Scale lock bypass");
        var edge=new float[]{0,1,0,1,0,1,0,1,0,1,0,1};
        var e=Resize(edge,2,2,8,8);
        for(int x=1;x<8;x++)if(e[x]<e[x-1])throw new Exception("Scale lock edge monotonicity");
    }
}
