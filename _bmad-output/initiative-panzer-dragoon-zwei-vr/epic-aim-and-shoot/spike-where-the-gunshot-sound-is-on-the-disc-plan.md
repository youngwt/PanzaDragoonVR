---
title: 'Where the gunshot sound is on the disc'
type: 'chore'
ticket: '10'
created: '2026-11-28'
status: 'built'
baseline_revision: 'ea321a68bd39bdb2a54a54069ee60dba555117ad'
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

**Problem:** Story 11 must extract the game's own gunshot from the player's disc, but nobody knows how a `.SND` file holds its sounds, in what sample format and rate, or which one is the gun's shot. CAP-8 asks for the shot to sound from the gun, the disc's own once it is known.

**Approach:** A spike, as the reticle's and the floor's were. The `.SND` files are about the size of the Saturn's 512 KB sound RAM, and the Episode 3 save state holds the sound chip's state: compare the state's sound RAM with `EPISODE3.SND` and `COMMON.SND` to learn what loads where, then read the layout (the sound driver, its tone banks, each tone's start, length, bit depth, rate and loop) from the files, with the code in Ghidra or Mednafen's debugger run by the author only if needed. Find the gun's shot among the tones, decode it to a WAV under `extracted/`, and settle whether it is a plain sample or a voice the sound driver shapes (pitch, envelope, effects) so that a faithful copy would need the sound chip emulated.

## Boundaries & Constraints

**Always:**
- A finding is "confirmed" only by a byte comparison that could have failed (the files against the state's sound RAM); otherwise a "lead" with what it rests on. Which tone is the gun is confirmed by the author's ear.
- Everything read from the disc or the state, and anything decoded, stays under `extracted/` (git-ignored). Only the author's own scripts, tests (on hand-built bytes) and notes are committed; the notes give offsets, sizes and layouts, never the sound.
- Work on GS-9049 V1.001 (`rom/JP/`); check the PAL ISO when a finding is confirmed, and say where offsets differ.
- The notes say plainly whether story 11 is feasible as written (a plain sample written as a WAV in the contract's subset: PCM, 8 or 16 bits, mono or stereo, 8000 to 48000 Hz), and if not, what it would take.
- Time box: three working sessions without a candidate, then write up what was ruled out and bring it to the author.

**Never:**
- No change to `lib/PdzDecoding`, the game, the asset contract or the manifest: extracting for real is story 11.
- No guessing presented as fact; no downloading other people's rips of the soundtrack or effects.

</frozen-after-approval>

## Code Map

- `extracted/disc/*.SND` -- 17 files from 1,001 bytes (`AREAMAP.SND`) to about 479 KB; `COMMON.SND` (432,480 bytes), `EPISODE3.SND` (469,824), `E3BOSS.SND`. All under the 512 KB of sound RAM.
- `extracted/state_e03/state.mc` -- the Mednafen save state; it has `SOUND` and `SCSP` sections (at about byte 2.3 M), not yet unpacked. `tools/mednafen_state.py` (`parse`, the section map at :22, `swap16`) unpacks the others into `extracted/state_e03/`: extend it, or a new probe, to write the sound RAM and the SCSP's 32 slot registers (each slot's start address, loop, length, bit depth, pitch).
- The SCSP: 32 slots; a slot plays 8- or 16-bit PCM from sound RAM at a start address with a loop start and end, its pitch set by octave and FNS (44100 Hz at octave 0, FNS 0), its envelope by attack, decay, release rates. The 68000 runs a sound driver (Sega's, as in most Saturn games, or the studio's own) from sound RAM; tone data sits beside it.
- `tools/sprite_probe.py`, `tools/plane_probe.py` -- the pattern for a probe script (f-strings, `<tool>: error: ...` and exit 1, output under `extracted/` only) and its unit tests in `tests/tools/` on hand-built bytes.
- `EPISODE3.PRG`, `1ST_READ.PRG` -- where the game asks the driver to play an effect (a command to the 68000's shared memory); Ghidra headless (`~/.local/bin/ghidra-headless`, `extracted/ghidra/zwei.gpr`) if the tone cannot be told from the data. Mednafen: `tools/mednafen/run.sh` on the host via `flatpak-spawn --host`.
- `zwei-disc-formats.md` -- the Files table (`EPISODE3.SND`, `E3BOSS.SND` "Unexamined"), a new section of its own, its Next list. Its Leads list names the Panzer Dragoon Legacy MIDI thread, a lead on the music side only.

## Tasks & Acceptance

**Execution:**
- [x] `tools/sound_probe.py` (new) -- unpack the state's sound RAM and slot registers; compare with each `.SND` file (where it loads); read the file's layout (driver, tone banks, tone headers); list the tones with their offset, length, bit depth, loop and implied rate; write each candidate as a WAV under `extracted/`; mark the slots the state was playing.
- [x] `tests/tools/test_sound_probe.py` (new) -- the layout reading and the WAV writing, on hand-built bytes.
- [x] Find the gun's shot: by the tones' sizes and the state's slots, then by ear with the author (a short list of candidates, each a WAV), then the code that triggers it if needed. If static work stalls, write the author a Mednafen session (fire in Episode 3, watch the slots' start addresses).
- [x] `zwei-disc-formats.md` -- a Sound section: where each `.SND` loads, its layout, the tone format, the shot's place (file, bank, tone) and how the driver plays it, PAL differences, each point confirmed or lead; whether story 11 is feasible as written; the Files table and Next list updated.

**Acceptance Criteria:**
- Given the notes, when read, then the `.SND` layout and the shot's place and format are each marked confirmed or lead, with whether it is a plain sample or a shaped voice and so whether story 11 is feasible as written.
- Given `tools/sound_probe.py` on the JP disc, when it runs, then it writes the candidates as WAVs under `extracted/` only, and the author confirms by ear which is the gun.
- Given the findings, when presented, then entry 11's `unknown` is replaced by the answer (through `bmad-ticket`, after the build).
- Given `tools/test.sh`, when it runs, then every suite passes.

## Implementation Notes

- 2026-11-28, first session (well inside the time box). `EPISODE3.SND` is sound RAM from 0xB000 as Sega's standard driver (`SDDRVS.TSK`) lays it out by `AREAMAP.SND`'s map 4; every area but the DSP work RAM equals the state's sound RAM (confirmed). Tone and sequence bank layouts, the pitch rule (confirmed on all 32 slots) and the game's effect table (`COMMON.DAT` 0x56B0, confirmed against work RAM low) are in `zwei-disc-formats.md`, "Sound".
- The shot, by the code (lead): effect 0, played by the player's update 0x060229E8 right after it queues a shot through 0x0601868E. Effect 0 is sequence bank 1 song 0: tone bank 1 voice 1 at note 48, two layers of one 16-bit sample (11,025 Hz and 12,375 Hz) with an attack, a 155 ms gate, a release and a DSP send: a shaped voice. The effect the state is playing, effect 3, is the wing flap by the code (0x06021168, on the wing beat's phase), so it was ruled out.
- Story 11 is feasible as written for the plain sample (16-bit mono PCM at 11,025 Hz); a faithful copy needs the two layers mixed and the envelope applied, which needs no chip emulation except for the DSP's effect.
- PAL: `EPISODE3.SND` is the same, and the probe gives the same comparisons and byte-identical WAVs on both discs.
- 2026-11-30: the author found effect 0's WAVs did not sound right, so a state after shots settled it (the check the notes' Next list named). Taken in RetroArch's Beetle Saturn core in Episode 1, unwrapped by hand from RetroArch's `RASTATE` chunks to the Mednafen state inside, and run through `sound_probe.py --file EPISODE1.SND`: twelve slots play tone bank 1 voice 1, the most recent at note 48.00, the older ones lower, so the shot is confirmed and has a pitch envelope (fitted, not decoded). A throwaway render with the fall (`extracted/sound-probe-shot/`) is the one the author picked. Written into `zwei-disc-formats.md`, Sound; entry 11's `unknown` answered with the decision.
- Beyond the plan: no change to the probes for RetroArch states; the wrapper's layout is in the notes.
- Beyond the plan's file list: `tools/README.md` gained a paragraph on `sound_probe.py` and the probe in the Python tests' list, as for the other probes.

## Plan Change Log

## Review Triage Log

Quick lens, one pass: 6 low patched; 2 not code findings.

| Finding | Verdict | Route | Evidence |
|---------|---------|-------|----------|
| `sound_probe.py` exits 1 with no error line when a comparison differs, copying `plane_probe.py`'s listed exception | low | patch | One `sound_probe: error: <what> differs from the state` line per difference, exit 1; README updated. |
| `main` lets `struct.error` and `IndexError` out as tracebacks; an empty map has no error line | low | patch | Both caught; `parse_held_map` gives `sound RAM 0x500 holds no area map`. |
| `mix_song` steps back one loop only once, so a step longer than the loop indexes past the sample | low | patch | Modulo wrap; test with a 1-sample loop two octaves up. |
| The state's area map split on every 0xFF, cutting at one inside an address or size | low | patch | `parse_held_map` reads 8-byte entries to the ending 0xFF; test added. |
| The Sound section says the probe repeats every comparison | low | patch | It now names which the probe repeats and which the throwaway scripts in `extracted/sound-spike/` did. |
| README says the WAVs are per sound effect | low | patch | Per song of every sequence bank but bank 0, as the docstring says. |
| Acceptance 2: the author's ear | -- | author | Asked. |
| Acceptance 3: entry 11's `unknown` | -- | after | Replaced through the ticket tree after the author's word. |

## Verification

Run 2026-11-28 (see Implementation Notes for results): `tools/test.sh`; the probe on the JP track and the PAL ISO with `extracted/state_e03`; `git status --short`.

**Commands:**
- `tools/test.sh` -- expected: all pass
- `python3 tools/sound_probe.py ...` on the JP track and the PAL ISO -- expected: the comparisons with the state print identical where the notes say confirmed; WAVs under `extracted/` only
- `git status --short` -- expected: nothing under `rom/` or `extracted/`, no sound file

**Manual checks (if no CLI):**
- The author listens to the candidates and names the gun's shot.
- 2026-11-30, the author: of effect 0's WAVs, "that sound doesn't sound right", and that it was the right sound played wrongly ("its 2"); then, of the renders with the pitch fall from the state after shots, "shot_sweep_mix_gated.wav is best": both layers, the fall, cut at the gate with a release.
