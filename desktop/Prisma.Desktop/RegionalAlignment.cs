namespace Prisma.Desktop;
internal static class RegionalAlignment
{
    const int Tile=32;
    readonly record struct Shift(int X,int Y,float Confidence);
    public static (float[] Pixels,float Motion,float Weight,float X,float Y) Apply(float[] current,float[]? prior,float[] source,float[]? priorSource,int w,int h,float strength,bool align,bool subpixel,bool regional){
        var baseline=SubpixelAlignment.Apply(current,prior,source,priorSource,w,h,strength,align,subpixel);
        if(!regional||!align||strength<=0||prior==null||priorSource==null||w<32||h<24||current.Length!=3*w*h||prior.Length!=current.Length||source.Length!=current.Length||priorSource.Length!=current.Length)return baseline;
        int plane=w*h,nx=(w+Tile-1)/Tile,ny=(h+Tile-1)/Tile;
        int gx=(int)MathF.Round(baseline.X),gy=(int)MathF.Round(baseline.Y);
        var field=new Shift[nx*ny];bool any=false;
        for(int ty=0;ty<ny;ty++)for(int tx=0;tx<nx;tx++){
            int x0=tx*Tile,y0=ty*Tile,x1=Math.Min(w,x0+Tile),y1=Math.Min(h,y0+Tile);
            // Every candidate uses the same interior; small edge tiles fall back.
            int l=Math.Max(x0,8),t=Math.Max(y0,8),rr=Math.Min(x1,w-8),bb=Math.Min(y1,h-8);
            if(rr-l<8||bb-t<8)continue;
            float Score(int dx,int dy){
                double sum=0;int n=0;
                for(int y=t;y<bb;y+=2)for(int x=l;x<rr;x+=2){
                    int i=y*w+x,j=(y+dy)*w+x+dx;
                    for(int c=0;c<3;c++)sum+=Math.Abs(source[c*plane+i]-priorSource[c*plane+j]);n+=3;
                }
                return n==0?1:(float)(sum/n);
            }
            float reference=Score(gx,gy),best=reference,second=float.PositiveInfinity;int bx=gx,by=gy;
            for(int dy=Math.Max(-8,gy-4);dy<=Math.Min(8,gy+4);dy++)
            for(int dx=Math.Max(-8,gx-4);dx<=Math.Min(8,gx+4);dx++){
                if(dx==gx&&dy==gy)continue;
                float score=Score(dx,dy);
                if(score<best){second=best;best=score;bx=dx;by=dy;}else second=Math.Min(second,score);
            }
            if(reference-best<.012f||best>reference*.65f||best>.08f||second-best<.003f)continue;
            field[ty*nx+tx]=new Shift(bx,by,Math.Clamp((reference-best)/.08f,0,1));any=true;
        }
        if(!any)return baseline;
        var output=(float[])baseline.Pixels.Clone();
        double sumWeight=0;int count=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int tx=x/Tile,ty=y/Tile;var m=field[ty*nx+tx];if(m.Confidence<=0)continue;
            int px=x+m.X,py=y+m.Y;if(px<1||py<1||px>=w-1||py>=h-1||x<1||y<1||x>=w-1||y>=h-1)continue;
            // Feather each tile into the global result, never interpolate across
            // unrelated motion vectors; reject changed neighborhoods.
            int edge=Math.Min(Math.Min(x-tx*Tile,Math.Min(w,(tx+1)*Tile)-1-x),Math.Min(y-ty*Tile,Math.Min(h,(ty+1)*Tile)-1-y));
            float fade=Math.Clamp(edge/6f,0,1);if(fade<=0)continue;
            float residual=0;
            for(int yy=-1;yy<=1;yy++)for(int xx=-1;xx<=1;xx++){
                int a=(y+yy)*w+x+xx,b=(py+yy)*w+px+xx;float d=0;
                for(int c=0;c<3;c++)d+=Math.Abs(source[c*plane+a]-priorSource[c*plane+b])/3;
                residual=Math.Max(residual,d);
            }
            float confidence=Math.Clamp(1-residual/.12f,0,1)*m.Confidence*fade;
            if(confidence<=0)continue;
            float weight=Math.Clamp(strength,0,.75f)*confidence;
            for(int c=0;c<3;c++){int a=c*plane+y*w+x,b=c*plane+py*w+px;float local=current[a]+(prior[b]-current[a])*weight;output[a]=baseline.Pixels[a]+(local-baseline.Pixels[a])*confidence;}
            sumWeight+=weight;count++;
        }
        // Report baseline global motion and weight; regional contribution is optional
        // and does not redefine existing diagnostic fields.
        return(output,baseline.Motion,baseline.Weight,baseline.X,baseline.Y);
    }
    public static void SelfTest(){
        const int w=96,h=64,p=w*h;var prev=new float[3*p];var src=new float[3*p];var cur=new float[3*p];var old=new float[3*p];var rng=new Random(81);
        for(int i=0;i<prev.Length;i++){prev[i]=(float)rng.NextDouble();cur[i]=.2f;old[i]=.8f;}
        for(int c=0;c<3;c++)for(int y=0;y<h;y++)for(int x=0;x<w;x++){int dx=x>=32&&x<64&&y<32?3:0;src[c*p+y*w+x]=prev[c*p+y*w+Math.Min(w-1,x+dx)];}
        var legacy=SubpixelAlignment.Apply(cur,old,src,prev,w,h,.5f,true,false);
        var disabled=Apply(cur,old,src,prev,w,h,.5f,true,false,false);
        if(!legacy.Pixels.SequenceEqual(disabled.Pixels))throw new Exception("Regional bypass");
        var enabled=Apply(cur,old,src,prev,w,h,.5f,true,false,true);
        if(enabled.Pixels[16*w+48]<=legacy.Pixels[16*w+48]+.05f||enabled.Pixels[16*w+32]!=legacy.Pixels[16*w+32]||enabled.Pixels.Any(v=>!float.IsFinite(v)||v<0||v>1))throw new Exception("Regional motion/feather");
        if(!ReferenceEquals(Apply(cur,old,src,prev,w,h,0,true,true,true).Pixels,cur))throw new Exception("Regional zero strength");
    }
}
