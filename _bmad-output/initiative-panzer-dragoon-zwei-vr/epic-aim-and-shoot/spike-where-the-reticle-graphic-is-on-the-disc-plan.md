---
title: 'Where the reticle graphic is on the disc'
type: 'chore'
ticket: '12'
created: '2026-11-27'
status: 'built'
baseline_revision: 'c005852f0e589d092e99146a5bb939fbefa35c7b'
route: 'full'
route_source: 'auto'
risk: 'high'
review: 'quick'
review_source: 'pinned'
lenses_ran: ['quick']
review_loop_iteration: 0
context:
  - '{project-root}/AGENTS.md'
  - '{project-root}/_bmad-output/initiative-panzer-dragoon-zwei-vr/spec-panzer-dragoon-zwei-vr/zwei-disc-formats.md'
---

<frozen-after-approval reason="human-owned intent — do not modify unless human renegotiates">

## Intent

**Problem:** Story 13 must extract the game's own aiming reticle, a round white ring shaped like bone, from the player's disc, but nobody knows which file holds it or in what format: by eye it is not among the `COMMON` or `E03CMN` textures already decoded. CAP-6 asks for the game's own graphic.

**Approach:** A spike, as the floor and canopy spike was. The Episode 3 save state shows the reticle on screen, so VDP1 drew it that frame: walk the state's VDP1 command list to the sprite drawn there, take its pixels, colour mode and palette from VDP1 VRAM and colour RAM, then trace those bytes back to a disc file, by byte search, then the code that loads them (Ghidra headless), and only if both fail with Mednafen's debugger run by the author. Also find the lock-on marker if it is a separate sprite. Prove each finding by a byte comparison that could have failed, write it into `zwei-disc-formats.md`, and decode it to a PNG under `extracted/` for the author to recognise.

## Boundaries & Constraints

**Always:**
- A finding is "confirmed" only when bytes from the disc equal the save state's (pixels, palette); otherwise a "lead" with what it rests on, as the notes already mark things.
- Everything read from the disc or the state, and anything decoded, stays under `extracted/` (git-ignored). Only the author's own scripts, tests and notes are committed; the notes give offsets, sizes and layouts, never the image.
- Work on GS-9049 V1.001 (`rom/JP/`); check the PAL ISO too when a finding is confirmed, and say where offsets differ.
- Time box: stop after three working sessions' worth of effort without a confirmed source, write up what was ruled out and bring it to the author.

**Never:**
- No change to `lib/PdzDecoding`, the game, the asset contract or the manifest: extracting for real is story 13.
- No guessing presented as fact; no downloading other people's extracted assets.

</frozen-after-approval>

## Code Map

- `extracted/state_e03/` -- the Episode 3 save state unpacked by `tools/mednafen_state.py`, in Saturn byte order: `VDP1_VRAM.bin` (512 KB: the command table from 0, then sprite pixels and colour tables), `VDP2_CRAM.bin`, `WorkRAMH.bin`, `WorkRAML.bin`, and `preview.png`, where a small ring is drawn near the screen's centre (about x 150, y 80 of 302x240, yellow-green in that frame: the colour may come from its palette or a lock-on state).
- VDP1 commands are 32 bytes: CMDCTRL (end bit 0x8000, jump mode, command 0 normal / 1 scaled / 2 distorted sprite), CMDLINK, CMDPMOD, CMDCOLR, CMDSRCA, CMDSIZE, then the corner words. CMDSRCA and CMDCOLR are VRAM addresses divided by 8; size as in `zwei-disc-formats.md`'s Textures section; the colour modes and the mode 4 / mode 0 palette rules are there too.
- `tools/cgb_textures.py` -- decodes VDP1 textures in each colour mode from `.CGB` bytes and `.MDB` records: reuse its pixel decoding for the state's sprite. `tools/plane_probe.py` -- the pattern for a probe script that unpacks, compares with the state and writes under `extracted/` (f-strings, epic-era error rules: `plane_probe: error: ...`, exit 1), with `tests/tools/test_plane_probe.py` testing it on hand-built bytes; its LZ77 unpacker may be needed if the sprite is packed.
- `extracted/disc/` -- the JP disc's files from `tools/saturn_disc.py`. `EPISODE3.PRG` loads at 0x06080000, `1ST_READ.PRG` at 0x06008000; `COMMON.CGB`/`.DAT` and the other `COMMON.*` are candidates, as is the high-entropy region of `EPISODE3.PRG`.
- Ghidra headless: `~/.local/bin/ghidra-headless`, project `extracted/ghidra/zwei.gpr`. Mednafen: `tools/mednafen/run.sh` on the host via `flatpak-spawn --host`.
- `zwei-disc-formats.md` -- the Files table, and a new section of its own for the reticle; its Next list.

## Tasks & Acceptance

**Execution:**
- [x] `tools/sprite_probe.py` (new) -- walk the state's VDP1 command list, list the sprites with their screen box, mode, size and source, and pick the reticle by its place and size; decode its pixels with its palette to a PNG under `extracted/`; and search the disc's files for its pixel bytes (and the colour table, for mode 1). If it is not found plain, trace the load with Ghidra (who writes its VRAM address) and try the LZ77 unpacker on candidate streams; once found, decode it from the disc and compare with the state, on both discs.
- [x] `tests/tools/test_sprite_probe.py` (new) -- the command-list walk and any decoding it adds, on hand-built bytes.
- [x] (Not needed: static work found the source.) If static work stalls: write the author a step-by-step Mednafen debugger session (a write watch on the sprite's VDP1 VRAM address), run it with them, record what it shows.
- [x] `zwei-disc-formats.md` -- a Reticle section: the file, offset, size, colour mode and palette, packing, the lock-on marker (separate or not), PAL differences, each marked confirmed or lead with evidence; what was ruled out; the Files table and Next list updated.

**Acceptance Criteria:**
- Given the notes, when read, then the reticle's source, format and palette are each named and marked confirmed (with the byte comparison) or lead, or the ruled-out paths are listed.
- Given `tools/sprite_probe.py` on the JP disc, when it runs, then it writes the reticle as a PNG under `extracted/` only, and the author recognises it as the game's reticle.
- Given the findings, when presented, then the author confirms what story 13 extracts, and entry 13's `unknown` is replaced by the answer (through `bmad-ticket`, after the build).
- Given `tools/test.sh`, when it runs, then every suite passes.

## Implementation Notes

- Found in one session, by the state's command list and a byte search: the reticle is `COMMON.CGB` 0x49C0 (24x22, colour mode 1, colour table at 0x5420 in the same file, stored plain), one of four frames listed at `1ST_READ.PRG` 0x58C9C (PAL 0x58D1C). Confirmed against the state on both discs: `COMMON.CGB` at VDP1 VRAM 0x10000, the pixels, the colour table, the command words and the Gouraud table. The yellow-green is a Gouraud tint from four tables before the list, not in the sprite.
- The lock-on marker is a separate sprite, `COMMON.CGB` 0x3F40 (24x24, colour table 0x5760), from the literal pool at `1ST_READ.PRG` 0xDB62 (PAL 0xDBA2): a lead from code only, as the state has no lock.
- The Mednafen session was not needed.
- `sprite_probe.py`'s usage error is `sprite_probe: error: expected <disc image> <out_dir> <state_dir>; -h prints the usage`, not `plane_probe.py`'s `error: usage: ...`, which AGENTS.md lists as an exception not to copy.
- `tools/README.md` gained a paragraph for the probe and a mention in the Python tests' list.
- Waiting on the author: recognising `extracted/sprite-probe-jp/sheet.png` (frames 0 to 3, the state's sprite, the marker), confirming what story 13 extracts, and entry 13's `unknown` through `bmad-ticket`.

## Plan Change Log

## Review Triage Log

Quick lens, one pass: 1 medium and 6 low patched; 1 not a code finding.

| Finding | Verdict | Route | Evidence |
|---------|---------|-------|----------|
| `sprite_probe.py`: the reticle was picked by its command words equalling a record, then "equal to the record" printed untested; the notes' confirmation rested on it | medium | patch | Picked by place and size alone (a scaled sprite 16 to 32 px, nearest the centre), the record found by its pixel address, the five words compared with `compare()`, which can print "differs" and exit 1. |
| The plan's disc-wide byte search not done; only `COMMON.CGB` compared | low | patch | `search_files()` searches every file for the pixels and colour table; found only in `COMMON.CGB` at 0x49C0 and 0x5420, on both discs. |
| Pixel and colour lengths assume colour mode 1 unchecked | low | patch | `require_mode_1()` for the reticle and the marker; other modes are an error. |
| Zoom-point scaled sprites' screen box mixed a width into x | low | patch | Box from the zoom point with XB/YB as the size; tests added. |
| Notes marked Ghidra-only points "Confirmed by code", against this plan's rule | low | patch | Now leads naming their code; "confirmed" kept for the byte comparisons the probe repeats. |
| Notes' date not moved | low | patch | 2026-11-27. |
| CMDPMOD 0x148C decode left out bit 0x400 | low | patch | User clipping added. |
| Acceptance 2 and 3 (the author recognises the PNG; story 13's scope and entry 13's `unknown`) | -- | author | Asked at the end of the build. |

## Verification

**Commands:**
- `tools/test.sh` -- expected: all pass
- `python3 tools/sprite_probe.py ...` on the JP track and the PAL ISO -- expected: the state's sprite bytes equal the disc's ("identical"), PNGs under `extracted/` only
- `git status --short` -- expected: nothing under `rom/` or `extracted/`, no image

**Run (2026-11-27, after the review's patches):** `tools/test.sh` all pass (Python 125, GameLogic 448, Decoding 294); `sprite_probe.py` on the JP track and the PAL ISO exits 0 with every comparison "identical"; `git status` shows nothing under `rom/` or `extracted/` and no image.

**Manual checks (if no CLI):**
- The author looks at the PNG and recognises the reticle (and the lock-on marker, if separate).
- 2026-11-27, the author on `extracted/sprite-probe-jp/sheet.png` (`d0e0cee`): "yes they look right", recognising the reticle's frames and the marker; "extract all 4", deciding that story 13 extracts all four frames. Entry 13's `unknown` is replaced by the answer and the decision is in its notes.
