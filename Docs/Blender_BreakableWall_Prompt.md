# Prompt Blender: Breakable Wall (tường phá được)

Dán nguyên phần dưới vào trợ lý AI trong Blender (hoặc làm theo tay).
Kích thước, trục và tên object khớp với prefab `Assets/Prefabs/Props/BreakableWall.prefab`.

---

Create a low-poly, stylized **damaged interior plaster wall** for a horror house-renovation game (Unity, URP, flat-shaded low-poly look similar to the existing props: simple faceted shapes, solid colors, no texture maps).

**Scale and orientation (very important)**
- Units: metric, 1 unit = 1 m. Final wall size: **2.0 m wide (X) × 2.5 m tall (Z) × 0.15 m thick (Y)**.
- Origin at the **bottom center** of the wall (x = 0, y = 0, z = 0); the wall stands on the ground plane.
- The front face (the side the player hits) faces **-Y** in Blender (Blender's front view). Rotation is matched in Unity on import, so just keep this orientation.
- Apply all transforms (Ctrl+A → All Transforms) before export.

**Look of the intact-but-cracked wall (object `Wall_Cracked`)**
- Thin plaster/drywall slab with a few broken edges, NOT a perfect box: slightly uneven top edge, 1–2 small chunks already missing at the edges/corners.
- One clear **impact point** at about (x = 0.25, z = 1.45) with a natural crack network spreading out from it:
  - 4–6 main cracks that zig-zag (not straight lines), thinning towards the tips, the longest about 0.6–0.9 m;
  - smaller branch cracks that split off at 20–50° angles;
  - around the impact point, a shallow crater (2–4 cm deep) with a few loose flakes, and some exposed inner material.
- Cracks must be **real geometry** (cut into the surface with knife/boolean, 5–15 mm wide, 1–3 cm deep), so they cast shading under a flashlight. Make cracks go through on both faces near the impact point.
- A slightly darker, dusty band at the bottom (moisture stain) and 2–3 small hairline cracks elsewhere so it does not look like a single sticker.
- Keep it low-poly: **under 3,000 triangles**, flat shading (no smooth/auto-smooth), no subdivision.

**Materials (keep exactly these names, solid base colors only)**
- `Plaster` – warm off-white `#B8AE9C`, roughness 0.9
- `PlasterInner` – the exposed core inside cracks and crater, darker gray-brown `#5E554A`
- `CrackDark` – almost black `#141110` for the deepest part of the cracks
- `Brick` (optional) – muted red `#7A3B2E` if you show a few bricks/lath strips behind the crater
Unity will tint `Plaster` per room, so do not bake lighting or color into the plaster.

**Destruction pieces (collection `Wall_Chunks`)**
- Duplicate the wall, then use **Cell Fracture** (Object > Quick Effects or the Cell Fracture add-on) with about **18–25 pieces**, more pieces (smaller) near the impact point, larger pieces away from it.
- Source: own particles or a few hand-placed points clustered around the impact point.
- Inner faces of the chunks use `PlasterInner`; outer faces keep `Plaster`.
- Name the pieces `Chunk_00`, `Chunk_01`, … Each chunk's origin set to its own center of mass (Set Origin > Origin to Center of Mass (Volume)).
- Chunks must line up exactly with `Wall_Cracked` when both are visible (same location, no gaps).

**Optional damage stages** (for showing damage before the wall breaks)
- `Wall_Damage0` = light cracks only, `Wall_Damage1` = the full crack network above, `Wall_Damage2` = crater plus a few chunks already fallen out. Same size, origin and materials as `Wall_Cracked`.

**Export**
- One FBX file: `BreakableWall.fbx`, containing `Wall_Cracked` (+ damage stages if made) and the `Wall_Chunks` collection.
- FBX settings: Apply Scalings = FBX All, Forward = -Z, Up = Y, Apply Transform ON, Mesh: Apply Modifiers ON, no animation, no cameras or lights.
- Put the file in `Assets/Models/Props/` of the Unity project.
