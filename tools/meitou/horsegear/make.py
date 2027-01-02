#!/usr/bin/env python3
"""Makes three of Combat Mode's stand-in pieces, for mods/meitou/ArtOfWar.CombatMode/assets:

  aow_riding_saddle.mesh      the saddle of aow_warhorse_saddle.mesh, fitted to the horse's skeleton, so that a horse can wear it as its pack
  aow_horse_wagon.mesh        a large covered wagon with its load, its shafts to the front, as a horse draws it: the origin is the ground under the horse
  aow_horse_wagon_camp.mesh   the same wagon standing in a camp: the origin is the ground under its own middle, and its shafts rest on the ground

Usage: make.py <the assets folder> [triangles.json]      needs ogre-python (pip install ogre-python; tried with 14.6.6)
Units are Kenshi's, 10 to a metre; +Y is up and +Z the front. Colours are cells of the stand-in palette (aow_standin_palette.dds, 8 by 8). Every file is
read back after it is written. triangles.json is for looking at the wagon without the game."""
import ctypes, json, math, sys
import Ogre

assets = sys.argv[1]
Ogre.LogManager().createLog("", True, False, True)
root = Ogre.Root("", "", "")
buffers = Ogre.DefaultHardwareBufferManager()
groups, meshes = Ogre.ResourceGroupManager.getSingleton(), Ogre.MeshManager.getSingleton()
groups.addResourceLocation(assets, "FileSystem", "General")
materials = Ogre.MaterialManager.getSingleton(); materials.initialise()
for name in ("aow_horse_wagon", "aow_warhorse_saddle", "aow_warhorse_barding"): materials.create(name, "General")  # only their names go into the files

# Cells of the palette, by what they are for: (row, column) from the top left.
WOOD, WOOD_LIGHT, WOOD_DARK, WOOD_RED = (6, 6), (6, 1), (7, 1), (5, 2)
IRON, CLOTH, CLOTH_SHADE, LINEN, SACK, ROPE = (7, 4), (4, 6), (7, 6), (3, 3), (6, 0), (4, 4)
STRAW, RED, BLUE, GREEN, COPPER, BLACK = (3, 1), (7, 3), (2, 1), (5, 6), (2, 3), (4, 2)


class Shape:
    """Triangles with a normal and a palette cell each corner."""
    def __init__(self): self.corners, self.triangles = [], []

    def quad(self, a, b, c, d, cell):
        u = [b[i] - a[i] for i in range(3)]; v = [d[i] - a[i] for i in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]); k = math.sqrt(sum(x * x for x in n)) or 1
        n = tuple(x / k for x in n); first = len(self.corners)
        for i, p in enumerate((a, b, c, d)):  # the corners lie a little apart inside the cell, so that tangents can be worked out
            self.corners.append((p, n, ((cell[1] + .4 + .2 * (i in (1, 2))) / 8, (cell[0] + .4 + .2 * (i in (2, 3))) / 8)))
        self.triangles += [(first, first + 1, first + 2), (first, first + 2, first + 3)]

    def box(self, centre, size, cell, turn=(0, 0, 0)):
        """A box, turned by degrees about x, then y, then z."""
        x, y, z = (s / 2 for s in size); rx, ry, rz = (math.radians(t) for t in turn)
        def at(p):
            a, b, c = p
            b, c = b * math.cos(rx) - c * math.sin(rx), b * math.sin(rx) + c * math.cos(rx)
            a, c = a * math.cos(ry) + c * math.sin(ry), -a * math.sin(ry) + c * math.cos(ry)
            a, b = a * math.cos(rz) - b * math.sin(rz), a * math.sin(rz) + b * math.cos(rz)
            return a + centre[0], b + centre[1], c + centre[2]
        v = [at((sx * x, sy * y, sz * z)) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]  # 0..7: x, y, z as bits
        for a, b, c, d in ((4, 6, 7, 5), (0, 1, 3, 2), (2, 3, 7, 6), (0, 4, 5, 1), (1, 5, 7, 3), (0, 2, 6, 4)): self.quad(v[a], v[b], v[c], v[d], cell)

    def drum(self, centre, radius, length, axis, cell, sides=14, caps=None, bulge=0):
        """A cylinder along x, y or z; a barrel with a bulge; caps in a cell of their own."""
        i = 'xyz'.index(axis); j, k = (i + 1) % 3, (i + 2) % 3
        rings = [(-.5, 1), (.5, 1)] if not bulge else [(-.5, 1), (-.2, 1 + bulge), (.2, 1 + bulge), (.5, 1)]
        def at(along, r, s):
            p = [0, 0, 0]; p[i] = centre[i] + along * length; p[j] = centre[j] + radius * r * math.cos(s); p[k] = centre[k] + radius * r * math.sin(s); return tuple(p)
        for s in range(sides):
            a, b = 2 * math.pi * s / sides, 2 * math.pi * (s + 1) / sides
            for (l0, r0), (l1, r1) in zip(rings, rings[1:]): self.quad(at(l0, r0, a), at(l0, r0, b), at(l1, r1, b), at(l1, r1, a), cell)
            for l, r, way in ((-.5, 1, 1), (.5, 1, -1)):
                mid = at(l, 0, 0); p, q = (at(l, r, a), at(l, r, b))[::way]; self.quad(mid, q, p, mid, caps or cell)

    def wheel(self, centre, radius, spokes):
        """A wagon wheel across x: a wooden rim with an iron tyre, spokes and a hub."""
        sides = 20; x = centre[0]
        for inner, outer, wide, cell in ((radius - 1.3, radius - .35, 1.5, WOOD_LIGHT), (radius - .35, radius, 1.7, IRON)):
            for s in range(sides):
                a, b = 2 * math.pi * s / sides, 2 * math.pi * (s + 1) / sides
                def at(r, t, side): return x + side * wide / 2, centre[1] + r * math.sin(t), centre[2] + r * math.cos(t)
                self.quad(at(outer, a, -1), at(outer, a, 1), at(outer, b, 1), at(outer, b, -1), cell)
                self.quad(at(inner, b, -1), at(inner, b, 1), at(inner, a, 1), at(inner, a, -1), cell)
                self.quad(at(inner, a, 1), at(inner, b, 1), at(outer, b, 1), at(outer, a, 1), cell)
                self.quad(at(inner, b, -1), at(inner, a, -1), at(outer, a, -1), at(outer, b, -1), cell)
        for s in range(spokes): self.box((x, centre[1] + math.sin(2 * math.pi * s / spokes) * radius * .48, centre[2] + math.cos(2 * math.pi * s / spokes) * radius * .48), (.6, .7, radius * .86), WOOD, (-360 * s / spokes, 0, 0))
        self.drum(centre, 1.2, 2.6, 'x', WOOD_DARK, 10, IRON)

    def mesh(self, name, material):
        o = Ogre.ManualObject(name + " shape"); o.begin(material, Ogre.RenderOperation.OT_TRIANGLE_LIST)
        for p, n, uv in self.corners: o.position(*p); o.normal(*n); o.textureCoord(*uv)
        for t in self.triangles: o.triangle(*t)
        o.end(); made = o.convertToMesh(name, "General"); made.buildTangentVectors(); return made


def wagon(standing=False):
    w = Shape(); front, rear = -24, -60; half = 9.2; floor = 9.5  # the origin is the ground under the horse; the wagon is behind it
    for x in (-10.8, 10.8): w.wheel((x, 5.6, front - 2), 5.6, 10); w.wheel((x, 7.4, rear + 6), 7.4, 12)
    for z, y in ((front - 2, 5.6), (rear + 6, 7.4)): w.box((0, y, z), (21, 1.1, 1.4), IRON); w.box((0, y + 1.3, z), (15, 1.8, 2.2), WOOD_DARK)
    for x in (-4.5, 4.5): w.box((x, floor - 1.2, (front + rear) / 2), (1.4, 1.6, front - rear + 1), WOOD_DARK)
    for i in range(6): w.box((-half + half / 6 * (2 * i + 1), floor, (front + rear) / 2), (half / 3 - .15, .7, front - rear), WOOD if i % 2 else WOOD_LIGHT)
    for x in (-half, half):  # the sides: three planks and their posts
        for i in range(3): w.box((x, floor + 1.5 + 2 * i, (front + rear) / 2), (.7, 1.8, front - rear), (WOOD, WOOD_RED, WOOD)[i])
        for z in range(rear + 2, front, 8): w.box((x * 1.05, floor + 3.2, z), (.6, 7.4, 1.2), WOOD_DARK)
    for z, top in ((front, 3), (rear, 2)):
        for i in range(top): w.box((0, floor + 1.5 + 2 * i, z), (2 * half, 1.8, .7), WOOD)
    # the tilt: cloth over five hoops, its edge below the boards' top; the last hoops stand free, so that the load shows
    def arch(t, r=1.0, up=0.0): return -math.cos(math.pi * t) * (half + .6) * r, floor + 6 + up + math.sin(math.pi * t) * 15.5 * r
    near, far = front - 1, rear + 6; steps, lengths = 14, 8
    for i in range(steps):
        for j in range(lengths):
            z0, z1 = near + (far - near) * j / lengths, near + (far - near) * (j + 1) / lengths; sag = lambda q: -.55 * (q % 2)  # the cloth sinks between the hoops
            a, b = arch(i / steps), arch((i + 1) / steps); cell = CLOTH if (i + j) % 5 else CLOTH_SHADE
            p = [(a[0], a[1] + sag(j), z0), (b[0], b[1] + sag(j), z0), (b[0], b[1] + sag(j + 1), z1), (a[0], a[1] + sag(j + 1), z1)]
            w.quad(*p, cell); w.quad(*[(q[0] * .97, q[1] - .25, q[2]) for q in reversed(p)], LINEN)
    for j in range(0, lengths + 3, 2):
        z = near + (far - near) * j / lengths
        if z < rear: break
        for i in range(steps):
            (x0, y0), (x1, y1) = arch(i / steps, .985), arch((i + 1) / steps, .985)
            w.box(((x0 + x1) / 2, (y0 + y1) / 2, z), (math.hypot(x1 - x0, y1 - y0) + .2, .5, .7), WOOD_DARK, (0, 0, math.degrees(math.atan2(y1 - y0, x1 - x0))))
    for x in (-half - .3, half + .3): w.box((x, floor + 6.1, (near + far) / 2), (.5, .5, near - far), ROPE)
    # the load: barrels, sacks, crates, rolls of cloth and hay, heaped to the back
    for x, z in ((-5.6, rear + 4), (-5.6, rear + 10), (.2, rear + 3.6)): w.drum((x, floor + 4, z), 2.5, 7, 'y', WOOD_LIGHT, 12, WOOD_DARK, .14); w.drum((x, floor + 2.4, z), 2.75, .5, 'y', IRON, 12); w.drum((x, floor + 5.6, z), 2.75, .5, 'y', IRON, 12)
    for x, z, s, t in ((5.6, rear + 4.5, 6, 6), (5.2, rear + 12, 6.5, -8), (5.8, rear + 4.8, 4.4, 20)): w.box((x, floor + (.35 + s / 2 if s > 5 else 8.6), z), (s, s, s), WOOD, (0, t, 0)); w.box((x, floor + (.35 + s / 2 if s > 5 else 8.6), z), (s + .3, .9, s + .3), WOOD_DARK, (0, t, 0))
    for i, (x, y, z) in enumerate(((-.6, 2.4, rear + 10), (-5.5, 9, rear + 7), (0, 9.2, rear + 8.5), (-1, 2.4, rear + 16), (4, 2.4, rear + 19), (-5.6, 2.4, rear + 17))): w.drum((x, floor + y, z), 2.3, 5.2, 'xz'[i % 2], SACK if i % 3 else ROPE, 9, CLOTH_SHADE, .22)
    for i, cell in enumerate((RED, BLUE, GREEN, COPPER)): w.drum((-4 + i * 2.7, floor + 1.7, front - 9), 1.25, 11, 'z', cell, 9, LINEN)
    w.box((0, floor + 3.2, front - 20), (13, 5.6, 7), STRAW, (0, 4, 0)); w.box((.5, floor + 7.2, front - 20), (9, 3, 6), STRAW, (0, -7, 0))
    # a seat in front, a water barrel and a bucket on the side, a lantern, and the shafts to the horse
    w.box((0, floor + 7, front + 1.5), (17, .8, 4), WOOD_LIGHT); w.box((0, floor + 3, front + 3.4), (17, .7, 4.5), WOOD, (20, 0, 0))
    w.drum((half + 3.4, floor + 2.6, rear + 19), 2.4, 6, 'y', WOOD_RED, 12, WOOD_DARK, .12); w.drum((-half - 2.4, floor - 1, rear + 21), 1.5, 2.8, 'y', WOOD, 10, BLACK)
    w.box((-half - .8, floor + 12, front), (1.6, 2.4, 1.6), COPPER); w.box((-half - .8, floor + 9, front), (.5, 4, .5), IRON)
    for x in (-5.2, 5.2):
        if standing: w.box((x, 4, front + 15), (.9, 1, 32), WOOD_LIGHT, (14, 0, 0)); w.box((x * .98, .6, front + 29), (1.3, 1.5, 2.4), IRON, (14, 0, 0))
        else: w.box((x, 9, front + 14), (.9, 1, 33), WOOD_LIGHT, (-5, 0, 0)); w.box((x * .98, 10.6, front + 29), (1.3, 1.5, 2.4), IRON, (-5, 0, 0))
    w.box((0, 7.9, front + 1.5), (11.5, 1.1, 1.4), WOOD_DARK)
    if standing: w.corners = [((p[0], p[1], p[2] - (front + rear) / 2), n, uv) for p, n, uv in w.corners]
    return w


def saddle(hang=(0, 1.7, 0)):
    """The rigid saddle moved to where it hangs on the standing horse (Bip01 Spine1, as in config/mounts.json), and bound to that bone alone."""
    made = meshes.load("aow_warhorse_saddle.mesh", "General").clone("aow_riding_saddle.mesh")
    horse = meshes.load("aow_warhorse_barding.mesh", "General").getSkeleton(); horse.reset(True); bone = horse.getBone("Bip01 Spine1"); at = bone._getDerivedPosition()
    move = [at.x + hang[0], at.y + hang[1], at.z + hang[2]]; lo, hi = made.getBounds().getMinimum(), made.getBounds().getMaximum()
    made.setSkeletonName("aow_warhorse.skeleton")
    for sub in made.getSubMeshes():
        data = made.sharedVertexData if sub.useSharedVertices else sub.vertexData
        where = data.vertexDeclaration.findElementBySemantic(Ogre.VES_POSITION); buffer = data.vertexBufferBinding.getBuffer(where.getSource())
        floats = (ctypes.c_float * (buffer.getSizeInBytes() // 4)).from_address(int(buffer.lock(Ogre.HardwareBuffer.HBL_NORMAL))); step = buffer.getVertexSize() // 4; first = where.getOffset() // 4
        for v in range(data.vertexCount):
            for i in range(3): floats[v * step + first + i] += move[i]
        buffer.unlock()
        for v in range(data.vertexCount):
            a = Ogre.VertexBoneAssignment(); a.vertexIndex, a.boneIndex, a.weight = v, bone.getHandle(), 1.0
            (made if sub.useSharedVertices else sub).addBoneAssignment(a)
    made._setBounds(Ogre.AxisAlignedBox(*(lo_ + m for lo_, m in zip((lo.x, lo.y, lo.z), move)), *(hi_ + m for hi_, m in zip((hi.x, hi.y, hi.z), move))))
    return made


def write(mesh, name):
    Ogre.MeshSerializer().exportMesh(mesh, f"{assets}/{name}", Ogre.MESH_VERSION_1_10)


def told(name):
    """What a file holds, read back."""
    m = meshes.load(name, "Back"); b = m.getBounds(); lo, hi = b.getMinimum(), b.getMaximum(); subs = m.getSubMeshes()
    bound = sum(len(list(x.getBoneAssignments())) for x in subs) + len(list(m.getBoneAssignments()))
    print(f"{name}: {sum(x.indexData.indexCount for x in subs) // 3} triangles, {hi.x - lo.x:.1f} wide, {hi.y - lo.y:.1f} high, {hi.z - lo.z:.1f} long, from y {lo.y:.1f}, z {lo.z:.1f} to {hi.z:.1f}; skeleton {m.getSkeletonName() or 'none'}, {bound} bone assignments")


if __name__ == "__main__":
    w, camp = wagon(), wagon(standing=True)
    made = [(w.mesh("aow_horse_wagon.mesh", "aow_horse_wagon"), "aow_horse_wagon.mesh"), (camp.mesh("aow_horse_wagon_camp.mesh", "aow_horse_wagon"), "aow_horse_wagon_camp.mesh"),
            (saddle(), "aow_riding_saddle.mesh")]
    for mesh, name in made: write(mesh, name)
    groups.addResourceLocation(assets, "FileSystem", "Back")
    for mesh, name in made: meshes.remove(name, "General"); told(name)
    if len(sys.argv) > 2: json.dump({"corners": w.corners, "triangles": w.triangles}, open(sys.argv[2], "w"))
