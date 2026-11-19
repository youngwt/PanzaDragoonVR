---
title: 'The reticle changes colour over a cube'
type: 'feature'
ticket: '5'
created: '2026-11-19'
status: 'built'
baseline_revision: '43589102cff1e1ac28cd0a31b82c78cd9c2bbe88'
route: 'full'
route_source: 'auto'
risk: 'low'
review: 'quick'
review_source: 'pinned'
lenses_ran: ['quick']
review_loop_iteration: 0
context:
  - '{project-root}/AGENTS.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** The reticle (5.1) follows the gun and six cubes fly round the player (5.4), but nothing tells the player when they are aimed at one. CAP-6 asks for the reticle to change colour over a target, and the shots (5.6, 5.7) need to know which cube is aimed at.

**Approach:** An engine-free aim test in `game/Logic/` picks, from the cubes present, the nearest one within a small built-in angle of the aim ray: generous, as Rez's is, so a cube can be aimed at without the ring sitting exactly on it. Each frame the game feeds it the aim and the six cubes, keeps the pick for the shots to come, and tints the reticle while there is one. The tint multiplies the reticle's colour, so it works as well on the disc's ring image (13) as on the drawn ring.

## Boundaries & Constraints

**Always:**
- The ray is the one the reticle sits on: from the left controller's aim point along the gun's barrel (`Gun.Barrel`), so a pitched gun aims where it points.
- The angle is a built-in constant, not a tuning setting (epic decision, 2026-11-11), measured at the ray's origin between the ray and the line to the cube's centre. Start at 4 degrees: a grey cube 6 m to 8 m away is about 3.6 to 4.8 degrees across, so the pick reaches a little beyond its edge.
- Nearest means nearest to the ray's origin. A cube that is destroyed (not present), or behind the ray's origin, is never picked.
- The over-target colour is a built-in constant, a clear warm colour on the white ring (start at orange-red, about (1, 0.35, 0.2)); off a target the ring is white as now. Only the ring's light part is tinted; its dark backing stays as it is.
- The pick is kept where the shots can read it (the picked cube's index, or none), and is none while the reticle is hidden.
- Tested in `GameLogic.Tests`, with `Subject_Behaviour` names.

**Never:**
- No firing, lock-on, sound or change to the cubes; those are 5.6 onwards.
- No tuning setting, asset ID, or change to the reticle's placement or size.
- No physics ray casts or collision shapes.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| On a cube | A present cube's centre on the ray | That cube picked; ring tinted | None |
| Just inside | A cube 3.9 degrees off the ray | Picked | None |
| Just outside | A cube 4.1 degrees off the ray | Not picked; ring white | None |
| Two in reach | Two present cubes within the angle | The nearer to the ray's origin | None |
| Destroyed | The only cube in reach not present | None picked | None |
| Behind | A cube behind the ray's origin, on its line | Not picked | None |
| No direction | Ray direction shorter than 0.001 | None picked | None |
| Reticle hidden | Left controller not tracked, or ray misses the sphere | None picked | None |

</frozen-after-approval>

## Code Map

- `game/Logic/ReticlePlacement.cs` -- the pattern for the aim test: a static class of plain floats, `ReticlePoint` for points, null for none, direction length checked against 1e-6 squared. The new `game/Logic/AimTest.cs` (or the like) follows it, taking the ray and the cubes' positions and presence, and returning the picked index or null.
- `game/Logic/CubeFlight.cs` -- `Count`, `Position(i)` (`CubePoint`, in the `Cubes` node's frame), `IsPresent(i)`. The game can feed either the flight's points turned into the scene's frame, or each cube node's `GlobalPosition`; `Cubes` sits at the scene's origin today, but use the global positions so a moved node stays right.
- `game/CubeFlock.cs` -- holds the flight and the six `FlyingCube` nodes privately. Expose what the aim test needs (each cube's global position and whether it is present), read-only.
- `game/Main.Reticle.cs` -- `ReticleShader` (white `ring` and `centre`, dark `backing`); `StartReticle` builds the `ShaderMaterial`; `PlaceReticle` computes the ray (`aim.Origin`, `Gun.Barrel`) and hides the reticle when untracked or off the sphere. Add a `tint` uniform applied to the light part only, the pick after placing, and a field holding the pick; clear it on every early return.
- `game/Main.cs:108` -- `GetNode<CubeFlock>("Cubes")`; add a property beside `Gun` and `Dragon` for it.
- `tests/GameLogic.Tests/ReticlePlacementTests.cs` -- the pattern for the tests.

## Tasks & Acceptance

**Execution:**
- [x] `game/Logic/AimTest.cs` -- the angle constant and the pick.
- [x] `tests/GameLogic.Tests/AimTestTests.cs` -- every row of the matrix that the logic decides (all but "Reticle hidden").
- [x] `game/CubeFlock.cs` -- read-only access to the cubes' global positions and presence.
- [x] `game/Main.Reticle.cs`, `game/Main.cs` -- the tint uniform and colour constants, the pick each frame, the kept pick; summaries.

**Acceptance Criteria:**
- Given the headset, when the author sweeps the reticle across each of the six cubes, then it turns orange-red while over each one and white again off it, and the log reads `PDZ-FPS target=90` with an average of about 90.
- Given `tools/test.sh`, when it runs, then every suite passes.

## Implementation Notes

- `AimTest.Pick(origin, direction, ReadOnlySpan<ReticlePoint> cubes, ReadOnlySpan<bool> present)` returns the index or null, following `ReticlePlacement`: plain floats, direction checked against 1e-6 squared. The angle test compares the dot product with `cos(ReachDegrees)` times both lengths, so no direction is normalised and nothing is divided; a cube level with or behind the origin (dot product at or below 0) is skipped, which also covers a cube at the origin. Lengths that differ throw `ArgumentException`.
- `CubeFlock.CentreOf(i)` (the cube node's `GlobalPosition`) and `CubeFlock.IsPresent(i)` are the read-only access. `Main.Cubes` sits beside `Gun` and `Dragon`, and `ShowAssets` now uses it.
- `Main.Reticle.cs`: the shader has `uniform vec3 tint : source_color`, multiplied into `ALBEDO` only, so the backing (albedo 0) stays dark. `source_color` makes (1, 0.35, 0.2) show as that sRGB colour. The pick is kept in `_aimedCube`, and `Aim` sets it and changes the uniform only when the pick changes. Both early returns (controller not tracked, ray off the sphere) call `Aim(null)`. The cubes' centres go into two fixed arrays, so nothing is allocated each frame.
- Order within a frame: `Main._Process` runs before its child `Cubes`, so the pick uses the cubes' positions from the previous frame. At 6 m to 8 m and 14 s a lap, that is about 0.3 degrees, against a 4-degree reach. Left as it is.
- Verification: `tools/test.sh` passes (Python 108, GameLogic 392, Decoding 294). `dotnet build game/PanzaDragoonVR.csproj` gives 0 warnings and 0 errors. `tools/build-quest.sh` built, installed and started the app. The APK lists `PdzDecoding.dll` and no disc data (only `uid_cache.bin` and Kotlin's `DebugProbesKt.bin` end in `.bin`). The headset logged `PDZ-FPS target=90 avg=90.0` and no shader errors. Godot generated `game/Logic/AimTest.cs.uid`, which belongs in the commit as the other `.uid` files do.
- Not yet done: the author's look in the headset (the ring orange-red over each of the six cubes, white off them).

## Plan Change Log

## Review Triage Log

Quick lens, one pass: 1 low patched; 1 not a code finding.

| Finding | Verdict | Route | Evidence |
|---------|---------|-------|----------|
| `game/Main.cs:39` lost the space in `Gun =>GetNode` | low | patch | Space restored, as at the baseline. |
| The headset criterion (the colour over each cube) not yet met | -- | author | The author's check, asked at the end of the build. |

## Verification

**Commands:**
- `tools/test.sh` -- expected: all pass
- `dotnet build game/PanzaDragoonVR.csproj` -- expected: 0 warnings, 0 errors
- `tools/build-quest.sh` -- expected: installs and starts; the APK lists `PdzDecoding.dll` and no disc data

**Manual checks (if no CLI):**
- Headset (the author): the reticle turns orange-red over each of the six cubes and white off them; 90 Hz.
- 2026-11-19, the author in the headset (`4aa4857`): "lgtm", on the reticle turning orange-red over the cubes and white off them. The log read `PDZ-FPS target=90 avg=90.0`.
