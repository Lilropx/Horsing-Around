---
name: image-to-3d
description: Convert one concept image into a cute low-poly game model (R.E.P.O-style toy look) with the Meshy API, import it into Blender, clean it up and export FBX for Unity. Use when the user wants to turn an image/concept art into a 3D model.
---

# Image → low-poly 3D (Meshy → Blender → Unity)

Adapted from github.com/kevinbadi/blender-skills (image-to-3d) for the Horsing Around project:
defaults are low-poly, no PBR, and output goes into the Unity project.

## Prerequisites
- `MESHY_API_KEY` environment variable set by the user (never ask them to paste the key in chat; never write it to files).
- Blender running with the connected Blender MCP (use its `execute_blender_code` tool).
- A local image (.png/.jpg). Best: a clean front or 3/4 view on a white background, made with the concept prompts in `GDD/MonsterArtPrompts.md`.

## Flow

### 1. Prepare
Work dir: `<scratchpad>/meshy/<name>/`. Encode the image (Git Bash on Windows):
```bash
B64=$(base64 -w0 "<image_path>")
printf '{"image_url":"data:image/png;base64,%s","ai_model":"latest","model_type":"lowpoly","topology":"triangle","target_polycount":2000,"should_remesh":true,"should_texture":true,"enable_pbr":false,"remove_lighting":true,"symmetry_mode":"auto","target_formats":["glb"]}' "$B64" > request.json
```
For humanoids add `"pose_mode":"a-pose"` (easier rigging in Mixamo).

### 2. Create the task
```bash
curl -s https://api.meshy.ai/openapi/v1/image-to-3d -X POST \
  -H "Authorization: Bearer ${MESHY_API_KEY}" -H 'Content-Type: application/json' -d @request.json
```
→ `{"result":"<task_id>"}`. Tell the user this spends Meshy credits before running it the first time in a session.

### 3. Poll (run in background / every ~15 s, not in a tight loop)
```bash
curl -s https://api.meshy.ai/openapi/v1/image-to-3d/<task_id> -H "Authorization: Bearer ${MESHY_API_KEY}"
```
`status`: PENDING / IN_PROGRESS (`progress` %) / SUCCEEDED (`model_urls.glb`) / FAILED (`task_error.message`).

### 4. Download
```bash
curl -L -o "<work_dir>/<name>.glb" "<model_urls.glb>"
```

### 5. Import + R.E.P.O-style cleanup in Blender (`execute_blender_code`)
Do NOT clear the user's scene without asking; import into a new collection named `<name>`.
```python
import bpy
col = bpy.data.collections.new("<name>"); bpy.context.scene.collection.children.link(col)
before = set(bpy.data.objects)
bpy.ops.import_scene.gltf(filepath=r"<work_dir>/<name>.glb")
new = [o for o in bpy.data.objects if o not in before]
for o in new:
    for c in o.users_collection: c.objects.unlink(o)
    col.objects.link(o)
    if o.type == 'MESH':
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        if tris > 2500:  # keep it chunky
            m = o.modifiers.new("Decimate", 'DECIMATE'); m.ratio = 2500 / tris
        for p in o.data.polygons: p.use_smooth = False   # visible facets, flat shading
        for mat in o.data.materials:
            if not mat or not mat.use_nodes: continue
            for n in mat.node_tree.nodes:
                if n.type == 'BSDF_PRINCIPLED':
                    n.inputs['Roughness'].default_value = 1.0
                    n.inputs['Metallic'].default_value = 0.0
                if n.type == 'TEX_IMAGE' and n.image and max(n.image.size) > 512:
                    n.image.scale(512, 512)  # low-res toy texture
                    n.interpolation = 'Closest'
```
Then: apply the Decimate modifier, set origin to the bottom center (pivot at ground), scale to the real size from the table in `GDD/MonsterArtPrompts.md` §0.4, face +Z in Unity (−Y forward in Blender), render a viewport screenshot and show it to the user.

### 6. Export for Unity (after the user approves the look)
FBX to `Assets/Art/Monsters/<Name>/<Name>.fbx`: selected objects only, Apply Transform, forward −Z / up Y, Path Mode Copy + Embed Textures (or save the 512 PNG next to it).

## Errors
402 no credits · 429 rate limit (wait, retry) · FAILED → report `task_error.message` · Blender MCP not connected → ask the user to connect it.

## Tips for the R.E.P.O look
- The concept image matters more than the settings: chunky toy shapes, bead eyes, flat colors.
- If the result is too detailed: lower `target_polycount` (800–1500) or decimate harder.
- If Meshy invents scary details (teeth, wrinkles), regenerate the concept image with the negative prompt from §0.2b.
