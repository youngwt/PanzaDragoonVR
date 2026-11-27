"""tools/sprite_probe.py's command-list walk, frame lists and lock-on marker search, on bytes built by hand."""
import contextlib
import io
import struct
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
import sprite_probe  # noqa: E402


def command(ctrl, link=0, pmod=0, colr=0, srca=0, size=0, xy=(0,) * 8, grda=0):
    return struct.pack(">6H8h2H", ctrl, link, pmod, colr, srca, size, *xy, grda, 0)


def vram_with(commands):
    """VRAM holding (address, command bytes) pairs."""
    vram = bytearray(0x1000)
    for address, data in commands:
        vram[address:address + 32] = data
    return bytes(vram)


class WalkCommandsTests(unittest.TestCase):
    def test_sprites_are_placed_by_the_local_coordinates(self):
        vram = vram_with([
            (0x00, command(9, xy=(0, 0, 0, 0, 352, 224, 0, 0))),
            (0x20, command(10, xy=(176, 112, 0, 0, 0, 0, 0, 0))),
            (0x40, command(0x0001, pmod=0x148C, colr=0x2A84, srca=0x2938, size=0x0316,
                           xy=(-10, -46, 0, 0, 14, -24, 0, 0), grda=0xFFBA)),
            (0x60, command(0x0002, size=0x0208, xy=(1, 2, 9, 2, 9, 10, 1, 10))),
            (0x80, command(0x8000)),
        ])
        screen, drawn = sprite_probe.walk_commands(vram)
        self.assertEqual(screen, (352, 224))
        self.assertEqual([c.address for c in drawn], [0x40, 0x60])
        self.assertEqual(drawn[0].box, (166, 66, 190, 88))
        self.assertEqual((drawn[0].width, drawn[0].height, drawn[0].grda), (24, 22, 0xFFBA))
        self.assertEqual(drawn[1].box, (177, 114, 185, 122))

    def test_a_scaled_sprite_with_a_zoom_point_is_placed_by_it(self):
        # Zoom point 0xA (centre): XA/YA is the centre, XB/YB the width and height drawn.
        # Zoom point 0x5 (top left): XA/YA is the top left corner.
        vram = vram_with([
            (0x00, command(0x0A01, size=0x0316, xy=(100, 50, 24, 22, 0, 0, 0, 0))),
            (0x20, command(0x0501, size=0x0316, xy=(100, 50, 24, 22, 0, 0, 0, 0))),
            (0x40, command(0x0F01, size=0x0316, xy=(100, 50, 24, 22, 0, 0, 0, 0))),
            (0x60, command(0x8000)),
        ])
        _, drawn = sprite_probe.walk_commands(vram)
        self.assertEqual([c.box for c in drawn], [(88, 39, 112, 61), (100, 50, 124, 72), (76, 28, 100, 50)])

    def test_jumps_skips_and_the_end_bit_are_followed(self):
        # 0x00 calls 0x100, which returns to 0x20; 0x20 is skipped; 0x40 jumps to 0x200, which ends.
        vram = vram_with([
            (0x000, command(0x2000 | 0, link=0x100 // 8, size=0x0108)),
            (0x100, command(0x3000 | 0, size=0x0108)),
            (0x020, command(0x4000 | 0, size=0x0108)),
            (0x040, command(0x1000 | 0, link=0x200 // 8, size=0x0108)),
            (0x200, command(0x8000)),
            (0x060, command(0, size=0x0108)),
        ])
        _, drawn = sprite_probe.walk_commands(vram)
        self.assertEqual([c.address for c in drawn], [0x000, 0x100, 0x040])

    def test_a_loop_stops_at_a_command_already_seen(self):
        vram = vram_with([(0x00, command(0x1000, link=0, size=0x0108))])
        _, drawn = sprite_probe.walk_commands(vram)
        self.assertEqual(len(drawn), 1)


def record(flags, srca, size, colr, x=-10, y=11):
    width, height = (size >> 8) * 8, size & 0xFF
    return struct.pack(">6H4i", flags, 0x1001, 0x148C, srca, size, colr,
                       width << 12, height << 12, x << 12, y << 12)


class FrameListTests(unittest.TestCase):
    def test_a_list_runs_to_the_record_with_the_end_flag(self):
        prg = b"\x00" * 6 + record(1, 0x2938, 0x0316, 0x2A84) + record(0x101, 0x295C, 0x0311, 0x2A84, -9, 9)
        lists = sprite_probe.find_frame_lists(prg)
        self.assertEqual(len(lists), 1)
        self.assertEqual([f.offset for f in lists[0]], [6, 6 + 28])
        self.assertEqual((lists[0][1].srca, lists[0][1].width, lists[0][1].height, lists[0][1].x, lists[0][1].y),
                         (0x295C, 24, 17, -9, 9))

    def test_records_whose_size_disagrees_are_not_frames(self):
        bad = bytearray(record(0x101, 0x2938, 0x0316, 0x2A84))
        struct.pack_into(">i", bad, 12, 16 << 12)
        self.assertEqual(sprite_probe.find_frame_lists(bytes(bad)), [])

    def test_a_list_with_no_end_flag_is_not_kept(self):
        self.assertEqual(sprite_probe.find_frame_lists(record(1, 0x2938, 0x0316, 0x2A84)), [])

    def test_the_list_is_found_by_the_pixel_address(self):
        prg = record(1, 0x2000, 0x0316, 0x2A84) + record(0x101, 0x2938, 0x0316, 0x2A84)
        frames, frame = sprite_probe.find_list(sprite_probe.find_frame_lists(prg), 0x2938)
        self.assertEqual((len(frames), frame.offset), (2, 28))

    def test_no_record_with_the_pixel_address_is_an_error(self):
        with self.assertRaisesRegex(ValueError, "CMDSRCA 0x2938"):
            sprite_probe.find_list([], 0x2938)


def sprite(address, command, box):
    return sprite_probe.Command(address=address, command=command, ctrl=0x1001, pmod=0x148C, colr=0x2A84,
                                srca=0x2938, size=0x0316, width=24, height=22, box=box, grda=0)


class PickReticleTests(unittest.TestCase):
    def test_the_reticle_is_the_scaled_sprite_of_its_size_nearest_the_centre(self):
        far = sprite(0x40, 1, (0, 0, 24, 22))
        near = sprite(0x60, 1, (160, 80, 184, 102))
        distorted = sprite(0x80, 2, (170, 105, 190, 125))
        large = sprite(0xA0, 1, (150, 90, 200, 140))
        small = sprite(0xC0, 1, (174, 110, 180, 116))
        self.assertEqual(sprite_probe.pick_reticle((352, 224), [far, near, distorted, large, small]).address, 0x60)

    def test_no_sprite_of_the_size_is_an_error(self):
        with self.assertRaisesRegex(ValueError, "no scaled sprite"):
            sprite_probe.pick_reticle((352, 224), [sprite(0x40, 1, (0, 0, 64, 64))])

    def test_a_reticle_not_in_colour_mode_1_is_an_error(self):
        with self.assertRaisesRegex(ValueError, "colour mode 4"):
            sprite_probe.require_mode_1("the reticle", 0x14A0)
        sprite_probe.require_mode_1("the reticle", 0x148C)


class MarkerTests(unittest.TestCase):
    def test_the_marker_is_the_literal_pool_pointing_into_common_cgb(self):
        prg = b"\x00\x09" + struct.pack(">5H", 0x1001, 0x048C, 0x2AEC, 0x27E8, 0x0318)
        self.assertEqual(sprite_probe.find_marker(prg, 0x5840), (2, 0x2AEC, 0x27E8, 0x0318))

    def test_a_pool_outside_common_cgb_is_not_the_marker(self):
        prg = struct.pack(">5H", 0x1001, 0x048C, 0x2AEC, 0x3000, 0x0318)
        with self.assertRaisesRegex(ValueError, "found 0"):
            sprite_probe.find_marker(prg, 0x5840)


class MainTests(unittest.TestCase):
    def test_help_prints_the_usage_and_exits_0(self):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            self.assertEqual(sprite_probe.main(["sprite_probe.py", "-h"]), 0)
        self.assertIn("sprite_probe.py [-h]", out.getvalue())

    def test_wrong_argument_count_is_one_error_line(self):
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            self.assertEqual(sprite_probe.main(["sprite_probe.py", "disc.bin", "out"]), 1)
        self.assertTrue(err.getvalue().startswith("sprite_probe: error: expected <disc image>"))
        self.assertEqual(err.getvalue().count("\n"), 1)

    def test_out_dir_outside_extracted_is_an_error(self):
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            self.assertEqual(sprite_probe.main(["sprite_probe.py", "disc.bin", "/tmp/out", "state"]), 1)
        self.assertIn("sprite_probe: error: out_dir must be inside", err.getvalue())


if __name__ == "__main__":
    unittest.main()
