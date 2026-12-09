using System.Diagnostics;
namespace Prisma.Desktop;

// Per-view temporal policy. No frame allocation, GPU claims or future-frame buffering.
internal sealed class AdaptiveFluid
{
    long start;
    public float Motion {get;private set;}
    public float DurationMs {get;private set;}=120;
    public void Begin(float motion)
    {
        Motion=Math.Clamp(motion,0,1);
        DurationMs=120-90*Motion;
        start=Stopwatch.GetTimestamp();
    }
    public float Progress => Ease((float)Stopwatch.GetElapsedTime(start).TotalMilliseconds/DurationMs);
    internal static float Ease(float t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}
    internal static float Difference(float[] a,float[] b)
    {
        if(a.Length!=b.Length||a.Length==0)return 1;
        double sum=0;int n=0;
        for(int i=0;i<a.Length;i+=17){sum+=Math.Abs(a[i]-b[i]);n++;}
        return Math.Clamp((float)(sum/n)*4,0,1);
    }
    // Source-over weights preserving the total requested overlay opacity.
    internal static float PriorOpacity(float alpha,float t)
    {
        alpha=Math.Clamp(alpha,0,1);t=Math.Clamp(t,0,1);
        float denominator=1-alpha*t;
        return denominator<=0?0:alpha*(1-t)/denominator;
    }
    internal static void SelfTest()
    {
        if(Ease(-1)!=0||Ease(1)!=1||Ease(.5f)!=.5f)throw new Exception("AFX ease");
        if(Difference(new float[64],new float[64])!=0||Difference(new float[64],Enumerable.Repeat(1f,64).ToArray())!=1)throw new Exception("AFX difference");
        foreach(float alpha in new[]{0f,.5f,1f})foreach(float t in new[]{0f,.25f,.5f,1f}){
            float current=alpha*t,prior=PriorOpacity(alpha,t);
            if(Math.Abs(current+(1-current)*prior-alpha)>1e-5f)throw new Exception("AFX opacity conservation");
        }
        var f=new AdaptiveFluid();f.Begin(1);if(f.DurationMs!=30)throw new Exception("AFX cut");
    }
}
