namespace Prisma.Desktop;
internal static class PhaseScale
{
    // Target motif reference is 256px. Choose an exact integer lattice with
    // valid DNW dimensions; every output pixel has its own neural prediction.
    public static int Factor(string model,int w,int h,bool locked){
        if(!locked||(model!="eyeballs"&&model!="four"&&model!="pandas"))return 1;
        int best=1,dist=Math.Abs(w-256);
        for(int f=2;f<=4;f++){
            if(w%(8*f)!=0||h%(8*f)!=0||w/f<32||h/f<24)continue;
            int d=Math.Abs(w/f-256);if(d<dist){best=f;dist=d;}
        }
        return best;
    }
    public static (float[] pixels,double milliseconds) Run(float[] input,int w,int h,int factor,Func<float[],(float[] pixels,double milliseconds)> infer,CancellationToken ct=default){
        if(factor==1)return infer(input);
        if(factor<1||w%factor!=0||h%factor!=0||input.Length!=3*w*h)throw new ArgumentException("Phase scale dimensions");
        int sw=w/factor,sh=h/factor,n=w*h,sn=sw*sh;
        var result=new float[input.Length];var phase=new float[3*sn];double ms=0;
        // All phases sample the SAME captured frame, not consecutive frames.
        // Keep output at full native grid for temporal processing and feedback.
        for(int py=0;py<factor;py++)for(int px=0;px<factor;px++){
            ct.ThrowIfCancellationRequested();
            for(int c=0;c<3;c++)for(int y=0;y<sh;y++)for(int x=0;x<sw;x++)
                phase[c*sn+y*sw+x]=input[c*n+(y*factor+py)*w+x*factor+px];
            var p=infer(phase);ms+=p.milliseconds;
            if(p.pixels.Length!=phase.Length||p.pixels.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("Phase output invalid");
            for(int c=0;c<3;c++)for(int y=0;y<sh;y++)for(int x=0;x<sw;x++)
                result[c*n+(y*factor+py)*w+x*factor+px]=p.pixels[c*sn+y*sw+x];
        }
        return(result,ms);
    }
    public static void SelfTest(){
        if(Factor("eyeballs",512,384,true)!=2||Factor("eyeballs",768,576,true)!=3||Factor("eyeballs",1024,768,true)!=4||Factor("candy",512,384,true)!=1||Factor("eyeballs",512,384,false)!=1)throw new Exception("Scale HD factor");
        foreach(int factor in new[]{2,3,4}){
            int w=32*factor,h=24*factor;var x=new float[3*w*h];var rng=new Random(22);for(int i=0;i<x.Length;i++)x[i]=(float)rng.NextDouble();
            int calls=0;
            var r=Run(x,w,h,factor,p=>{calls++;return(p.Select(v=>v*.7f+.1f).ToArray(),1);});
            if(calls!=factor*factor||r.milliseconds!=calls||!r.pixels.SequenceEqual(x.Select(v=>v*.7f+.1f)))throw new Exception("Scale HD lattice coverage");
        }
        var a=new float[3*32*24];if(!ReferenceEquals(Run(a,32,24,1,p=>(p,0)).pixels,a))throw new Exception("Scale HD bypass");
    }
}
