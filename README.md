# Bus Lane Priority

Version 1.0.4 for Cities: Skylines.

Bus Lane Priority tunes supported road assets so dedicated bus lanes preserve
their intended vehicle restrictions and receive a strong vanilla pathfinding
preference.

On managed roads, the mod:

- converts detected bus lanes to `TransportVehicle / Car / Bus|Trolleybus`;
- boosts their path speed without forcing active buses to repath;
- removes only bus and trolleybus permission from eligible general lanes;
- preserves every other original vehicle type and category permission,
  including bicycle and city-service access;
- refreshes the road prefab's derived lane metadata using vanilla-equivalent
  grouping rules; and
- restores the captured original lane and road state when the city unloads.

The mod does not own vehicle routing, transport-line lifecycle, road
replacement, stop loading, passenger exchange, or multi-bus stop operation.
Vanilla continues to calculate routes, and existing buses adopt the tuned
metadata during normal path recalculation.

## Build

Build `BusLanePriorityMod.csproj` against the Cities: Skylines managed
assemblies. The public project includes the shared one-time update-notice source
required by version 1.0.4.

## Support

Report bugs through the
[public support form](https://github.com/GitHubbier182/scratchys-cities-skylines-mod-support/issues/new?template=bug_report.yml)
and include `Player.log` or `output_log.txt`.

## Copyright and intellectual property

Copyright © 2026 ScratchyBald. All rights reserved.

This repository is published for source transparency and reference only. No
licence is granted to copy, modify, compile, distribute, repackage, republish,
or incorporate its code or documentation into another project without prior
written permission, except as permitted by applicable law and GitHub's Terms of
Service.

**Bus Lane Priority** and its associated original branding identify a
ScratchyBald release. They may not be used in a way that falsely suggests
authorship, endorsement, or affiliation. Original concepts and functionality
are claimed only to the extent protected by applicable law.

Cities: Skylines and related marks are the property of their respective owners.
This independent community modification is not affiliated with or endorsed by
Colossal Order or Paradox Interactive.
