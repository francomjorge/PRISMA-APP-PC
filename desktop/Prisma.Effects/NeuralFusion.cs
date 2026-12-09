namespace Prisma.Effects;
public static class NeuralFusion
{
    // Extract high-frequency luminance from a second neural result. Gate by existing
    // structural edges; never replace the base composition or introduce chroma.
    public static float[] Apply(float[] basis,float[] high,int w,int h,float strength)
    {
        if(strength<=0)return basis;
        int n=w*h;
        if(basis.Length!=3*n||high.Length!=3*n||w<3||h<3)throw new ArgumentException("Fusion shape");
        var dst=(float[])basis.Clone();
        float Y(float[] a,int p)=>.299f*a[p]+.587f*a[n+p]+.114f*a[2*n+p];
        for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++){
            int p=y*w+x;
            float v=Y(basis,p), l=Y(basis,p-1),r=Y(basis,p+1),u=Y(basis,p-w),d=Y(basis,p+w);
            float edge=Math.Max(Math.Abs(r-l),Math.Abs(d-u));
            float hv=Y(high,p),hl=Y(high,p-1),hr=Y(high,p+1),hu=Y(high,p-w),hd=Y(high,p+w);
            float alignment=(r-l)*(hr-hl)+(d-u)*(hd-hu);
            if(alignment<=0)continue;
            float residual=hv-(hl+hr+hu+hd)*.25f;
            float gain=Math.Clamp(strength,0,1)*Math.Clamp(edge*5,0,1);
            float delta=Math.Clamp(residual,-.04f,.04f)*gain;
            float lo=Math.Min(v,Math.Min(Math.Min(l,r),Math.Min(u,d))),hi=Math.Max(v,Math.Max(Math.Max(l,r),Math.Max(u,d)));
            delta=Math.Clamp(delta,lo-v,hi-v);
            for(int c=0;c<3;c++){int i=c*n+p;dst[i]=Math.Clamp(basis[i]+delta,0,1);}
        }
        return dst;
    }
    public static void SelfTest(){
        var flat=Enumerable.Repeat(.5f,75).ToArray();
        var high=Enumerable.Range(0,75).Select(i=>i%2==0?0f:1f).ToArray();
        if(!ReferenceEquals(flat,Apply(flat,high,5,5,0)))throw new Exception("Fusion bypass");
        if(!flat.SequenceEqual(Apply(flat,high,5,5,1)))throw new Exception("Fusion flat preservation");
        var edge=new float[75];for(int c=0;c<3;c++)for(int y=0;y<5;y++)for(int x=0;x<5;x++)edge[c*25+y*5+x]=x==2?.3f:x<2?.2f:.8f;
        var result=Apply(edge,edge,5,5,1);
        if(result[12]>=edge[12]||result.Zip(edge,(a,b)=>Math.Abs(a-b)).Any(v=>v>.040001f))throw new Exception("Fusion residual");
    }
}
