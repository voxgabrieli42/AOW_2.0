# Naval stand-in art

Kenshi meshes from the Three Kingdoms pipeline's stand-in kit (project files `asset-list-stand-ins/kenshi/`), found by bare name from the mod's
folder. Every hull has the water surface at height 0 and its bow toward +Z; harbour pieces have the water at 0 too.

- Hulls: `aow_boat_{raft,sampan,fishing,fireship,barge,mengchong,transport,junk_trade,cargo,junk_sea,louchuan}.mesh` and each `_wreck.mesh`.
- Harbour: `aow_harbour_{pier,dock,wall}.mesh` and each `_ruin.mesh` (not placed by code yet; for docks built as buildings).
- Materials: `aow_standins.material` with the shared palette `aow_standin_palette.dds` (+ normal and metal maps).

Swap a stand-in by dropping a mesh of the same name here, or point `config/hulls.json` at another mesh.
