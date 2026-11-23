# Prince Porky's tooth icon

`python3 -B porky_tooth_icon.py` → `out/PorkyTooth.png` (120×120, same frame and pose as
`../GoldTeeth/out/icon/GoldTooth.png`). Preview only, not in an atlas or item yet (2026-11-21).

- Same molar SDF, 45° NE / 30° tilt, toon bands, top-left light, sparkles (imported from
  `gold_tooth_icon.py`) as the approved gold tooth.
- Smaller: `--scale 0.66` of the gold tooth's size (Porky is smaller than most combatants).
- "Perfect": pearly white enamel (Porky's teeth are white), identical cusps, mirror-symmetric
  roots, almost no brush noise; lavender shade, mint sheen, pink-pearl bounce on the shadow rim.
- Royal: gold coronet collar round the neck (8 points with ball tips) and a scalloped gold
  bezel with a sky-blue cabochon, copied from the brooch on his hat (Headgear.png).
- Outline: enamel in Porky's dark-green line art (58,124,18)→(30,82,6); gold parts in the gold
  tooth's umber.
- Shine toned down on request (2026-11-21): satin enamel (smaller, softer highlight shapes,
  no white core, weaker mint sheen and lit rim), only two small sparkles (crown + gem).
  The shinier first version is kept as `out/PorkyTooth_v1.png`.
