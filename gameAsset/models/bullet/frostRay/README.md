# freezeBeam glTF

Updated package: thicker solid-color capsule + cel-style transparent aura shell + inverted-hull outline shell.

## Nodes

```text
freezeBeam
├─ BeamOrb
│  ├─ BeamOrb_Aura        transparent 3D aura shell
│  └─ BeamOrb_Outline     cel / inverted-hull outline shell
└─ BeamCapsule
   ├─ BeamCapsule_Aura    transparent 3D aura shell
   └─ BeamCapsule_Outline cel / inverted-hull outline shell
```

## Capsule

- Capsule body radius: **0.18 m** (solid-color, single material `freezeBeam_White`; no longitudinal stripes).
- Base cylinder length: **1.4 m**.
- Blender: scale `BeamCapsule` local Y.
- glTF / Godot: scale `BeamCapsule` local Z.
- `BeamCapsule_Aura` and `BeamCapsule_Outline` are children of `BeamCapsule`, so they inherit the length scale automatically. The orb stays fixed.
- Keep the outline materials single-sided / culled back; they are inverted hulls and must not be double-sided.

## Shell materials

- `freezeBeam_Aura`: alpha blend, alpha 0.20, pale ice-cyan transparent film.
- `freezeBeam_Outline`: dark navy cel outline, single-sided inverted hull.
- Hide the `*_Aura` nodes if you want outline only; hide `*_Outline` if you want the transparent film only.
- Capsule front caps stay inside the orb for roughly 1-4x; at larger factors the outer aura cap may poke past the orb.

## Files

- `freezeBeam.gltf` + `freezeBeam.bin`
- `freezeBeam_complete.gltf` (binary buffer embedded)

No textures. Capsule body has 1 solid material; orb uses 7 materials; shells use 2 transparent/outline materials (9 unique `freezeBeam_*` materials total).
