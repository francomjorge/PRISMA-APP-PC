namespace Prisma.Effects;
public static class GuidedDetail
{
    // All inputs are planar RGB in [0,1], matching the same captured frame.
    // Add only a bounded luminance residual, not new neural motifs or source colors.
    public static float[] Apply(float[] styled,float[] sourceHigh,float[] sourceLow,int w,int h,int ow,int oh,float strength)
    {
        var output=StructureLock.Resize(styled,w,h,ow,oh);
        if(strength<=0||(w==ow&&h==oh))return output;
        // Keep RGB arithmetic order unchanged for the residual itself; avoid redundant modulo in traversal.
        var low=StructureLock.Resize(sourceLow,w,h,ow,oh);
        int n=ow*oh;
        strength=Math.Clamp(strength,0,1);
        for(int row=0;row<oh;row++)for(int x=0;x<ow;x++){
            int i=row*ow+x;
            float residual=.299f*(sourceHigh[i]-low[i])+.587f*(sourceHigh[n+i]-low[n+i])+.114f*(sourceHigh[2*n+i]-low[2*n+i]);
            float y=.299f*output[i]+.587f*output[n+i]+.114f*output[2*n+i];
            int j=x+1<ow?i+1:i,k=row+1<oh?i+ow:i;
            float edge=Math.Max(Math.Abs(output[i]-output[j]),Math.Abs(output[i]-output[k]));
            float gain=strength*(.25f+.75f*Math.Clamp(edge*8,0,1))*Math.Clamp(Math.Min(y,1-y)*8,0,1);
            float d=Math.Clamp(residual,-.075f,.075f)*gain;
            for(int c=0;c<3;c++){int p=c*n+i;output[p]=Math.Clamp(output[p]+d,0,1);}
        }
        return output;
    }
    public static void SelfTest()
    {
        var a=Enumerable.Repeat(.5f,12).ToArray();
        var b=Enumerable.Repeat(.5f,48).ToArray();
        var flat=Apply(a,b,a,2,2,4,4,1);
        if(flat.Any(v=>Math.Abs(v-.5f)>1e-6f))throw new Exception("Guided detail flat");
        b[0]=b[16]=b[32]=1;
        var refined=Apply(a,b,a,2,2,4,4,1);
        if(refined[0]<=.5f||refined.Any(v=>v<.425f||v>.575f))throw new Exception("Guided detail bound");
        var bypass=Apply(a,b,a,2,2,4,4,0);
        if(bypass.Any(v=>Math.Abs(v-.5f)>1e-6f))throw new Exception("Guided detail bypass");
        if(!ReferenceEquals(a,Apply(a,a,a,2,2,2,2,1)))throw new Exception("Guided detail native bypass");
    }
}
