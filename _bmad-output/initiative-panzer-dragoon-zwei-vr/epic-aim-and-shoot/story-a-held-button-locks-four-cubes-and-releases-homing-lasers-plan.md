---
title: 'A held button locks four cubes and releases homing lasers'
type: 'feature'
ticket: '7'
created: '2026-11-27'
status: 'done'
baseline_revision: 'baa8a2ccb1425bb2ffc31d699ea573c7e5c680c6'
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

**Problem:** The player can shoot cubes one bolt at a time (5.6), but the epic's outcome is a full lock-on volley destroying four cubes (CAP-8, Done when 4), and it is milestone 6's clip.

**Approach:** Rez style, on the left controller's top (index) trigger, the gun's own: a press fires one bolt at once; held past a short delay, it locks each cube the reticle passes over, up to four, each marked by a clone of the reticle that follows its cube; releasing sends one homing laser from the gun to each lock, which destroys it on arrival. The locks and the lasers are engine-free in `game/Logic/` and tested; the game reads the trigger, feeds the reticle's pick and the cubes, draws the marks and the lasers.

**Decision (author, 2026-11-27):** lock-on is on the top trigger, not X, replacing the epic's decision of 2026-11-14; and, so the bolts do not destroy the cubes being locked, a press fires one bolt and holding locks, Rez style, in place of 5.6's eight bolts a second while held. That goes against 5.6's frozen Always ("8 shots a second while held"), so the change to the rapid fire is its own commit naming this decision, recorded in 5.6's Plan Change Log. Rapid shots are then as fast as the player presses.

## Boundaries & Constraints

**Always:**
- A lock is taken from the reticle's own pick (`_aimedCube`, 5.5), so a cube locks exactly when the ring turns orange-red over it. Each cube locks at most once; a cube with a laser on its way cannot be locked again until that laser lands.
- The trigger: a press fires one bolt at once, through 5.6's `RapidFire` (bolts, range, hits, pool unchanged), and holding fires no more. Held for 0.25 s (built in) it starts locking; a press released sooner only fired its bolt. Pressing again fires at once.
- At most four locks; a fifth cube crossed while four are held is ignored.
- A lock is lost when its cube is destroyed before the release (by a bolt); its mark goes, and its place is free for another cube.
- Releasing the trigger fires one laser per lock, all at once, from the left controller's aim point; the locks clear. Release with no locks fires nothing.
- The trigger is read only while focused and the left controller is tracked. Losing either while held drops the locks without firing, since the hand's position is stale.
- Each lock mark is made by the same code that makes the reticle (one shared builder of the ring's quad and material), tinted the over-target orange-red, facing the head, at the reticle's distance on the line from the head to its cube (at the cube if nearer), so it looks the reticle's size sitting on the cube, every frame.
- The lasers always hit: each flies a curve from the aim point to its cube's current position, ending there after a fixed flight time, leaving along the barrel and fanned out sideways so the four are told apart. A laser whose cube is destroyed before it lands (by a bolt) is spent without effect.
- Built-in constants, not tuning settings (epic decision): the 0.25 s hold, 4 locks, the lasers' flight time 0.6 s, their fan.
- Lasers drawn bright and unlit, a colour other than the bolts' (cyan), a short trail along their curve, the author's own shapes, from fixed pools so nothing is allocated a frame.
- Tested in `GameLogic.Tests`, with `Subject_Behaviour` names.

**Never:**
- No sound (5.9 is the gunshot only; lasers stay silent), no hit effect beyond the cube vanishing.
- No Godot physics, ray casts or collision shapes.
- No input on the right controller; A, B and its stick stay the tuning list's. No input on X.
- No tuning setting or asset ID.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Tap | Trigger pressed, released 0.1 s later | One bolt on the press; no locks; no lasers | None |
| Hold | Trigger held 1 s, the pick on no cube | One bolt on the press, no more | None |
| Too soon | Trigger held 0.1 s, the pick on cube 2 | Not locked yet | None |
| Lock | Held past 0.25 s, the pick goes to cube 2 | Cube 2 locked | None |
| No double | Held, the pick leaves cube 2 and returns | Still one lock on cube 2 | None |
| Four | Held, the pick crosses five cubes in turn | The first four locked; the fifth not | None |
| Lost | Cube 2 locked, then not present | Lock gone; a fourth cube can still lock | None |
| Pick while released | Trigger up, the pick on a cube | No lock | None |
| Release | Three locks, the trigger released | Three lasers, one per cube; no locks | None |
| Empty release | No locks, the trigger released | No lasers | None |
| Landing | A laser's flight time has run | Its cube destroyed; the laser spent | None |
| Target moves | The cube moves during the flight | The laser ends at the cube's position as it lands | None |
| Target gone | The laser's cube destroyed mid-flight | The laser spent; nothing destroyed | None |
| In flight | A cube with a laser on its way, held, the pick on it | Not locked | None |
| Lost aim | Locks held, focus or tracking lost | Locks dropped; no lasers | None |

</frozen-after-approval>

## Code Map

- `game/Main.Reticle.cs` -- `StartReticle` builds the ring's `ShaderMaterial` and quad; split that into a builder the marks reuse (each mark its own material instance for its tint, or one shared orange-red material). `_aimedCube` is the pick to lock from; `PlaceReticle`'s head-facing basis (lines 110-120) is the one the marks need, so share it.
- `game/Logic/ReticlePlacement.cs` -- `Radius` (6 m), `Size`: the mark's distance and size.
- `game/Logic/RapidFire.cs` -- the pattern for the new logic: fixed arrays, `Span<bool>` presence and hits, `ReticlePoint`s, built-in constants. Change only `Trigger` (one shot on the press, none while held) and drop `ShotsPerSecond` and the repeat; `Fire`, `Advance`, `MaxBolts` stay. Its tests in `tests/GameLogic.Tests/RapidFireTests.cs` for the repeat become tests of one shot per press.
- `game/Main.Shots.cs` -- how the left controller is read (focus, tracking, `IsButtonPressed`), the cube arrays filled from the flock, `Cubes.Destroy(i)`, a `TopLevel` pool drawn from the logic. Follow it in a new `game/Main.LockOn.cs`.
- `game/Main.cs` -- `_Ready` (`StartShots()` after `StartReticle()`) and `_Process` (`DriveShots` after `PlaceReticle`): add the lock-on after the shots; update the class summary and `_Process`'s.
- `game/CubeFlock.cs` -- `CentreOf`, `IsPresent`, `Destroy`; nothing to add.
- `tools/README.md:120` -- the line on what to expect in the headset says "streams ... eight a second"; it becomes a press for a bolt, a hold to lock, a release for the lasers.
- `_bmad-output/.../epic-aim-and-shoot/story-the-top-trigger-fires-rapid-shots-plan.md` -- 5.6's plan: a Plan Change Log entry naming the decision.

## Tasks & Acceptance

**Execution:**
- [x] `game/Logic/RapidFire.cs`, `tests/GameLogic.Tests/RapidFireTests.cs`, 5.6's plan's Plan Change Log, the README line's fire rate -- one bolt per press (the decision's own commit).
- [x] `game/Logic/LockOn.cs` -- the hold timer, the locks (take from a pick once held past 0.25 s, cap, no double, lost on destroy, release into lasers, drop) and the lasers (flight, curve point and direction for drawing, land and report the cube, spent on a gone cube).
- [x] `tests/GameLogic.Tests/LockOnTests.cs` -- every row of the matrix the logic decides (all but where "Lost aim" reads the controller; the drop itself is tested).
- [x] `game/Main.Reticle.cs` -- the shared ring builder and head-facing basis.
- [x] `game/Main.LockOn.cs` (new partial) and `game/Main.cs` -- read the trigger as `Main.Shots.cs` does, lock, place the marks, fire, draw the lasers, destroy; summaries.
- [x] `tools/README.md` -- the headset line names the hold and the lasers.

**Acceptance Criteria:**
- Given the headset, when the author taps the top trigger, then one bolt flies per press; when they hold it and sweep the reticle over four cubes, then each gets a ring that stays on it as it flies; when it is released, four cyan lasers curve out from the gun and each destroys its cube, the four returning about 4 s later; the log reads `PDZ-FPS target=90` with an average of about 90.
- Given that build, when the author records a clip of a full volley, then it is milestone 6's clip.
- Given `tools/test.sh`, when it runs, then every suite passes.

## Implementation Notes

- The rapid-fire change is its own commit, `9785e2b` ("feat: a press of the top trigger fires one bolt"), naming the decision, with 5.6's Plan Change Log entry. `RapidFire.Trigger` now takes only whether the trigger is held (the time it took is no longer needed); `ShotsPerSecond` and the repeat are gone.
- `LockOn` (`game/Logic/LockOn.cs`): `Trigger(held, seconds, pick, present)` loses the locks on gone cubes, then locks from the pick once held 0.25 s since the press, and returns true on the frame the trigger is let go; the game then calls `Release(origin, barrel, up)`, which fires one `Laser` per lock (in lock order, fanned up-left, up-right, down-left, down-right) and clears the locks. `Drop()` clears the locks and forgets the trigger, so no release follows and a press held again starts its delay afresh; the lasers in flight fly on. `Advance(seconds, present, landed)` spends a laser whose cube is gone and lands the rest at 0.6 s. `MarkAt(head, cube)` gives the mark's place. `Laser.PointAt` and `DirectionAt` are the Bézier and its derivative to the cube's centre as passed.
- The laser pool is `LockOn.MaxLasers` = 8, not 4: a second volley can be locked and released while the first is still flying (each cube has at most one laser on its way, so with six cubes it never fills). A built-in constant beside the plan's, not a tuning setting. `BarrelReach` (3 m) and `Fan` (1.5 m) are the design notes' values.
- Each frame the lock-on runs after the shots: the lasers move first and the cubes they land on are destroyed, then the trigger, so a cube a bolt or a laser has just destroyed is not locked. The reticle, the shots and the lock-on share `FillCubes`, and the shots and the lock-on share `CanReadLeftHand` (focus and tracking).
- `Main.Reticle.cs`: `BuildRing(name, tint)` builds the ring's quad and its own material over one shared shader, used by the reticle and the four marks; `FacingHead(at, camera)` is the head-facing basis both use. The marks are tinted `ReticleOnTarget`.
- Each laser is drawn as a trail of 5 cyan unlit sticks covering 15% of its flight behind its head (shorter as it leaves the gun), from a pool of `MaxLasers * 5` built once.
- The epic's decision of 2026-11-14 (lock-on on X) still reads as written in `epic-aim-and-shoot.md`; this plan's decision replaces it, but the epic was not edited.
- Verified: `tools/test.sh` all pass (Python 108; GameLogic 448, with 30 new lock-on tests; Decoding 294); `dotnet build game/PanzaDragoonVR.csproj` 0 warnings, 0 errors; `tools/build-quest.sh` built, installed and started, the APK lists `PdzDecoding.dll` and no disc data, and the log read `PDZ-FPS target=90 avg=90.0` with nobody wearing the headset. The headset checks (a tap, a hold and sweep locking four, the lasers destroying them, the milestone 6 clip) are the author's and not made yet.

## Plan Change Log

## Review Triage Log

Quick lens, one pass: 5 low patched; 1 false.

| Finding | Verdict | Route | Evidence |
|---------|---------|-------|----------|
| The spec's CAP-8 success still says a face button locks and the trigger fires rapid shots | low | patch | Spec line updated with the 2026-11-27 decision. The epic's 2026-11-14 note and Done when 4 are a ticket file, left for `bmad-ticket`. |
| `LockOnTests` `ACubeWithALaserOnItsWay_IsNotLocked`: its tail only repeats the absent-cube test | low | patch | Tail deleted; the in-flight half stays. |
| `LockOnTests` `ACubeWhoseLaserHasLanded_CanBeLockedAgainOnceBack` never takes the cube away | low | patch | The cube is now absent for a held frame (no lock), then back and locked. |
| `RapidFireTests.cs:2`: `System.Collections.Generic` unused | false | reject | Still used by the `HashSet<float>` in `AShotAtTheCap_IsDroppedAndNoneInFlightLost`; removing it fails the build (CS0246). |
| `Main.Reticle.cs`: the ring shader in a static field outlives `Main` | low | patch | Now an instance field, made in `StartReticle` before `StartLockOn`. |
| `FillCubes` in `Main.LockOn.cs`, away from the arrays it fills and its first caller | low | patch | Moved unchanged to `Main.Reticle.cs` beside the arrays. |

## Design Notes

The laser's curve is a quadratic Bézier, recomputed each frame so it follows the cube: start `S` the aim point at release, control `C = S + barrel * 3 m + fan_k`, end `E` the cube's centre now; position at `t = elapsed / 0.6 s`. `fan_k` is one of four sideways offsets of about 1.5 m, perpendicular to the barrel (up-left, up-right, down-left, down-right in the barrel's frame, taken from the hand's basis at release). At `t >= 1` the laser lands. The logic stores `S`, `C` and the cube index; the game passes the cubes' centres each frame.

## Verification

**Commands:**
- `tools/test.sh` -- expected: all pass
- `dotnet build game/PanzaDragoonVR.csproj` -- expected: 0 warnings, 0 errors
- `tools/build-quest.sh` -- expected: installs and starts; the APK lists `PdzDecoding.dll` and no disc data

**Run (2026-11-27, after the review's patches):** `tools/test.sh` all pass (Python 108, GameLogic 448, Decoding 294); `dotnet build game/PanzaDragoonVR.csproj` 0 warnings, 0 errors; `tools/build-quest.sh` built, installed and started (status 0); the APK lists `PdzDecoding.dll` and no disc data; the headset's log showed `PDZ-FPS target=90 avg=90.0` with nobody wearing it. The headset check below is the author's and not yet made.

**Manual checks (if no CLI):**
- Headset (the author): a tap fires one bolt; holding and sweeping locks up to four cubes, each ringed; releasing sends four lasers that destroy them; 90 Hz; the milestone 6 clip recorded.
- 2026-11-27, the author in the headset (`83a4bcd`): "that looked fucking brilliant", on the tap, the hold and lock, and the volley of lasers. The log read `PDZ-FPS target=90 avg=90.0` throughout the play before the headset was taken off (one reading of 90.1, none lower). Not yet confirmed: the milestone 6 clip.
- 2026-11-27, the author: "I didn't try 6 but I trust it for now", marking 5.7 done. Not made: the milestone 6 clip of a full volley.
