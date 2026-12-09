"""Experimental 2x phase model: joint per-channel statistics across the four lattices."""
import argparse,json
from pathlib import Path
import numpy as np
import onnx
from onnx import helper as h,numpy_helper as nh
import onnxruntime as ort

def export(root,name,coupled=False):
    suffix='-coupled2' if coupled else '-shared2'
    original=root/(name+'.onnx')
    model=onnx.load(original);g=model.graph
    meta=json.loads((root/(name+'.json')).read_text())
    inp,out=meta['input'],meta['output']
    nodes=list(g.node);del g.node[:]
    counter=0
    def const(v):
        nonlocal counter
        counter+=1;n='shared_const_'+str(counter);g.initializer.append(nh.from_array(np.asarray(v),n));return n
    def node(op,inputs,out=None,**attrs):
        nonlocal counter
        counter+=1
        if out is None:out='shared_value_'+str(counter)
        g.node.append(h.make_node(op,inputs,[out],name='shared_op_'+str(counter),**attrs))
        return out
    axes=const(np.array([2,3],np.int64));steps=const(np.array([2,2],np.int64))
    ends=const(np.array([9223372036854775807]*2,np.int64))
    phases=[node('Slice',[inp,const(np.array([y,x],np.int64)),ends,axes,steps]) for y in range(2) for x in range(2)]
    packed=node('Concat',phases,axis=0)
    norm_count=0;coupling_count=0
    for n in nodes:
        ins=[packed if v==inp else v for v in n.input]
        outs=['shared_phase_output' if v==out else v for v in n.output]
        # Exchange coarse semantic features once, before the first decoder
        # upsample. Preserve half of each phase's own latent representation.
        if coupled and n.op_type=='Resize' and coupling_count==0:
            latent=ins[0]
            avg=node('ReduceMean',[latent],axes=[0],keepdims=1)
            ins[0]=node('Add',[node('Mul',[latent,const(np.float32(.5))]),node('Mul',[avg,const(np.float32(.5))])])
            coupling_count+=1
        if n.op_type=='InstanceNormalization':
            norm_count+=1
            v,gamma,beta=ins
            mean=node('ReduceMean',[v],axes=[0,2,3],keepdims=1)
            centered=node('Sub',[v,mean])
            var=node('ReduceMean',[node('Mul',[centered,centered])],axes=[0,2,3],keepdims=1)
            eps=next((a.f for a in n.attribute if a.name=='epsilon'),1e-5)
            normalized=node('Div',[centered,node('Sqrt',[node('Add',[var,const(np.float32(eps))])])])
            affine_shape=const(np.array([1,-1,1,1],np.int64))
            node('Add',[node('Mul',[normalized,node('Reshape',[gamma,affine_shape])]),node('Reshape',[beta,affine_shape])],outs[0])
        else:
            clone=onnx.NodeProto();clone.CopyFrom(n);del clone.input[:];clone.input.extend(ins);del clone.output[:];clone.output.extend(outs);g.node.append(clone)
    assert norm_count>0 and coupling_count==int(coupled)
    # [phase_y,phase_x,C,H/2,W/2] -> [C,H/2,phase_y,W/2,phase_x]
    shp=node('Shape',[inp])
    spatial=node('Gather',[shp,const(np.array([2,3],np.int64))],axis=0)
    half=node('Div',[spatial,const(np.array([2,2],np.int64))])
    packed_shape=node('Concat',[const(np.array([2,2,3],np.int64)),half],axis=0)
    arranged=node('Transpose',[node('Reshape',['shared_phase_output',packed_shape])],perm=[2,3,0,4,1])
    node('Reshape',[arranged,shp],out)
    onnx.checker.check_model(model)
    dest=root/(name+suffix+'.onnx');onnx.save(model,dest)
    opt=ort.SessionOptions();opt.intra_op_num_threads=2
    base=ort.InferenceSession(str(original),sess_options=opt,providers=['CPUExecutionProvider'])
    shared=ort.InferenceSession(str(dest),sess_options=opt,providers=['CPUExecutionProvider'])
    rng=np.random.default_rng(412)
    controls=np.array([[c['min']+.37*(c['max']-c['min']) for c in meta['controls']]],np.float32)
    def run(session,x):
        feed={inp:x}
        if len(meta['controls']):feed['controls']=controls
        return session.run([out],feed)[0]
    # Identical phase inputs must reproduce original predictions at all four offsets.
    x=rng.random((1,3,24,32),dtype=np.float32)
    repeated=np.repeat(np.repeat(x,2,axis=2),2,axis=3)
    expected=np.repeat(np.repeat(run(base,x),2,axis=2),2,axis=3)
    actual=run(shared,repeated)
    assert actual.shape==repeated.shape and np.isfinite(actual).all()
    error=float(np.max(np.abs(actual-expected)));assert error<.015,(name,error)
    for w,height in [(64,48),(256,192)]:
        src=rng.random((1,3,height,w),dtype=np.float32)
        dst=run(shared,src)
        assert dst.shape==src.shape and np.isfinite(dst).all() and dst.min()>=-.001 and dst.max()<=1.001
    meta.update(name=meta['name']+(' Coupled Phase x2' if coupled else ' Shared Phase x2'),shared_phase_factor=2,shared_normalizations=norm_count,repeat_max_error=error,latent_coupling=coupling_count)
    if coupled:
        reference=ort.InferenceSession(str(root/(name+'-shared2.onnx')),sess_options=opt,providers=['CPUExecutionProvider'])
        # Compare synthetic scene outputs without claiming visual superiority.
        yy,xx=np.mgrid[0:192,0:256].astype(np.float32)
        scene=np.stack([.5+.25*np.sin(xx*.027+yy*.031),.5+.25*np.cos(xx*.041-yy*.019),.5+.2*np.sin(xx*.017)*np.cos(yy*.035)])[None].astype(np.float32)
        def metrics(v):
            # Alternating 2x2 mixed difference: proxy for checkerboard energy,
            # not a perceptual score or a definitive separation of true texture.
            a,b,c,d=v[:,:,0::2,0::2],v[:,:,0::2,1::2],v[:,:,1::2,0::2],v[:,:,1::2,1::2]
            return {'phase_mixed_abs':float(np.mean(np.abs(a-b-c+d))),
                    'neighbor_detail':float((np.abs(np.diff(v,axis=2)).mean()+np.abs(np.diff(v,axis=3)).mean())/2)}
        meta['synthetic_comparison']={'shared2':metrics(run(reference,scene)),'coupled2':metrics(run(shared,scene))}
        print('PHASE_COMPARISON',name,json.dumps(meta['synthetic_comparison']),flush=True)
    (root/(name+suffix+'.json')).write_text(json.dumps(meta,indent=2))
    print('SHARED_PHASE_PASS',name,suffix,norm_count,error,flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('root',type=Path);args=p.parse_args()
    for name in ('eyeballs','four','pandas'):
        export(args.root,name)
        export(args.root,name,True)
