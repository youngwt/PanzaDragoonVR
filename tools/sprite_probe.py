#!/usr/bin/env python3
"""Find the aiming reticle (and the lock-on marker) on the disc and check them against a save state.

    python3 tools/sprite_probe.py [-h] <disc image> <out_dir> <state_dir>

The disc image is the data track: a MODE1/2352 track 1 .bin or a 2048-byte-sector
.iso. out_dir must be inside the repository's extracted/ folder. state_dir is the
output of tools/mednafen_state.py for a state with the reticle on screen.

What it does:
- walks the save state's VDP1 command list and prints every sprite drawn, with
  its screen box (after the local coordinates), colour mode, size and source;
- finds the sprite frame lists in 1ST_READ.PRG: 28-byte records of a flag word
  (0x0100 ends the list), CMDCTRL, CMDPMOD, CMDSRCA, CMDSIZE, CMDCOLR, then four
  20.12 longs (width, height, x and y offset), width and height agreeing with
  CMDSIZE;
- picks the reticle by place and size: the scaled sprite 16 to 32 pixels each
  way on screen nearest the screen's centre; it must be colour mode 1;
- finds the frame record with the reticle's pixel address;
- compares, byte for byte, COMMON.CGB with the state's VDP1 VRAM at the address
  the game loads it (0x10000), the reticle's pixels and colour table with
  COMMON.CGB, its command words with the record, and its Gouraud table with the
  four tables stored just before the frame list;
- searches every file on the disc for the reticle's pixels and colour table and
  prints each file and offset found;
- finds the lock-on marker's command words in 1ST_READ.PRG's literal pool (CMDCTRL
  0x1001 and CMDPMOD 0x048C, then CMDCOLR, CMDSRCA, CMDSIZE) and decodes it from
  COMMON.CGB. The save state does not show it, so it is not compared.

Writes reticle_frame<N>.png for each distinct frame, reticle_state.png (decoded
from the state's VRAM), lockon_marker.png, and sheet.png (all of them, 4x).
Exits 1 if any comparison differs.
"""
import struct
import sys
from collections import namedtuple
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from cgb_textures import decode
from plane_probe import DiscImage
from png import write_png

COMMON_CGB_VRAM = 0x10000      # where COMMON.CGB sits in VDP1 VRAM (by the state)
CGB_BASE = COMMON_CGB_VRAM // 8  # the same in the units of CMDSRCA and CMDCOLR
RECORD = 28                    # one frame record in a sprite list
LIST_END = 0x0100              # flag word bit that ends a list
GOURAUD_TABLES = 4             # tables of four RGB555 words before the reticle's list
MARKER_WORDS = (0x1001, 0x048C)  # CMDCTRL, CMDPMOD of the lock-on marker's literal pool
RETICLE_SIZE = (16, 32)        # the reticle is a scaled sprite 16 to 32 pixels each way on screen

Command = namedtuple("Command", "address command ctrl pmod colr srca size width height box grda")
Frame = namedtuple("Frame", "offset flags ctrl pmod srca size colr width height x y")


def walk_commands(vram):
    """Walk a VDP1 command table from address 0; return (screen size, [Command]) for the
    commands drawn, in drawing order. Follows next, assign, call and return jumps and
    the skip bit; stops at the end bit or a command already visited."""
    address, back, seen = 0, None, set()
    local_x = local_y = 0
    screen = (0, 0)
    drawn = []
    while address not in seen and address + 32 <= len(vram):
        seen.add(address)
        words = struct.unpack(">16H", vram[address:address + 32])
        ctrl = words[0]
        if ctrl & 0x8000:
            break
        xy = struct.unpack(">8h", vram[address + 12:address + 28])
        command = ctrl & 0xF
        if not ctrl & 0x4000:
            if command == 9:
                screen = (xy[4], xy[5])
            elif command == 10:
                local_x, local_y = xy[0], xy[1]
            elif command <= 7:
                zoom = (ctrl >> 8) & 0xF
                if command == 1 and zoom == 0:
                    xs, ys = (xy[0], xy[4]), (xy[1], xy[5])
                elif command == 1:
                    # Zoom point: low two bits left, centre or right; high two top, centre or bottom.
                    # XA/YA is that point, XB/YB the width and height drawn.
                    x0 = xy[0] - xy[2] * ((zoom & 3) - 1) // 2
                    y0 = xy[1] - xy[3] * ((zoom >> 2) - 1) // 2
                    xs, ys = (x0, x0 + xy[2]), (y0, y0 + xy[3])
                elif command == 0:
                    width, height = (words[5] >> 8) * 8, words[5] & 0xFF
                    xs, ys = (xy[0], xy[0] + width), (xy[1], xy[1] + height)
                else:
                    xs, ys = xy[0::2], xy[1::2]
                box = (min(xs) + local_x, min(ys) + local_y, max(xs) + local_x, max(ys) + local_y)
                drawn.append(Command(address, command, ctrl, words[2], words[3], words[4], words[5],
                                     (words[5] >> 8) * 8, words[5] & 0xFF, box, words[14]))
        jump = (ctrl >> 12) & 3
        if jump == 0:
            address += 32
        elif jump == 1:
            address = words[1] * 8
        elif jump == 2:
            back, address = address + 32, words[1] * 8
        else:
            address, back = (back, None) if back is not None else (address + 32, None)
    return screen, drawn


def colour_mode(pmod):
    return (pmod >> 3) & 7


def find_frame_lists(prg):
    """Return [[Frame]], each list ending with the record whose flag word has LIST_END."""
    lists, current, offset = [], [], 0
    while offset + RECORD <= len(prg):
        flags, ctrl, pmod, srca, size, colr, w, h, x, y = struct.unpack(">6H4i", prg[offset:offset + RECORD])
        width, height = (size >> 8) * 8, size & 0xFF
        if width and height and w == width << 12 and h == height << 12 and flags & ~LIST_END in (0, 1):
            current.append(Frame(offset, flags, ctrl, pmod, srca, size, colr, width, height, x >> 12, y >> 12))
            offset += RECORD
            if flags & LIST_END:
                lists.append(current)
                current = []
            continue
        current = []
        offset += 2
    return lists


def frame_words(frame):
    return (frame.ctrl, frame.pmod, frame.colr, frame.srca, frame.size)


def command_words(command):
    return (command.ctrl, command.pmod, command.colr, command.srca, command.size)


def pick_reticle(screen, drawn):
    """Return the scaled sprite RETICLE_SIZE pixels each way on screen nearest the screen's centre."""
    centre = (screen[0] / 2, screen[1] / 2)
    best = None
    low, high = RETICLE_SIZE
    for command in drawn:
        x0, y0, x1, y1 = command.box
        if command.command != 1 or not (low <= x1 - x0 <= high and low <= y1 - y0 <= high):
            continue
        distance = ((x0 + x1) / 2 - centre[0]) ** 2 + ((y0 + y1) / 2 - centre[1]) ** 2
        if best is None or distance < best[0]:
            best = (distance, command)
    if best is None:
        raise ValueError(f"no scaled sprite {low} to {high} pixels each way in the state's command list")
    return best[1]


def find_list(lists, srca):
    """Return (frame list, record) for the first record whose pixels are at srca."""
    for frames in lists:
        for frame in frames:
            if frame.srca == srca:
                return frames, frame
    raise ValueError(f"no frame record in 1ST_READ.PRG has the reticle's pixels (CMDSRCA 0x{srca:04X})")


def search_files(disc, pattern):
    """Return [(file name, offset)] for every place pattern is found in the disc's files."""
    found = []
    for name, lba, size in disc.files:
        data = disc.read_file(lba, size)
        at = data.find(pattern)
        while at >= 0:
            found.append((name, at))
            at = data.find(pattern, at + 1)
    return found


def require_mode_1(label, pmod):
    if colour_mode(pmod) != 1:
        raise ValueError(f"{label} is colour mode {colour_mode(pmod)} (CMDPMOD 0x{pmod:04X}), not 1")


def find_marker(prg, cgb_size):
    """Return (offset, colr, srca, size) of the lock-on marker's literal pool in 1ST_READ.PRG."""
    found = []
    head = struct.pack(">2H", *MARKER_WORDS)
    at = prg.find(head)
    while at >= 0:
        if at % 2 == 0 and at + 10 <= len(prg):
            colr, srca, size = struct.unpack(">3H", prg[at + 4:at + 10])
            inside = lambda unit, n: 0 <= (unit - CGB_BASE) * 8 and (unit - CGB_BASE) * 8 + n <= cgb_size
            width, height = (size >> 8) * 8, size & 0xFF
            if width and height and inside(colr, 32) and inside(srca, width * height // 2):
                found.append((at, colr, srca, size))
        at = prg.find(head, at + 1)
    if len(found) != 1:
        raise ValueError(f"expected one lock-on marker literal pool in 1ST_READ.PRG, found {len(found)}")
    return found[0]


def compare(label, ours, theirs):
    if ours == theirs:
        print(f"{label}: identical ({len(ours):#x} bytes)")
        return True
    first = next((i for i, (a, b) in enumerate(zip(ours, theirs)) if a != b), min(len(ours), len(theirs)))
    print(f"{label}: differs from byte {first:#x}")
    return False


def scale(width, height, rgba, factor):
    out = bytearray()
    for y in range(height * factor):
        row = rgba[(y // factor) * width * 4:(y // factor + 1) * width * 4]
        for x in range(width * factor):
            out += row[(x // factor) * 4:(x // factor) * 4 + 4]
    return width * factor, height * factor, bytes(out)


def sheet(images, factor=4, pad=4):
    scaled = [scale(w, h, rgba, factor) for w, h, rgba in images]
    width = sum(w for w, _, _ in scaled) + pad * (len(scaled) + 1)
    height = max(h for _, h, _ in scaled) + pad * 2
    out = bytearray(b"\x30\x30\x30\xff" * (width * height))
    x0 = pad
    for w, h, rgba in scaled:
        for y in range(h):
            start = ((pad + y) * width + x0) * 4
            out[start:start + w * 4] = rgba[y * w * 4:(y + 1) * w * 4]
        x0 += w + pad
    return width, height, bytes(out)


def main(argv):
    if len(argv) == 2 and argv[1] in ("-h", "--help"):
        print(__doc__)
        return 0
    if len(argv) != 4 or any(a.startswith("-") for a in argv[1:]):
        print("sprite_probe: error: expected <disc image> <out_dir> <state_dir>; -h prints the usage",
              file=sys.stderr)
        return 1
    out = Path(argv[2]).resolve()
    extracted = (Path(__file__).resolve().parent.parent / "extracted").resolve()
    if extracted not in out.parents and out != extracted:
        print(f"sprite_probe: error: out_dir must be inside {extracted}", file=sys.stderr)
        return 1
    disc = DiscImage(argv[1])
    header = disc.header()
    cgb, prg = disc.file("COMMON.CGB"), disc.file("1ST_READ.PRG")
    vram = (Path(argv[3]) / "VDP1_VRAM.bin").read_bytes()
    print(f"{header['product']} {header['version']}")

    screen, drawn = walk_commands(vram)
    print(f"state: screen {screen[0]}x{screen[1]}, {len(drawn)} commands drawn")
    for c in drawn:
        if c.command <= 2:
            print(f"  0x{c.address:05X} cmd {c.command} box {c.box} mode {colour_mode(c.pmod)} "
                  f"{c.width}x{c.height} pmod 0x{c.pmod:04X} colr 0x{c.colr * 8:05X} srca 0x{c.srca * 8:05X}")

    command = pick_reticle(screen, drawn)
    require_mode_1("the reticle", command.pmod)
    frames, record = find_list(find_frame_lists(prg), command.srca)
    print(f"reticle: command 0x{command.address:05X}, box {command.box}, {command.width}x{command.height}, "
          f"mode {colour_mode(command.pmod)}, pixels VRAM 0x{command.srca * 8:05X}, colours 0x{command.colr * 8:05X}")
    start = frames[0].offset
    print(f"frame list: 1ST_READ.PRG 0x{start:X}, {len(frames)} records: "
          + ", ".join(f"COMMON.CGB 0x{(f.srca - CGB_BASE) * 8:X} {f.width}x{f.height}" for f in frames))

    same = compare(f"COMMON.CGB (VDP1 VRAM 0x{COMMON_CGB_VRAM:X})", cgb,
                   vram[COMMON_CGB_VRAM:COMMON_CGB_VRAM + len(cgb)])
    pixels = (command.srca - CGB_BASE) * 8
    size = command.width * command.height // 2
    same &= compare(f"reticle pixels (COMMON.CGB 0x{pixels:X})", cgb[pixels:pixels + size],
                    vram[command.srca * 8:command.srca * 8 + size])
    colours = (command.colr - CGB_BASE) * 8
    same &= compare(f"reticle colours (COMMON.CGB 0x{colours:X})", cgb[colours:colours + 32],
                    vram[command.colr * 8:command.colr * 8 + 32])
    same &= compare(f"reticle command words (record at 1ST_READ.PRG 0x{record.offset:X})",
                    struct.pack(">5H", *frame_words(record)), struct.pack(">5H", *command_words(command)))
    for label, pattern in (("reticle pixels", cgb[pixels:pixels + size]), ("reticle colours", cgb[colours:colours + 32])):
        found = search_files(disc, pattern)
        print(f"{label} on the disc: " + (", ".join(f"{name} 0x{at:X}" for name, at in found) or "nowhere"))
    tables = start - GOURAUD_TABLES * 8
    state_gouraud = vram[command.grda * 8:command.grda * 8 + 8]
    match = [i for i in range(GOURAUD_TABLES) if prg[tables + i * 8:tables + i * 8 + 8] == state_gouraud]
    if match:
        print(f"reticle Gouraud table (VRAM 0x{command.grda * 8:05X}): identical to table {match[0]} "
              f"at 1ST_READ.PRG 0x{tables + match[0] * 8:X}")
    else:
        print(f"reticle Gouraud table (VRAM 0x{command.grda * 8:05X}): matches none of the tables "
              f"at 1ST_READ.PRG 0x{tables:X}")
        same = False

    marker_at, marker_colr, marker_srca, marker_size = find_marker(prg, len(cgb))
    require_mode_1("the lock-on marker", MARKER_WORDS[1])
    marker_w, marker_h = (marker_size >> 8) * 8, marker_size & 0xFF
    print(f"lock-on marker (lead): 1ST_READ.PRG 0x{marker_at:X}, COMMON.CGB "
          f"0x{(marker_srca - CGB_BASE) * 8:X} {marker_w}x{marker_h}, colours 0x{(marker_colr - CGB_BASE) * 8:X}")

    out.mkdir(parents=True, exist_ok=True)
    images, written = [], []
    for f in frames:
        key = frame_words(f)
        if any(frame_words(g) == key for g in frames[:frames.index(f)]):
            continue
        n = len(written)
        rgba = decode(cgb, CGB_BASE, f.pmod, f.colr, f.srca, f.width, f.height)
        write_png(out / f"reticle_frame{n}.png", f.width, f.height, rgba)
        images.append((f.width, f.height, rgba))
        written.append(f"reticle_frame{n}.png")
    rgba = decode(vram, 0, command.pmod, command.colr, command.srca, command.width, command.height)
    write_png(out / "reticle_state.png", command.width, command.height, rgba)
    images.append((command.width, command.height, rgba))
    rgba = decode(cgb, CGB_BASE, MARKER_WORDS[1], marker_colr, marker_srca, marker_w, marker_h)
    write_png(out / "lockon_marker.png", marker_w, marker_h, rgba)
    images.append((marker_w, marker_h, rgba))
    write_png(out / "sheet.png", *sheet(images))
    print(f"wrote {', '.join(written)}, reticle_state.png, lockon_marker.png and sheet.png to {out}")
    return 0 if same else 1


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv))
    except (OSError, ValueError, IndexError, StopIteration, struct.error) as e:
        print(f"sprite_probe: error: {e}", file=sys.stderr)
        sys.exit(1)
