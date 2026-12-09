namespace Prisma.Desktop;
internal static class MotionAlignment
{
    // Current (x,y) corresponds to prior (x+dx,y+dy). Fixed common interior
    // avoids rewarding candidates that discard difficult borders.
    public static (int X,int Y,float Error) Estimate(float[] current,float[] prior,int w,int h)
    {
        int radius=Math.Min(8,Math.Min(w,h)/4),step=Math.Max(2,Math.Min(w,h)/48);
        if(radius<1||current.Length!=3*w*h||prior.Length!=current.Length)return (0,0,1);
        int plane=w*h;
        float Score(int dx,int dy){
            double sum=0;int count=0;
            for(int y=radius;y<h-radius;y+=step)for(int x=radius;x<w-radius;x+=step){
                int a=y*w+x,b=(y+dy)*w+x+dx;
                for(int c=0;c<3;c++)sum+=Math.Abs(current[c*plane+a]-prior[c*plane+b]);
                count+=3;
            }
            return count>0?(float)(sum/count):1;
        }
        float zero=Score(0,0),best=zero;int bx=0,by=0;
        for(int dy=-radius;dy<=radius;dy+=2)for(int dx=-radius;dx<=radius;dx+=2){
            float e=Score(dx,dy);if(e<best){best=e;bx=dx;by=dy;}
        }
        int cx=bx,cy=by;
        for(int dy=Math.Max(-radius,cy-1);dy<=Math.Min(radius,cy+1);dy++)
        for(int dx=Math.Max(-radius,cx-1);dx<=Math.Min(radius,cx+1);dx++){
            float e=Score(dx,dy);if(e<best){best=e;bx=dx;by=dy;}
        }
        return zero-best>=.005f&&best<zero*.8f?(bx,by,best):(0,0,zero);
    }
    public static (float[] Pixels,float Motion,float Weight,int X,int Y) Apply(float[] current,float[]? prior,float[] source,float[]? priorSource,int w,int h,float strength,bool align)
    {
        if(!align||strength<=0||prior==null||priorSource==null||prior.Length!=current.Length||source.Length!=current.Length||priorSource.Length!=source.Length||current.Length!=3*w*h){
            var old=TemporalStability.Apply(current,prior,source,priorSource,strength);return (old.Pixels,old.Motion,old.Weight,0,0);
        }
        var m=Estimate(source,priorSource,w,h);
        // Even without accepted translation, reject local changes instead of blending globally.
        // Sparse search scores are suitable for choosing a shift, not for
        // measuring scene-wide motion: a single changed sampled pixel can
        // disproportionately suppress history in otherwise static regions.
        int plane=w*h;double total=0;int count=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int px=x+m.X,py=y+m.Y;if(px<0||px>=w||py<0||py>=h)continue;
            int a=y*w+x,b=py*w+px;
            for(int c=0;c<3;c++)total+=Math.Abs(source[c*plane+a]-priorSource[c*plane+b]);
            count+=3;
        }
        float motion=count>0?(float)(total/count):1;
        float weight=Math.Clamp(strength,0,.75f)*Math.Clamp(1-motion/.12f,0,1);
        if(weight<=0)return (current,motion,0,m.X,m.Y);
        var output=(float[])current.Clone();
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int px=x+m.X,py=y+m.Y;if(px<0||px>=w||py<0||py>=h)continue;
            int a=y*w+x,b=py*w+px;
            float residual=0;for(int c=0;c<3;c++)residual+=Math.Abs(source[c*plane+a]-priorSource[c*plane+b])/3;
            float local=weight*Math.Clamp(1-residual/.15f,0,1);
            // Reject a one-pixel neighborhood around changed regions to reduce edge ghosts.
            for(int yy=Math.Max(0,y-1);yy<=Math.Min(h-1,y+1)&&local>0;yy++)
            for(int xx=Math.Max(0,x-1);xx<=Math.Min(w-1,x+1)&&local>0;xx++){
                int qx=xx+m.X,qy=yy+m.Y;if(qx<0||qx>=w||qy<0||qy>=h)continue;
                int aa=yy*w+xx,bb=qy*w+qx;float rr=0;
                for(int c=0;c<3;c++)rr+=Math.Abs(source[c*plane+aa]-priorSource[c*plane+bb])/3;
                local=Math.Min(local,weight*Math.Clamp(1-rr/.15f,0,1));
            }
            for(int c=0;c<3;c++){int i=c*plane+a;output[i]=current[i]+(prior[c*plane+b]-current[i])*local;}
        }
        return (output,motion,weight,m.X,m.Y);
    }
    public static void SelfTest(){
        const int w=32,h=24,p=w*h;var prior=new float[3*p];var source=new float[3*p];var neural=new float[3*p];var old=new float[3*p];
        var rng=new Random(42);for(int i=0;i<prior.Length;i++){prior[i]=(float)rng.NextDouble();old[i]=.8f;neural[i]=.2f;}
        for(int c=0;c<3;c++)for(int y=0;y<h;y++)for(int x=0;x<w;x++)source[c*p+y*w+x]=prior[c*p+Math.Clamp(y-2,0,h-1)*w+Math.Clamp(x+4,0,w-1)];
        var m=Estimate(source,prior,w,h);if(m.X!=4||m.Y!=-2||m.Error>1e-6)throw new Exception("Motion translation");
        var a=Apply(neural,old,source,prior,w,h,.5f,true);
        if(Math.Abs(a.Pixels[10*w+10]-.5f)>1e-6||a.Pixels[0]!=.2f||a.Pixels.Any(v=>!float.IsFinite(v)||v<0||v>1))throw new Exception("Motion warp");
        if(!ReferenceEquals(Apply(neural,old,source,prior,w,h,0,true).Pixels,neural))throw new Exception("Motion bypass");
        var flat=new float[3*p];var changed=(float[])flat.Clone();
        for(int c=0;c<3;c++)changed[c*p+10*w+10]=1;
        var local=Apply(neural,old,changed,flat,w,h,.5f,true);
        if(local.X!=0||local.Y!=0||local.Pixels[10*w+10]!=.2f||local.Pixels[10*w+11]!=.2f||local.Pixels[5*w+5]<.49f)throw new Exception("Motion local rejection");
        if(Math.Abs(local.Motion-1f/p)>1e-6f)throw new Exception("Motion dense residual");
        var offGrid=(float[])flat.Clone();for(int c=0;c<3;c++)offGrid[c*p+11*w+11]=1;
        var off=Apply(neural,old,offGrid,flat,w,h,.5f,true);
        if(Math.Abs(off.Weight-local.Weight)>1e-6f||off.Pixels[11*w+12]!=.2f)throw new Exception("Motion sampling phase invariance");
        var b=Apply(neural,old,source,prior,w,h,.5f,false);var legacy=TemporalStability.Apply(neural,old,source,prior,.5f);
        if(!b.Pixels.SequenceEqual(legacy.Pixels)||b.Weight!=legacy.Weight)throw new Exception("Motion legacy");
    }
}
