# Kenshi files for the combat stand-ins

Binary Ogre meshes written by OGRE's own serializer (ogre-python 14.6, header `[MeshSerializer_v1.100]`,
the format of 1,740 base-game meshes; Meitou's `OgreMeshReader` reads it). Each file was read back by OGRE
after writing. Units: 10 per metre. Axes: Ogre Y up; "forward" is +Z unless noted.

| File | What | Size (units) | Origin and axes |
| --- | --- | --- | --- |
| `aow_cm_stamina_tonic.mesh` | item mesh, upright flask | 1.0 x 1.7 (tall) x 1.1 | bottom centre, upright along +Y |
| `aow_cm_stamina_tonic_ground.mesh` | ground mesh, flask lying on its side | 1.0 x 1.1 (tall) x 1.7 | bottom centre, resting on Y = 0 |
| `aow_warhorse_saddle.mesh` | rigid saddle with cloth and stirrups | 9.6 wide, 9.2 long | the point on the spine it hangs from; seat surface about 0.7 above it (pommel top 3.4); front is +Z, up is +Y |
| `aow_ammo_arrow.mesh` | bow arrow | 7 long | nose at the origin, shaft along -Y, so it flies along +Y |
| `aow_warhorse.mesh` + `aow_warhorse.skeleton` | warhorse stand-in, skinned (4,870 bone assignments) | 6.6 wide, 15.5 at the withers, 28 long | origin on the ground under the body; faces +Z; +X is its left |
| `aow_warhorse_barding.mesh` | lamellar barding skinned to `aow_warhorse.skeleton` (worn like an animal backpack) | | same rig |
| `aow_riding_saddle.mesh` | the saddle of `aow_warhorse_saddle.mesh`, skinned to `aow_warhorse.skeleton` so that a horse wears it as its pack | | same rig |
| `aow_horse_wagon.mesh` | the horse traders' large covered wagon with its load, as a horse draws it | 28 wide, 31 high, 68 long with its shafts | the ground under the horse that draws it; the shafts run forward along +Z |
| `aow_horse_wagon_camp.mesh` | the same wagon standing in a camp, its shafts on the ground | 28 wide, 31 high, 68 long | the ground under its own middle |

## The warhorse rig

31 bones named like a 3ds Max Biped horse: `Bip01`, `Bip01 Pelvis`, `Bip01 Spine`, `Bip01 Spine1`, `Bip01 Spine2`,
`Bip01 Neck`, `Bip01 Neck1`, `Bip01 Head`, per side `Clavicle`, `UpperArm`, `Forearm`, `Hand`, `Finger0` (fore leg) and
`Thigh`, `Calf`, `HorseLink`, `Foot`, `Toe0` (hind leg), and `Bip01 Tail`, `Tail1`, `Tail2`. Every bone's bind
orientation is the identity, so each bone's local axes are the model's: +X the horse's left, +Y up, +Z forward.

- Rider bone: `Bip01 Spine1`, at (0, 14.0, 2.5) in the model. The saddle hangs on it with offset (0, 1.7, 0) and no
  rotation; the seat surface is 2.35 units above the bone.
- Clips (Kenshi animal names): `idle1` 4 s, `idle2` 4 s, `walk` 1.2 s, `run` 0.62 s (gallop), `attack1` 1.4 s (rear
  and strike), `attack2` 1.1 s (buck kick), `gotosleep` 2 s, `sleep` 4 s. Played in OGRE 14 from the files:
  `../previews/aow_warhorse_clips.png`.
- No ragdoll `.phs` (that needs the Scythe physics editor) and no rider clips (those need Kenshi's human skeleton).
  When `bull.skeleton` is available the horse can be re-skinned onto it to take the bull's clips instead.

Materials: each mesh names its own material (`aow_cm_stamina_tonic` for both tonic meshes, `aow_warhorse_saddle`,
`aow_ammo_arrow`), defined in `aow_combat_standins.material`. Each one inherits Kenshi's `StaticObject` template
(`import StaticObject from "objects.material"`) and sets only its `diffuseMap`, `normalMap` and `metalnessMap` texture units,
the unit names Kenshi's own material builder fills. OGRE 14 parsed the script against a test copy of `StaticObject` and
resolved all three units per material; against the real `objects.material` it is not checked yet.

Textures (DXT1 DDS, no mipmaps):

- Tonic: `aow_cm_stamina_tonic_d.dds` (texture map, 1024 px, baked), `aow_cm_stamina_tonic_n.dds` (flat normal map).
- Saddle and arrow use the shared stand-in palette: `aow_standin_palette.dds` (texture map), `aow_standin_normal.dds`
  (flat normal map), `aow_standin_metal.dds` (black metalness map).

The riding saddle and both wagons are made by `tools/meitou/horsegear/make.py` from the parts above and the shared palette.

Not checked yet in the game itself. The saddle is modelled in mesh space (up +Y, forward +Z). A bone's local axes
may differ, so if it sits rotated on a bull's `Bip01 Spine1` it needs a rotation offset where it is attached.
