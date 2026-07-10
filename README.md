# Bus Lane Priority

Version 1.0.3 bug-fix release for Cities: Skylines.

Standalone Cities: Skylines mod for correcting bus-lane road metadata.

The current release manages the starter road profiles documented in
`ROAD_ASSET_DESIGN.md`:

- `APT Small Two-Way Bus Lane Road`
- `APT Large Three-Lane Bus Avenue`
- `APT One-Way Bus Lane Street`

It also applies a generic profile to other loaded road prefabs that expose
bus/public-transport lanes or bus-lane naming, and rewrites those lanes to
`TransportVehicle / Car / Bus|Trolleybus` with a strong speed advantage so
vanilla bus pathfinding treats them as preferred lanes without opening them to
ordinary traffic. On managed roads where a
bus-priority lane is actually detected, ordinary vehicle lanes are rewritten to
exclude bus and trolleybus categories while preserving the other vehicle
categories already allowed on those lanes.

This project is intentionally separate from Auto Public Transit. Build and deploy from this folder:

```bash
bash ./build+deploy.sh
```

This build adjusts loaded `NetInfo` lane metadata on level load and restores
the original values on unload. Active buses are not force-repathed; they pick
up the tuned lane metadata on their normal path recalculations.

It does not modify stop loading, passenger exchange, or bus stop queue behavior.
The experimental multi-bus stop pocket behavior now lives in Stop Stacker under
`MultipleStopPitLoadingMod`.

## Release Notes

Version 1.0.3 refreshes derived road metadata after lane tuning so ordinary
traffic stays out of managed bus lanes while buses retain access. It also
removes obsolete disabled repathing and diagnostic scaffolding without changing
the accepted lane-tuning behavior.

Version 1.0.2 is a bug-fix update. It adds compatibility, performance and
stability fixes while keeping forced active-bus repathing, stop loading, bus
stop stacking, and route automation out of scope.

Version 1.0.1 is a bug-fix update. It restores original road prefab lane
metadata on level unload and keeps stop loading, bus stop stacking, forced
active-bus repathing, and route automation out of scope.

Version 1.0.0 was the initial public release. It focused on runtime bus-lane
metadata correction for bus-lane roads and kept stop loading and route
automation out of scope.
