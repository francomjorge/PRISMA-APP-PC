# PRISMA APP PC

Windows x64 native companion for PRISMA PSYCHO CAM.

## Proposed architecture
- PRISMA.exe: application host, connection UI, fullscreen, diagnostics.
- Prisma.Camera.dll: network transport, JPEG/MJPEG decode, reconnect, latest-frame queue.
- Prisma.GPU.dll: native Direct3D 11 rendering, GPU timing, texture management.
- Prisma.Effects.dll: shader-based effects, temporal feedback, independent effect modules; neural Deep Dream is a separate later backend.
- Versioned C ABI for plugins; explicit resource ownership and compatibility checks.

## Initial milestones
1. PC001: connect to existing appliance using configurable URL; discover and verify actual camera endpoint before selecting transport. Display original stream, fullscreen, reconnect and log capture/decode/render FPS and latency.
2. PC002: native GPU shader pipeline, animated feedback, distortion and parameter controls; measure GPU vs CPU performance.
3. PC003: evaluate ONNX Runtime / DirectML neural inference for genuine Deep Dream-style feature optimization, subject to GPU capability and benchmarks.
4. PC004: presets, recording, independent effect DLL deployment.

## Constraints
Do not change validated ESP32 firmware or AP behavior. Keep the latest frame rather than accumulating lag. Do not claim measured FPS until hardware testing. Windows x64 portable executable and DLLs, automated CI build and smoke tests planned. Preserve stable releases; version every build.

## Status
Original proposal retained above. DESKTOP02 branch imports the working DESKTOP01 camera path (MJPEG port 81 /stream) from prismapsychocam@82369c2. User verified connection and original video; neural display did not work on hardware. DESKTOP02 adds separate controls, F2 extended live diagnostics, explicit DNET start, DirectML/CPU/Auto selection, explicit CPU fallback on errors, and a CPU end-to-end rendering test. Hardware acceptance pending. The prototype uses .NET 8/WinForms and ORT, not the planned native C ABI or Direct3D compositor. Multi-appliance and Composition remain planned. No appliance changes.


DESKTOP02 hardware: user screenshot confirms Eyeballs 256x192, RX 22.1, DNET 2.9 FPS under 3/s cap, DirectML requested, Run 51.1 ms, Total 83.2 ms, valid output delta 36.17/255. Not proof of all operators on GPU. DESKTOP03 adds hostname/IP entry and appliance eye; network setup lives in firmware LAN01. No inference pipeline changes.
