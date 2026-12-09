# Multi-appliance host (PC001 requirement)

One persistent device registry; one tab per device identity, not per IP address. Manual IP/hostname/URL entry is mandatory; mDNS and optional LAN discovery supplement it. Device identity uses a verified stable ID when available, otherwise a locally assigned UUID with explicit reconciliation. No duplicate tabs for the same verified identity.

Each tab owns its connection state, adapter, settings, credentials reference, frame queue, effect state, logs and cancellation lifecycle. Connecting, disconnecting or reconnecting one device must not block another. Remember registered devices and optionally restore tabs on restart. Show disconnected, connecting, connected, unsupported and error states. Closing a tab releases its resources without deleting its registry entry. Fullscreen applies to the selected device; Escape returns to tabs.

Adapters are versioned DLLs with capability negotiation. Camera, Retro, Audio and future types use separate adapters; unknown HTTP appliances may expose a generic web administration view if supported. Arbitrary devices cannot be guaranteed compatible without a protocol adapter. No firmware changes required for initial manual connection. Support multiple devices on reachable networks; simultaneous isolated APs require separate network interfaces or shared LAN connectivity.

PC001 acceptance: add two endpoints; open two distinct tabs; independently reconnect and close either; preserve device registry across restart; show unsupported protocol honestly; verify no cross-device frames, settings or logs. Hardware and protocol validation pending.
