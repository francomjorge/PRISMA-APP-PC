# Source file map and extension guide

All paths below are planned unless explicitly marked existing. Update this map and the relevant module documentation in the same commit as any source change. Each source file must document purpose, public contract, dependencies, ownership/threading, error handling and extension points. Avoid comments that merely repeat code.

| Path | Responsibility | Extension |
|---|---|---|
| README.md (existing) | Project entry point | milestones and build links |
| docs/MULTIAPPLIANCE.md (existing) | Tab and device lifecycle | new device requirements |
| docs/COMPOSITION.md (existing) | Resource and composition contract | new layer capabilities |
| docs/FILE_MAP.md (existing) | File ownership map | every new source file |
| CMakeLists.txt | Build targets and DLL boundaries | add independent targets |
| src/app/Main.cpp | Entry point and startup | initialization only |
| src/app/MainWindow.cpp | Device and composition tab shell | new workspace views |
| src/core/DeviceRegistry.cpp | Persistent device identities | discovery adapters |
| src/core/DeviceSession.cpp | Connection lifecycle | adapter implementations |
| src/core/PluginLoader.cpp | DLL discovery and ABI checks | versioned plugin contracts |
| include/prisma/PluginABI.h | Stable C ABI | additive versioned interfaces |
| include/prisma/ResourceABI.h | Typed resource descriptors and handles | new versioned types |
| src/core/ResourceBus.cpp | Publish, subscribe, availability and lifetime | resource providers |
| src/network/Discovery.cpp | mDNS and manual endpoints | protocol discovery |
| src/adapters/camera/CameraAdapter.cpp | Camera resource publication | verified stream protocols |
| src/adapters/retro/RetroAdapter.cpp | Retro capabilities | verified APIs |
| src/adapters/audio/AudioAdapter.cpp | Audio resource publication | verified APIs |
| src/gpu/GpuContext.cpp | GPU device and texture lifetime | rendering backends |
| src/composition/Layer.cpp | Layer properties and source binding | versioned layer types |
| src/composition/Compositor.cpp | Render graph, blending and output | passes and blend modes |
| src/composition/CompositionView.cpp | Layer stack, source picker and inspector | editing tools |
| src/effects/EffectChain.cpp | Ordered per-layer/global effects | effect DLLs |
| src/effects/ShaderEffect.cpp | Shader effect adapter | new shaders |
| src/project/ProjectStore.cpp | Project save/load and migration | schema revisions |
| src/diagnostics/Metrics.cpp | Per-device and per-stage metrics | new counters |
| tests/ResourceBusTests.cpp | Resource ownership and disconnect tests | new resource types |
| tests/CompositionTests.cpp | Layer order, missing sources, cycles | new layer behavior |
| tests/DeviceSessionTests.cpp | Independent tab lifecycle | new adapters |
| .github/workflows/windows.yml | Build/test/package Windows x64 | release validation |

Companion headers are created with implementation where needed; list them individually when created. No planned path is a claim of implemented code. DLL interfaces must not expose STL containers, C++ exceptions or ambiguous memory ownership across ABI boundaries. Document device protocols only after verification. No appliance firmware changes.


## Implemented managed desktop prototype (DESKTOP02)
The C++/C ABI layout above remains the future native-plugin design, not an implemented interface. The current portable WinForms x64 application uses managed DLL boundaries. Firmware is out of scope.

| Path | Responsibility and contract |
|---|---|
| desktop/Prisma.Camera/MjpegClient.cs | HTTP multipart client, immutable JPEG byte arrays, cancellation and bounded length; independent of UI. |
| desktop/Prisma.Camera/Prisma.Camera.csproj | Camera DLL build. |
| desktop/Prisma.DreamNet/Engine.cs | One ORT session owned by inference worker; FP32 NCHW input, model metadata and controls, synchronous completion and error propagation. |
| desktop/Prisma.DreamNet/Prisma.DreamNet.csproj | DirectML/ORT dependency and x64 build. |
| desktop/Prisma.Effects/Images.cs | JPEG decoding, crop/resampling, tensor conversion and CPU feedback; bitmap owner disposes. |
| desktop/Prisma.Effects/Prisma.Effects.csproj | Effects DLL build. |
| desktop/Prisma.Desktop/Program.cs | Host, sidebar, fullscreen, single camera session, latest-frame mailbox, inference task, diagnostic panel and UI self-test. UI thread owns presented bitmaps; worker owns ORT session; published arrays immutable. |
| desktop/Prisma.Desktop/Prisma.Desktop.csproj | Self-contained WinForms x64 host. |
| desktop/tools/export_dnw.py | Pinned DNW conversion and independent numerical validation. |
| desktop/README-DESKTOP01.txt | Current operator instructions (DESKTOP02). |
| .github/workflows/desktop02.yml | Windows build, model and UI tests, portable artifact. |

DESKTOP02 proves one camera session first. Multi-appliance and composition requirements in the other documents remain planned. No C ABI compatibility promised by the managed assemblies.


DESKTOP03: Endpoint.Parse normalizes IPv4, DNS/mDNS hostname or explicit HTTP MJPEG URL. BrandMark reproduces the appliance eye in the header. Both live in Program.cs; no inference or camera changes. Endpoint normalization unit assertions run in --self-test. mDNS resolution on actual Windows/LAN remains pending.

## DESKTOP04 actual files
- `desktop/Prisma.Desktop/WorkspaceForm.cs`: tab host, endpoint registry, session lifetime, workspace smoke test.
- `desktop/Prisma.Desktop/Program.cs`: existing camera session plus host entry and lifecycle hooks.
- `.github/workflows/desktop04.yml`: Windows publish and model/UI/workspace checks.
- `docs/DESKTOP04.md`: implementation scope, limitations and extension guide.

## DESKTOP05
- `desktop/Prisma.Desktop/AdaptiveFluid.cs`: per-view transition policy and deterministic tests; extend with confidence and motion analysis.
- `desktop/Prisma.Desktop/Program.cs`: optional AFX integration, bitmap lifetime and diagnostics.
- `desktop/Prisma.Desktop/WorkspaceForm.cs`: build label update.
- `.github/workflows/desktop05.yml`: build and regression tests.
- `docs/DESKTOP05.md`: implementation limits, performance gates and roadmap.

## DESKTOP05-R1
- Existing AdaptiveFluid.cs, Program.cs and WorkspaceForm.cs: transition weights, inference-aligned motion, redraw gating, paint diagnostics and version label; see DESKTOP05.md.
- `.github/workflows/desktop05-r1.yml`: separate Windows build and AFX smoke-test pipeline.

## DESKTOP05-R2
- `desktop/Prisma.Effects/AdaptiveDetail.cs`: pure CHW residual, worker-owned output, bounded edge policy and unit tests.
- `desktop/Prisma.Effects/ProceduralSource.cs`: per-worker deterministic animated reference source, bounded buffers, JPEG output and tests; extend with native texture resource later.
- `desktop/Prisma.Desktop/Program.cs`: opt-in detail parameter, local source session lifecycle, diagnostics, UI smoke tests.
- `desktop/Prisma.Desktop/WorkspaceForm.cs`: version label.
- `.github/workflows/desktop05-r2.yml`: build and regression checks.

## DESKTOP06
- `desktop/Prisma.Desktop/ResourceBus.cs`: UI-thread borrowed visual slots, revisions, draw contract and synchronous pixel tests; migrate to typed owned resource handles.
- `desktop/Prisma.Desktop/CompositionView.cs`: layer editor, reference CPU compositor and pixel tests; GPU renderer and project persistence are future work.
- `desktop/Prisma.Desktop/Program.cs`: resource publication hooks and disconnect cleanup; bitmap ownership remains in View.
- `desktop/Prisma.Desktop/WorkspaceForm.cs`: per-session registration and removal, composition tab and smoke test.
- `.github/workflows/desktop06.yml`: Windows package and regression tests.
- `docs/DESKTOP06.md`: contracts, limits, validation and staged GPU roadmap.
