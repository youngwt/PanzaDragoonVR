#!/usr/bin/env python3
"""Read the game's sound files (.SND) from the disc, check them against a save state and
write the sound effects' samples as WAVs.

    python3 tools/sound_probe.py [-h] <disc image> <out_dir> [<state_dir>] [--file NAME.SND]

The disc image is the data track: a MODE1/2352 track 1 .bin or a 2048-byte-sector
.iso. out_dir must be inside the repository's extracted/ folder. state_dir is the
output of tools/mednafen_state.py (its state.mc is read). --file picks the .SND
file to list and write (EPISODE3.SND by default).

What it does:
- reads AREAMAP.SND: maps of 8-byte areas (type << 4 | bank, a 24-bit sound RAM
  address, a flag byte, a 24-bit size), each map ending in 0xFF. Types: 0 tone
  bank, 1 sequence bank, 2 DSP program, 3 DSP work RAM;
- matches each .SND file to the maps whose areas, loaded from the lowest address,
  end where the file does;
- splits the chosen file into its areas and reads each tone bank (four table
  offsets, the voices' offsets, then voices of a 4-byte header and 32-byte
  layers) and each sequence bank (a song count, the songs' offsets, then per song
  a header, tempo events and one stream of events);
- with state_dir: unpacks the SCSP's sound RAM and slot registers from the state,
  finds the area map the driver holds at sound RAM 0x500, compares every area of
  the file (DSP work RAM aside) with sound RAM byte for byte, names the tone bank,
  voice and layer of each slot and the note it is playing (which must be whole),
  compares the slot's registers with the layer's words, and prints the host
  command blocks at sound RAM 0x700 and the game's sound effect table (from the
  state's work RAM; state_dir must also hold WorkRAMH.bin and WorkRAML.bin);
- writes, for each song of every sequence bank but bank 0 (the music), the sample
  its first note plays, as a WAV at the rate that note plays it
  (<file>_seq<b>_song<nn>_v<vv>_key<kk>_L<n>.wav, one for each layer that note
  sounds), and a rough mix of the whole song
  (..._mix.wav: every note at its pitch, cut at the end of its gate or of the
  sample, with no envelope and no effects).

Writes the WAVs, and with state_dir scsp_ram.bin, to out_dir. A comparison with
the state that differs gives one error line on stderr each, and the exit status 1.
"""
import math
import struct
import sys
from collections import namedtuple
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from mednafen_state import parse, swap16
from plane_probe import DiscImage

AREA_TYPES = {0: "tone", 1: "seq", 2: "dsp program", 3: "dsp work"}
STATE_MAP = 0x500          # where the sound driver keeps the current area map (by the state)
HOST_COMMANDS = 0x700      # the host command blocks, 16 bytes each (by the state)
BASE_RATE = 44100          # a slot at OCT 0, FNS 0 steps one sample per output sample
MIX_RATE = 44100
EFFECT_RECORD = 0x0607EC64  # the pointer to the effect table's record (JP 1ST_READ literal at 0x0603D7CC)

Area = namedtuple("Area", "kind bank address flags size")
Layer = namedtuple("Layer", "start_note end_note loop pcm8 sa lsa lea env1 env2 tl lfo isel pan base_note fine raw")
Note = namedtuple("Note", "tick channel program bank key velocity gate")
Song = namedtuple("Song", "offset resolution tempos notes length end")


def parse_area_maps(data):
    """Return the maps in AREAMAP.SND as lists of Area; each map ends in 0xFF."""
    maps, current, pos = [], [], 0
    while pos < len(data):
        if data[pos] == 0xFF:
            maps.append(current)
            current, pos = [], pos + 1
            continue
        if pos + 8 > len(data):
            raise ValueError(f"area map entry at {pos:#x} runs off the end")
        e = data[pos:pos + 8]
        current.append(Area(e[0] >> 4, e[0] & 15, int.from_bytes(e[1:4], "big"), e[4], int.from_bytes(e[5:8], "big")))
        pos += 8
    if current:
        raise ValueError("the last area map has no 0xFF end")
    return [m for m in maps if m]


def parse_held_map(data):
    """The first area map in data, which may be followed by anything: entries are read
    8 bytes at a time up to the 0xFF that ends the map, so an 0xFF inside an address
    or size does not cut it."""
    areas, pos = [], 0
    while pos < len(data) and data[pos] != 0xFF:
        if pos + 8 > len(data):
            raise ValueError(f"the area map at sound RAM {STATE_MAP:#x} has no 0xFF end")
        areas.append(parse_area_maps(data[pos:pos + 8] + b"\xff")[0][0])
        pos += 8
    if not areas:
        raise ValueError(f"sound RAM {STATE_MAP:#x} holds no area map")
    return areas


def map_span(areas):
    """Return (lowest address, end of the highest area)."""
    return min(a.address for a in areas), max(a.address + a.size for a in areas)


def maps_for_size(maps, size):
    """Indexes of the maps that fill exactly size bytes from their lowest address."""
    return [i for i, m in enumerate(maps) if map_span(m)[1] - map_span(m)[0] == size]


def word(data, pos):
    return int.from_bytes(data[pos:pos + 2], "big")


def parse_layer(raw):
    w = struct.unpack(">16H", raw)
    return Layer(start_note=raw[0], end_note=raw[1], loop=(w[1] >> 5) & 3, pcm8=bool(w[1] & 0x10),
                 sa=(w[1] & 15) << 16 | w[2], lsa=w[3], lea=w[4], env1=w[5], env2=w[6], tl=w[7] & 0xFF,
                 lfo=w[10], isel=w[11], pan=raw[24], base_note=raw[25],
                 fine=raw[26] - 256 if raw[26] & 0x80 else raw[26], raw=bytes(raw))


def parse_tone_bank(bank):
    """Return (tables, voices): tables is the four offsets (mixer, velocity, PEG, PLFO);
    voices is a list of (offset, header bytes, [Layer])."""
    tables = [word(bank, i) for i in range(0, 8, 2)]
    first = min(tables)
    if first < 8 or first % 2 or first > len(bank):
        raise ValueError(f"tone bank's first table offset {first:#x} is not a header length")
    voices = []
    for i in range(8, first, 2):
        offset = word(bank, i)
        header = bank[offset:offset + 4]
        if len(header) < 4:
            raise ValueError(f"voice {len(voices)} at {offset:#x} is outside the bank")
        count = header[2] + 1 if header[2] < 0x80 else 0
        layers = []
        for n in range(count):
            raw = bank[offset + 4 + n * 32:offset + 36 + n * 32]
            if len(raw) < 32:
                raise ValueError(f"voice {len(voices)} layer {n} runs off the bank")
            layers.append(parse_layer(raw))
        voices.append((offset, bytes(header), layers))
    return tables, voices


def sample_bytes(layer):
    """Bytes a layer's sample takes from its start address: LEA samples (a lead)."""
    return layer.lea * (1 if layer.pcm8 else 2)


def parse_song(seq, offset, limit):
    """Parse one song starting at seq[offset]; events stop at 0x83 or at limit.
    Event grammar (a lead, checked by the song length against the tempo event's step):
    0x00-0x7F note (status & 15 channel, | 0x40 adds 0x100 to the gate, | 0x20 adds
    0x100 to the delta): key, velocity, gate, delta; 0x81 (a reference, not
    followed): three bytes; 0x82: one byte; 0x83 end;
    0x88-0x8B add 0x200, 0x800, 0x1000, 0x2000 to the next gate; 0x8C-0x8F add 0x100,
    0x200, 0x800, 0x1000 to the next delta; 0xA0-0xBF and 0xE0-0xEF two bytes then a
    delta; 0xC0-0xDF one byte then a delta."""
    resolution, tempo_count, data_offset = word(seq, offset), word(seq, offset + 2), word(seq, offset + 4)
    tempos = [struct.unpack(">II", seq[offset + 8 + i * 8:offset + 16 + i * 8]) for i in range(tempo_count)]
    pos, tick = offset + data_offset, 0
    program, bank = {}, {}
    gate_add = delta_add = 0
    notes, length = [], 0
    while True:
        if pos >= limit:
            raise ValueError(f"song at {offset:#x} runs past {limit:#x} with no end")
        status = seq[pos]
        if status < 0x80:
            key, velocity, gate, delta = seq[pos + 1:pos + 5]
            gate += gate_add + (0x100 if status & 0x40 else 0)
            channel = status & 15
            notes.append(Note(tick, channel, program.get(channel), bank.get(channel), key, velocity, gate))
            length = max(length, tick + gate)
            tick += delta + delta_add + (0x100 if status & 0x20 else 0)
            gate_add = delta_add = 0
            pos += 5
        elif status == 0x83:
            pos += 1
            break
        elif status == 0x81:
            pos += 4
        elif status == 0x82:
            pos += 2
        elif 0x88 <= status <= 0x8B:
            gate_add += (0x200, 0x800, 0x1000, 0x2000)[status - 0x88]
            pos += 1
        elif 0x8C <= status <= 0x8F:
            delta_add += (0x100, 0x200, 0x800, 0x1000)[status - 0x8C]
            pos += 1
        elif 0xA0 <= status <= 0xBF or 0xE0 <= status <= 0xEF:
            a, b, delta = seq[pos + 1:pos + 4]
            if status & 0xF0 == 0xB0 and a == 0x20:
                bank[status & 15] = b
            tick += delta + delta_add
            delta_add = 0
            pos += 4
        elif 0xC0 <= status <= 0xDF:
            a, delta = seq[pos + 1:pos + 3]
            if status & 0xF0 == 0xC0:
                program[status & 15] = a
            tick += delta + delta_add
            delta_add = 0
            pos += 3
        else:
            raise ValueError(f"song at {offset:#x}: unknown event {status:#04x} at {pos:#x}")
    return Song(offset, resolution, tempos, notes, max(length, tick), pos)


def parse_sequence_bank(seq):
    """Return the songs of a sequence bank (a word count, then that many long offsets):
    a Song each, or a string saying why the song could not be read."""
    count = word(seq, 0)
    offsets = [int.from_bytes(seq[2 + i * 4:6 + i * 4], "big") for i in range(count)]
    if any(o >= len(seq) for o in offsets):
        raise ValueError("a song offset is outside the sequence bank")
    limits = sorted(set(offsets)) + [len(seq)]
    songs = []
    for o in offsets:
        try:
            songs.append(parse_song(seq, o, limits[limits.index(o) + 1]))
        except (ValueError, IndexError, struct.error) as error:
            songs.append(str(error) or "malformed")
    return songs


def find_layers(voices, program, key):
    """The layers of voice `program` whose note range holds key. All of them sound
    together (a lead: read from the data, where some voices have two layers over the
    same range with different base notes)."""
    if program is None or program >= len(voices):
        return []
    return [l for l in voices[program][2] if l.start_note <= key <= l.end_note]


def pitch_ratio(key, layer):
    """Steps per output sample at 44100 Hz: 2 ** ((key - base note + fine / 256) / 12).
    The key and base note part is confirmed by the state's slots; the fine part is a lead."""
    return 2 ** ((key - layer.base_note + layer.fine / 256) / 12)


def slot_ratio(octave, fns):
    return 2 ** octave * (1 + fns / 1024)


def samples(bank, layer):
    """The layer's sample as signed integers (8- or 16-bit, big-endian in sound RAM)."""
    raw = bank[layer.sa:layer.sa + sample_bytes(layer)]
    if layer.pcm8:
        return [b - 256 if b & 0x80 else b for b in raw], 8
    return list(struct.unpack(f">{len(raw) // 2}h", raw[:len(raw) // 2 * 2])), 16


def wav_bytes(values, bits, rate):
    """A mono PCM WAV of signed values: 8-bit is stored unsigned, 16-bit little-endian."""
    if bits == 8:
        data = bytes((v + 128) & 0xFF for v in values)
    else:
        data = struct.pack(f"<{len(values)}h", *values)
    block = bits // 8
    return (b"RIFF" + struct.pack("<I", 36 + len(data)) + b"WAVE"
            + b"fmt " + struct.pack("<IHHIIHH", 16, 1, 1, rate, rate * block, block, bits)
            + b"data" + struct.pack("<I", len(data)) + data)


def mix_song(song, banks, tempo_us):
    """A rough render of a song at 44100 Hz, 16-bit: every layer of every note at its pitch,
    looped while the gate lasts if the layer loops, scaled by velocity / 127, with no
    envelope, no TL and no effects. banks maps a tone bank number to (bytes, voices)."""
    tick_s = tempo_us / 1e6 / song.resolution
    out = [0.0] * int(song.length * tick_s * MIX_RATE + 1)
    for note in song.notes:
        if note.bank not in banks:
            continue
        data, voices = banks[note.bank]
        for layer in find_layers(voices, note.program, note.key):
            values, bits = samples(data, layer)
            scale = (256 if bits == 8 else 1) * note.velocity / 127
            step, pos = pitch_ratio(note.key, layer), 0.0
            start, end = int(note.tick * tick_s * MIX_RATE), int((note.tick + note.gate) * tick_s * MIX_RATE)
            for i in range(start, min(end, len(out))):
                p = int(pos)
                if p >= len(values):
                    if layer.loop and layer.lea > layer.lsa:
                        pos = layer.lsa + (pos - layer.lsa) % (layer.lea - layer.lsa)
                        p = int(pos)
                    else:
                        break
                out[i] += values[p] * scale
                pos += step
    peak = max((abs(v) for v in out), default=0)
    gain = 32767 / peak if peak > 32767 else 1
    return [int(v * gain) for v in out]


def unpack_state(state):
    """Return (sound RAM in Saturn order, 32 slots of 16 register words, each slot's
    play position in samples from its start)."""
    _, _, _, variables = parse(state)
    ram = swap16(variables[("SCSP", "RAM")])
    regs = struct.unpack("<512H", variables[("SCSP", "SlotRegs")])
    positions = struct.unpack("<32H", variables[("SCSP", "Slots->CurrentAddr")])
    return ram, [regs[i * 16:i * 16 + 16] for i in range(32)], positions


def decode_slot(regs):
    """The fields of one slot's registers that the probe uses."""
    octave = (regs[8] >> 11) & 15
    return {
        "key_on": bool(regs[0] & 0x0800), "loop": (regs[0] >> 5) & 3, "pcm8": bool(regs[0] & 0x10),
        "sa": (regs[0] & 15) << 16 | regs[1], "lsa": regs[2], "lea": regs[3],
        "octave": octave - 16 if octave >= 8 else octave, "fns": regs[8] & 0x3FF, "env1": regs[4], "env2": regs[5],
        "tl": regs[6] & 0xFF,
    }


def effect_table(work_h, work_l):
    """The sound effect table the game's request routine (0x0603D044, GS-9049 V1.001)
    reads: the long at 0x0607EC64 points at a record whose long at +4 is the table and
    whose word at +10 is its length; an entry is 4 bytes (sequence bank, song, 0, a
    fixed control number + 1 or 0). Returns (table address, [entry bytes])."""
    def read(address, size):
        if 0x06000000 <= address < 0x06100000:
            return work_h[address - 0x06000000:address - 0x06000000 + size]
        if 0x00200000 <= address < 0x00300000:
            return work_l[address - 0x00200000:address - 0x00200000 + size]
        raise ValueError(f"effect table pointer {address:#x} is outside work RAM")
    record = int.from_bytes(read(EFFECT_RECORD, 4), "big")
    head = read(record, 12)
    table, count = int.from_bytes(head[4:8], "big"), int.from_bytes(head[10:12], "big")
    data = read(table, count * 4)
    return table, [data[i * 4:i * 4 + 4] for i in range(count)]


def print_effect_table(state_dir, disc):
    work_h, work_l = (state_dir / "WorkRAMH.bin").read_bytes(), (state_dir / "WorkRAML.bin").read_bytes()
    table, entries = effect_table(work_h, work_l)
    print(f"state: sound effect table at {table:#x}, {len(entries)} entries (effect: sequence bank, song)")
    print("  " + ", ".join(f"{i}: {e[0]} {e[1]}" for i, e in enumerate(entries)))
    common = disc.file("COMMON.DAT")
    at = common.find(b"".join(entries))
    found = []
    while at >= 0:
        found.append(f"{at:#x}")
        at = common.find(b"".join(entries), at + 1)
    print(f"  in COMMON.DAT at {', '.join(found) or 'no offset'} (COMMON.DAT loads at 0x200000, by the state)")


LAYER_WORDS = (  # (name, layer word index, mask, slot register index, mask)
    ("loop and 8-bit", 1, 0x0070, 0, 0x0070),
    ("loop start", 3, 0xFFFF, 2, 0xFFFF),
    ("loop end", 4, 0xFFFF, 3, 0xFFFF),
    ("attack and decay", 5, 0xFFFF, 4, 0xFFFF),
    ("release and decay level", 6, 0xFFFF, 5, 0xFFFF),
    ("LFO", 10, 0xFFFF, 9, 0xFFFF),
    ("DSP input", 11, 0xFFFF, 10, 0xFFFF),
    ("pan", 12, 0xFF00, 11, 0xFF00),
)


def layer_differences(layer, regs):
    """Names of the slot registers that differ from the layer's words."""
    words = struct.unpack(">16H", layer.raw)
    return [name for name, w, wm, r, rm in LAYER_WORDS if words[w] & wm != regs[r] & rm]


def compare(label, ours, theirs):
    if ours == theirs:
        print(f"  {label}: identical ({len(ours):#x} bytes)")
        return True
    first = next((i for i, (a, b) in enumerate(zip(ours, theirs)) if a != b), min(len(ours), len(theirs)))
    print(f"  {label}: differs from byte {first:#x}")
    print(f"sound_probe: error: {label} differs from the state", file=sys.stderr)
    return False


def envelope_text(layer):
    e1, e2 = layer.env1, layer.env2
    return (f"AR {e1 & 31} D1R {(e1 >> 6) & 31} D2R {e1 >> 11} DL {(e2 >> 5) & 31} RR {e2 & 31} "
            f"TL {layer.tl} LFO {layer.lfo:#06x} ISEL/IMXL {layer.isel:#06x} PEG/PLFO bytes {layer.raw[27:32].hex()}")


def main(argv):
    if len(argv) == 2 and argv[1] in ("-h", "--help"):
        print(__doc__)
        return 0
    args, name = list(argv[1:]), "EPISODE3.SND"
    if "--file" in args:
        i = args.index("--file")
        if i + 1 >= len(args):
            print("sound_probe: error: --file needs a file name", file=sys.stderr)
            return 1
        name = args[i + 1].upper()
        del args[i:i + 2]
    if len(args) not in (2, 3) or any(a.startswith("-") for a in args):
        print("sound_probe: error: expected <disc image> <out_dir> [<state_dir>] [--file NAME.SND]; -h prints the usage",
              file=sys.stderr)
        return 1
    out = Path(args[1]).resolve()
    extracted = (Path(__file__).resolve().parent.parent / "extracted").resolve()
    if extracted not in out.parents and out != extracted:
        print(f"sound_probe: error: out_dir must be inside {extracted}", file=sys.stderr)
        return 1
    try:
        return run(args[0], out, Path(args[2]) if len(args) == 3 else None, name)
    except (OSError, ValueError, KeyError, IndexError, struct.error) as error:
        print(f"sound_probe: error: {error}", file=sys.stderr)
        return 1


def run(image, out, state_dir, name):
    disc = DiscImage(image)
    header = disc.header()
    print(f"{header['product']} {header['version']}")
    maps = parse_area_maps(disc.file("AREAMAP.SND"))
    print(f"AREAMAP.SND: {len(maps)} maps")
    sizes = {n: s for n, _, s in disc.files if n.endswith(".SND") and n != "AREAMAP.SND"}
    for n, s in sizes.items():
        print(f"  {n} ({s} bytes): maps {maps_for_size(maps, s) or 'none'}")
    data = disc.file(name)
    candidates = maps_for_size(maps, len(data))
    if not candidates:
        raise ValueError(f"no area map fills {name}'s {len(data)} bytes")
    index = candidates[0]
    areas = maps[index]
    base = map_span(areas)[0]
    print(f"{name}: map {index}, loaded at sound RAM {base:#x}")
    for a in sorted(areas, key=lambda a: a.address):
        print(f"  {AREA_TYPES.get(a.kind, a.kind)} {a.bank}: sound RAM {a.address:#07x}, file {a.address - base:#07x}, "
              f"{a.size:#x} bytes")

    tones, seqs, sizes_of_seq, seq_bytes = {}, {}, {}, {}
    for a in areas:
        part = data[a.address - base:a.address - base + a.size]
        if a.kind == 0:
            tones[a.bank] = (part, parse_tone_bank(part)[1])
        elif a.kind == 1:
            seqs[a.bank] = parse_sequence_bank(part)
            sizes_of_seq[a.bank] = len(part)
            seq_bytes[a.bank] = part
    for bank, (part, voices) in sorted(tones.items()):
        print(f"tone bank {bank}: {len(voices)} voices")
        for v, (offset, head, layers) in enumerate(voices):
            for n, l in enumerate(layers):
                print(f"  v{v:02} L{n} notes {l.start_note}-{l.end_note} base {l.base_note} fine {l.fine} "
                      f"{'8' if l.pcm8 else '16'}-bit SA {l.sa:#07x} LSA {l.lsa:#06x} LEA {l.lea:#06x} "
                      f"loop {l.loop} {envelope_text(l)}")
    for bank, songs in sorted(seqs.items()):
        print(f"sequence bank {bank}: {len(songs)} songs")
        for s, song in enumerate(songs):
            if isinstance(song, str):
                print(f"  song {s:02}: not read: {song}")
                continue
            later = [o.offset for o in songs if not isinstance(o, str) and o.offset > song.offset]
            limit = min(later) if later else sizes_of_seq[bank]
            rest = seq_bytes[bank][song.end:limit]
            if len(rest) <= 1 and not any(rest):
                check = "ends where the next begins (padded to a word)"
            elif not later and not any(rest):
                check = "ends before the bank's zero fill"
            else:
                check = f"ends at {song.end:#x}, next at {limit:#x}"
            first = song.notes[0] if song.notes else None
            what = (f"bank {first.bank} voice {first.program} key {first.key}" if first else "no notes")
            print(f"  song {s:02} at {song.offset:#06x}: {len(song.notes)} notes, {what}, "
                  f"{song.length} ticks, {check}")

    same = True
    if state_dir is not None:
        ram, slots, positions = unpack_state((state_dir / "state.mc").read_bytes())
        out.mkdir(parents=True, exist_ok=True)
        (out / "scsp_ram.bin").write_bytes(ram)
        state_areas = parse_held_map(ram[STATE_MAP:STATE_MAP + 0x100])
        held = [Area(a.kind, a.bank, a.address, 0, a.size) for a in state_areas]
        plain = [Area(a.kind, a.bank, a.address, 0, a.size) for a in areas]
        print(f"state: sound RAM 0x500 holds the area map {'of ' + name if held == plain else 'of another file'} "
              f"(flags {' '.join(f'{a.flags:#04x}' for a in state_areas)})")
        print(f"state: {name} against sound RAM")
        for a in sorted(areas, key=lambda a: a.address):
            label = f"{AREA_TYPES.get(a.kind, a.kind)} {a.bank} (sound RAM {a.address:#07x})"
            if a.kind == 3:
                print(f"  {label}: DSP work RAM, not compared")
                continue
            same &= compare(label, data[a.address - base:a.address - base + a.size], ram[a.address:a.address + a.size])
        print("state: slots")
        tone_areas = {a.bank: a.address for a in areas if a.kind == 0}
        whole = 0
        for i, regs in enumerate(slots):
            s = decode_slot(regs)
            best = None
            for bank, address in tone_areas.items():
                for v, (_, _, layers) in enumerate(tones[bank][1]):
                    for n, l in enumerate(layers):
                        if address + l.sa == s["sa"]:
                            differ = layer_differences(l, regs)
                            if best is None or len(differ) < len(best[3]):
                                best = (bank, v, n, differ, l)
            if best is None:
                where = "outside the tone banks"
                same = False
                print(f"sound_probe: error: slot {i:02} plays from outside the tone banks", file=sys.stderr)
            else:
                bank, v, n, differ, l = best
                key = 12 * math.log2(slot_ratio(s["octave"], s["fns"])) + l.base_note - l.fine / 256
                where = (f"tone bank {bank} v{v:02} L{n}, key {key:.2f}, registers "
                         + ("as the layer" if not differ else "differ: " + ", ".join(differ)))
                whole += not differ
                if abs(key - round(key)) >= 0.02 or set(differ) - {"pan"}:
                    same = False
                    print(f"sound_probe: error: slot {i:02}'s note or registers differ from the state", file=sys.stderr)
            print(f"  slot {i:02} {'on ' if s['key_on'] else 'off'} SA {s['sa']:#07x} LEA {s['lea']:#06x} "
                  f"OCT {s['octave']} FNS {s['fns']:#05x} at sample {positions[i]}: {where}")
        print(f"  {whole} of {len(slots)} slots hold their layer's words exactly (pan aside, every slot must)")
        print_effect_table(state_dir, disc)
        print("state: host command blocks at sound RAM 0x700")
        for i in range(HOST_COMMANDS, HOST_COMMANDS + 0x80, 16):
            block = ram[i:i + 16]
            if any(block):
                print(f"  {i:#06x}: {block.hex(' ')}")

    out.mkdir(parents=True, exist_ok=True)
    stem = name.rsplit(".", 1)[0]
    written = 0
    for bank, songs in sorted(seqs.items()):
        if bank == 0:
            continue
        for s, song in enumerate(songs):
            if isinstance(song, str) or not song.notes:
                continue
            first = song.notes[0]
            if first.bank not in tones:
                continue
            part, voices = tones[first.bank]
            layers = find_layers(voices, first.program, first.key)
            if not layers:
                continue
            base_name = f"{stem}_seq{bank}_song{s:02}_v{first.program:02}_key{first.key}"
            for n, layer in enumerate(layers):
                values, bits = samples(part, layer)
                rate = round(BASE_RATE * pitch_ratio(first.key, layer))
                layer_name = f"{base_name}_L{n}.wav"
                (out / layer_name).write_bytes(wav_bytes(values, bits, rate))
                print(f"wrote {layer_name}: {bits}-bit, {len(values)} samples at {rate} Hz "
                      f"({len(values) / rate:.2f} s), loop {layer.loop}")
                written += 1
            tempo = song.tempos[0][1] if song.tempos else 500000
            (out / f"{base_name}_mix.wav").write_bytes(wav_bytes(mix_song(song, tones, tempo), 16, MIX_RATE))
            print(f"wrote {base_name}_mix.wav: {len(song.notes)} notes")
            written += 1
    print(f"wrote {written} WAVs to {out}")
    return 0 if same else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
