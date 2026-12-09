namespace Prisma.Effects;
public static class MotifDetail
{
    // Non-iterative, luminance-only, local range-limited sharpening of generated motifs.
    public static float[] Apply(float[] src,int w,int h,float strength)
    {
        if(strength<=0||w<3||h<3)return src;
        strength=Math.Clamp(strength,0,1);
        int n=w*h;var dst=(float[])src.Clone();
        float Y(int p)=>.299f*src[p]+.587f*src[n+p]+.114f*src[2*n+p];
        for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++){
            int p=y*w+x;float v=Y(p),a=Y(p-1),b=Y(p+1),c=Y(p-w),d=Y(p+w);
            float lo=Math.Min(v,Math.Min(Math.Min(a,b),Math.Min(c,d))),hi=Math.Max(v,Math.Max(Math.Max(a,b),Math.Max(c,d)));
            float contrast=hi-lo;
            float delta=Math.Clamp((v-(a+b+c+d)*.25f)*strength,-.04f,.04f)*Math.Clamp(contrast*8,0,1);
            delta=Math.Clamp(delta,lo-v,hi-v);
            for(int k=0;k<3;k++){int i=k*n+p;dst[i]=Math.Clamp(src[i]+delta,0,1);}
        }
        return dst;
    }
    public static void SelfTest(){
        var flat=Enumerable.Repeat(.5f,75).ToArray();
        if(!ReferenceEquals(flat,Apply(flat,5,5,0)))throw new Exception("Motif bypass");
        if(!flat.SequenceEqual(Apply(flat,5,5,1)))throw new Exception("Motif flat");
        var a=new float[75];for(int c=0;c<3;c++)for(int y=0;y<5;y++)for(int x=0;x<5;x++)a[c*25+y*5+x]=x==0?.1f:x==1?.2f:x==2?.3f:x==3?.8f:.9f;
        var b=Apply(a,5,5,1);
        if(b[12]>=a[12]||b.Zip(a,(v,o)=>Math.Abs(v-o)).Any(v=>v>.040001f))throw new Exception("Motif edge bound");
        if(b.Any(v=>v<.09999f||v>.90001f))throw new Exception("Motif range");
    }
}
