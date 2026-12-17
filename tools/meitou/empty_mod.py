"""Writes the data mod a code mod sits beside (the file, and its description): an FCS file with no records (MeitouClient's docs/formats/fcs-mod.md "File": type 16, version 1)."""
import struct
import sys

def string(s: str) -> bytes:
    b = s.encode("utf-8")
    return struct.pack("<i", len(b)) + b

with open(sys.argv[1], "wb") as f:
    f.write(struct.pack("<ii", 16, 1))
    f.write(string("") + string(sys.argv[2] if len(sys.argv) > 2 else "Art of War: nations rise, wage war and fall around you (code mod)") + string("") + string(""))
    f.write(struct.pack("<ii", 0x4C67BE, 0))
