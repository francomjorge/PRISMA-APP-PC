# General Composition workspace

Status: design specification, not implemented. PC001 includes tab and resource contracts; PC002 implements compositor.

## Workspace
Permanent Composition tab alongside Devices and one tab per appliance. Each composition contains an ordered layer stack, preview, source picker, inspector and fullscreen output. Add, duplicate, remove, reorder, hide, solo and lock layers. Select resources from any connected device or local source. Multiple instances of one resource may have independent transforms and effects. Support named compositions later.

## Resource contract
Each adapter publishes typed resources to a central registry: stable device ID + resource ID, type, label, format, dimensions/sample rate, timestamp, sequence, availability and capabilities. Types: video frames, still images, audio, telemetry/control values and rendered outputs. Resource IDs must survive reconnection where possible. No cross-tab UI references. Consumer subscriptions are independent of tab visibility. Device removal marks resources offline, does not silently replace them. Closing a device tab retains capture only while a composition or other subscriber needs it; explicit disconnect stops capture. Default offline behavior: transparent layer with status in inspector; optional last frame.

## Layer model
Layer ID, source reference, z-order, visibility, lock, opacity, position, scale, rotation, crop, fit, blend mode, mask and ordered effect chain. GPU compositor uses a common output canvas and premultiplied alpha convention; normal/add/multiply/screen initially. Video/image are visual inputs; audio and telemetry are modulation inputs, not visual layers unless converted by an explicit adapter. Local generated textures, text and color layers use the same contract. Audio mixing and recording are later milestones. Prevent dependency cycles when composition outputs become resources.

## Runtime
Each source decoded once; share immutable frame handles across subscribers. Latest-frame mailbox for live sources; bounded queues; no UI blocking. GPU texture reuse, explicit lifetime and device ownership, fallback upload when interop is unavailable. Composition renders on its own clock; timestamp sources, report age and dropped frames. No guarantee of synchronization across independent appliances without clock calibration. Hidden device tabs do not stop subscribed sources. Measure capture, decode, upload, effects, composition, presentation and GPU memory independently.

## Persistence
Versioned project JSON stores source IDs, layers, transforms, effects and output settings; no secrets. Credentials stored separately. Reopen missing devices as unresolved placeholders. Save atomically; support schema migration. Fullscreen preview independent of device tab fullscreen. Default canvas 1920x1080, adjustable; target 60 fps is a goal, not a measurement.

## Acceptance
Two appliance sources plus a local layer; reorder and blend; same source twice with independent transforms; hide device tab without freezing composition; disconnect one source without stopping others; save/reopen with missing sources; reject dependency cycles; check bounded memory and per-stage metrics. No ESP32 firmware changes.
