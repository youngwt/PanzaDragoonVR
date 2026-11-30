# Zwei disc formats

What is known about the disc as of 2026-11-30 (first written 2026-10-06), worked out from the image, one Episode 3 save state and, for the sound, one Episode 1 state taken after shots. "By eye" means confirmed only by looking at the output.

## Disc

- `PANZER DRAGOON ZWEI`, GS-9049, V1.001, 1996-02-27.
- Track 1 is MODE1/2352 with an ordinary ISO9660 file system. Tracks 2 to 4 are short CD audio.
- 308 files, named by episode.

## Files

| Files | Holds | State |
|-------|-------|-------|
| `EPISODE3.PRG` | Episode 3 code; loads the `E03*` and `COMMON` pairs by name. Also holds the floor and canopy planes, packed (0x3FDAC to 0x52ACB), which make up most of the high-entropy region (about 0x40000 to 0x53FFF) | Loads at 0x06080000; mostly undisassembled |
| `EPISODE3.DAT` | Repeating 3x4 matrices in 4.12 fixed point (rotation plus position) | Looks like recorded motion; what it drives is unknown |
| `AREAMAP.SND`, `*.SND` | Sound: Sega's standard sound driver's area maps, and one file per part of the game with its tone and sequence banks | `EPISODE3.SND` worked out and confirmed against the state; the gun's shot a lead, to be confirmed by ear (see Sound) |
| `COMMON.DAT` | Loads at 0x00200000 (work RAM low). Holds the sound effect tables, among other things | Confirmed: the whole file equals the state's work RAM low from 0x200000 (see Sound); the rest not looked at |
| `E03CMN`, `E03B0N0`..`E03B1N2`, `E03BOSS`, `E03END` (`.MDB` + `.CGB`) | Episode 3 models and textures | Textures decoded; geometry in the second layout (see Models) |
| `DRA01A`..`DRA10J` (`.MDB`, `.CGB`, `.MTB`) | The ten dragon forms | Textures and geometry worked out (see Models); `.MTB` is the forms' motion, worked out (see Motion) |
| `DRAnnE01`..`E07.GRB` | Per-corner shading words, 8 bytes a polygon | Confirmed for Episode 3 and `DRA09I`: the game points the models at `E03` (see Shading) |
| `COMMON.MDB`, `.CGB` | The rider. `COMMON.CGB` also holds sprites no `.MDB` record names, among them the aiming reticle and the lock-on marker | Geometry worked out (see The rider); reticle confirmed, marker a lead (see Reticle and lock-on marker) |
| `EPISODE2.SCB` (131,072 bytes) | The only `.SCB` on the disc | Guess: an Episode 2 scroll plane |
| `OPENINGA/B/C.cpk` | Intro videos | Not needed |
| `1ST_READ.PRG` | Core engine, including the LZ77 unpacker at 0x0600FD1C (see Floor and canopy), and the reticle's frame list and the lock-on marker's command words (see Reticle and lock-on marker) | Loads at 0x06008000 |

## Textures: `.CGB` + `.MDB`

- `.CGB` is raw VDP1 pixel data with no header.
- The paired `.MDB` holds, per polygon, four big-endian words in VDP1 command order: CMDPMOD, CMDCOLR, CMDSRCA, CMDSIZE.
- Width is `(CMDSIZE >> 8) * 8`. Height is `CMDSIZE & 0xFF`.
- CMDSRCA and CMDCOLR are VRAM addresses divided by 8. The address each `.CGB` loads at is not in the file; `tools/cgb_textures.py` infers it from the records, and it differs from file to file.
- The textures across all the pairs:

| Colour mode | State |
|-------------|-------|
| 1: 16 colours through a lookup table | Decoded in colour. The 32-byte RGB555 table is inside the `.CGB`. By eye on `E03B0N0`, `E03BOSS`, `DRA01A` |
| 4: 256 colours | Palette is in VDP2 colour RAM, filled from `EPISODE3.PRG` for Episode 3 (see Palettes). Coloured by eye on `E03CMN` and `E03END`; the extractor colours them from the table it finds (ticket 2.6) |
| 0: 16 colours from a colour bank | Records found by the scan, not all real. Lead: same colour RAM as mode 4. In Episode 3 the clear case is `E03BOSS`'s shadows (one dark colour); most other mode 0 records do not fit their `.CGB` and are likely false |
| 5 | Not handled |

- `.MDB` geometry: see Models.

## Models: `.MDB` geometry

Found 2026-10-30 (spike, ticket 2), from the files, the Episode 3 save state and the code in Ghidra. **Confirmed** below means a check that could have failed; **lead** means it fits but nothing tested it. All addresses are the JP disc's. Anyone can repeat the drawing from this section alone; the throwaway scripts are in `extracted/spike-mdb/`, which is git-ignored, and the drawings in `extracted/spike-mdb/out/`.

Everything is big-endian. A file holds absolute pointers, so an offset is `pointer - load address`.

### Load addresses

| File | Load address | Evidence |
|------|--------------|----------|
| `DRA*.MDB` (all ten) | 0x20288000 | Confirmed: the literal at 0x0601ED08 is passed to the file loader with the name table, and `DRA09I` is at that address in the state |
| `COMMON.MDB` | 0x20280000 | Confirmed: in the state at that address |
| `E03B0N*`, `E03BOSS` | 0x202DD000 | `E03B0N0` confirmed in the state; others lead, from their pointers |
| `E03B1N*` | 0x202EF000 | `E03B1N0` confirmed in the state; others lead |
| `E03CMN` | 0x202A0000 | Confirmed in the state |
| `E03END` | 0x202E3000 | Lead, from its pointers |

Ruled out: the lead that `DRA01A`'s longs in 0x0603xxxx are pointers. They are polygons' four one-byte corner indexes that happen to read that way (confirmed: they lie inside the polygon tables the headers point at). The real pointers are 0x2028xxxx, and `E03B0N0`'s are 0x202DDxxx.

### Node tree

- A node is three longs: mesh pointer, first child, next sibling. Any may be 0. A node with no mesh still takes a matrix, so it is a pure joint. Nodes are written children first, so they fill the end of the file. Confirmed: walking from the roots reaches a mesh that parses at every non-zero pointer, in all ten forms, `COMMON` and the nine `E03` files, with no corner index out of range.
- A root is a node that no other node points at. The last 12 bytes of a dragon file are its shadow root (below).
- Each root's tree has one 48-byte matrix per node, in depth-first order (node, children, then siblings), straight after that tree's last mesh. Confirmed: the table's pointers land exactly there, and the rebuilt model holds together.
- A matrix is 12 longs, row by row: `[r r r tx] [r r r ty] [r r r tz]`. The r values are 16.16 fixed point; the translations are whole units, as the vertices are. A vertex's position is the product of the matrices from the root down, applied to the vertex.

### First layout: 32-bit vertices (dragons, rider)

Mesh header, 32 bytes:

| Offset | Long |
|--------|------|
| 0 | Radius: the furthest vertex from the node's origin. Confirmed: radius / furthest vertex is 0.9997 to 1.0003 for all of `DRA01A` |
| 4 | Vertex count minus 1 |
| 8 | Pointer to the vertices: 3 signed longs each (x, y, z), whole units, not 16.16 |
| 12 | Polygon count minus 1 |
| 16 | Pointer to the polygons |
| 20 | Pointer to the shading table |
| 24 | Pointer to the normals: 3 longs each, 16.16, one per polygon. Confirmed: length 1 on all but one polygon across the forms |
| 28 | 0 |

Header, confirmed: every pointer and count parses on all ten forms and `COMMON`, and on `DRA01A` and `DRA05E`, where each mesh's tables were listed, the normals end exactly at its header. Vertices in whole units, confirmed by the radius check above and by the projection fit (see Corners).

A polygon is 16 bytes: 4 bytes of corner indexes (A, B, C, D), then CMDPMOD, CMDCOLR, CMDSRCA, CMDSIZE, then a flag word twice. Confirmed: no index is out of range on any form, the four words match the state's VDP1 commands, and the corner order passes the fit (see Corners). The two flag words were equal on every polygon of all ten forms (confirmed by count); why it is held twice is not known.

The file order is the vertices, polygons, shading, normals and header of each mesh in turn. Confirmed on `DRA01A` and `DRA05E` from the same listing; lead on the others.

### Second layout: 16-bit vertices (Episode 3, dragon shadows)

- Mesh header, 12 bytes: radius (long), vertex count (word), 0 (word), pointer to the vertices, then the polygons follow at once. The vertices are 3 signed words each, stored before the header, padded to a long. Confirmed: all such meshes in the nine `E03` files and the 14 on each dragon parse, with the vertices fitting before the header and no index out of range. That they sit directly before it and the padding: lead, seen in the gaps listed, not checked on every mesh.
- A polygon: 4 words of corner indexes, a word whose meaning is not known (0x2E00, 0x2C00, 0x2A00, 0x0C00 and 0x0800 are seen), the flag word, the four texture words, and, when CMDPMOD's low three bits are 4, 6 or 7, 4 shading words in place. Eight zero bytes end the list. Confirmed for low bits 4 and 0: walking the lists this way never ran off a file, and the flag and texture words land as records (nearly every scan record in the nine `E03` files is one of them). Lead for 6 and 7: no polygon with them was seen, and the rule comes from the VDP1 manual's Gouraud modes. Whether the flag word's meaning matches the first layout's: lead, by the same values and `E03B0N1`'s drawing.
- Vertices are scaled: multiply by 16, or by 64 in `E03END`. Confirmed: radius / furthest stored vertex is 16.00 to 16.13 across `E03B0N0`, `E03B0N1`, `E03B0N2`, `E03BOSS`, `E03CMN` and `DRA01A`'s shadow, and 64.00 for all of `E03END`. Where the game keeps the 64 is not traced. With the 16, `E03B0N1` draws as a flyer's body and two wings, by eye.
- `E03CMN`'s tail has many roots of one node each, so it is a set of separate pieces; how they are placed is not worked out.

So one Episode 3 `.MDB` does not have the dragon's layout: it has the same tree and matrices, and different meshes. Story 4.5 needs the first layout only; CAP-9 needs the second. `COMMON` and all dragon bodies are the first.

### The ten forms

- Each form is one file set, with no sharing between forms. Confirmed: no two of the `DRA01`..`DRA10` files are byte-identical, the load tables name each form's own `.MDB`, `.CGB` and `.MTB`, and every pointer walked stays inside its own file. Number and letter go together: `DRA01A`, `02B`, `03C`, `04D`, `05E`, `06F`, `07G`, `08H`, `09I`, `10J`.
- 1ST_READ at 0x0601ECAC takes a form index and loads that form. Its tables are indexed in this order, not the files' order: **0 A, 1 I, 2 B, 3 F, 4 C, 5 D, 6 H, 7 E, 8 G, 9 J**. Confirmed: the name tables in the state read so.
- 1ST_READ file offsets of the tables (add 0x06008000 for the address); PAL offsets are 0x9C more, same contents checked for the seat table:

| JP file offset | PAL | What |
|----------------|-----|------|
| 0x547C8 | 0x54864 | Body matrices, 10 pointers |
| 0x547F0 | 0x5488C | Body roots, 10 pointers |
| 0x54818 | | Shadow roots, 10 pointers |
| 0x54840 | 0x548DC | Rider offsets, 10 of 3 longs |

- Confirmed: for all ten, the body root found as the first unreferenced node equals the table's, the matrices follow its last mesh, and the shadow root is the last 12 bytes.
- Each file also holds a body tree of 27 nodes; a shadow tree of 27 nodes, in the second layout, of 14 flat cards (lead that they are a shadow: flat, one colour table, drawn through the body's matrices, 0x06021722); and, in forms A, B, C, D, F and I only, 30 more roots of 3 nodes each, each with its own 3 matrices. Those are 15 wing shapes a side that the game swaps into the wing nodes while the dragon raises or lowers its wings, not flapping frames (confirmed by code, see Motion: wing shapes). The still pose and the wing beat do not need them.
- Body nodes, depth first, the same in all ten (body parts by eye on `DRA01A`): 0 root; 1 to 5 hind leg at -X; 6 to 10 hind leg at +X; 11 trunk; 12 neck; 13 head; 14 empty; 15 to 20 tail; 21 to 23 wing at -X; 24 to 26 wing at +X. Mesh-bearing nodes vary between 17 and 24; the others are joints.
- Each form's measured size is left out of these notes: the spike's scripts in `extracted/spike-mdb/` print it. Forms differ a lot in size, `DRA05E` the smallest and `DRA10J` the largest (confirmed by measuring the rest pose).

- Separately moving parts: yes, the nodes. Confirmed: in the state the 27 live matrices at 0x0607CD88 are not the file's, with legs, wings and tail each turned their own way. Each mesh-bearing node is one `ModelPart`, its origin the translation of its product of matrices. The game copies 27 x 12 bytes for the tree (0x144) and animates from `.MTB` (see Motion).

### Link to the texture records

- A polygon's CMDPMOD, CMDCOLR, CMDSRCA and CMDSIZE **are** a texture record: at polygon offset + 4 in the first layout, + 12 in the second. A polygon's texture is the numbered texture with the same four words, as `Textures.Number` dedupes by them.
- Confirmed: on `DRA01A`, `DRA07G` the numbered textures and the polygons' distinct records are the same set; on `DRA09I` the one difference is 1 false numbered record and the flat polygon below. `FindRecords`' scan finds many false records, at any even offset, but few fit the `.CGB` and survive numbering.
- Polygons not found by the scan, and so not numbered: flat colours (CMDSIZE 0), in all forms; and mesh polygons, whose CMDPMOD high byte is 0x05, in `E03CMN` and none on a dragon. This does not affect story 4.5. It will need the author's call before CAP-9, because `FindRecords` fixes the numbering.

### Corners, flips, drawing mode, flat colour, three corners

- Corners: A, B, C, D go to VDP1's XA/YA to XD/YD in order. Confirmed: fitting one projection to 53 of `DRA09I`'s polygons against the state's VDP1 commands leaves a mean error of 0.37 pixels. On the 4 polygons whose words are unique, 0.27 pixels with the corners in order and 6.1 with them turned by one.
- Flips: the flag word's low byte is CMDCTRL's. 0x10 flips left to right, 0x20 top to bottom, low four bits 2 are a textured quad (distorted sprite). Confirmed: it equals the command's low byte on all 66 polygons matched in the state; flip meanings from the VDP1 manual, and the drawings look right by eye. The flips do not change the corner order (see Axes). Seen on the dragons: 0x02, 0x12, 0x22, 0x32, 0x04.
- Drawing mode to material, from CMDPMOD (lead, by the VDP1 manual; `opaque` and `cutout` look right by eye):

| Bits | Meaning | Material |
|------|---------|----------|
| 0x0040 set | Index 0 is drawn | `opaque` |
| 0x0040 clear | Index 0 is transparent | `cutout` |
| Low three bits 3 or 7 | Half-transparent | `half`. Not seen on any file checked |
| 0x0100 set | Mesh | `mesh`. Only in `E03CMN` |

  Dragons hold only CMDPMOD 0x04CC (`opaque`, shaded), 0x048C (`cutout`, shaded), 0x04C4 (flat, shaded) and, in the shadow, 0x0488 and 0x04C8 (no shading). All body polygons are shaded, and nearly all are colour mode 1.
- Flat colour: flag word low four bits 4, CMDSIZE 0, CMDSRCA 0, CMDCOLR the colour, RGB555 with the top bit set. Lead, from the VDP1 manual. Six body polygons across the forms, including `DRA03C`, `DRA05E`, `DRA08H`.
- Three corners: one index repeated. Any corner may be the repeated one, D = C most often. Confirmed by count; none has fewer than three distinct corners. As the asset contract says, the repeat is kept.

### Shading

- Each polygon has 4 RGB555 words, one per corner A to D, top bit set: 8 bytes a polygon. This is VDP1's Gouraud shading, and is baked: the backs are bright and the bellies dark.
- The file's table is replaced at load. Confirmed: in the state, every mesh pointer at header + 20 in `DRA09I`'s body and in `COMMON` is rewritten into 0x20233000, the bytes there equal `DRA09E03.GRB`, and the body's pointers advance by 8 per polygon, starting at 0, in tree order. Rider's start at 0x5B0. The wing frames and shadow are not rewritten.
- `DRAnnE01`, `03`, `05`, `07` hold one table (body + rider + others); `E02` and `E04` are ten times the size, `E06` twenty, except that `DRA02E06.GRB` is a little over twenty tables (confirmed by file sizes on all ten). Lead: frames of a change of light through those episodes. The table used per episode is from 0x0605CD5C and the pointers from 0x0605CA8C and 0x0605CBCC, indexed by episode and form.
- How to use them: VDP1 adds `word - 16` per channel, a known hardware rule, so 0x4210 changes nothing (lead for this game). The drawings multiply by `word / 16`, as a close stand-in.

### Axes and the front

- The rest pose has **+Y up, +X to the dragon's right, head towards -Z**. This is a right-handed system, the same handedness as glTF. Confirmed:
  - In the state's fit, +Y moves up the screen.
  - Moving towards +X reduces the projection's depth, with +Z going to the left of the screen: right-handed.
  - For every non-degenerate polygon of all ten forms and the rider, (B-A) x (C-A) points opposite the stored normal, flips or not. So corners A to D go clockwise seen from outside, as VDP1 draws them. That needs a right-handed system.
  - In the state's commands the rider's head is above his feet on the screen, and by eye `DRA01A_side.png` is the right way up.
- To glTF with the front on +Z: `(x, y, z)` becomes `(-x, y, -z)`, a half-turn about Y, so it is not a mirror. The wing pose of the rest differs by form: roughly level in most, but raised in `DRA06F` and `DRA07G`, whose wings reach several times higher than the rest of the body (confirmed by measuring the rest pose; by eye on `forms_quarter_sheet.png`). `DRA10J`'s also sit wholly above the origin, at y 2,462 to 2,956.

### The rider

- The rider is `COMMON.MDB`, first layout, 11 nodes. 0 hips; 1, 2 and 3, 4 legs; 5 body; 6, 7 arm; 8, 9 arm and gun; 10 head. By eye: a man in blue with a red hat, holding a gun out in front. The save state holds his live tree at 0x0607E3E8, built from the root 0x2028130C (0x0601F826).
- Where he goes. Confirmed by code: 0x060218CA and 0x06023966 read the offset (x, y, z) from the table at 0x0605C840, indexed by the form byte (getter 0x0601EED0), translate by it, and then draw the rider's tree (object + 0x28). Confirmed by fit, for `DRA09I` only: the projection fitted to the dragon misses the rider by a mean 8.1 pixels with no offset, and by 1.2 with the table's entry. Searching for the best offset independently landed within 150 units of that entry on each axis, at 1.05. Both trees share the root's matrix: 0x0607CD88 and 0x0607E46C start with the same 48 bytes.

- The table is 10 entries of 3 longs (x, y, z), in the index order above, at 1ST_READ file offset 0x54840 on JP and 0x548DC on PAL. Its values are not copied here, because they come from the disc. x is 0 in all ten (confirmed by reading them). It was found on each disc by searching for its bytes, so it is known only for these two discs; what happens on any other disc is story 5's to define.
- Decision (author, 2026-10-30): the seat is the game's rider position for that form, read from this table in 1ST_READ on the player's disc. The seat point is the rider's origin from the table, which lies inside his hips, not on the dragon's surface: the hips' mesh spans both sides of that origin in y (confirmed from `COMMON.MDB`'s vertices). The tuning settings adjust from there. By eye on `DRA01A` he sits astride the neck, near the head, not mid-way along the back.

### Scale

**4,000 units to a metre.** Nothing in the data says what a unit is, so the lead assumed a rider 1.7 m tall, measured by standing his parts up. Confirmed by the author's eye in the headset (story 4.6, 2026-10-30), a choice and not a fact of the disc; the seat settings can also rescale.

### On the PAL disc

Confirmed: the `DRA*`, `COMMON*` and `E03*` files are byte for byte the same on MK-81022 V1.000, including every `.MDB`, `.CGB`, `.MTB` and `.GRB`. Only `COMMON.DAT` differs.

### Not known

- Why the flag word is held twice, and the second layout's unknown word.
- The bytes before a dragon's first mesh (0x40 zeros) and the 0x20-byte zero blocks between some meshes. Lead: they stand for the empty joints. A few larger gaps in `DRA07G` and `DRA08H` were not looked at.
- Why `DRA02E06.GRB` is a little over twenty tables.
- Where `E03END`'s 64 comes from, and how `E03CMN`'s pieces are placed.

### How the drawing was made

Walk the body root's tree, multiply matrices, take each polygon's four corners, sample its decoded texture (corner A top left, B top right, C bottom right, D bottom left, then the flips), multiply by shading, add the rider at the table's offset, z-buffered. `python3 draw2.py` in `extracted/spike-mdb/` writes `out/forms_quarter_sheet.png` (all ten, with the rider) and `out/DRA01A_above.png`, `_side.png`, `_behind.png`.

## Motion: `.MTB`

Found 2026-11-09 (spike, backlog 18), from the files, the Episode 3 save state and the code in Ghidra. **Confirmed** and **lead** as in Models. Addresses are the JP disc's unless named. The throwaway scripts are in `extracted/spike-mtb/` (git-ignored), the drawings in `extracted/spike-mtb/out/`.

The answer in short: the wing beat, like all the dragon's movement, is in the form's own `.MTB`, as one Euler-angle pose per frame for 24 of the 27 body nodes. The game steps through the frames with no blending between them. Form 9, `DRA09I`, has a full wing beat in its own files, and the save state is caught on frame 25 of it.

### Load and layout

- Every `DRA*.MTB` loads at 0x20215000. Confirmed: the form loader 0x0601ECAC passes the literal at 0x0601ED20 with the form's `.MTB` name, and in the state `DRA09I.MTB` is at that address byte for byte. (The same loader also loads `SANAGI.MTB`; not looked at.)
- Big-endian. A file is frame records, then a table of absolute pointers that fills the end of the file. Each frame takes 300 bytes in all: a 288-byte pose and a 4-byte pointer in each of three tables (below), so the file size is a whole number of 300 bytes and the pointer table starts at `size - size / 300 * 12`. Confirmed: all ten sizes divide by 300, every pointer lands inside the file in increasing order, and the pointers run to the table's own start.
- A record is 12 bytes, six signed words: `tx ty tz rx ry rz`. The translation is in units of 16 (multiply by 16 for whole units), and the angles are 4,096 to a turn (both confirmed by the fit below).
- A pose is split into three parts with their own pointers. For a motion of n frames, the pointer table holds n pointers to part A, then n to part B, then n to part C, and the frames are stored in the same order (all A, all B, all C). Then the next motion follows.

| Part | Records | Body nodes (Models numbering) |
|------|---------|-------------------------------|
| A | 8 (96 bytes) | 12 neck, 13 head, 15 to 20 tail |
| B | 10 (120 bytes) | 0 root, 2 to 5 hind leg at -X, 7 to 10 hind leg at +X, 11 trunk |
| C | 6 (72 bytes) | 21 to 23 wing at -X, 24 to 26 wing at +X |

- Nodes 1, 6 (the hip joints) and 14 (the empty node) are not in the file: the game copies their matrices from the `.MDB` each frame. Confirmed by code (0x0601FF04, below) and by the state, where those three live matrices equal the file's.
- The node mapping is confirmed by code: 0x0601FF04 calls 0x0601FDB4 for node 0 with B's first record, then 0x0601FE64 with node numbers 2 to 5 and 7 to 11 on B's records 1 to 9, 12, 13 and 15 to 20 on A's, 21 to 26 on C's. The translations agree: each record's translation times 16 is near the `.MDB` matrix's for the node it drives, exactly in `DRA07G` and `DRA10J` and within 1,151 units in the rest (checked over every frame of all ten forms; some leg, wing and tail nodes change length a little through a motion).

### Building a node's matrix

- The local matrix is `Ry(ry) * Rx(rx) * Rz(rz)` with the translation `(tx, ty, tz) * 16`, replacing the `.MDB` matrix. `R` is the usual right-handed rotation (`Rz = [[c, -s, 0], [s, c, 0], [0, 0, 1]]`). Then the tree is multiplied as in Models.
- Confirmed by fit: of the six orders, `y x z` rebuilds all 24 of the state's live local matrices at 0x0607CD88 from `DRA09I` motion slot 0, frame 25, with every element within 4e-5 of the state's (the next-best frame is over 100 times worse), and every translation exactly. The other orders do not fit any frame. Confirmed by code: 0x0601FE64 starts from the identity, then calls the Y, X and Z rotations in that order, each with `angle << 16` plus a per-node value, then writes the translation shifted left by 4.
- The game adds its own per-node angle (from a 0x70-byte record per node) and, for node 0, a translation; they are zero in the state. Lead: they turn the head and body for steering. The drawing and the fit ignore them.

### Motions

- The motions are listed in 1ST_READ, not in the `.MTB`. A table of 10 pointers at 1ST_READ file offset 0x54750 (0x0605C750), in the form-index order of Models (0 A, 1 I, ...), points at each form's 12 slots. A slot is 16 bytes: pointers to its A, B and C pointer lists, then the frame count as 16.16 (a whole number). A slot of zeros is a motion the form does not have. The slots are at file offsets 0x53BC0 to 0x5433F, 0xC0 a form, in the files' order (A, B, C, D, E, F, G, H, I, J). On PAL the slot table is 0x9C later (0x53C5C), same bytes; the code is 0x44 later. The table of 10 pointers sits 0xA0 before the body roots table on both discs (0x54750 and 0x547F0 on JP, 0x547EC and 0x5488C on PAL), so the extractor finds it the way it finds the seat table (confirmed by extracting both discs, backlog 22).
- Every non-zero slot names a run of the file whose three pointer lists are each its frame count long (confirmed on all ten forms). Some slots share a run (slots 3 and 4 in most forms), and a few runs are in no slot (`DRA06F`'s last, `DRA10J`'s second).
- Which slot is which, from the code that chooses them (0x0601EB94) and the wing angles. Slots 0, 1, 5 and 6 loop; 3 and 4 play once then return to 0; 7 then 5; 8 then 6; 10 then 5; 11 then 0. By the wing root's roll: slot 0 is the wing beat, slot 1 a glide (wings near level, a slow ripple), slot 10 raises the wings, slot 11 lowers them, slots 5 to 9 are held with the wings raised (5 flutters, 6 holds them still while the tail and legs move), 3 and 4 are a beat that starts at the top. 0x0601EB94 sets nothing for slots 2 and 9 (slot 2 is a short beat); lead that they are unused or started elsewhere. The meanings beyond "wings up, down, held" are a lead.

| Form | Slots present | Slot 0 (wing beat) frames |
|------|---------------|---------------------------|
| `DRA01A`, `DRA02B`, `DRA09I` | all 12 | 54 |
| `DRA06F` | all 12 | 54 |
| `DRA03C` | all 12 | 65 |
| `DRA04D` | all 12 | 59 |
| `DRA05E` | 0, 2, 3, 4 | 19 |
| `DRA07G` | 0, 2 (the same run) | 86 |
| `DRA08H` | 0, 2 | 44 |
| `DRA10J` | 0, 1 (the same run), 2 | 59 |

- Slot 0 moves the wings in all ten forms (confirmed: both wing roots' roll changes over the run). Slot 1 is as long as slot 0, and `DRA07G`'s slot 2 shares slot 0's run; the others run from 19 to 41 frames. `python3 slots.py` in `extracted/spike-mtb/` lists every form's slots and counts.
- Playback (confirmed by code, 0x0601FF04 and 0x0602057A): a 16.16 phase advances by a speed each update and wraps at the slot's count; the frame shown is the phase's whole part, with no blending between frames or between motions. A queued motion starts when the phase wraps. In the state the phase is 25.0, the count 54.0, the speed 1.0 and the slot 0 (object at 0x0607CC44, phase at + 0x1A74, speed at + 0x1AC0, slot at + 0x1AC7, form at + 0x1AC8).
- Rate: one frame per update at speed 1.0. How often the update runs is not traced; lead that it is once per game frame. At 30 updates a second `DRA09I`'s beat would take 1.8 seconds, at 60 0.9. Checking it needs the emulator run on, or the main loop traced.

### `DRA09I`'s wing beat

- Slot 0, 54 frames, a loop: the wings start level, rise to the top at frame 9, beat down to the bottom at frame 26, then come back up slowly to level. The root bobs and pitches, and the tail and legs move with the beat. Confirmed by drawing (wing tips above the body at frame 9, below it at frame 26; +Y is up as in Models), and the author is to recognise it by eye.
- To draw a pose: read the slot from the table above (or split the file's pointer list where the stride goes from 72 bytes back to 96), take frame f's A, B and C records, build the 24 local matrices as above, keep the `.MDB` matrices for nodes 1, 6 and 14, and draw as in Models. `python3 drawpose.py` in `extracted/spike-mtb/` writes `out/DRA09I_beat_behind_sheet.png` and `_side_sheet.png`: the rest pose, then frames 9 (raised), 17 and 26 (lowered).

### Wing shapes

- The 30 extra roots of forms A, B, C, D, F and I are 15 shapes of each wing (3 nodes each). Confirmed by code: tables at 0x0605C778 (1ST_READ file offset 0x54778, the -X wing) and 0x0605C7A0 (0x547A0, the +X wing) point, per form index 0 to 5, at 15 roots each; 0x0601F70C(k) copies shape k's three mesh pointers into the live tree's wing nodes 21 to 23 and 24 to 26 (it also sets a shading pointer in the new meshes, not followed).
- 0x06020F7E steps k from 0 to 14 by 0.5 an update while slot 10 (raise) plays and from 14 to 0 while slot 11 (lower) plays; 0x0601F826 sets shape 14 whenever the slot is 5 to 9. So the wings change shape as they are raised and keep the last shape while held up. In the wing beat (slot 0) the wings keep the body's own meshes (confirmed: the state's live tree has the file's mesh pointers).
- These six forms are the ones with all 12 slots. Forms E, G, H and J have no shapes and no raise or lower motions.

### Not known (motion)

- How often the motion update runs (the rate above). Not traced in the spike's first session.
- What sets the speed, and the per-node angles the game adds.
- Slot 2's use, and `SANAGI.MTB`.

## Palettes for colour banks (modes 0 and 4)

Found 2026-10-17, ticket 2.3.

- Banks below are 256-colour blocks of colour RAM numbered by byte offset / 0x200: bank 2 starts at byte 0x400 and holds colour codes 0x200 to 0x2FF.
- Lead (by eye): a mode 4 pixel is the colour code `((CMDCOLR & 0xFF00) | pixel) & 0x7FF` into VDP2 colour RAM, with no sprite colour offset. `E03CMN`'s 116 mode 4 textures coloured from the Episode 3 save state's colour RAM this way come out as forest foliage, vines and trunks, and `E03END`'s 45 likewise.
- Lead (by inference): a mode 0 pixel is `((CMDCOLR & 0xFFF0) | pixel) & 0x7FF`. The only clear case is `E03BOSS`'s shadows at code 0x400, where bank 4 is one transparent entry and fifteen of colour 0x0022.
- Confirmed (a byte comparison that could have failed): the save state's colour RAM from byte 0x000 to 0x9FF equals `EPISODE3.PRG`'s blocks at 0x31E30 (banks 0 and 1), 0x32230 (banks 2 and 3) and 0x34030 (bank 4), byte for byte. Recolouring `E03CMN` from the disc's block instead of the save state gives an identical image.
- `EPISODE3.PRG` holds tables of pairs of big-endian words: destination (`0x25F00000` plus a colour RAM byte offset) then source (a load address, `0x06080000` plus a file offset). Lead (by inference, no code traced): each pair copies 0x200 bytes (256 colours), as the 0x200 stride between destinations and the matching blocks suggest; a table ends at the first pair whose destination is not `0x25Fxxxxx`, as the word after each table (0x06022E58, 0x060A5B7C) suggests. The two known tables were found by their references to 0x060B1E30; a rule for where a table starts is not known.
- Two tables, at file offsets 0x288 and 0xE23C:

| Colour RAM | Table at 0x288 | Table at 0xE23C |
|------------|----------------|-----------------|
| 0x000 (bank 0) | 0x31E30 | 0x31E30 |
| 0x200 (bank 1) | 0x32030 | 0x32030 |
| 0x400 (bank 2) | 0x33230 | 0x32230 |
| 0x600 (bank 3) | 0x33430 | 0x32430 |
| 0x800 (bank 4) | 0x34030 | 0x34030 |

- Offsets in the table are bytes of colour RAM, so "bank 2" at 0x400 holds colour codes 0x200 to 0x2FF.
- The save state matches the table at 0xE23C. `E03END` (banks 0 to 3) looks right with it by eye; with the 0x288 table its stone textures turn greener with red specks. Which part of Episode 3 uses which table is a lead, not known: the code that picks one is not traced.
- Colour RAM above 0xA00 bytes (codes 0x500 up) is not filled from these tables. Codes 0x500 to 0x5FF are all zero in the save state. Codes 0x600 to 0x6FF are the floor and canopy colours (see Floor and canopy), and codes 0x700 to 0x77F are 0x53244's 128 colours. The planes' set-up code copies both, not a table. Confirmed: `plane_probe.py` compares both blocks with the state's colour RAM (bytes 0xC00 to 0xDFF and 0xE00 to 0xEFF). Codes 0x780 up match nothing on the disc found so far.
- The offsets above are for GS-9049 V1.001. The tables' file offsets, and the load address 0x06080000, would differ on another version.

## Floor and canopy

Found 2026-10-25 (spike, ticket 2). Every "confirmed" below is a byte comparison against the Episode 3 save state that could have failed; `tools/plane_probe.py` repeats them.

- They are the two rotation-parameter planes of VDP2's RBG0 layer: plane A is the floor, plane B the canopy. By eye against the save state's screenshot.
- Each is one 512x512 page of 16x16-pixel cells in 256 colours, with one-word pattern names.
- VDP2 registers in the state: CHCTLB=0x1100, PNCR=0x8008, PLSZ=0, MPOFR=0x33, RPMD=3 (A and B switched by window), CRAOFB=0 (no colour offset for RBG0). Plane A map 0xC0 (VRAM 0x60000), plane B map 0xC1 (VRAM 0x60800). CRAM mode 1 (2048 colours, RGB555). NBG0 and NBG3 are also on. The code that sets these registers is not traced; lead (by inference): the lists of number pairs at 0x52B58, 0x52BB4, 0x52C10, 0x52C24 and 0x52C30, which the set-up code passes to 1ST_READ routines at 0x060444F0, 0x06045DC4, 0x06046400, 0x060465C4 and 0x06046A74.

### Where they are

All in `EPISODE3.PRG`. The packed streams are back to back and fill most of the region whose entropy is about 7.7 bits a byte (about 0x40000 to 0x53FFF):

| What | File offset (JP) | Packed | Unpacked | Goes to | State |
|------|------------------|--------|----------|---------|-------|
| Cells | 0x3FDAC | 0x1285C | 0x1BD00 | VRAM 0x40000 to 0x5BCFF | Confirmed |
| Plane A map | 0x52608 | 0x274 | 0x800 | VRAM 0x60000 | Confirmed |
| Plane B map | 0x5287C | 0x250 | 0x800 | VRAM 0x60800 | Confirmed |
| Map list | 0x52ACC | | | Two pointers (0x060D2608, 0x060D287C) and a zero word | Traced |
| Colours | 0x52C44 | stored plain | 0x200 (256 colours) | Colour RAM 0xC00 (codes 0x600 to 0x6FF) | Confirmed |
| Other colours | 0x53244 | stored plain | 0x100 (128 colours) | Colour RAM 0xE00 (codes 0x700 to 0x77F) | Confirmed; what uses them is not known (lead: NBG0 or NBG3) |

- Each packed stream ends where the next begins, and the map list follows the last.
- The code (traced in Ghidra): the function at 0x06095CF0 (file 0x15CF0), reached through a table of function pointers at file 0x53344, does this in order:
  1. calls 0x0600DA80 to copy 0x100 colours from 0x060D2C44 to colour RAM 0x25F00C00, and 0x80 from 0x060D3244 to 0x25F00E00;
  2. calls 1ST_READ's unpacker 0x0600FD1C with source 0x060BFDAC and destination 0x25E40000: the cells;
  3. calls 0x06039218 with the map list 0x060D2ACC and destination 0x25E60000, which calls 0x0600FD1C for each pointer in the zero-ended list, adding 0x800 to the destination after each.
- Then it passes the tables at 0x52AD8 (16 words of 0x25E60000) and 0x52B18 (16 of 0x25E60800) to 0x060399F0 with 0 and 1: the 16-plane map tables of rotation parameters A and B, every plane pointing at the one page. Lead (by inference from the values; 0x060399F0 not read).
- Which part of Episode 3 the function at 0x06095CF0 serves is a lead: it is the only reference to these sources found, so the floor and canopy look the same through the episode, but the state is from one point only.

### Packing

LZ77, read from the unpacker's code and confirmed by the comparisons above:

- Flag bits are read least significant first, eight to a byte; the stream starts with a flag byte, and a new flag byte is read from the stream when the eight are used.
- Flag 1: copy one literal byte.
- Flags 0, 0: a short copy. Two more flag bits (first one high) give the length minus 2 (2 to 5); the next byte is the offset minus 256 (back 1 to 256 bytes).
- Flags 0, 1: a long copy. The next two bytes are a little-endian word. Its top 13 bits are the offset minus 8192 (back 1 to 8192 bytes). Its low 3 bits are the length minus 2 (3 to 9), or when they are 0, the next byte plus 1 is the length (1 to 256).
- A long-copy word of 0 ends the stream. The routine returns the number of bytes written.
- Copies go byte by byte, so a copy may overlap what it writes.

### Layout

- Cells: 16x16 pixels, 256 colours, 256 bytes each, in the four-8x8 order VDP2 uses (top left, top right, bottom left, bottom right). Cell 0 (VRAM 0x40000) is blank. A pattern name `w` points at VRAM `((w & 0x3FF) << 2 | 0x2000) * 0x20`, with the supplement bits from PNCR=0x8008.
- Plane A uses cells 1 to 256 (VRAM 0x40100 to 0x500FF); plane B uses all 188 cells 257 to 444 (0x50100 to 0x5BCFF). Every name is palette 6 (codes 0x600 up) with no flips.
- Plane A's pixels use only colour indexes 1 to 127, and plane B's only 128 to 255: the two share colour block 0x600 to 0x6FF, half each.
- The maps are stored, not generated (confirmed: they unpack to the state's maps). Plane A's map is cells 1 to 256 in order as a 16x16 grid, repeated 2x2: the floor's repeating unit is 256x256 pixels.
- Plane B's map is not a 2x2 repeat. Its left and right halves are the same, but top and bottom differ: the canopy's repeating unit is 256 pixels wide and 512 tall (the whole page's height). Within it, in rows of 16 cells: rows 0 to 7 hold cells 257 to 383 in order (one used twice); rows 8 to 15 keep rows 0 to 7's outer four columns each side and put cells 384 to 444 in most of the middle eight; rows 16 to 23 are those outer columns side by side, twice; rows 24 to 31 repeat rows 0 to 7.

### On the PAL disc

- MK-81022 V1.000 moves things by two different amounts, all found by searching the PAL file:
  - The code moves 4 bytes later: the set-up function is at file offset 0x15CF4 (0x06095CF4, its first 0x118 bytes the same as JP's), its literal pool's 0x25E40000 at 0x15E6C (JP 0x15E68), and the colour RAM literals 0x25F00C00 at 0x15E30 (JP 0x15E2C) and 0x25F00E00 at 0x15E3C (JP 0x15E38).
  - The data and tables move 0x1C bytes earlier: cells at 0x3FD90, maps at 0x525EC and 0x52860, map list at 0x52AB0, colours at 0x52C28 and 0x53228, and the function pointer table at 0x53328 (JP 0x53344).
  - 1ST_READ's unpacker is at 0x0600FC84 (JP 0x0600FD1C).
- Confirmed: `plane_probe.py` on the PAL ISO gives bytes identical to the JP save state for the cells, both maps and both colour blocks, so the planes are the same on both discs.
- `plane_probe.py` finds the sources by the literal pool (0x25E40000 then a source pointer, and 0x25E60000 then the map list) and the colour RAM literals 0x3C and 0x30 bytes before it, not by fixed offsets.

### Ruled out

- The cells as plain bytes in any disc file or in work RAM (64-byte probes, before the trace).
- Code that writes the maps: they are packed data.
- `EPISODE3.PRG` changing once loaded: the save state's work RAM H from 0x06080000 equals the file byte for byte, packed planes included, so the game unpacks straight into VRAM and keeps no unpacked copy.

## Reticle and lock-on marker

Found 2026-11-27 (spike, ticket 12), from the Episode 3 save state, the files and the code in Ghidra. **Confirmed** and **lead** as in Models. Addresses are the JP disc's unless named. Every **confirmed** below is one of the byte comparisons in the table under "Where it is on the disc"; `tools/sprite_probe.py` repeats each of them and the search of the disc's files, and writes the PNGs. Points that rest on reading the code in Ghidra are leads, named with the code they rest on; the Ghidra decompilations are in `extracted/sprite-spike/` (git-ignored).

The answer in short: the reticle is four 24-pixel sprites in `COMMON.CGB`, colour mode 1 with their own colour tables in the same file, stored plain, and listed as eight frame records in `1ST_READ.PRG`. No `.MDB` record names them, which is why they were not among the decoded textures. The lock-on marker is a separate 24x24 sprite in `COMMON.CGB`, with its command words in `1ST_READ.PRG`'s code.

### The reticle on screen

- The state's VDP1 command list (walked from VRAM 0) has a system clip of 352x224 and local coordinates (175, 111) when the reticle is drawn. The reticle is the command at VRAM 0x9A0: a scaled sprite (CMDCTRL 0x1001), CMDPMOD 0x148C, 24x22, drawn at screen x 165 to 189, y 65 to 87, the ring near the centre of `preview.png`. Its pixels are at VRAM 0x149C0, its colour table at 0x15420, its Gouraud table at 0x7FDD0.
- CMDPMOD 0x148C: colour mode 1 (16 colours through a table), index 0 transparent (bit 0x40 clear), end codes off (0x80), user clipping on (0x400), Gouraud shading (low bits 4), high-speed shrink (0x1000). From the VDP1 manual.

### Where it is on the disc

| What | Where (JP) | PAL | State |
|------|------------|-----|-------|
| `COMMON.CGB`, whole file (0x5840 bytes) | VDP1 VRAM 0x10000 | same file | Confirmed: the file equals the state's VRAM from 0x10000, byte for byte. Lead: the literal 0x25C10000 at 1ST_READ file offset 0x3BC40, not traced |
| Reticle frame 0 pixels, 24x22, 4 bits a pixel (0x108 bytes) | `COMMON.CGB` 0x49C0 | same | Confirmed: equal to the state's VRAM 0x149C0 |
| Its colour table, 16 RGB555 words | `COMMON.CGB` 0x5420 | same | Confirmed: equal to the state's VRAM 0x15420 |
| Frame list, 8 records of 28 bytes | `1ST_READ.PRG` 0x58C9C to 0x58D7B | 0x58D1C | Confirmed: the state's command words (CMDCTRL, CMDPMOD, CMDCOLR, CMDSRCA, CMDSIZE) equal the first record's |
| Four Gouraud tables, 4 RGB555 words each | `1ST_READ.PRG` 0x58C7C, just before the list | 0x58CFC | Confirmed: the state's table at VRAM 0x7FDD0 equals the third (0x58C8C) |

- `COMMON.CGB` is byte for byte the same on MK-81022 V1.000 (as Models' "On the PAL disc" says), so the pixels and colours are at the same offsets. In `1ST_READ.PRG` the list and the Gouraud tables are 0x80 bytes later on PAL. `sprite_probe.py` finds the list by its shape, not by offset, and finds one list on each disc.
- Packing: none. The pixels are stored plain, so the floor's LZ77 is not involved.
- Confirmed: a search of every file on each disc finds the reticle's pixels (0x108 bytes) and its colour table (0x20 bytes) only in `COMMON.CGB`, at 0x49C0 and 0x5420.

### The frame list

- A record is 28 bytes, big-endian: a flag word (0x0001, or 0x0101 on the last: 0x0100 ends the list), then CMDCTRL, CMDPMOD, CMDSRCA, CMDSIZE, CMDCOLR (note the order: not VDP1's), then four 20.12 longs: width, height, x offset, y offset. Confirmed for the first record's five words, which equal the state's command (CMDCTRL, CMDPMOD, CMDCOLR, CMDSRCA, CMDSIZE). The rest is a lead from code: 0x0603CADC copies the words into a VDP1 command in that order, and 0x0603CB98 places corner A at the projected point plus the offsets (y upwards) and corner C width and height on; the state's corners (-10, -46) and (14, -24) fit offsets -10 and 11 and 24x22 (checked by hand, not by the probe).
- The eight records are four sprites, then the same four in reverse:

| Frame | `COMMON.CGB` pixels | Size | Colour table | Offsets |
|-------|---------------------|------|--------------|---------|
| 0 | 0x49C0 | 24x22 | 0x5420 | -10, 11 |
| 1 | 0x4AE0 | 24x17 | 0x5420 | -9, 9 |
| 2 | 0x4BC0 | 24x22 | 0x5820 | -10, 11 |
| 3 | 0x4CE0 | 24x24 | 0x5720 | -11, 12 |

- By eye (`sprite_probe.py`'s PNGs): frame 0 is a white ring of four arcs, the ring in `preview.png`; frames 1 to 3 the same ring turning pink, orange and red. Only frame 0 is in the state, so only frame 0 is compared; frames 1 to 3 are decoded from the disc only.
- Which frame shows. Lead, from the code (0x0603CA28, the reticle's update, reached through the table entry at 0x06060C6C): the frame index (object + 0x19) is 0 at rest; while 0x06018676 returns 1 it steps up one an update to 3 and stays; when it returns 0 it steps back down to 0. 0x06018676 tests bit 3 of an input word; lead that this is the lock-on (fire) button held. Only records 0 to 3 are read (index times 28); lead that records 4 to 7 are unused. In the state the object (0x060E0090) is at frame 0 (read from work RAM by hand, not by the probe).
- The Gouraud table. Confirmed: the state's table equals the third of the four. Lead, from the code (0x0603CADC): the draw takes table `counter & 3` from 0x06060C7C (file 0x58C7C) and the counter (object + 0x24) rises each draw, so the four tables, which are the same three colours turned one corner each time, make a sheen that goes round the ring. By the VDP1 rule (add `word - 16` per channel, as in Shading), 0x8705 tints green and 0x8318 yellow, which is the yellow-green of the ring in `preview.png` (by eye). The tint is not in the sprite.
- When the byte at 0x06073381 is 4, the update draws the reticle eight more times, at offsets of 48 pixels in a 3x3 grid (a table at 0x0605F618). Lead: some special mode; not seen in the state, where the byte is 0.

### The lock-on marker

All lead: the save state has no target locked, so nothing here is compared with the screen.

- A separate sprite. 0x06015964 builds a scaled sprite command from the literal pool at 1ST_READ file offset 0xDB62 (PAL 0xDBA2): CMDCTRL 0x1001, CMDPMOD 0x048C (mode 1, index 0 transparent, Gouraud), CMDCOLR 0x2AEC, CMDSRCA 0x27E8, CMDSIZE 0x0318. That is `COMMON.CGB` 0x3F40, 24x24, colour table at 0x5760 (no `.MDB` record names either: the colour table lies in 0x5760 to 0x583F, which `COMMON.MDB`'s records leave unused, as does the reticle's frame 2 table at 0x5820). By eye, a grey ring of two arcs with arrow heads.
- It is drawn at a projected 3D point, at a size from a table at 0x0605EB98 (eight half-sizes, so 2x0 growing to 52x38 and settling at 24x18), with all four Gouraud words one colour from 0x0605EBCC (dark to white) or, when a flag byte is set, 0x0605EBDC (dark to red).
- 0x06015B06 draws it with a step count: steps 0 to 9 also draw a box (a polyline, CMDCTRL 0x1005, colours from 0x0605EBB8) that closes in from the screen's edges onto the point (0x060157E8, scales 0.1 to 1.0 from 0x0605EB70); from step 8 the marker keeps step 7's size.
- Lead that this is the lock-on marker: its caller, 0x06015508, is an object that follows a target's position (target + 0x34 indexes a 0x5C-byte table), counts down a timer each update, and on ending sets target + 0x3A to 0xFF and counts down target + 0x3C, as a lock count would be.
- The homing lasers are other objects (handlers 0x0603B2C8, 0x0603B420, 0x0603C488, tables at 0x06060A00 to 0x06060BCF), drawn with Gouraud colour tables, not sprites. Not followed further.

### Ruled out

- The reticle in an `.MDB` record or among the decoded `COMMON`, `E03CMN` and other textures: no `.MDB` record names it. `COMMON.MDB`'s records use `COMMON.CGB` up to 0x21E0, from 0x53C0 to 0x575F and nothing after; the reticle's and the marker's pixels lie in 0x21E0 to 0x53BF.
- `EPISODE3.PRG`'s packed region: not needed, the bytes were found plain.
- The radar: the other HUD sprites near the top right of the state (VRAM commands 0x940, a 64x64 mesh-shaded fan, and 0x960, a 24x24 dragon) are the radar, from literal pools at 1ST_READ 0x1F6E8 and 0x1FA7C. Not the lock-on marker.

### Not known

- Which button bit 3 is, and what mode 4 is.
- The lock-on marker on screen: needs a save state with a target locked, then `sprite_probe.py` can compare it as it does the reticle.

## Sound

Found 2026-11-28 (spike, ticket 10), from the files, the Episode 3 save state and the code in Ghidra. **Confirmed** and **lead** as in Models. Addresses are the JP disc's unless named. `tools/sound_probe.py` repeats the comparisons with the state's sound RAM and slots, the walk of the songs to their ends, and the search of `COMMON.DAT` for the state's effect table, and writes the WAVs; run on the PAL ISO it also gives the PAL comparisons and WAVs. Done only by the throwaway scripts in `extracted/sound-spike/` (git-ignored), with the Ghidra decompilations: `COMMON.DAT` as a whole against work RAM low, the search of every `.SND` file for the shot's sample and song, the comparison of each `.SND` file between the two discs, and the search for the moved PAL code addresses.

The answer in short: the game uses Sega's standard sound driver (1ST_READ's sound set-up, 0x0603CD48, loads `SDDRVS.TSK` and `AREAMAP.SND` by name). Each `.SND` file is a straight copy of the sound RAM from 0xB000 up: sequence banks, tone banks, the DSP program and its work area, as `AREAMAP.SND` lays them out. Tones are plain signed PCM, 8- or 16-bit, mono, uncompressed. The gun's shot is, by the code that fires it, sound effect 0: sequence bank 1, song 0, which plays tone bank 1's voice 1 at note 48. That voice is one 16-bit sample of 3,333 samples, sounded twice at once (two layers, base notes 72 and 70, so 11,025 Hz and 12,375 Hz), with a slow attack, a release when the note's gate ends after about 155 ms, and a send to the DSP's effects. So it is a shaped voice, not a plain sample, and its pitch falls as it plays (below, "Confirmed by a save state after shots"). Confirmed by a save state taken just after firing, and by the author's ear on a render with the pitch fall (2026-11-30).

### Where each file loads

- `AREAMAP.SND` holds 16 maps, each a list of 8-byte areas ending in 0xFF: a byte of type (high nibble: 0 tone bank, 1 sequence bank, 2 DSP program, 3 DSP work RAM) and bank number (low nibble), a 24-bit sound RAM address, a flag byte (0x80 once loaded) and a 24-bit size. Lead for the meaning of the types and the flag: Sega's driver; they fit everything below.
- Every map starts at 0xB000, and each `.SND` file is the bytes from there to the end of its map's last area: the sizes pick one map for each of the 16 files (`COMMON.SND` and `EPISODE1.SND`, the same size, fit maps 0 and 1, which are the same). `EPISODE3.SND` is map 4.
- Confirmed: in the state the driver holds map 4 at sound RAM 0x500 with every flag 0x80, and every area of `EPISODE3.SND` but the DSP work RAM equals the state's sound RAM byte for byte (sound RAM is Mednafen's `SCSP` `RAM`, swapped to Saturn order as the other regions are):

| Area | Sound RAM | `EPISODE3.SND` | Size | State |
|------|-----------|----------------|------|-------|
| Sequence bank 0 (the music) | 0x0B000 | 0x00000 | 0x7000 | Confirmed |
| Tone bank 0 (the music's instruments) | 0x1B000 | 0x10000 | 0x30000 | Confirmed |
| Sequence bank 1 (common effects) | 0x4B000 | 0x40000 | 0x4F0 | Confirmed |
| Tone bank 1 | 0x4B4F0 | 0x404F0 | 0xE000 | Confirmed |
| DSP work RAM | 0x5A000 | 0x4F000 | 0x10100 | Not compared: the DSP writes it (its echo buffer) |
| Tone bank 2 (Episode 3's effects) | 0x6A100 | 0x5F100 | 0x13000 | Confirmed |
| Sequence bank 2 | 0x7D100 | 0x72100 | 0x500 | Confirmed |
| DSP program | 0x7D600 | 0x72600 | 0x540 | Confirmed |

- `E3BOSS.SND` is map 5, laid out the same way at other addresses; not compared (the state is not at the boss).

### Tone banks

Big-endian, offsets from the bank's start.

- Header: four word offsets (the mixer, velocity, pitch envelope and pitch LFO tables, in that order), then one word offset per voice up to the first table. Tone bank 1 has 18 voices, bank 2 has 22, bank 0 has 9. Lead for the tables' names (Sega's driver); none of them is read.
- A voice is a 4-byte header, whose byte 2 is the number of layers minus 1, then 32 bytes per layer.
- A layer, with the words that match the sound chip's slot registers (confirmed: for all 32 of the state's slots, which hold 9 different layers, the words marked confirmed equal the slot's, and the start address is the bank's address plus the layer's):

| Bytes | Meaning | State |
|-------|---------|-------|
| 0, 1 | Lowest and highest note the layer sounds for | Lead (by the drum voice's single-note layers, such as 36 to 36 on a slot playing note 36) |
| 2, 3 | Slot word 0's low bits: loop mode (bits 6 and 5: 0 none, 1 forward), 8-bit (bit 4), start address bits 19 to 16. Bit 15 is set on some layers; its meaning is not known | Confirmed |
| 4, 5 | Start address, low 16 bits, in bytes from the bank's start | Confirmed |
| 6, 7 | Loop start, in samples | Confirmed |
| 8, 9 | Loop end (LEA), in samples | Confirmed |
| 10, 11 | Attack, decay 1, decay 2 rates and hold (slot word 4) | Confirmed |
| 12, 13 | Release rate, decay level, key rate scaling (slot word 5) | Confirmed |
| 14, 15 | Base total level: the driver adds to it from the note's velocity and the volume | Lead (the slot's is larger) |
| 20, 21 | LFO (slot word 9) | Confirmed |
| 22, 23 | DSP input select and mix level (slot word 10) | Confirmed |
| 24 | Direct send level and pan (slot word 11's high byte) | Lead: equal on 21 slots; on the 11 playing two of the music's voices the slot's differs (lead: the song sets the pan) |
| 25 | Base note: the note at which the sample plays at 44,100 Hz | Confirmed, below |
| 26 | Fine tune, signed, in 1/256 of a semitone | Lead: the one playing layer with one (+126) fits only this unit |
| 27 to 31 | Indexes into the velocity, pitch envelope and LFO tables | Lead |

- Pitch. Confirmed: the sound chip steps `2^OCT * (1 + FNS / 1024)` samples per output sample at 44,100 Hz, and for every slot the state is playing, `12 * log2` of that, plus the layer's base note, less its fine tune, is a whole note to within 0.01. So a note plays a layer's sample at `44100 * 2^((note - base note + fine / 256) / 12)` Hz.
- Length. Lead: a sample is LEA samples long from its start address. Samples sit back to back with 0 to 4 bytes between, and one ends exactly where the next starts if it is LEA long.
- Sample format: signed PCM, big-endian for 16-bit, mono, no compression. Confirmed by the slot registers (the 8-bit bit and the addresses) and by the files being raw sound RAM; that it is not ADPCM or any packing is a lead from the data (the chip has no other format).

### Sequence banks and songs

- A bank is a word count of songs, then a long offset for each. A song is a header (word ticks per beat, word number of tempo events, word offset of its events, word offset of the tempo loop), the tempo events (8 bytes each: a long step count, a long tempo in microseconds a beat; every effect has one, 500,000, so 120 beats a minute), then one stream of events ending in 0x83.
- Events, as Sega's driver's format (lead, but confirmed in its effect: walking every song of sequence banks 1 and 2 this way ends exactly at the next song's start, or at the bank's zero fill, on all 35): 0x00 to 0x7F a note (low nibble the channel, 0x40 adds 0x100 to the gate and 0x20 0x100 to the delta), then note, velocity, gate and delta; 0x81 a reference (3 bytes, not followed); 0x82 one byte; 0x88 to 0x8B add 0x200, 0x800, 0x1000, 0x2000 to the next gate; 0x8C to 0x8F add 0x100, 0x200, 0x800, 0x1000 to the next delta; 0xA0 to 0xBF and 0xE0 to 0xEF two bytes and a delta; 0xC0 to 0xDF one byte and a delta. Control change 0x20 picks the tone bank and a program change the voice. The music (sequence bank 0) does not parse with these rules alone; it is not needed. Some songs in other files (for example `COMMON.SND`'s sequence bank 2, songs 8 and 9) do not parse either; not looked at.
- Every effect in sequence bank 1 picks tone bank 1, and in sequence bank 2 tone bank 2.

### Sound effects

- The game asks for an effect by number through 0x0603D044 (number, mode, two more bytes; mode 1 plays it). It reads a table of 4-byte entries: sequence bank, song, 0, and a fixed control number plus 1, or 0 to take a free one from 3 to 7. Then 0x0603D664 sends the driver's command 1 (start a song: control number, bank, song) through a 64-entry queue (0x0603D502) to the command blocks at sound RAM 0x700. Lead, from the code.
- The table. Confirmed: the long at 0x0607EC64 (read by 0x0603D664) points at a record in work RAM low whose long at +4 is the table (0x002056B0) and word at +10 its length (36); `COMMON.DAT` equals the state's work RAM low from 0x200000, so the table is `COMMON.DAT` 0x56B0. The same 144 bytes are at five other places in `COMMON.DAT` (tables for other parts of the game, lead). For Episode 3: effects 0 to 21 are sequence bank 1 songs 0 to 21, 22 is the music (bank 0 song 0), and 23 to 35 are sequence bank 2 songs 0 to 12.
- In the state the command block at sound RAM 0x700 holds command 1's parameters for control 7, bank 1, song 3 (the command byte already cleared by the driver; lead), and slot 5 is keyed on, 107 samples into tone bank 1 voice 4 at note 50, song 3's first note (confirmed: the slot's registers equal that layer's).

What plays which effect, by the code (all leads):

| Effect | Song | Played by | Read as |
|--------|------|-----------|---------|
| 0 | Bank 1 song 0: voice 1, note 48, gate 119 | 0x060229E8, the player's update: when the fire countdown (object + 0x2D0) runs out and a shot is queued (+ 0x2CF, set by input bit 0x80, or by bit 0x100 held), it calls 0x0601868E, which adds one to the byte at + 0xA0 of the object at 0x0607CC2C (0x060E0490 in the state), then plays effect 0 | **The gun's shot** |
| 1 | Bank 1 song 1 | The lock-on marker's object (0x06015508's caller, at 0x0601548A) | A lock-on sound |
| 2 | Bank 1 song 2 | 0x06015230, which makes a lock-on marker for a target and adds to the target's lock count (+ 0x3C), unless its mode is 2 | A lock-on sound |
| 3 | Bank 1 song 3: voice 4, notes 50 and 55 | 0x06021168, with the dragon's object (0x0607CC44): in the wing beat (motion slot 0) once the phase passes 22, and in slots 3 and 4 once it passes 5 | The wing flap. The state fits: phase 25.0 in slot 0, and effect 3 just started |
| 5, 6 | Bank 1 songs 5, 6 | 0x060229E8, when the player is hit: 6 above a damage threshold, 5 below | Hit sounds |
| 7 | Bank 1 song 7 | 0x060229E8, when the player's health falls below 0, or when input bits 0x800, 1, 2 and 4 are all held | A death sound |
| 18 | Bank 1 song 18 | 0x06021168, in motion slot 5 (wings held up) once the phase reaches 9, or when a second phase it reads is 20 | A wing sound |
| 10, 12, 13, 15, 19, 20, 21 | Bank 1 | 1ST_READ calls with a fixed number at 0x060093D4, 0x0601E22C, 0x06008BAE, 0x06008BC2, 0x060236E0, 0x060237DA, 0x06009582 | Not followed (13 and 15 follow button tests: lead, menu sounds) |
| 23 up | Bank 2 | `EPISODE3.PRG`, 68 calls with fixed numbers from 23 | Episode 3's own effects, not followed |

- Effects 4, 8, 9, 11, 14, 16 and 17 have no call with a fixed number found (other callers pass the number from an object, 0x0603DB94).

### The gun's shot

- File and place: `EPISODE3.SND`, tone bank 1 (file 0x404F0), voice 1, both layers at bank offset 0x333C (file 0x4382C, sound RAM 0x4E82C): one 16-bit sample, LEA 0xD05 (3,333 samples), no loop. The bank's sequence 1, song 0, is one note: note 48, velocity 127, gate 119 ticks (at 384 ticks a beat and 120 beats a minute, 155 ms), after two ticks of set-up.
- Layer 0: base note 72, so 11,025 Hz at note 48 (0.30 s); attack rate 23, no decay, release rate 16, total level 12, DSP mix level 1. Layer 1: base note 70, 12,375 Hz (0.27 s); attack rate 17, the rest the same but DSP mix level 2. Both send fully to the direct output, panned centre. Read from the bank; the shot is not playing in the state, so none of this is compared with a slot.
- So the game plays the sample twice at once, two semitones apart, each with its own attack, cuts both at the gate's end with a release, and sends both to the DSP (lead: a reverb or echo, by the DSP work area's size; its program is not read).
- The same voice 1 sample and the same sequence bank 1 song 0 are in every `.SND` file but `AREAMAP.SND` and `INTER12.SND` (confirmed by searching the files for their bytes), so the shot is the same throughout the game.
- `sound_probe.py` writes `EPISODE3_seq1_song00_v01_key48_L0.wav` (11,025 Hz) and `_L1.wav` (12,375 Hz), the plain sample at each layer's rate, and `_mix.wav`, both layers together for the gate's length with no envelope or DSP. The author's short list to listen to, in `extracted/sound-probe-jp/`: effect 0 (`EPISODE3_seq1_song00_*`), then effects 2 and 1 (`song02`, `song01`) and 3 (`song03`), to rule out the lock-on and the wing flap.

### Confirmed by a save state after shots

- 2026-11-30: a RetroArch save state (Beetle Saturn core) taken in Episode 1 just after several shots. The JP disc's `EPISODE1.SND` (map 0) equals its sound RAM in every area but the DSP work RAM, and 29 of its 32 slots hold their layer's words exactly (the other three differ only in pan, as in the Episode 3 state).
- Confirmed: twelve slots play tone bank 1 voice 1, both layers, the shot's sample (start address and LEA 0xD05 as the layer's); the most recent, 675 samples in, at note 48.00 exactly. The gun's shot is that voice, as the code said.
- Confirmed, a pitch envelope: the older shots' slots play the same voice at notes between 46.6 and 43.3, lower the further into the sample they are. A fit to the eight slots part way through (lead: not the driver's table): note 48 for the first 675 samples, then `43.3 + 4.7 * exp(-(s - 675) / 730)` at sample `s`, a fall of about 4.7 semitones that levels off. Layer bytes 27 to 31 index the pitch envelope table, which is not decoded.
- The author's ear (2026-11-30): of the plain sample, both layers mixed, and both layers with the fitted pitch fall cut at the gate with a short release, the last is the closest to the game.
- How the state was read: a RetroArch state file is `RASTATE` and a version byte, then chunks of a 4-byte tag and a 4-byte little-endian size, each padded to 8 bytes, ending with `END `; the `MEM ` chunk is a Mednafen state (`MDFNSVST`, with a 0 by 0 preview) that `tools/mednafen_state.py`'s `parse` reads unchanged. Saved uncompressed (RetroArch's `savestate_file_compression` off). Unwrapped by hand; neither probe reads the wrapper.

### Is story 11 feasible as written?

- As written (the shot as a plain sample written as a WAV in the contract's subset): yes. The sample is plain 16-bit PCM, mono, in `EPISODE3.SND` (and the other files) with no packing, and at layer 0's rate, 11,025 Hz, it is inside 8,000 to 48,000 Hz. Writing it needs only the byte order swapped and a WAV header, which is byte-for-byte the same on every runtime. It can be found without fixed offsets: `AREAMAP.SND`'s map that fits the file's size, tone bank 1, the voice that sequence bank 1's song 0 plays, and the layer's base note.
- But that is not quite the game's sound: it is one of the two layers, at full length, with no attack, no cut at 155 ms, no release and no DSP. A closer copy needs no emulation of the sound chip as a whole: the library could mix both layers at their rates and apply the attack and release curves (from the chip's rate tables) over the gate, all in integer arithmetic. Only the DSP's effect would need the DSP program run. That choice is for story 11 to make with the author.

### On the PAL disc

- `EPISODE3.SND` is byte for byte the same on MK-81022 V1.000, and `sound_probe.py` on the PAL ISO gives the same comparisons with the state and the same WAVs, byte for byte (confirmed). Of the other `.SND` files, `AREAMAP.SND`, `EPISODE1.SND`, `INTER12.SND`, `EPISODE2.SND` and `EPISODE4.SND` differ (`EPISODE4.SND` is 1,086 bytes shorter); not looked at.
- `COMMON.DAT` differs (as Models' "On the PAL disc" says): the effect tables are 0x160 bytes earlier, the Episode 3 one at 0x5550 (lead: the third of the six, as on JP). 1ST_READ's code moves: the request routine is at 0x0603D094 (0x50 later), the shot's code 0x06022D80 (0x44), the wing flap 0x060211AC (0x44), the lock-on 0x0601526C (0x3C), found by searching for JP's bytes. The pointer to the table's record is not the same literal on PAL; not looked for.

### Ruled out

- A `.SND` file as packed or with a header of its own: it is sound RAM from 0xB000 as it is.
- Effect 3, which the state is playing, as the gun: by the code it is the wing flap, played on the wing beat's phase.

### Not known

- Which button input bits 0x80 and 0x100 are (lead: the fire button pressed and held).
- What the DSP program does, the velocity and pitch envelope tables (the shot has a pitch envelope; only its fitted shape is known), bit 15 of layer bytes 2 and 3, and the music's event rules.
- How the driver turns velocity and volume into the total level.

## Save states

- Mednafen stores RAM, VRAM and CRAM as host-endian 16-bit words. Swap bytes in pairs to get Saturn order.
- `tools/mednafen_state.py` unpacks a state into `extracted/state_e03/`.
- A RetroArch state from the Beetle Saturn core (Mednafen's Saturn emulator) holds a Mednafen state in its `MEM ` chunk; see Sound, "Confirmed by a save state after shots".

## Code

- Ghidra's auto-analysis found 938 functions: 849 in the core engine and 38 in the Episode 3 range. Level code is reached through address tables that auto-analysis does not follow, so the Episode 3 region (0x06080000 onward, about 348 KB) needs disassembling directly.

## Leads not yet followed

- yaz0r's open-source Azel (a reverse-engineered PC port of Panzer Dragoon Saga): same studio, later engine. Shared formats are unconfirmed.
- The SegaXtreme forums.
- [Panzer Dragoon Legacy: MIDI files extracted from Zwei and Saga](https://discuss.panzerdragoonlegacy.com/t/i-have-extracted-the-midi-files-from-panzer-dragoon-zwei-and-saga/9013), for the audio side.

## Next

1. Trace which code picks the colour upload table at 0x288 or 0xE23C, and for which part of Episode 3.
2. Port the planes' unpacking to the decoding library (story 3.4), using `tools/plane_probe.py` as the reference.
3. Trace the VDP2 register set-up lists (0x52B58 onward) if story 3.4 needs the plane settings from the disc rather than as constants.
4. Disassemble the Episode 3 region, then trace the code that reads `EPISODE3.DAT`.
5. Confirm the lock-on marker against a save state with a target locked (the reticle's frames 1 to 3 should show in it too), with `tools/sprite_probe.py`.
6. Decode the sound driver's pitch envelope table (tone bank header's third offset, indexed from layer bytes 27 to 31) for story 11's render of the shot, and check it against the fitted fall in Sound, "Confirmed by a save state after shots".
