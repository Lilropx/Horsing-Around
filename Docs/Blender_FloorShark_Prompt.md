# Prompt Blender: Land Shark (cá mập bơi dưới sàn)

Dán phần tiếng Anh vào trợ lý AI trong Blender. Kích thước, trục, tên xương / animation khớp với
`FloorShark.cs` và prefab `Assets/Prefabs/Monsters/FloorShark.prefab`.
Xuất xong thả file vào `Assets/Monster/FloorShark_Animated.fbx` rồi báo tôi để nối Animator.

---

## 1. Model

Create a **stylized low-poly "land shark"** monster for a first-person horror house-renovation game (Unity, URP, flat-shaded, solid colors, no texture maps — same style as low-poly chunky props). It swims *through the wooden floor* of a haunted house as if the floor were water.

**Scale, pivot, orientation**
- Units: metric, 1 unit = 1 m. Total length nose-to-tail ≈ **3.4 m**, body max height ≈ 0.9 m (without fin), max width ≈ 0.9 m.
- The **dorsal fin** is tall and sharp: its tip ≈ **1.45 m** above the belly line, so it can cut through the floor while the body stays hidden.
- Pivot / origin at the **bottom of the belly, under the center of mass** (x = 0, y = 0, z = 0). In Blender the shark faces **-Y** (Blender front view); Unity will rotate to +Z on import.
- Apply all transforms before export.

**Shape & details**
- Wedge-like head with a heavy, slightly **open jaw**; two rows of big uneven triangular teeth (upper and lower), gums dark red.
- Small, **dead black glossy eyes**, set far back on the sides of the head; 3–4 gill slits on each side.
- Muscular torpedo body tapering into a narrow tail stock and a **forked tail** (upper lobe bigger than lower).
- Pectoral fins angled down, small pelvic and anal fins, a ragged dorsal fin with a few notches / scars.
- It has been swimming through houses: **broken floorboards, splinters and bent nails stuck in its back and fin**, a few scrapes on the skin, dust/plaster crumbs in the folds (all as simple low-poly geometry).
- Under 6,000 triangles, flat shading, no subdivision.

**Materials (keep these names, solid colors)**
- `SharkSkin` – dark slate grey-blue `#4C5760`
- `SharkBelly` – dirty off-white `#C2BBA8`
- `SharkMouth` – dark red `#611017`
- `SharkTeeth` – bone white `#F0E8D2`
- `SharkEye` – glossy black `#0D0D0D`
- `Wood` – `#8C5C33` (stuck floorboards), `Metal` – `#6E7378` (nails)

## 2. Rig

- Simple chain skeleton along the spine: `Root` (at origin) → `Spine_01` … `Spine_05` → `Tail_01`, `Tail_02` (tail fin), plus `Head` → `Jaw` (hinge for opening the mouth), `Fin_Dorsal`, `Fin_L`, `Fin_R`.
- Weight-paint smoothly so the body can bend side to side like a swimming fish.
- **Do not move the Root bone in any animation** (no root motion): the game moves the shark and changes its depth itself.

## 3. Animations (names must match exactly, 30 fps)

| Name | Length | Loop | Description |
|---|---|---|---|
| `Swim` | 1.6 s | yes | Slow side-to-side S-curve swim, tail sweeping, jaw almost closed. Used while hidden / tracking under the floor. |
| `SwimFast` | 0.8 s | yes | Aggressive fast swim, bigger tail sweeps, jaw half open, head jerking. Used when chasing half out of the floor. |
| `Breach` | 0.7 s | no | Bursts upward: body arches up, head lifts, jaw snaps open, fins flare. Played when it surfaces to chase. |
| `Bite` | 0.6 s | no | Lunges forward and up, jaw opens wide then slams shut at ~0.35 s (the hit frame), head shakes left-right after the bite. |
| `Dive` | 0.8 s | no | Nose dips down, tail flicks up, body slides down and back into the floor. |
| `Idle` | 2.0 s | yes | Hovering in place, slow tail sway, gills pulse. |

## 4. Export

- One FBX: `FloorShark_Animated.fbx` with the mesh, armature and all 6 actions (NLA / "All Actions").
- FBX settings: Apply Scalings = FBX All, Forward = -Z, Up = Y, Apply Transform ON, Add Leaf Bones OFF, Bake Animation ON, no cameras / lights.
