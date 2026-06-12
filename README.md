# Bus Lane Priority

Version 1.0.1 bug-fix release for Cities: Skylines.

Standalone Cities: Skylines mod for correcting bus-lane road metadata.

The current release manages these starter road profiles:

- `APT Small Two-Way Bus Lane Road`
- `APT Large Three-Lane Bus Avenue`
- `APT One-Way Bus Lane Street`

It also applies a generic profile to other loaded road prefabs that expose
bus/public-transport lanes or bus-lane naming, and rewrites those lanes to
`TransportVehicle / Car / All` with a strong speed advantage so vanilla bus
pathfinding treats them as preferred lanes. On managed roads where a
bus-priority lane is actually detected, ordinary vehicle lanes are rewritten to
exclude bus and trolleybus categories while preserving the other vehicle
categories already allowed on those lanes.

This project is intentionally separate from Auto Public Transit. Private
deployment scripts and local release notes are intentionally not included in
this public source snapshot.

This build adjusts loaded `NetInfo` lane metadata on level load, refreshes
active bus paths so stale lane choices can pick up the tuned bus-lane metadata,
and restores the original values on unload.

It does not modify stop loading, passenger exchange, or bus stop queue behavior.
The experimental multi-bus stop pocket behavior now lives in Stop Stacker.
Stop Stacker source sharing is paused until a stable public version is ready.

## Release Notes

Version 1.0.1 is a bug-fix update. It refreshes active bus paths after
bus-lane metadata tuning, restores original road prefab lane metadata on level
unload, and keeps stop loading, bus stop stacking, and route automation out of
scope.

Version 1.0.0 was the initial public release. It focused on runtime bus-lane
metadata correction for bus-lane roads and kept stop loading and route
automation out of scope.
