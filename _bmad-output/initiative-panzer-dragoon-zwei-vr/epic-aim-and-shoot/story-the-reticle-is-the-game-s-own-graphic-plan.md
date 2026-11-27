---
title: 'The reticle is the game''s own graphic'
type: 'feature'
ticket: '13'
created: '2026-11-27'
status: 'built'
baseline_revision: 'a1dbdd049b490e74f0667227e5cbb26049a83a7e'
route: 'full'
route_source: 'auto'
risk: 'medium'
review: 'quick'
review_source: 'pinned'
lenses_ran: ['quick']
review_loop_iteration: 0
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/_bmad-output/initiative-panzer-dragoon-zwei-vr/spec-panzer-dragoon-zwei-vr/asset-contract.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** The reticle is a ring the game draws (5.1), but CAP-6 asks for the game's own graphic. Spike 12 found it: four colour mode 1 sprites in `COMMON.CGB`, listed in `1ST_READ.PRG`'s frame list (`zwei-disc-formats.md`, Reticle and lock-on marker).

**Approach:** The extractor writes the four frames as PNG images under new IDs; the game draws them as the reticle and its lock marks in place of the drawn ring, which stays as the placeholder when the folder has none.

**Decisions (author, 2026-11-27):**
- IDs `hud.reticle_0` to `hud.reticle_3`, one PNG per frame at its own size, under a new prefix `hud.` (the player's sights and screen furniture).
- Frame 0 is the reticle at rest, tinted orange-red over a cube as 5.5 tints it. While the trigger is held past 5.7's hold (locking), the reticle steps up through frames 1 to 3, untinted, and back down after the release, as the disc's code does (a lead). Lock marks show frame 3, untinted.
- The game drawing the disc's reticle goes against 5.1's frozen "a shape the game draws itself", on the author's word of 2026-11-15; that change is its own commit, naming the decision.

## Boundaries & Constraints

**Always:**
- The library finds the frame list by its shape, not by offset (as `tools/sprite_probe.py` does), so both discs work; frames decoded with `Textures.DecodeMode1`'s rules (index 0 transparent), written with `PngWriter`; byte-identical on the PC and the headset.
- A disc whose reticle cannot be read (no `1ST_READ.PRG` or `COMMON.CGB`, no list, a frame outside the file, not mode 1) still extracts everything else; the extractor's end line ends `no reticle: <reason>`, with a launch-table row and board line as the floor and canopy and the dragons have.
- The four IDs are an all-or-nothing set in the game: any frame missing or unreadable, and the drawn ring is used for all (with the usual problem lines from the asset folder).
- The extractor's version rises 0.5 to 0.6 in every place AGENTS.md lists, as do the contract's IDs table (new prefix), What-extraction-writes table and the launch table.
- The reticle quad keeps its size and place; each frame keeps its own aspect (they differ in height), centred where the ring was.
- Frame stepping: one frame each 1/30 s, a built-in constant, engine-free in `game/Logic/` and tested.
- Tests: `Decoding.Tests` build their own small disc with a `1ST_READ.PRG` and `COMMON.CGB` in the spike's format and check the four images and the failure notice; `GameLogic.Tests` cover the stepping and the new left-out line.

**Never:**
- No disc bytes in git, tests or notes; values measured from the disc (offsets, sizes, counts) are fine.
- No lock-on marker sprite (the author's decision); no change to the aim, the shots or the lock-on rules.
- No tuning setting.

## I/O & Edge-Case Matrix

| Scenario | Input / State | Expected Output / Behavior | Error Handling |
|----------|--------------|---------------------------|----------------|
| Both discs | `pdz-extract` on JP and PAL | Four PNGs, same bytes from both | None |
| No list | `1ST_READ.PRG` without a frame list | Rest extracted; `no reticle: <reason>` | Notice, not a failure |
| Missing file | No `COMMON.CGB` | As above | Notice |
| Bad frame | A record pointing outside `COMMON.CGB`, or not mode 1 | As above | Notice |
| One frame missing | Folder lists three of the four | Drawn ring, problem line for the missing one | Placeholder |
| At rest | Not locking, off a cube | Frame 0, white | None |
| Over a cube | Not locking | Frame 0, tinted orange-red | None |
| Locking | Held past the hold | Frames 1, 2, 3 at 1/30 s each, then 3 | None |
| Released | After locking | Steps back down to 0 | None |

</frozen-after-approval>

## Code Map

- `lib/PdzDecoding/Extraction.cs` -- `Run` (:208): add the reticle beside the floor and canopy (:225, PNGs :266-271) with its own `(value, Notice)` pair; `ExtractionResult` (:45-48) gains `ReticleNotice`; `PlaneLine`/`DragonLine` (:120-123) and `Details` (:91-114) the model for a `ReticleLine`; `AssetCount` (:57); `Version` (:158).
- `lib/PdzDecoding/Dragons.cs:155-190` -- the pattern for reading `1ST_READ.PRG` (`disc.Find`, `ReadFile`, a missing file as a notice). `Textures.DecodeMode1` (Textures.cs:139), `Rgb555` (:278), `PngWriter.Encode` (PngWriter.cs:19).
- `tools/sprite_probe.py` -- `find_frame_lists` (:111) and the record layout: the reference for a new `lib/PdzDecoding/Reticle.cs`. `zwei-disc-formats.md` -- the record's field order (not VDP1's).
- `game/AssetIds.cs:12-25` -- add four constants. The asset rules check only ID syntax; no change to `manifest.py` or the shared cases.
- `game/Logic/ExtractionLines.cs:97-112` -- `NoFloorAndCanopy`, `NoDragons`, `LeftOut(...)`: add `NoReticle` and a third notice; called from `game/DiscExtraction.cs:214`, applied in `game/Main.Extraction.cs:43-46`; tests in `ExtractionLinesTests.cs:124-152`.
- `game/Main.cs` -- `LoadAssets` (:153-189) loads images with `assets.Image(...)`; `ShowAssets` (:106) passes them on.
- `game/Main.Reticle.cs` -- `BuildRing` (:86) and the `tint` shader (:59); the marks (`game/Main.LockOn.cs`) use it too. A textured variant samples the frame's image where the shader draws the ring; the lock-on's locking state comes from `LockOn` (held past `HoldSeconds`).
- `asset-contract.md` -- IDs table (:98-109), extracted-asset tables (:124-150), What extraction writes (:182+, manifest example :192, :47), launch rows (:329-332), board rule (:220).
- Version places: `Extraction.cs:158`, `PdzDecoding.csproj:11`, `Manifest.cs:35`, `tools/README.md:534`, the contract (:47, :192), `ExtractionModesTests.cs`, `Decoding.Tests/ExtractionTests.cs:360`, `tests/Decoding.Tests/expected/fixed-disc-manifest.json`.
- `tools/compare-headset.sh` -- compares the headset's files with the PC's byte for byte; nothing to change.

## Tasks & Acceptance

**Execution:**
- [x] `lib/PdzDecoding/Reticle.cs` (new), `Extraction.cs`, version places, `Decoding.Tests` -- find, decode and write the four frames; the notice; the version rise.
- [x] `game/Logic/ExtractionLines.cs`, `game/DiscExtraction.cs`, `game/Main.Extraction.cs`, tests -- the left-out line.
- [x] `asset-contract.md`, `tools/README.md` -- prefix, IDs, tables, launch rows, version history.
- [x] (Own commit, naming the decision) `game/AssetIds.cs`, `game/Logic/ReticleFrames.cs` (new, the stepping) and tests, `game/Main.cs`, `game/Main.Reticle.cs`, `game/Main.LockOn.cs` -- load the four images, draw them as the reticle and marks, step them while locking.

**Acceptance Criteria:**
- Given `pdz-extract` on both discs, when it runs, then it writes the four `hud.reticle_*` PNGs, which the author recognises, and `tools/compare-headset.sh` reports identical after the headset extracts.
- Given the headset, when the author aims and locks, then the reticle is the game's own ring, orange-red over a cube, stepping to red while locking, the marks red, at 90 Hz; with the four IDs left out of the folder the drawn ring shows as before.
- Given `tools/test.sh`, when it runs, then every suite passes; the APK holds no disc data.

## Implementation Notes

- The list is the one list of eight records whose second four mirror the first four, among those `sprite_probe.py`'s shape rule finds; `COMMON.CGB`'s base is VRAM 0x10000 (a constant, from the state). On both discs the four PNGs equal `sprite_probe.py`'s frames pixel for pixel and are byte-identical between JP and PAL (list at 0x58C9C and 0x58D1C).
- Notices: `the disc has no 1ST_READ.PRG`, `the disc has no COMMON.CGB`, `1ST_READ.PRG holds no reticle frame list (...)`, `1ST_READ.PRG holds <n> reticle frame lists, not one`, `frame <i> (the record at 0x... of 1ST_READ.PRG) lies outside COMMON.CGB`, `... is colour mode <m> (CMDPMOD 0x...), not 1`. `ReticleLine` follows `DragonLine` in `Details()` and is its own line in `pdz-extract`.
- The whole-output hash now covers the reticle (the synthetic disc gains a list and `COMMON.CGB`); the recorded `.glb` samples were re-recorded because their `asset.generator` names the version (one byte each).
- One frame missing: the folder's usual lines apply (nothing for an unlisted ID, as the contract's table says); the game also logs one `PDZ-ASSETS` warning naming the missing frames. No new board line.
- Stepping: the first step after a change of way (from rest, or turning back part way) comes at once, then one each 1/30 s, as the disc's update steps on the update that sees the button. `LockOn.IsLocking` (held past `HoldSeconds`) is new, read-only; the lock rules are unchanged.
- The disc frames are sampled with linear filtering and mipmaps; the drawn ring's dark backing is not added behind them.

## Plan Change Log

- 2026-11-27, after the author's first look: on the author's word ("can we try it with a black edge around the colour parts?"), the disc's frames are drawn with a black edge one texel wide round their coloured parts, made in `ReticleSpriteShader` from the neighbouring texels' alpha; the tint colours the frame, not the edge. The extracted PNGs are unchanged.

## Review Triage Log

Quick lens, one pass: 1 medium and 2 low patched; 1 rejected; 1 not a code finding.

| Finding | Verdict | Route | Evidence |
|---------|---------|-------|----------|
| The game's drawing of the disc's reticle not yet its own commit | low | patch | Committed in two: the extractor, lines and docs first; the game's drawing second, naming the decision. The docs' lines on the drawing went in with the first, as one file each. |
| 5.1's plan does not name the decision its frozen Always is crossed by | low | patch | A Plan Change Log entry in 5.1's plan, in the drawing commit. 5.5's and 5.7's Nevers ("no asset ID") bound those stories' scope, not later ones: rejected for them. |
| `tools/README.md` "What the game uses": the chequered-placeholder sentence is wrong for the reticle frames | low | patch | The reticle frames named as the exception. |
| Transparent pixels' colour bleeds into a fringe under linear filtering and mipmaps | medium | patch | `AssetFolder.Image(..., fixAlphaEdges: true)` for the reticle frames only, `Image.FixAlphaEdges()` before the mipmaps; the PNG bytes unchanged. |
| Acceptance 1 and 2 (the author's look; `compare-headset.sh`) | -- | author | `compare-headset.sh` run on my side (below); the look is the author's. |

## Verification

**Commands:**
- `tools/test.sh` -- expected: all pass
- `dotnet build game/PanzaDragoonVR.csproj` -- expected: 0 warnings, 0 errors
- `pdz-extract` on the JP track and the PAL ISO into `extracted/` -- expected: four PNGs, identical between the discs
- `tools/build-quest.sh`, then `tools/compare-headset.sh` -- expected: installs and starts; identical; the APK lists `PdzDecoding.dll` and no disc data

**Run (2026-11-27, after the review's patches):** `tools/test.sh` all pass (Python 125, GameLogic 460, Decoding 310); `dotnet build` 0 warnings, 0 errors; `tools/build-quest.sh` installed and started (status 0); the APK lists `PdzDecoding.dll` and no disc data; the headset extracted the JP disc and logged `hud.reticle_0` to `_3` in use (24x22, 24x17, 24x22, 24x24); `tools/compare-headset.sh` with the JP cue: identical, 438 files, the manifest included. The implementer's `pdz-extract` runs: the four PNGs identical between the JP and PAL discs. The headset look is the author's and not yet made.

**Manual checks (if no CLI):**
- Headset (the author): the game's own reticle at rest, orange-red over a cube, stepping to red while locking, red marks; 90 Hz.
- 2026-11-27, the author in the headset (`e34a8ba`, then the black edge): "white at rest, turns orange on hover"; "didn't notice it step through colours on lock on", the step to red taking under a tenth of a second and following the orange-red tint, and then "don't worry about the stepping", accepting it as built; on the black edge, "edge looks fantastic". The log read `PDZ-FPS target=90 avg=90.0`. Not yet remarked on: the lock marks showing the red frame.
- 2026-11-27, the author (`cd48378`): "lgtm", on the lock marks showing the red frame with its black edge.
