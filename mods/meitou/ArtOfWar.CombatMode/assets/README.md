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

Materials: each mesh names its own material (`aow_cm_stamina_tonic` for both tonic meshes, `aow_warhorse_saddle`,
`aow_ammo_arrow`), defined in `aow_combat_standins.material`. Each one inherits Kenshi's `StaticObject` template
(`import StaticObject from "objects.material"`) and sets only its `diffuseMap`, `normalMap` and `metalnessMap` texture units,
the unit names Kenshi's own material builder fills. OGRE 14 parsed the script against a test copy of `StaticObject` and
resolved all three units per material; against the real `objects.material` it is not checked yet.

Textures (DXT1 DDS, no mipmaps):

- Tonic: `aow_cm_stamina_tonic_d.dds` (texture map, 1024 px, baked), `aow_cm_stamina_tonic_n.dds` (flat normal map).
- Saddle and arrow use the shared stand-in palette: `aow_standin_palette.dds` (texture map), `aow_standin_normal.dds`
  (flat normal map), `aow_standin_metal.dds` (black metalness map).

Not checked yet in the game itself. The saddle is modelled in mesh space (up +Y, forward +Z). A bone's local axes
may differ, so if it sits rotated on a bull's `Bip01 Spine1` it needs a rotation offset where it is attached.
