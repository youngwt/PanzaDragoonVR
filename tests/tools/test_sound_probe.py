"""tools/sound_probe.py's area maps, tone and sequence banks, pitch, WAV writing and mix, on bytes built by hand."""
import contextlib
import io
import struct
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
import sound_probe  # noqa: E402


def area(kind, bank, address, size, flags=0):
    return bytes([kind << 4 | bank]) + address.to_bytes(3, "big") + bytes([flags]) + size.to_bytes(3, "big")


def layer(start=0, end=127, flags=0x0000, sa=0, lsa=0, lea=0, env1=0x001F, env2=0x000F, tl=0, lfo=0, isel=0,
          pan=0xE0, base=60, fine=0):
    return struct.pack(">2B11H3B5x", start, end, flags, sa, lsa, lea, env1, env2, tl, 0, 0, lfo, isel,
                       pan, base, fine & 0xFF)


def tone_bank(voices, tail=b""):
    """A bank whose four tables are empty and sit, as on the disc, straight after the voices'
    offsets; voices is a list of lists of layer bytes."""
    header_size = 8 + 2 * len(voices)
    body, offsets = b"", []
    for layers in voices:
        offsets.append(header_size + len(body))
        body += bytes([0, 0, (len(layers) - 1) & 0xFF, 0]) + b"".join(layers)
    tables = [header_size] * 4
    return struct.pack(f">4H{len(voices)}H", *tables, *offsets) + body + tail


def song(events, resolution=0x180, step=0x20, tempo=500000):
    return struct.pack(">4H2I", resolution, 1, 0x10, 0x08, step, tempo) + bytes(events)


def sequence_bank(songs):
    head = 2 + 4 * len(songs)
    out, offsets = b"", []
    for s in songs:
        offsets.append(head + len(out))
        out += s + (b"\0" if len(s) % 2 else b"")
    return struct.pack(f">H{len(songs)}I", len(songs), *offsets) + out


class AreaMapTests(unittest.TestCase):
    def test_maps_end_at_0xff_and_split_into_areas(self):
        data = (area(1, 0, 0xB000, 0x100) + area(0, 1, 0xB100, 0x200, 0x80) + b"\xff"
                + area(0, 0, 0xB000, 0x80) + b"\xff")
        maps = sound_probe.parse_area_maps(data)
        self.assertEqual(len(maps), 2)
        self.assertEqual(maps[0][1], sound_probe.Area(0, 1, 0xB100, 0x80, 0x200))
        self.assertEqual(sound_probe.map_span(maps[0]), (0xB000, 0xB300))

    def test_a_file_matches_the_maps_that_fill_its_size(self):
        maps = sound_probe.parse_area_maps(area(1, 0, 0xB000, 0x100) + area(0, 0, 0xB100, 0x200) + b"\xff"
                                           + area(1, 0, 0xB000, 0x300) + b"\xff" + area(1, 0, 0xB000, 0x10) + b"\xff")
        self.assertEqual(sound_probe.maps_for_size(maps, 0x300), [0, 1])
        self.assertEqual(sound_probe.maps_for_size(maps, 0x301), [])

    def test_a_map_with_no_end_is_an_error(self):
        with self.assertRaises(ValueError):
            sound_probe.parse_area_maps(area(1, 0, 0xB000, 0x100))


class ToneBankTests(unittest.TestCase):
    def test_voices_and_layers_are_read_from_the_header(self):
        bank = tone_bank([
            [layer(flags=0x0030, sa=0x1234, lsa=5, lea=100, base=72, fine=-16, isel=0x0001)],
            [layer(start=0, end=59, sa=0x10, lea=8), layer(start=60, end=127, flags=0x0001, sa=0x20, lea=8)],
        ])
        tables, voices = sound_probe.parse_tone_bank(bank)
        self.assertEqual(len(voices), 2)
        first = voices[0][2][0]
        self.assertEqual((first.loop, first.pcm8, first.sa, first.lsa, first.lea), (1, True, 0x1234, 5, 100))
        self.assertEqual((first.base_note, first.fine, first.isel, first.pan), (72, -16, 0x0001, 0xE0))
        self.assertEqual(voices[1][2][1].sa, 0x10020)
        self.assertEqual(tables, [tables[0]] * 4)

    def test_layers_are_chosen_by_their_note_range_and_overlapping_ones_all_sound(self):
        bank = tone_bank([[layer(start=0, end=59, sa=1), layer(start=60, end=127, sa=2), layer(sa=3)]])
        _, voices = sound_probe.parse_tone_bank(bank)
        self.assertEqual([l.sa for l in sound_probe.find_layers(voices, 0, 40)], [1, 3])
        self.assertEqual([l.sa for l in sound_probe.find_layers(voices, 0, 60)], [2, 3])
        self.assertEqual(sound_probe.find_layers(voices, 1, 60), [])
        self.assertEqual(sound_probe.find_layers(voices, None, 60), [])

    def test_a_voice_outside_the_bank_is_an_error(self):
        bank = struct.pack(">5H", 10, 10, 10, 10, 0x400)
        with self.assertRaises(ValueError):
            sound_probe.parse_tone_bank(bank)

    def test_a_first_table_shorter_than_the_header_is_an_error(self):
        with self.assertRaises(ValueError):
            sound_probe.parse_tone_bank(struct.pack(">4H", 4, 4, 4, 4))

    def test_samples_are_signed_and_lea_long(self):
        data = tone_bank([[layer(flags=0x0010, sa=0, lea=3), layer(sa=4, lea=2)]])
        _, voices = sound_probe.parse_tone_bank(data)
        bank = bytes([0x7F, 0x80, 0xFF, 0x00, 0x12, 0x34, 0xFF, 0xFE]) + data[8:]
        self.assertEqual(sound_probe.samples(bank, voices[0][2][0]), ([127, -128, -1], 8))
        self.assertEqual(sound_probe.samples(bank, voices[0][2][1]), ([0x1234, -2], 16))


class SequenceTests(unittest.TestCase):
    def test_a_song_gives_its_notes_with_bank_program_and_ticks(self):
        events = [0xB0, 0x20, 0x01, 0x00,       # bank select 1, delta 0
                  0xC0, 0x04, 0x01,             # program 4, delta 1
                  0xB0, 0x07, 0x7D, 0x01,       # volume, delta 1
                  0x00, 0x32, 0x5D, 0x63, 0x02,  # key 50, gate 0x63, delta 2
                  0x40, 0x37, 0x71, 0xD0, 0x15,  # key 55, gate 0x1D0, delta 0x15
                  0x83]
        songs = sound_probe.parse_sequence_bank(sequence_bank([song(events)]))
        s = songs[0]
        self.assertEqual(s.resolution, 0x180)
        self.assertEqual(s.tempos, [(0x20, 500000)])
        self.assertEqual([(n.tick, n.bank, n.program, n.key, n.velocity, n.gate) for n in s.notes],
                         [(2, 1, 4, 50, 0x5D, 0x63), (4, 1, 4, 55, 0x71, 0x1D0)])
        self.assertEqual(s.length, 4 + 0x1D0)

    def test_gate_and_delta_extensions_add_to_the_next_note(self):
        events = [0x88, 0x8C, 0x20, 0x30, 0x7F, 0x80, 0x02, 0x00, 0x31, 0x7F, 0x01, 0x00, 0x83]
        s = sound_probe.parse_sequence_bank(sequence_bank([song(events)]))[0]
        self.assertEqual([(n.tick, n.gate) for n in s.notes], [(0, 0x280), (0x202, 1)])

    def test_a_song_ends_at_0x83_before_the_next(self):
        bank = sequence_bank([song([0x00, 0x30, 0x7F, 0x10, 0x00, 0x83]), song([0x83])])
        first, second = sound_probe.parse_sequence_bank(bank)
        self.assertEqual(first.end, first.offset + 0x10 + 6)
        self.assertEqual(second.notes, [])

    def test_an_unreadable_song_is_reported_and_the_others_kept(self):
        bank = sequence_bank([song([0x00, 0x30, 0x7F, 0x10, 0x00]), song([0x84]), song([0x83])])
        first, second, third = sound_probe.parse_sequence_bank(bank)
        self.assertIn("no end", first)
        self.assertIn("unknown event 0x84", second)
        self.assertEqual(third.notes, [])


class PitchTests(unittest.TestCase):
    def test_a_note_plays_at_44100_hz_times_two_to_the_semitones_from_the_base_note(self):
        l = sound_probe.parse_layer(layer(base=72))
        self.assertAlmostEqual(sound_probe.pitch_ratio(48, l), 0.25)
        self.assertAlmostEqual(sound_probe.pitch_ratio(84, l), 2.0)
        self.assertAlmostEqual(sound_probe.pitch_ratio(72, sound_probe.parse_layer(layer(base=72, fine=64))),
                               2 ** (0.25 / 12))

    def test_the_slot_pitch_is_octave_and_fns(self):
        self.assertAlmostEqual(sound_probe.slot_ratio(-4, 0x259), 2 ** -4 * (1 + 0x259 / 1024))
        self.assertAlmostEqual(12 * __import__("math").log2(sound_probe.slot_ratio(-2, 0)), -24)

    def test_a_slot_s_registers_are_decoded(self):
        regs = [0x0835, 0x12EE, 0x0004, 0x143E, 0x0014, 0x000C, 0x001F, 0, 0x6259, 0, 0x0001, 0xC000, 0, 0, 0, 0]
        s = sound_probe.decode_slot(regs)
        self.assertEqual((s["key_on"], s["loop"], s["pcm8"], s["sa"], s["lsa"], s["lea"]),
                         (True, 1, True, 0x512EE, 4, 0x143E))
        self.assertEqual((s["octave"], s["fns"], s["tl"]), (-4, 0x259, 0x1F))


class WavTests(unittest.TestCase):
    def test_a_16_bit_wav_is_little_endian_pcm(self):
        data = sound_probe.wav_bytes([1, -2], 16, 11025)
        self.assertEqual(data[:4], b"RIFF")
        self.assertEqual(struct.unpack("<I", data[4:8])[0], len(data) - 8)
        self.assertEqual(data[8:16], b"WAVEfmt ")
        self.assertEqual(struct.unpack("<IHHIIHH", data[16:36]), (16, 1, 1, 11025, 22050, 2, 16))
        self.assertEqual(data[36:44], b"data" + struct.pack("<I", 4))
        self.assertEqual(data[44:], struct.pack("<2h", 1, -2))

    def test_an_8_bit_wav_is_stored_unsigned(self):
        data = sound_probe.wav_bytes([-128, 0, 127], 8, 8000)
        self.assertEqual(struct.unpack("<IHHIIHH", data[16:36]), (16, 1, 1, 8000, 8000, 1, 8))
        self.assertEqual(data[44:], bytes([0, 128, 255]))


class MixTests(unittest.TestCase):
    def test_a_note_plays_its_sample_for_its_gate_and_every_layer_sounds(self):
        bank_data = tone_bank([[layer(sa=0, lea=4, base=60), layer(sa=0, lea=4, base=48)]])
        bank = bytes(struct.pack(">4h", 100, 200, 300, 400)) + bank_data[8:]
        _, voices = sound_probe.parse_tone_bank(bank_data)
        tick = sound_probe.Note(0, 0, 0, 1, 60, 127, 1)
        s = sound_probe.Song(0, 441, [], [tick], 1, 0)   # one tick of 1/441 s at 1 s a beat: 100 samples
        out = sound_probe.mix_song(s, {1: (bank, voices)}, 1_000_000)
        self.assertEqual(len(out), 101)
        # The base-60 layer plays at 1 step a sample, the base-48 one at 2.
        self.assertEqual(out[:4], [100 + 100, 200 + 300, 300 + 0, 400 + 0])
        self.assertEqual(out[4:], [0] * 97)

    def test_a_looping_layer_repeats_from_its_loop_start(self):
        bank_data = tone_bank([[layer(flags=0x0020, sa=0, lsa=1, lea=3, base=60)]])
        bank = bytes(struct.pack(">3h", 10, 20, 30)) + bank_data[6:]
        _, voices = sound_probe.parse_tone_bank(bank_data)
        s = sound_probe.Song(0, 441, [], [sound_probe.Note(0, 0, 0, 1, 60, 127, 1)], 1, 0)
        out = sound_probe.mix_song(s, {1: (bank, voices)}, 1_000_000)
        self.assertEqual(out[:7], [10, 20, 30, 20, 30, 20, 30])


    def test_a_loop_shorter_than_a_step_stays_inside_the_sample(self):
        # A 1-sample loop played two octaves above the base note steps 4 samples at a time.
        bank_data = tone_bank([[layer(flags=0x0020, sa=0, lsa=2, lea=3, base=60)]])
        bank = bytes(struct.pack(">3h", 10, 20, 30)) + bank_data[6:]
        _, voices = sound_probe.parse_tone_bank(bank_data)
        s = sound_probe.Song(0, 441, [], [sound_probe.Note(0, 0, 0, 1, 84, 127, 1)], 1, 0)
        out = sound_probe.mix_song(s, {1: (bank, voices)}, 1_000_000)
        self.assertEqual(out[:4], [10, 30, 30, 30])


class HeldMapTests(unittest.TestCase):
    def test_an_0xff_inside_an_address_or_size_does_not_end_the_map(self):
        data = area(0, 0, 0xB0FF00, 0x00FFFF) + area(1, 0, 0xB000, 0x10) + b"\xff" + b"\x10\x00"
        areas = sound_probe.parse_held_map(data)
        self.assertEqual([(a.address, a.size) for a in areas], [(0xB0FF00, 0xFFFF), (0xB000, 0x10)])

    def test_no_map_is_an_error(self):
        with self.assertRaises(ValueError):
            sound_probe.parse_held_map(b"\xff" + bytes(15))


class CompareTests(unittest.TestCase):
    def test_a_difference_is_one_error_line(self):
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            self.assertFalse(sound_probe.compare("tone 1", b"ab", b"ac"))
            self.assertTrue(sound_probe.compare("seq 1", b"ab", b"ab"))
        self.assertEqual(err.getvalue(), "sound_probe: error: tone 1 differs from the state\n")


class EffectTableTests(unittest.TestCase):
    def test_the_table_is_found_through_the_record_pointer(self):
        work_h = bytearray(0x100000)
        work_l = bytearray(0x100000)
        work_h[0x7EC64:0x7EC68] = (0x00205DF8).to_bytes(4, "big")
        work_l[0x5DF8:0x5E04] = struct.pack(">IIHH", 0x00205CF8, 0x002056B0, 4, 2)
        work_l[0x56B0:0x56B8] = bytes([1, 0, 0, 0, 1, 3, 0, 2])
        table, entries = sound_probe.effect_table(bytes(work_h), bytes(work_l))
        self.assertEqual(table, 0x2056B0)
        self.assertEqual(entries, [bytes([1, 0, 0, 0]), bytes([1, 3, 0, 2])])

    def test_a_pointer_outside_work_ram_is_an_error(self):
        work_h = bytearray(0x100000)
        work_h[0x7EC64:0x7EC68] = (0x25A00000).to_bytes(4, "big")
        with self.assertRaises(ValueError):
            sound_probe.effect_table(bytes(work_h), bytes(0x100000))


class MainTests(unittest.TestCase):
    def test_help_prints_the_usage_and_exits_0(self):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            self.assertEqual(sound_probe.main(["sound_probe.py", "-h"]), 0)
        self.assertIn("sound_probe.py [-h]", out.getvalue())

    def test_wrong_argument_count_is_one_error_line(self):
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            self.assertEqual(sound_probe.main(["sound_probe.py", "disc.bin"]), 1)
        self.assertTrue(err.getvalue().startswith("sound_probe: error: expected"))
        self.assertEqual(err.getvalue().count("\n"), 1)

    def test_out_dir_outside_extracted_is_an_error(self):
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            self.assertEqual(sound_probe.main(["sound_probe.py", "disc.bin", "/tmp/out"]), 1)
        self.assertIn("out_dir must be inside", err.getvalue())

    def test_a_missing_disc_is_one_error_line(self):
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            self.assertEqual(sound_probe.main(["sound_probe.py", str(ROOT / "no-such-disc.bin"),
                                               str(ROOT / "extracted" / "sound-probe-test")]), 1)
        self.assertTrue(err.getvalue().startswith("sound_probe: error: "))
        self.assertEqual(err.getvalue().count("\n"), 1)

    def test_file_needs_a_name(self):
        err = io.StringIO()
        with contextlib.redirect_stderr(err):
            self.assertEqual(sound_probe.main(["sound_probe.py", "disc.bin", "out", "--file"]), 1)
        self.assertIn("--file needs a file name", err.getvalue())


if __name__ == "__main__":
    unittest.main()
