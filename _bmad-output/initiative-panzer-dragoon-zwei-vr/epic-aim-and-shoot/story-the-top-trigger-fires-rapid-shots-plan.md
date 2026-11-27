---
title: 'The top trigger fires rapid shots'
type: 'feature'
ticket: '6'
created: '2026-11-19'
status: 'done'
baseline_revision: '8089aa19e659246eea1d4540d01f47a9307d6894'
route: 'full'
route_source: 'auto'
risk: 'medium'
review: 'quick'
review_source: 'pinned'
lenses_ran: ['quick']
review_loop_iteration: 0
context:
  - '{project-root}/AGENTS.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** The player can aim at the six cubes (5.1, 5.4, 5.5) but cannot shoot them. CAP-8 asks for rapid shots that destroy them; the epic settled on fast, visible bolts, not instant hits.

**Approach:** Holding the left controller's top (index) trigger fires bolts from the gun's grip along the barrel, a few a second. Each bolt flies straight; the first present cube it touches is destroyed (returning 4 s later, as 5.4 made it) and the bolt is spent. The fire rate and the bolts' flight and hits are engine-free in `game/Logic/` and tested; the game reads the trigger, feeds the cubes and draws the bolts.

## Boundaries & Constraints

**Always:**
- The ray is the reticle's: from the left controller's aim point along `Gun.Barrel`, read when each bolt is fired; a bolt then flies on its own, whatever the hand does.
- Built-in constants, not tuning settings (epic decision): 8 shots a second while held, the first on the press itself; bolts at 60 m/s; a bolt is spent once 20 m from where it was fired; a cube is touched when a bolt's path in a frame passes within 0.5 m of its centre, which is about the reticle's 4-degree reach at the cubes' 6 m to 8 m, so a cube the ring is orange over is one a bolt can hit.
- The hit is tested along the whole of a frame's move, not only at its end, so a fast bolt cannot jump through a cube. When a move passes more than one present cube, the one it reaches first is hit.
- A destroyed cube cannot be hit until it returns; a bolt passes through where it is.
- Bolts are drawn bright and unlit, small and long along their flight (about 3 cm across, 30 cm long), shapes of the author's own, from a fixed pool so nothing is allocated a frame; the logic caps the bolts in flight at the pool's size, and a shot fired at the cap is dropped.
- The trigger is read only while the session has the focus, as the tuning list is. Releasing it stops the stream; pressing again fires at once.
- Tested in `GameLogic.Tests`, with `Subject_Behaviour` names.

**Never:**
- No sound (5.9), no lock-on (5.7), no hit effect beyond the cube vanishing.
- No Godot physics, ray casts or collision shapes.
- No input on the right controller; its A, B and stick stay the tuning list's.
- No tuning setting or asset ID.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Press | Trigger goes down | One shot at once | None |
| Held | Held for 1 s | 8 or 9 shots in all, evenly spaced | None |
| Released and pressed | Released, pressed again 0.05 s later | A shot at the new press | None |
| Hit | A bolt's frame move passes 0.4 m from a present cube | That cube destroyed; the bolt spent | None |
| Miss | Passes 0.6 m from every cube | Nothing destroyed; the bolt flies on | None |
| Through in one frame | A move of 1 m whose middle is at the cube's centre | Hit | None |
| Two in the way | One move passes two present cubes | The nearer along the move hit; the other not | None |
| Destroyed cube | The cube in the way not present | Not hit; the bolt flies on | None |
| Range | A bolt 20 m from its start | Spent | None |
| At the cap | The pool full | The shot dropped; none in flight lost | None |
| No aim | Left controller not tracked, or not focused | No shots; bolts in flight fly on | None |

</frozen-after-approval>

## Code Map

- `game/Logic/AimTest.cs` -- the pattern: a static class of plain floats taking `ReadOnlySpan<ReticlePoint>` cubes and `ReadOnlySpan<bool>` presence; reuse those types for the bolts' hit test.
- `game/Logic/CubeFlight.cs` -- `Destroy(i)` (a no-op while destroyed), `IsPresent(i)`, `Count`. The shots call `Destroy` through the flock.
- `game/CubeFlock.cs` -- `CentreOf(i)` (global position), `IsPresent(i)`; add `Destroy(i)` passing to the flight. Its `_Process` advances the flight and places the cubes.
- `game/Main.Reticle.cs:122-132` -- already fills `_cubeCentres` and `_cubesPresent` from the flock each frame and computes the ray (`aim.Origin`, `Gun.Barrel`); the shots can share those arrays, or fill their own the same way. `_aimedCube` is 5.5's pick, not needed here.
- `game/Main.cs:80-91` -- `_Process`: add the shots after `PlaceReticle()`. `StartReticle()` is called only when OpenXR starts (`_Ready`); start the shots there too.
- `game/Main.TuningMenu.cs:51-58` -- how a controller is read (`IsButtonPressed`, the focused check). The left trigger in Godot's default OpenXR action map is `trigger_click` (bool) or `trigger` (float); use `trigger_click`.
- `game/Main.Reticle.cs:20-35` -- the reticle's unlit shader, a model for the bolts' look; a `StandardMaterial3D` with `ShadingMode = Unshaded` is enough.
- `tests/GameLogic.Tests/AimTestTests.cs` -- the test pattern.

## Tasks & Acceptance

**Execution:**
- [x] `game/Logic/RapidFire.cs` (or the like) -- the trigger's fire timing, and the bolts: fire, advance with the cubes and presence, report the cubes hit, spend, cap.
- [x] `tests/GameLogic.Tests/RapidFireTests.cs` -- every row of the matrix the logic decides (all but "No aim").
- [x] `game/CubeFlock.cs` -- `Destroy(i)`.
- [x] `game/Main.Shots.cs` (new partial) and `game/Main.cs` -- read the trigger, fire, advance, destroy, draw the pool; summaries.
- [x] `tools/README.md` -- the line on what to expect in the headset (line 120) names the trigger and the bolts.

**Acceptance Criteria:**
- Given the headset, when the author holds the left top trigger, then bolts stream from the gun towards the reticle and each cube they reach vanishes and comes back about 4 s later; releasing stops them; the log reads `PDZ-FPS target=90` with an average of about 90 while firing.
- Given `tools/test.sh`, when it runs, then every suite passes.

## Implementation Notes

- `game/Logic/RapidFire.cs`: `Trigger(held, seconds)` gives the shots due (one on the press, then one each 1/8 s held, from an accumulator so the spacing stays even); `Fire` adds a bolt unless `MaxBolts` (8, the pool's size; about 3 fly at once at 8 a second and 1/3 s of flight) are flying; `Advance` moves each bolt by its frame's move clipped at the 20 m range, tests the whole move as a segment against a 0.5 m sphere round each present cube, hits the one it enters first, and treats a cube hit this frame as gone for the bolts after it. `Bolt` exposes origin, unit direction and distance flown for drawing.
- `game/Main.Shots.cs`: the trigger counts as held only while focused, the left controller is tracked and `trigger_click` is pressed, so losing aim reads as a release and regaining it fires at once. Bolts are fired, then all are advanced in the same frame, against the flock's centres as of the last frame (as the reticle's aim test is). Drawn as an 8-stick pool of 3 cm by 30 cm unlit boxes, head at the bolt and tail back along the path, never longer than the way flown so a new bolt does not reach back through the hand. The pool is `TopLevel` children of `Main`.

## Plan Change Log

- 2026-11-27, decision (author): a press of the top trigger fires one bolt and holding fires no more, in place of the Always's "8 shots a second while held", so the bolts do not destroy the cubes being locked now that holding the same trigger locks them, Rez style (5.7, `story-a-held-button-locks-four-cubes-and-releases-homing-lasers-plan.md`, which also moves lock-on from X to this trigger). Rapid shots are as fast as the player presses. `RapidFire.ShotsPerSecond` and the repeat are gone and `RapidFire.Trigger` takes no time; bolts, range, hits and pool are unchanged. Its own commit.

## Review Triage Log

Quick lens, one pass: 1 low patched; 2 low rejected; 1 not a code finding.

| Finding | Verdict | Route | Evidence |
|---------|---------|-------|----------|
| `Main.Reticle.cs:25-27`: `_aimedCube`'s summary says the shots read it; they do not | low | patch | Summary corrected. |
| `Main.Shots.cs`: several shots due in one frame (after a long hitch) leave together as one bolt | low | reject | Only after a frame longer than 1/8 s; at 90 Hz a frame is 11 ms and one shot is due at most. The fix (backdating each extra shot) adds logic for a stall the player is already seeing. |
| `Main.Shots.cs:79-85`: the cube arrays are filled again after `PlaceReticle` filled them | low | reject | The plan allows it; `PlaceReticle` returns early when the hand is untracked, so sharing needs a restructure for no change in behaviour. |
| `tools/test.sh` not run by the reviewer | -- | none | Run on my side: all pass (below). |
| The headset criterion not yet met | -- | author | The author's check, asked at the end of the build. |

## Verification

**Commands:**
- `tools/test.sh` -- expected: all pass
- `dotnet build game/PanzaDragoonVR.csproj` -- expected: 0 warnings, 0 errors
- `tools/build-quest.sh` -- expected: installs and starts; the APK lists `PdzDecoding.dll` and no disc data

**Run (2026-11-19):** `tools/test.sh` all pass (Python 108, GameLogic 419, Decoding 294); `dotnet build game/PanzaDragoonVR.csproj` 0 warnings, 0 errors; `tools/build-quest.sh` built, installed and started (status 0), the APK lists `PdzDecoding.dll` and no disc data; the headset's log showed `PDZ-FPS target=90 avg=90.0` with nobody wearing it, no errors. The headset check below is the author's and not yet made.

**Manual checks (if no CLI):**
- Headset (the author): holding the left top trigger streams bolts at the reticle; the cubes they reach vanish and return; releasing stops; 90 Hz while firing.
- 2026-11-27, the author in the headset (`945d919`): "lgtm", on the bolts streaming from the gun to the reticle, the cubes they reach vanishing and returning, and releasing stopping them. Not made: the frame rate while firing. The headset's log held no `PDZ-FPS` lines by the time of the check; the only reading is the 2026-11-19 one above (`avg=90.0`, not firing).
