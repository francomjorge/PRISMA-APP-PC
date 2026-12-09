namespace Prisma.Effects;

// CHW RGB in [0,1]. Worker-owned buffers only; output does not alias input.
// Local luminance residual adds source structure without copying source chroma.
public static class AdaptiveDetail
{
    public static float[] Apply(float[] source,float[] styled,int w,int h,float amount)
    {
        int n=checked(w*h);
        if(w<1||h<1||source.Length!=3*n||styled.Length!=3*n)throw new ArgumentException("Invalid CHW shape");
        amount=Math.Clamp(amount,0,1);
        if(amount==0)return styled;
        var output=new float[styled.Length];
        float L(int p)=>.2126f*source[p]+.7152f*source[p+n]+.0722f*source[p+2*n];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int p=y*w+x;
            float c=L(p),l=L(y*w+Math.Max(0,x-1)),r=L(y*w+Math.Min(w-1,x+1)),u=L(Math.Max(0,y-1)*w+x),d=L(Math.Min(h-1,y+1)*w+x);
            float residual=c-(l+r+u+d)*.25f;
            float edge=Math.Clamp((Math.Abs(r-l)+Math.Abs(d-u))*2,0,1);
            // Suppress tiny JPEG/noise fluctuations and limit halos on strong edges.
            float magnitude=Math.Max(0,Math.Abs(residual)-.012f);
            float correction=MathF.CopySign(Math.Min(.18f,magnitude)*amount*(1-.45f*edge),residual);
            for(int channel=0;channel<3;channel++){
                int i=p+channel*n;
                output[i]=Math.Clamp(styled[i]+correction,0,1);
            }
        }
        return output;
    }
    public static void SelfTest()
    {
        const int w=8,h=8,n=w*h;
        var flat=Enumerable.Repeat(.5f,n*3).ToArray();
        var source=(float[])flat.Clone();
        for(int ch=0;ch<3;ch++)source[ch*n+3*w+3]=1;
        if(!ReferenceEquals(Apply(source,flat,w,h,0),flat))throw new Exception("Detail bypass");
        if(!Apply(flat,flat,w,h,1).SequenceEqual(flat))throw new Exception("Flat preservation");
        var output=Apply(source,flat,w,h,1);
        if(output[3*w+3]<=.5f||output[3*w+2]>=.5f||output.Any(x=>!float.IsFinite(x)||x<0||x>1)||flat.Any(x=>x!=.5f))throw new Exception("Detail residual/range/ownership");
    }
}
