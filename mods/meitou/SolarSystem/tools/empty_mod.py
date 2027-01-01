"""Writes an FCS data mod with no records (docs/formats/fcs-mod.md "File": type 16, version 1, empty strings)."""
import struct
import sys

def string(s: str) -> bytes:
    b = s.encode("utf-8")
    return struct.pack("<i", len(b)) + b

with open(sys.argv[1], "wb") as f:
    f.write(struct.pack("<ii", 16, 1))
    f.write(string("") + string("A real solar system for Kenshi's sky (code mod)") + string("") + string(""))
    f.write(struct.pack("<ii", 0x4C67BE, 0))
