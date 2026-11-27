---
id: SPEC-panzer-dragoon-zwei-vr
companions:
  - milestones.md
  - stack.md
  - zwei-disc-formats.md
  - later-ideas.md
  - asset-contract.md
sources:
  - ../../brainstorm-panzer-dragoon-zwei-vr/milestone-roadmap.md
  - ../../brainstorm-panzer-dragoon-zwei-vr/research-notes.md
---

> **Canonical contract.** This SPEC and the files in `companions:` are the complete, preservation-validated contract for what to build, test, and validate. Source documents listed in frontmatter are for traceability — consult them only if you need narrative rationale or prose color this contract intentionally omits.

# Panzer Dragoon Zwei VR

## Why

A vision to realize: riding the dragon through Panzer Dragoon Zwei's forest level (Episode 3) in VR, with a full 360-degree view. It is a solo passion project and the author's first VR project. The target is a playable demo on Quest 3 within a year of 2026-10-06, shared on SideQuest on a bring-your-own-ROM basis, with progress worth a short clip at every step.

The work runs on two tracks. The **pipeline** track is a C# library that turns the player's own disc image into ordinary files: the game runs it once on the headset, and a PC command runs it for reverse engineering. The **flight** track is the game's scene and loader. They meet only at an external asset folder and its manifest.

## Capabilities

- **CAP-1: VR scene on Quest 3**
  - **intent:** The player can look all around a 3D scene in the headset.
  - **success:** A C# Godot APK runs on a Quest 3 at a steady 90 Hz, showing a ground plane, a sky and a grey cube flying around the player.
- **CAP-2: External assets**
  - **intent:** The game ships with only the author's own placeholder assets and nothing copyrighted. At runtime it replaces them, ID by ID, with assets from a known folder on the headset, and checks that folder against a manifest at launch.
  - **success:** The ground and sky of the CAP-1 scene are textured from the user's own example images copied into the folder. A file the manifest lists but the folder lacks is reported at launch. With an empty folder the scene still appears, on placeholders.
- **CAP-3: In-game extraction**
  - **intent:** At launch the game finds the player's disc image in its folder and extracts the demo's assets, writing them and the manifest into the same folder: once in release mode, on every launch in development mode.
  - **success:** With a disc image copied to the headset, the first launch extracts the Episode 3 images; in release mode later launches skip extraction, in development mode they extract again. The same images, written by the PC command, are recognisable by eye in a file explorer.
- **CAP-4: Forest floor and canopy**
  - **intent:** The player flies through the Episode 3 forest between the extracted floor and canopy.
  - **success:** In the headset the floor loops endlessly beneath the player and the canopy sits overhead with no parallax.
- **CAP-5: Riding the dragon**
  - **intent:** The player sits on the extracted dragon, where the game places its rider.
  - **success:** In the headset the wings are on either side, the head in front and the tail behind.
- **CAP-6: Reticle**
  - **intent:** The player aims a reticle by pointing the aiming-hand controller.
  - **success:** The reticle follows the hand at a fixed distance around the player and changes colour over a target. It is the game's own reticle graphic, extracted from the player's disc, with a ring of the game's own drawing until then (author, 2026-11-15).
- **CAP-7: Gun in hand**
  - **intent:** The player sees a gun where the aiming hand is.
  - **success:** A gun model tracks the controller: the gun the rider holds, extracted from the player's disc, with a grey gun of the game's own until then (author, 2026-11-11).
- **CAP-8: Shooting**
  - **intent:** The player destroys targets with rapid shots or lock-on lasers.
  - **success:** Grey cubes corkscrew around the player. The top trigger fires a shot at each press; holding it locks up to four targets, each marked by a cloned reticle, and releasing it fires homing lasers that destroy them, Rez style (author, 2026-11-27, in place of a held face button). A shot sounds from the gun: the disc's gunshot, or a royalty-free one until it is extracted (author, 2026-11-14).
- **CAP-9: Real enemies**
  - **intent:** The targets are the Episode 3 flying enemies extracted from the disc.
  - **success:** The CAP-8 lock-on volley destroys four extracted Zwei enemies in the headset.

Build order and track for each capability are in `milestones.md`.

## Constraints

- Nothing copyrighted goes into git or the APK: the disc image, extracted or decoded assets, BIOS files, the soundtrack.
- All Saturn-format knowledge lives in one C# decoding library, used by the game on the headset and by the PC command. The game's scene and loader read only standard formats (PNG, glTF) from the asset folder.
- The two tracks share only the external asset folder and manifest, as defined in `asset-contract.md`. Flight work runs on own example images and grey cubes, so it never waits on extraction.
- Extraction runs on the headset, at launch, from the player's own disc image.
- Accepted disc images: bin/cue (one `.bin` for all tracks or one per track, read through the cue sheet) and plain 2048-byte-sector ISO.
- One setting is development mode, set by a marker file in the asset folder (asset contract, Extraction): it keeps the disc image and re-extracts on every launch, so improved decoders take effect at once. In release mode the disc image is deleted after a successful extraction, and extraction does not run again for the same disc and the same extractor version.
- Platform is standalone Quest 3, Godot 4.7, with C# from the first line (`stack.md`).
- The known folder is the app's own `Android/data/<package>/files`. Quest's scoped storage rules out arbitrary `/sdcard` paths.
- The game stays on rails as in the original: the dragon always moves forward.
- No full-body IK. Hands are floating controllers or guns.
- Information lives in the world, not on a HUD. The radar is the one permitted HUD element.
- Original assets are used as extracted, however rough they look in VR. No upscaled or redrawn art.
- Floor depth and canopy height are tuning values, not fixed up front: a small `tuning.json` in the asset folder, edited on the PC and pushed to the headset, read at launch.
- Extracted images are checked by eye; there is no formal reference comparison.
- Rez Infinite is the reference for reticle and aiming feel.
- Every milestone ends in something that can be recorded in fifteen seconds.

## Non-goals

- Any episode other than Episode 3.
- Everything in `later-ideas.md`: health, berserk, steering, view turns, building the radar, sound other than the gunshot, real enemy flight paths, centipedes, the boss, a bundled release.
- A custom asset viewer. The file explorer is the viewer.
- Compressed disc images such as CHD.
- Dates for individual milestones.

## Success signal

- Within a year of 2026-10-06, a player who has copied their own disc image to the headset rides the dragon through the Episode 3 forest on a Quest 3 and destroys four real Zwei enemies with one lock-on volley. The repository and the APK contain no copyrighted content.

## Assumptions

- The Python scripts in `tools/` are prototypes for format research; finished decoders move into the C# library.
- The Japanese disc (GS-9049, V1.001) is the reference the decoders are built and checked against. Other discs are attempted, with unknown results.
- The disc image goes in the `disc/` subfolder of the app's files folder (asset contract, Extraction).
- The aiming hand defaults to left; the left/right option is post-demo.
- The no-HUD rule was the brainstorm coach's synthesis of the author's ideas and is treated as a constraint.
- The demo ends at milestone 7.

## Open Questions

- Answered 2026-10-25 (spike, ticket 2 of the Forest floor and canopy epic): the floor and canopy cells and maps are packed (LZ77) in `EPISODE3.PRG` and their palette is stored plain beside them; unpacked from the disc they equal the save state byte for byte, on the JP and PAL discs. See `zwei-disc-formats.md`, Floor and canopy. The author decided story 3.4 takes the planes' VDP2 settings as constants read from the save state (2026-10-25); the code that sets those registers is not traced.
- Mostly answered: the save state's colour RAM codes 0x000 to 0x4FF (the 256-colour textures' palette) are `EPISODE3.PRG`'s blocks named by the table at 0xE23C (ticket 2.3), and codes 0x600 to 0x77F are copied from 0x52C44 and 0x53244 by the planes' set-up code (confirmed by `tools/plane_probe.py`'s comparison with the state's colour RAM). Still open: which part of Episode 3 uses the other table, at 0x288, and where codes 0x780 up come from.
- `.MDB` geometry is worked out for the dragons and the rider (spike 2 of Riding the dragon, 2026-10-30; see `zwei-disc-formats.md`, Models), which unblocks CAP-5. Episode 3's models use a second layout with the same tree, drawn only in part, so some of CAP-9 is still to do (how `E03CMN`'s pieces are placed, and its mesh polygons, which the texture scan misses). The format the extractor writes is settled (binary glTF, see `asset-contract.md`); its conventions were confirmed against the dragon by story 4.6.
- Which of the ten dragon forms does the demo use? Form 9, `DRA09I` (author, 2026-10-30, story 7 of Riding the dragon).
- Answered 2026-11-09 (spike, backlog 18): the dragon's wing animation, like all its movement, comes from the form's own `.MTB`, which holds one pose per frame (Euler angles and a translation) for 24 of the 27 body nodes. The motions themselves are listed in 1ST_READ, 12 slots a form, and slot 0 is a wing beat in all ten forms (54 frames for form 9, `DRA09I`, which the save state is caught in). Six forms also swap in 15 wing shapes as they raise or lower their wings. See `zwei-disc-formats.md`, Motion. Still open: how many updates a second the game plays the frames at.
- What do the `EPISODE3.DAT` motion matrices drive, and are enemy flight paths recorded data or an algorithm?
- What is the reference for behaviour and timing before CAP-9, given that checking by eye only works for images?
- Does SideQuest accept a bring-your-own-ROM project?
