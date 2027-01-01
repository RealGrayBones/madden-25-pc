# Modding guide

You can change how uniforms, helmets, fields, logos and most other pictures in the game look, and who plays for a team.
A set of changes is called a pack. This guide shows how to install one and how to make your own.

You need version 0.3.0-beta.2 or newer. Mods are a work in progress. Texture packs work. Roster
packs are new and need a version after 0.3.0-beta.2.

- [Install a pack](#install-a-pack)
- [Make a pack](#make-a-pack)
- [Make a pack with an AI](#make-a-pack-with-an-ai)
- [Change a roster](#change-a-roster)
- [Which picture is which](#which-picture-is-which)
- [Something does not work](#something-does-not-work)
- [Share your pack](#share-your-pack)
- [For advanced modders](#for-advanced-modders)

## Install a pack

1. Open the launcher and go to **Mods**.
2. Press **Import** and choose the zip of the pack.
3. Start the game.

The same page turns packs on and off. A change shows the next time the game starts. If two packs change the same
picture, the one that comes first by name wins, and the page tells you.

A pack with a roster has one more step. Save a roster in the game once, close the game, and press **Make roster**. The
launcher puts the changes into a copy of your roster, whose name begins with `ROSTER-MOD`. Load that one in the game. Your
own roster stays as it is.

## Make a pack

You need a picture editor that can save DDS files. [Paint.NET](https://www.getpaint.net) and
[GIMP](https://www.gimp.org) can, and both are free.

### 1. Save the game's pictures

1. Open **Mods** and press **Make a pack**. The game starts and saves every picture it shows. It stutters while it
   does that.
2. Show what you want to change. For a uniform, choose the team in Play Now and start the match.
3. Quit the game. The pictures are in `mods\saved-textures`.

It saves about 1000 pictures in a few minutes. To find yours faster, show only one team and sort the folder by date.
Uniforms are saved when the team is on the screen where you choose the uniform.

### 2. Change a picture

1. Make a folder for your pack in `mods\textures`, such as `mods\textures\My Falcons`.
2. **Copy** the picture into it. Never change the one in `saved-textures`.
3. Open the copy in your editor and paint.
4. Save it as DDS with the right settings:

| The name ends with | Paint.NET | GIMP |
|---|---|---|
| `dxt1` | BC1 (Linear, DXT1) | BC1 / DXT1 |
| `dxt3` | BC2 (Linear, DXT3) | BC2 / DXT3 |
| `dxt5` | BC3 (Linear, DXT5) | BC3 / DXT5 |
| `argb` | B8G8R8A8 (Linear, A8R8G8B8) | None, format BGRA8 |

Paint.NET usually has the right format chosen already. Also turn on **Generate Mip Maps**. Those are smaller copies of the picture for players who are far away.

Three rules:

- **Keep the size, or multiply it.** A 1024 x 2048 picture can stay that size, or be 2 to 8 times as wide and high, such as
  2048 x 4096. See [Larger pictures](#larger-pictures).
- **Keep the name.** The numbers at the start tell the game which picture it is. You can add words behind them, such as
  `8dc7c3be20062c01-1024x2048-dxt5 home jersey.dds`.
- **Keep the format** from the table.

### 3. Try it

Go to **Mods** in the launcher. Your folder is in the list, and if a file has a wrong size or format, the page says
which one. Start the game to see it.

For a uniform, the quickest look is in Play Now: choose the team, then **Edit Uniforms**.

You do not have to restart the game after each change. Save the file under the same name, go back to the menu and open
the uniform again. Only a new file needs a restart.

### 4. Add a picture and a description

Put these into the folder of your pack. The Mods page shows them:

- `preview.jpg` or `preview.png`: a screenshot of your pack. A square one of about 900 x 800 fits best.
- `about.txt`: one or two sentences, such as what it changes and who made it.

## Make a pack with an AI

An AI assistant such as Claude or ChatGPT can do the painting. It should be one that can open your files and run Python.

1. Press **Make a pack** under **Mods**, show your team in the game, and quit. See
   [Save the game's pictures](#1-save-the-games-pictures).
2. Find the pictures that you want to change in `mods\saved-textures`, such as the jersey, the pants and the helmet.
3. Give the AI this guide and those pictures, and say what you want: "Make this uniform purple with lime stripes."
4. It gives you a zip. Go to **Mods**, press **Import** and choose it.

If something looks wrong in the game, take a screenshot and show it to the AI.

The rest of this part is for the AI.

### Instructions for the AI

You are helping a player make a texture pack for the PC port of Madden NFL 25 (2013). A pack replaces pictures of the
game. The player gives you `.dds` files from `mods\saved-textures`, and you return a zip with changed ones.

**What to ask for.** You cannot make a pack without the saved files, because their names tell the game which picture to
replace. If the player has not given you any, ask for them and explain steps 1 and 2 above. Never invent a name.

**File names.** `a21fcb70022ee706-1024x2048-dxt5.dds` is 16 hexadecimal digits, the width and height, and the format.
Keep all of it. You may add a space and some words before `.dds`, such as `a21fcb70022ee706-1024x2048-dxt5 home.dds`.

**The file.** The changed picture must have the format that its name says, and the same width and height or 2 to 8 times both
(read [Larger pictures](#larger-pictures) first). The name keeps the original size. It also needs mipmaps down to
1 x 1. The script below does that. `dxt1` is BC1, `dxt3` is BC2, `dxt5` is BC3, and `argb` is uncompressed B8G8R8A8.

**Alpha.** Save the picture fully opaque unless you know why not. The game then keeps its own values for shine. On a
helmet, the shine has the shape of the old logo. If you paint over that logo, put `own-shine` into the file name
(`... own-shine.dds`), and the game uses your opaque picture as it is.

**How to paint.**

1. Convert the file to PNG and look at it. It is a flat layout: the front, back and sleeves of a jersey are separate areas
   of one picture. The screenshots of the player help you to see which area is which.
2. Paint on top of that picture. Do not generate a new one, because every seam and area has to stay where it is.
3. Keep the folds and stitches. To change a color, multiply the new color by the brightness of the old pixel instead of
   filling the area with one flat color.
4. Do not paint names or numbers of players on the jersey. The game puts them on, from pictures of their own.
5. Look at your PNG next to the original before you save it.

**What goes together.** A uniform is a jersey (1024 x 2048), pants (1024 x 512) and a helmet (1024 x 512), all `dxt5`.
The undershirt is 512 x 256, `dxt3`. Home and away uniforms are different files.

**What to return.** One zip with the `.dds` files, a `preview.png`, and an `about.txt` with one or two sentences. Tell the
player to press **Import** under **Mods**. Nothing else belongs in the zip, and the player should not change or share the
files in `saved-textures`.

**What a pack cannot do.** It cannot change shapes, animations, player names, ratings, sounds or
the text in menus.

Save this as `pack.py`. It needs numpy and Pillow.

```python
"""Texture tool for the Madden NFL 25 PC port. Needs Python with numpy and Pillow.
  python pack.py open "a21f...-1024x2048-dxt5.dds" jersey.png       DDS to PNG
  python pack.py save jersey.png "a21f...-1024x2048-dxt5 home.dds"  PNG to DDS, by the size and format in the name
  python pack.py zip "My pack" file1.dds file2.dds preview.png      a pack for the launcher's Import button
"""
import re, struct, sys, zipfile
from pathlib import Path
import numpy as np
from PIL import Image

NAME = re.compile(r"^([0-9a-f]{16})-(\d+)x(\d+)-(argb|dxt1|dxt3|dxt5)(?![a-z0-9])")

def blocks(a):  # Height x width x channels to one row of 16 pixels for each 4 x 4 block
    a = np.pad(a, ((0, -a.shape[0] % 4), (0, -a.shape[1] % 4), (0, 0)), "edge")
    h, w, c = a.shape
    return a.reshape(h // 4, 4, w // 4, 4, c).swapaxes(1, 2).reshape(-1, 16, c).astype(np.float32)

def color_part(rgb):
    b = blocks(rgb)
    mean = b.mean(1, keepdims=True)
    d = b - mean
    axis = np.linalg.eigh(np.einsum("nki,nkj->nij", d, d) + np.eye(3) * 1e-3)[1][:, :, 2]
    t = np.einsum("nki,ni->nk", d, axis)
    ends = [mean[:, 0] + axis * t.max(1)[:, None], mean[:, 0] + axis * t.min(1)[:, None]]
    scale = np.array([31, 63, 31])
    q = [np.clip(np.rint(e / 255 * scale), 0, scale).astype(np.uint32) for e in ends]
    c0, c1 = [x[:, 0] << 11 | x[:, 1] << 5 | x[:, 2] for x in q]
    c0, c1 = np.maximum(c0, c1), np.minimum(c0, c1)
    e0, e1 = [np.stack([c >> 11, c >> 5 & 63, c & 31], 1) / scale * 255 for c in (c0, c1)]
    palette = np.stack([e0, e1, (2 * e0 + e1) / 3, (e0 + 2 * e1) / 3], 1)
    pick = ((b[:, :, None] - palette[:, None]) ** 2).sum(3).argmin(2).astype(np.uint32)
    pick[c0 == c1] = 0
    out = np.empty((len(b), 2), "<u4")
    out[:, 0] = c0 | c1 << 16
    out[:, 1] = (pick << np.arange(0, 32, 2, dtype=np.uint32)).sum(1)
    return out

def alpha_part(alpha, kind):
    a = blocks(alpha[:, :, None])[:, :, 0]
    if kind == "dxt3":
        v = np.rint(a / 17).astype(np.uint64)
        return (v << np.arange(0, 64, 4, dtype=np.uint64)).sum(1, dtype=np.uint64).astype("<u8")
    hi, lo = a.max(1), a.min(1)
    steps = np.array([7, 0, 6, 5, 4, 3, 2, 1], np.float32) / 7  # Values 0 to 7 lie between the two ends
    pick = np.abs(a[:, :, None] - (lo[:, None] + (hi - lo)[:, None] * steps)[:, None]).argmin(2).astype(np.uint64)
    pick[hi == lo] = 0
    bits = (pick << np.arange(16, 64, 3, dtype=np.uint64)).sum(1, dtype=np.uint64)
    return (bits | hi.astype(np.uint64) | lo.astype(np.uint64) << np.uint64(8)).astype("<u8")

def encode(image, kind):
    p = np.asarray(image)
    if kind == "argb":
        return p[:, :, [2, 1, 0, 3]].tobytes()
    color = color_part(p[:, :, :3])
    if kind == "dxt1":
        return color.tobytes()
    alpha = alpha_part(p[:, :, 3], kind)
    return np.concatenate([alpha.view("<u4").reshape(-1, 2), color], 1).tobytes()

def save(png, dds):
    match = NAME.match(Path(dds).name)
    if not match:
        sys.exit("The new name must begin like the saved one: 16 hex digits, the size and the format.")
    w, h, kind = int(match[2]), int(match[3]), match[4]
    image = Image.open(png).convert("RGBA")
    times = image.width // w
    if not 1 <= times <= 8 or image.size != (w * times, h * times):
        sys.exit(f"The picture is {image.size[0]} x {image.size[1]}, but must be {w} x {h}, or 2 to 8 times as large.")
    w, h = image.size
    levels, data = 0, b""
    while True:
        data += encode(image, kind)
        levels += 1
        if image.size == (1, 1):
            break
        size = max(image.width // 2, 1), max(image.height // 2, 1)
        # Each channel on its own, because Pillow makes the color under transparent parts black otherwise
        image = Image.merge("RGBA", [band.resize(size, Image.BOX) for band in image.split()])
    plain = kind == "argb"
    size = w * h * 4 if plain else (w // 4) * (h // 4) * (8 if kind == "dxt1" else 16)
    head = struct.pack("<4s7I44x", b"DDS ", 124, 0x21007 | (8 if plain else 0x80000), h, w, w * 4 if plain else size, 0, levels)
    if plain:
        head += struct.pack("<2I4s5I", 32, 0x41, b"", 32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000)
    else:
        head += struct.pack("<2I4s5I", 32, 4, kind.upper().encode(), 0, 0, 0, 0, 0)
    head += struct.pack("<I16x", 0x401008)
    Path(dds).write_bytes(head + data)
    print(f"{dds}: {w} x {h}, {kind}, {levels} sizes")

if __name__ == "__main__":
    command, rest = (sys.argv + ["", ""])[1], sys.argv[2:]
    if command == "open" and len(rest) == 2:
        Image.open(rest[0]).convert("RGBA").save(rest[1])
    elif command == "save" and len(rest) == 2:
        save(*rest)
    elif command == "zip" and len(rest) > 1:
        with zipfile.ZipFile(rest[0] + ".zip", "w", zipfile.ZIP_DEFLATED) as out:
            for file in rest[1:]:
                out.write(file, Path(file).name)
    else:
        print(__doc__)
```

An example, from the saved file to the pack:

```
python pack.py open "a21fcb70022ee706-1024x2048-dxt5.dds" jersey.png
python pack.py save jersey-new.png "a21fcb70022ee706-1024x2048-dxt5 home.dds"
python pack.py zip "Purple and Lime" "a21fcb70022ee706-1024x2048-dxt5 home.dds" preview.png about.txt
```

## Change a roster

A roster pack is a table with only what you change: names, numbers, teams, positions and ratings. Everything else comes
from the roster of the player who uses it.

1. Save a roster in the game, then close the game.
2. Press **Make a pack** under **Mods**. The launcher writes `mods\players.csv`, a table of all players in your roster, and
   starts the game. You can quit the game right away if you only want the table.
3. Make a folder for your pack in `mods\textures`, and a file called `roster.csv` in it. A spreadsheet program can save one as
   CSV with commas.
4. Copy the `id` of each player that you want to change from `players.csv`, and add a column for each thing you change.
5. Choose the pack on the Mods page and press **Make roster**. If something is wrong, the launcher names the line.

This trades two players and gives one of them a new number and rating:

```
id,team,number,overall
28325,Saints,8,99
14118,Falcons,,
```

- An empty value changes nothing.
- To make a new player, take the `id` of one that you do not need and change the name, position, number and ratings.
- `position` is QB, HB, FB, WR, TE, LT, LG, C, RG, RT, LE, RE, DT, LOLB, MLB, ROLB, CB, FS, SS, K or P.
- `height` is in inches and `weight` in pounds. Ratings go from 0 to 99.
- `overall` does not follow from the other ratings, so change it too.
- A player with a new last name loses the old photo, and the announcers say the new name if another player in the roster has
  it. To choose for yourself, use the columns `photo` (0 is none) and `announcer` (1 is no name) with the number of another player.
- `head`, `skin` and `hair` are how a player looks. Copy all three from one player in `players.csv` who looks right, because not
  every head fits every skin.
- First names have up to 13 letters and last names up to 17.
- When a player changes team, position or `overall`, the launcher orders that position in the depth chart by
  `overall`. A team needs at least one player at each position.
- For everything else that the game stores for a player, use its four letters as the name of the column, such as `PSKI`. Nobody
  has a full list of what they mean yet.

A file called `teams.csv` changes teams. Its columns are `team`, `overall`, `offense`, `defense`, `offensive playbook` and
`defensive playbook`. The playbooks are numbers.

Do not share `players.csv` or a save from **Make roster**. Both have the game's whole roster in them. Share your `roster.csv`.

## Which picture is which

These are from the Falcons and the Buccaneers. Other teams should be the same.

| What | Size and format |
|---|---|
| Jersey | 1024 x 2048, `dxt5` |
| Pants | 1024 x 512, `dxt5` |
| Helmet | 1024 x 512, `dxt5` |
| Undershirt | 512 x 256, `dxt3` |
| Logos in the menus | 512 x 512, `argb` |
| Field with its paint | 1024 x 2048, `dxt1` |
| Banners around the field | 4096 x 512 and 2048 x 128, `dxt1` |
| The ball | 1024 x 512, `dxt1` |

- Home, away and other uniforms of a team are different pictures.
- The game makes the small uniforms of the crowd and the sideline from the big ones, so you do not have to change them.
- The field is saved more than once, because the game makes copies of it. Change the first one that was saved.
- The numbers and names on the jersey are not part of it. The game puts them on.
- Each digit from 0 to 9 is a picture of its own, 256 x 256, `dxt5`. The letters of the names are 64 x 128, `dxt3`. Most
  uniforms have their own set, with the color and the outline painted in.
- The shape of a digit or letter is in its transparency. Start from the copies in `mods\saved-textures\with-alpha`, keep
  the outside transparent, and do not save them as opaque pictures. Nobody has made a pack with them yet.
- If two uniforms use the same digits, a pack changes both.

## Something does not work

**Nothing changed in the game.**
Look at the Mods page first. It names files that the game cannot use. Then check that the pack is on, and that you look
at the same uniform that you saved.

**It looks right up close and wrong from far away.**
The file was saved without mipmaps. Save it again with **Generate Mip Maps** on.

**The old logo still shows on my helmet, or the helmet is too dark.**
The helmet's shine has the shape of the old logo. Put `own-shine` into the name of your file, such as
`c263abd2dac7330e-1024x512-dxt5 own-shine.dds`. The game then uses the picture as you painted it.

**The game does not start any more.**
Turn the pack off. If that helps, please tell us with **Report a problem** under **Game files**.

**The picture in my editor looks different from the game.**
Light, dirt and shine come from the game. See [For advanced modders](#for-advanced-modders).

## Share your pack

1. Put the files of your pack's folder into a zip. Its name becomes the name of the pack.
2. Send it to a friend, or post it in the mod sharing channel on the
   [Discord server](https://discord.gg/C85HmfAYMU).

Please keep to this:

- **Do not share your `saved-textures` folder.** Those pictures belong to the makers of the game.
- Put only what you changed into a pack.
- Team names, logos and uniforms belong to the NFL and its teams. This project does not host packs, and we are not
  lawyers. What you publish is your own responsibility.
- Name the people whose work you used, and ask them first.

A pack can only have DDS files, a roster.csv, a teams.csv, a preview and an about.txt. The launcher leaves out everything else.

## For advanced modders

**Shine.** Many pictures have a fourth value for each pixel beside red, green and blue. Editors show it as how see-through
the picture is. On uniforms it seems to be how much a part shines. On a helmet, parts with a low value look dark and
metallic, and parts with the highest value have the color that you painted. The pictures in `saved-textures` are solid, so
that you can paint without thinking about it. When yours is solid too, the game keeps its own values.

To change these values, use the file in `saved-textures\with-alpha`. The game takes them from your file as soon as one
pixel is not solid. The same goes for logos: to change the shape of one, and not only its colors, use the file in
`with-alpha`.

**Relief.** The files in `saved-textures\surfaces` tell how the light falls on seams and folds. They end with `bc5` or
`bc4`, and you can change them too.

**Names.** A name has 16 hexadecimal digits from the content of the picture, its size and its format. It is the same
on every PC with the same version of the game.

### Larger pictures

A picture can be 2 to 8 times as wide and high as the original, up to 16384 pixels on a side. This needs a version after 0.3.0.
Keep the name as it is, with the original size in it.

- It only helps if you draw new detail. We made the field, a stadium and a uniform 4 times as large with an AI upscaler, and the
  difference was hard to see in the game.
- Digits and letters of the jerseys have to keep their size.
- Your picture is used exactly as it is, with its shine. For a uniform or helmet, start from the file in
  `saved-textures\with-alpha` and enlarge that, or the shine is wrong.
- The game makes some pictures, such as the field, out of others while it loads. Change only the finished one.
- A 4096 x 8192 picture takes 20 to 45 MB on disk and on the graphics card, so use them for what is seen up close.

**Limits for now.** Shapes, animations, sounds and the menus' text cannot
be changed with a pack. `mods\saved-textures\list.csv` has the order in which the pictures were loaded.
