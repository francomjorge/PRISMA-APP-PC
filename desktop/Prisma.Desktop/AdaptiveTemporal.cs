namespace Prisma.Desktop;
internal static class AdaptiveTemporal
{
    // Keep the user's blend as the reference at 100ms between inferred frames.
    // Longer intervals reduce stale history instead of stretching it indefinitely.
    public static float Strength(float requested,double elapsedMs,float[] current,float[]? previous,bool enabled){
        if(!enabled)return requested;
        if(requested<=0||previous==null||previous.Length!=current.Length||!double.IsFinite(elapsedMs)||elapsedMs<=0||elapsedMs>1500)return 0;
        if(current.Length==0)return 0;
        // Sample the full tensor at deterministic stride for a cheap scene-change gate.
        double sum=0;int count=0;int stride=Math.Max(1,current.Length/4096);
        for(int i=0;i<current.Length;i+=stride){sum+=Math.Abs(current[i]-previous[i]);count++;}
        float difference=(float)(sum/count);
        float sceneGate=Math.Clamp((.40f-difference)/.18f,0,1);
        // No extra history beyond requested strength for high-cadence input.
        float decay=(float)Math.Pow(.5,Math.Max(0,elapsedMs-100)/250);
        return Math.Clamp(requested,0,.75f)*decay*sceneGate;
    }
    public static void SelfTest(){
        var a=new float[3072];var b=new float[3072];Array.Fill(b,1f);
        if(Strength(.35f,100,a,a,true)!=.35f)throw new Exception("Adaptive stable cadence");
        if(Math.Abs(Strength(.35f,350,a,a,true)-.175f)>1e-6f)throw new Exception("Adaptive half-life");
        if(Strength(.35f,100,a,b,true)!=0||Strength(.35f,2000,a,a,true)!=0||Strength(.35f,100,a,null,true)!=0)throw new Exception("Adaptive history rejection");
        if(Strength(.35f,2000,a,b,false)!=.35f)throw new Exception("Adaptive legacy");
        if(Strength(.35f,20,a,a,true)>.35f)throw new Exception("Adaptive cap");
    }
}
