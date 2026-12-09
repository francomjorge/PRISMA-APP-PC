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
