namespace Prisma.Desktop;
internal static class TemporalStability
{
    // Blend only the displayed neural tensor; never feed stabilized output back into inference.
    public static (float[] Pixels,float Motion,float Weight) Apply(float[] current,float[]? prior,float[] source,float[]? priorSource,float strength)
    {
        if(strength<=0||prior==null||priorSource==null||prior.Length!=current.Length||priorSource.Length!=source.Length||source.Length!=current.Length)
            return (current,0,0);
        double sum=0;
        for(int i=0;i<source.Length;i++)sum+=Math.Abs(source[i]-priorSource[i]);
        float motion=(float)(sum/source.Length);
        float weight=Math.Clamp(strength,0,.75f)*Math.Clamp(1-motion/.12f,0,1);
        if(weight<=0)return (current,motion,0);
        var output=new float[current.Length];
        for(int i=0;i<output.Length;i++)output[i]=current[i]+(prior[i]-current[i])*weight;
        return (output,motion,weight);
    }
    public static void SelfTest()
    {
        float[] a={.2f,.4f,.6f},b={.6f,.8f,1f},s={.1f,.2f,.3f},cut={.9f,.9f,.9f};
        if(!ReferenceEquals(Apply(a,b,s,s,0).Pixels,a))throw new Exception("Temporal bypass");
        var stable=Apply(a,b,s,s,.5f);
        if(Math.Abs(stable.Pixels[0]-.4f)>1e-6||stable.Weight!=.5f||stable.Motion!=0)throw new Exception("Temporal static");
        var moved=Apply(a,b,s,cut,.5f);
        if(!ReferenceEquals(moved.Pixels,a)||moved.Weight!=0)throw new Exception("Temporal cut");
        var slight=Apply(a,b,s,new float[]{.16f,.26f,.36f},.5f);
        if(Math.Abs(slight.Weight-.25f)>1e-5||slight.Pixels.Any(v=>!float.IsFinite(v)||v<0||v>1))throw new Exception("Temporal motion gate");
        if(!ReferenceEquals(Apply(a,new float[1],s,s,.5f).Pixels,a)||!ReferenceEquals(Apply(a,null,s,null,.5f).Pixels,a))throw new Exception("Temporal reset");
        if(a[0]!=.2f||b[0]!=.6f)throw new Exception("Temporal mutation");
    }
}
