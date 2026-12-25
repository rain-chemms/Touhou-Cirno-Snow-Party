# freezeBeam glTF

Solid white orb + thicker solid-white capsule + cel-style transparent aura and outline shells.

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

## Bodies

- `BeamOrb`: smooth solid sphere, single material `freezeBeam_White`.
- `BeamCapsule`: thicker solid-white capsule, single material `freezeBeam_White`.
- Capsule radius 0.18 m; cylinder length 1.4 m.
- Orb and capsule now share the same white material and match in color/style.

## Capsule length scaling

- Blender: scale `BeamCapsule` local Y.
- glTF / Godot: scale `BeamCapsule` local Z.
- `BeamCapsule_Aura` and `BeamCapsule_Outline` are children of `BeamCapsule` and inherit its length scale. The orb stays fixed.
- Keep outline materials single-sided / culled back; they are inverted hulls.

## Shell materials

- `freezeBeam_Aura`: alpha blend, alpha 0.20, pale ice-cyan transparent film.
- `freezeBeam_Outline`: dark navy cel outline, single-sided inverted hull.
- Hide `*_Aura` for outline only; hide `*_Outline` for transparent film only.

## Files

- `freezeBeam.gltf` + `freezeBeam.bin`
- `freezeBeam_complete.gltf` (binary buffer embedded)

No textures. Asset uses 3 materials: `freezeBeam_White`, `freezeBeam_Aura`, `freezeBeam_Outline`.
