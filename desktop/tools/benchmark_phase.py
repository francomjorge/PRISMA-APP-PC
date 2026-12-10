"""Independent CPU comparison of native and phase graphs; not a perceptual score."""
import argparse
import json
import time
from pathlib import Path
import numpy as np
import onnxruntime as ort

def main(root, output):
    report = {}
    yy, xx = np.mgrid[0:256, 0:256].astype(np.float32)
    scene = np.stack([.5+.25*np.sin(xx*.027+yy*.031),
                      .5+.25*np.cos(xx*.041-yy*.019),
                      .5+.2*np.sin(xx*.017)*np.cos(yy*.035)])[None].astype(np.float32)
    shifted = np.roll(scene, 2, axis=3)
    for name in ('eyeballs', 'four', 'pandas'):
        report[name] = {}
        for suffix in ('', '-shared2', '-coupled2'):
            stem = name + suffix
            meta = json.loads((root/(stem+'.json')).read_text())
            options = ort.SessionOptions()
            options.intra_op_num_threads = 2
            session = ort.InferenceSession(str(root/(stem+'.onnx')), sess_options=options,
                                           providers=['CPUExecutionProvider'])
            def run(x):
                feed = {meta['input']: x}
                if meta['controls']:
                    feed['controls'] = np.array([[c['min']+.37*(c['max']-c['min'])
                                                   for c in meta['controls']]], np.float32)
                y = session.run([meta['output']], feed)[0]
                assert y.shape == x.shape and np.isfinite(y).all(), stem
                assert y.min() >= -.001 and y.max() <= 1.001, stem
                return y
            base = run(scene)
            samples = []
            for _ in range(3):
                start = time.perf_counter()
                again = run(scene)
                samples.append((time.perf_counter()-start)*1000)
                np.testing.assert_allclose(again, base, rtol=1e-5, atol=1e-5)
            moved = run(shifted)
            # Exclude wrap boundary and outer receptive-field effects.
            aligned = np.roll(moved, -2, axis=3)
            crop = (slice(None), slice(None), slice(32,-32), slice(32,-32))
            a,b,c,d = base[:,:,0::2,0::2],base[:,:,0::2,1::2],base[:,:,1::2,0::2],base[:,:,1::2,1::2]
            report[name][suffix or 'native'] = {
                'cpu_ms_median': float(np.median(samples)),
                'cpu_ms_samples': samples,
                'shift2_aligned_mae': float(np.abs(aligned[crop]-base[crop]).mean()),
                'phase_mixed_abs': float(np.abs(a-b-c+d).mean()),
                'neighbor_detail': float((np.abs(np.diff(base,axis=2)).mean()+np.abs(np.diff(base,axis=3)).mean())/2),
                'shape': list(base.shape),
                'model_bytes': (root/(stem+'.onnx')).stat().st_size
            }
            del session
    output.write_text(json.dumps(report, indent=2, allow_nan=False))
    print(json.dumps(report, indent=2, allow_nan=False))

if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('root', type=Path)
    p.add_argument('output', type=Path)
    args = p.parse_args()
    main(args.root, args.output)
