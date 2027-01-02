"""Makes src/ArtOfWar.Meitou/mod/ui/aow-han.ttf: the brush characters the in-game window writes, cut out of the desktop client's Ma Shan Zheng.

The game's own font has none of them, and the whole typeface is megabytes. Needs fonttools and brotli, and npm ci in client/desktop.
The characters are read from the window's own sources, so run it again after adding one: it stops when the typeface lacks a character.
"""
import glob, os, re, shutil, sys, tempfile
from fontTools import merge, subset
from fontTools.ttLib import TTFont

root = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))
face = os.path.join(root, "client/desktop/node_modules/@fontsource/ma-shan-zheng")
out = os.path.join(root, "src/ArtOfWar.Meitou/mod/ui")
sources = glob.glob(os.path.join(root, "src/ArtOfWar.Core/Hosting/Desk/*.cs")) + [os.path.join(root, "src/ArtOfWar.Meitou/ArtWindow.cs")]
want = {ord(c) for f in sources if os.path.exists(f) for c in re.findall(r"[\u4e00-\u9fff]", open(f, encoding="utf-8").read())}

parts = []
with tempfile.TemporaryDirectory() as tmp:
    left = set(want)
    for f in sorted(glob.glob(os.path.join(face, "files/*-400-normal.woff2"))):
        font = TTFont(f)
        here = left & set(font.getBestCmap())
        if not here:
            continue
        left -= here
        options = subset.Options(layout_features=[], hinting=False, notdef_outline=True)
        cut = subset.Subsetter(options)
        cut.populate(unicodes=here)
        cut.subset(font)
        for table in ("GSUB", "GPOS", "GDEF", "vhea", "vmtx", "VORG", "BASE", "gasp"):
            if table in font:
                del font[table]
        font.flavor = None
        parts.append(os.path.join(tmp, f"{len(parts)}.ttf"))
        font.save(parts[-1])
    if left:
        sys.exit("the typeface lacks: " + "".join(map(chr, sorted(left))))
    font = merge.Merger().merge(parts)
    for record in font["name"].names:  # a cut-down copy goes by a name of its own
        if record.nameID in (1, 3, 4, 6, 16):
            record.string = "ArtOfWarHan" if record.nameID == 6 else "Art of War Han"
    font.save(os.path.join(out, "aow-han.ttf"))
shutil.copy(os.path.join(face, "LICENSE"), os.path.join(out, "OFL-MaShanZheng.txt"))
shutil.copy(os.path.join(os.path.dirname(face), "cormorant-garamond/LICENSE"), os.path.join(out, "OFL-CormorantGaramond.txt"))
print(len(want), "characters", "".join(map(chr, sorted(want))))
