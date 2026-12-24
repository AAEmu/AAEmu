# NPC navigation

- Audience: Server operators and contributors
- Last verified against: `develop` at `b733d977` with this PR on December 25, 2026
- Prerequisites: .NET 10 and ArcheAge 1.2 client data

The optional managed navigation engine uses the configured ArcheAge 1.2 client sources.
Enable it in the game server's local configuration.

```json
{
  "HeightMapsEnable": true,
  "NpcNavigation": { "Enabled": true }
}
```

Build and run AAEmu normally with .NET 10. The implementation uses C# and the BCL.
It needs no native libraries, Rust toolchain, external service, baked navigation
mesh or additional asset exports. It is disabled by default.

## Movement

Grounded NPCs validate their actual movement against terrain and solid brush
geometry in steps of at most 25 cm. They keep arbitrary movement headings.
The loader reads collision slot 0 from CGF models, including indexed meshes
that share render vertices, compiled meshes and primitive proxies. Cell transforms,
node rotation chains and vegetation transforms place these in game coordinates.

Static collision is shared through immutable spatial indices. On first use, a shared
world index reads brush and vegetation placement bounds without decoding models.
Queries load each owning cell once, including objects crossing cell edges or corners
and placements extending across several cells. Detailed geometry stays lazy. Up to 32 world cells
and 1,024 model entries are retained. The server still owns NPC speed, AI ticks,
aggro and movement packets. With navigation enabled, the caller evaluates flat and
percentage speed bonuses against the neutral movement multiplier and applies them
once to the movement budget. Flight, underwater movement and attached actors retain
their existing movement behavior.

A blocked chase starts weighted A* on the first blocked movement tick. It searches
for a position from which the mob can attack, using 3D range and line of sight.
A search slice allows 160 edges and approximately 12 ms, retaining its frontier
between ticks. The total limit is 1,024 edges. Cold asset loads can exceed the
slice time. Patrol and return movement can use the same search. Roaming abandons a destination
after five seconds without at least 5 cm of progress, then waits the normal interval
before choosing a new one. Pending searches and failed movement steps do not extend
that deadline, and a failed navigation result does not enable unchecked walking.

## Unreachable opponents

A pending search alone grants no immunity. An existing five-second obstruction deadline is
checked after every chase result, including pending replacement searches. Target
movement and restarting a search cannot extend that deadline. Once a search fails, the blocked
NPC reports immune to incoming damage. A successful movement step or a reachable
opponent clears protection. Five continuous seconds of protection clears aggro,
restores HP and MP and starts returning home. Movement restrictions, including crowd
control, displacement and active skill controllers, clear obstruction protection before
the NPC waits for movement to resume. Chase reach comes from the fallback attack and its equipped weapon, capped at 3 m
for base melee skill 2. A ready hostile queued or combat attack can extend that reach
only while the target lies within its minimum and maximum range. A previous temporary ranged skill cannot extend melee reach
after that skill enters cooldown. A ranged attacker can shoot an
elevated opponent while it has range and line of sight.

## Validation

Run the managed regression tests from the repository root.

```powershell
dotnet run --project AAEmu.UnitTests -- --treenode-filter "/*/*/LocalNavigatorTests/*"
dotnet run --project AAEmu.UnitTests -- --treenode-filter "/*/*/NavigationModelReaderTests/*"
```

The client-data check is explicit and requires a local asset file.

```powershell
$env:AAEMU_NAV_TEST_PAK = "D:/path/to/game_pak"
dotnet run --project AAEmu.UnitTests -- --treenode-filter "/*/*/NavigationClientDataTests/*"
```

## Current limits

The loader covers terrain, brush.dat and vegetation.dat. Geometry embedded only in
visareas.dat or voxel object records, moving platforms and runtime house/doodad
changes are not yet indexed. Unknown brush proxy formats use conservative bounding
boxes, counted in the cell diagnostic log. These can block a route that a more
detailed shape would allow. The bounded search can miss long detours.

The planner and collision readers are a C# adaptation of the GPL-3.0-or-later
[AAEmu Nav](https://github.com/GaunerDev/aaemu-nav) implementation and its AAEmu
Rust collision reference. No client assets are included.

## Related

- [Installation and setup](Installation-&-Setup)
- [Developer notes](Developer-Notes)
