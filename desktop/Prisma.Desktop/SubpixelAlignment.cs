namespace Prisma.Desktop;
internal static class SubpixelAlignment
{
    static float Sample(float[] a,int offset,int w,int h,float x,float y){
        int x0=(int)MathF.Floor(x),y0=(int)MathF.Floor(y);
        int x1=Math.Min(w-1,x0+1),y1=Math.Min(h-1,y0+1);
        float fx=x-x0,fy=y-y0;
        return (a[offset+y0*w+x0]*(1-fx)+a[offset+y0*w+x1]*fx)*(1-fy)
             +(a[offset+y1*w+x0]*(1-fx)+a[offset+y1*w+x1]*fx)*fy;
    }
    public static (float X,float Y,float Error) Estimate(float[] current,float[] prior,int w,int h){
        var m=MotionAlignment.Estimate(current,prior,w,h);
        int radius=Math.Min(8,Math.Min(w,h)/4),margin=radius+1,step=Math.Max(2,Math.Min(w,h)/48),plane=w*h;
        if(w<=2*margin||h<=2*margin||current.Length!=3*plane||prior.Length!=current.Length)return (m.X,m.Y,m.Error);
        float Score(float dx,float dy){
            double sum=0;int count=0;
            for(int y=margin;y<h-margin;y+=step)for(int x=margin;x<w-margin;x+=step){
                int a=y*w+x;for(int c=0;c<3;c++)sum+=Math.Abs(current[c*plane+a]-Sample(prior,c*plane,w,h,x+dx,y+dy));count+=3;
            }
            return count>0?(float)(sum/count):1;
        }
        float bx=m.X,by=m.Y,baseline=Score(bx,by),best=baseline,zero=Score(0,0);
        for(int iy=-1;iy<=1;iy++)for(int ix=-1;ix<=1;ix++){
            float dx=m.X+ix*.5f,dy=m.Y+iy*.5f;
            if(Math.Abs(dx)>radius||Math.Abs(dy)>radius)continue;
            float e=Score(dx,dy);if(e<best){best=e;bx=dx;by=dy;}
        }
        // Require improvement over integer alignment and unwarped input.
        return baseline-best>=.002f&&best<baseline*.9f&&zero-best>=.005f&&best<zero*.8f
            ?(bx,by,best):(m.X,m.Y,baseline);
    }
    public static (float[] Pixels,float Motion,float Weight,float X,float Y) Apply(float[] current,float[]? prior,float[] source,float[]? priorSource,int w,int h,float strength,bool align,bool subpixel){
        if(!subpixel||!align||strength<=0||prior==null||priorSource==null||prior.Length!=current.Length||source.Length!=current.Length||priorSource.Length!=source.Length||current.Length!=3*w*h){
            var old=MotionAlignment.Apply(current,prior,source,priorSource,w,h,strength,align);return(old.Pixels,old.Motion,old.Weight,old.X,old.Y);
        }
        var m=Estimate(source,priorSource,w,h);
        if(m.X==MathF.Truncate(m.X)&&m.Y==MathF.Truncate(m.Y)){
            var old=MotionAlignment.Apply(current,prior,source,priorSource,w,h,strength,true);return(old.Pixels,old.Motion,old.Weight,old.X,old.Y);
        }
        int plane=w*h,x0=Math.Max(0,(int)MathF.Ceiling(-m.X)),x1=Math.Min(w-1,(int)MathF.Floor(w-1-m.X));
        int y0=Math.Max(0,(int)MathF.Ceiling(-m.Y)),y1=Math.Min(h-1,(int)MathF.Floor(h-1-m.Y));
        var residuals=System.Buffers.ArrayPool<float>.Shared.Rent(plane);
        try{
            double total=0;int count=0;
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                int i=y*w+x;float rr=0;
                for(int c=0;c<3;c++){float d=Math.Abs(source[c*plane+i]-Sample(priorSource,c*plane,w,h,x+m.X,y+m.Y));rr+=d/3;total+=d;}
                residuals[i]=rr;count+=3;
            }
            float motion=count>0?(float)(total/count):1,weight=Math.Clamp(strength,0,.75f)*Math.Clamp(1-motion/.12f,0,1);
            if(weight<=0)return(current,motion,0,m.X,m.Y);
            var output=(float[])current.Clone();
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                float rr=0;
                for(int yy=Math.Max(y0,y-1);yy<=Math.Min(y1,y+1);yy++)
                for(int xx=Math.Max(x0,x-1);xx<=Math.Min(x1,x+1);xx++)rr=Math.Max(rr,residuals[yy*w+xx]);
                float local=weight*Math.Clamp(1-rr/.15f,0,1);
                for(int c=0;c<3;c++){int i=c*plane+y*w+x;output[i]=current[i]+(Sample(prior,c*plane,w,h,x+m.X,y+m.Y)-current[i])*local;}
            }
            return(output,motion,weight,m.X,m.Y);
        }finally{System.Buffers.ArrayPool<float>.Shared.Return(residuals);}
    }
    public static void SelfTest(){
        const int w=64,h=48,p=w*h;var prev=new float[3*p];var cur=new float[3*p];var neural=new float[3*p];var old=new float[3*p];
        // Smooth nonperiodic-ish texture with a known fractional displacement.
        for(int c=0;c<3;c++)for(int y=0;y<h;y++)for(int x=0;x<w;x++)prev[c*p+y*w+x]=.5f+.18f*MathF.Sin(x*.37f+y*.19f+c)+.19f*MathF.Cos(y*.43f-x*.13f+c);
        for(int c=0;c<3;c++)for(int y=0;y<h;y++)for(int x=0;x<w;x++){int i=c*p+y*w+x;cur[i]=Sample(prev,c*p,w,h,Math.Clamp(x+2.5f,0,w-1),Math.Clamp(y-1.5f,0,h-1));neural[i]=.2f;old[i]=.8f;}
        var m=Estimate(cur,prev,w,h);if(m.X!=2.5f||m.Y!=-1.5f||m.Error>1e-5f)throw new Exception("Subpixel estimate");
        var a=Apply(neural,old,cur,prev,w,h,.5f,true,true);
        if(Math.Abs(a.Pixels[20*w+20]-.5f)>1e-5||a.Pixels[0]!=.2f||a.Pixels.Any(v=>!float.IsFinite(v)||v<0||v>1))throw new Exception("Subpixel warp");
        var legacy=MotionAlignment.Apply(neural,old,cur,prev,w,h,.5f,true);
        var bypass=Apply(neural,old,cur,prev,w,h,.5f,true,false);
        if(!legacy.Pixels.SequenceEqual(bypass.Pixels)||legacy.Weight!=bypass.Weight||legacy.X!=bypass.X||legacy.Y!=bypass.Y)throw new Exception("Subpixel legacy");
        if(!ReferenceEquals(Apply(neural,old,cur,prev,w,h,0,true,true).Pixels,neural))throw new Exception("Subpixel zero");
    }
}
