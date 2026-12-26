# christmasCandle glTF

Standalone Christmas tabletop candlestick matching the `christmasTree` / `christmasDecorations` style.

## Nodes

```text
christmasCandle
├─ christmasCandle_Body
├─ christmasCandle_Flame
└─ christmasCandle_Outline
```

- Root origin: ground center.
- `christmasCandle_Flame` is a separate emissive mesh at the candle top (`0, 0, 0.54`); show/hide or animate it independently.
- `christmasCandle_Outline` is an inverted-hull outline for the body only; the flame has no outline.
- Approx. 0.469 × 0.451 × 0.675 m; 11 materials; no textures, no transparency, no animations.

## Files

- `christmasCandle.gltf` + `christmasCandle.bin`
- `christmasCandle_complete.gltf` (binary embedded)

Preview images, the Blender file and usage notes are in `../christmasCandle/`.
