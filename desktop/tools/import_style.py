"""Download upstream style models, wrap RGB normalization and validate against original."""
import argparse, hashlib, json, urllib.request
from pathlib import Path
import numpy as np
import onnx
from onnx import helper as h, numpy_helper as nh, TensorProto as T
import onnxruntime as ort

BASE="https://media.githubusercontent.com/media/onnx/models/main/validated/vision/style_transfer/fast_neural_style/model/"
def load(name,out):
    url=BASE+name+"-9.onnx"
    with urllib.request.urlopen(url,timeout=90) as response:
        raw=response.read(20_000_000)
    source=onnx.load_model_from_string(raw)
    onnx.checker.check_model(source)
    g=source.graph
    initial={v.name for v in g.initializer}
    inputs=[v for v in g.input if v.name not in initial]
    assert len(inputs)==1 and len(g.output)==1
    inp=inputs[0]; original_in=inp.name; original_out=g.output[0].name
    assert inp.type.tensor_type.elem_type==T.FLOAT
    assert len(inp.type.tensor_type.shape.dim)==4
    # Preserve original opset and learned weights. New input/output names are isolated.
    scale="prisma_scale255"; rgb="prisma_rgb"; result="prisma_result"
    names={x for n in g.node for x in (*n.input,*n.output)}|initial
    assert not ({scale,rgb,result}&names)
    g.initializer.append(nh.from_array(np.array(255,dtype=np.float32),scale))
    g.node.insert(0,h.make_node("Mul",[rgb,scale],[original_in],name="prisma_input_scale"))
    g.node.append(h.make_node("Div",[original_out,scale],[result],name="prisma_output_scale"))
    g.node.append(h.make_node("Clip",[result],["prisma_output"],name="prisma_output_clip",min=0.,max=1.))
    assert source.opset_import[0].version==9
    # Remove the original external input while retaining old-style initializer inputs.
    g.input.remove(inp)
    g.input.insert(0,h.make_tensor_value_info(rgb,T.FLOAT,[1,3,"height","width"]))
    del g.output[:]
    g.output.append(h.make_tensor_value_info("prisma_output",T.FLOAT,[1,3,"out_height","out_width"]))
    onnx.checker.check_model(source)
    path=out/(name+".onnx");onnx.save(source,path)
    opts=ort.SessionOptions();opts.intra_op_num_threads=4
    ref=ort.InferenceSession(raw,sess_options=opts,providers=["CPUExecutionProvider"])
    wrapped=ort.InferenceSession(str(path),sess_options=opts,providers=["CPUExecutionProvider"])
    # Native upstream parity at 224x224, then parity with only I/O shape metadata relaxed.
    relaxed=onnx.load_model_from_string(raw)
    for v in list(relaxed.graph.input)+list(relaxed.graph.output):
        if v.name not in (original_in,original_out): continue
        for axis,label in ((2,"height"),(3,"width")):
            dim=v.type.tensor_type.shape.dim[axis]
            dim.ClearField("dim_value")
            dim.dim_param=label
    onnx.checker.check_model(relaxed)
    dynamic_ref=ort.InferenceSession(relaxed.SerializeToString(),sess_options=opts,providers=["CPUExecutionProvider"])
    rng=np.random.default_rng(123)
    for w,hgt in [(224,224),(32,24),(256,192),(512,384)]:
        x=rng.random((1,3,hgt,w),dtype=np.float32)
        baseline=ref if (w,hgt)==(224,224) else dynamic_ref
        expected=np.clip(baseline.run(None,{original_in:x*255})[0]/255,0,1)
        actual=wrapped.run(None,{rgb:x})[0]
        assert actual.shape==x.shape and np.isfinite(actual).all()
        assert np.max(np.abs(expected-actual))<1e-4
        print("STYLE_PASS",name,w,hgt,flush=True)
    (out/(name+".json")).write_text(json.dumps({"name":name,"input":rgb,"output":"prisma_output","controls":[],"source":url,"source_sha256":hashlib.sha256(raw).hexdigest(),"license":"See upstream model card and notices"},indent=2),encoding="utf-8")

if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("out",type=Path);a=p.parse_args();a.out.mkdir(parents=True,exist_ok=True)
    for name in ("candy","rain-princess"):load(name,a.out)
