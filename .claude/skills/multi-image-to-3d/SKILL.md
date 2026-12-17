---
name: multi-image-to-3d
description: Convert 2-4 views of the same concept (front/side/back turnaround) into a cute low-poly game model with Meshy Multi-Image-to-3D, import into Blender, clean up R.E.P.O-style and export FBX for Unity. Use when the user has a turnaround sheet or several angles of one creature.
---

# Multi-image → low-poly 3D (Meshy → Blender → Unity)

Adapted from github.com/kevinbadi/blender-skills (multi-image-to-3d) for Horsing Around. More accurate than
single image when the concept is a turnaround sheet (front / side / back).

## Prerequisites
Same as the `image-to-3d` skill: `MESHY_API_KEY` env var (set by the user, never pasted in chat or saved),
Blender MCP connected, 1–4 images of the SAME character, plain white background, same lighting.
If the user gives one turnaround sheet, crop it into separate views first (Blender/PIL not needed: ask the user,
or use ImageMagick `magick sheet.png -crop 3x1@ +repage view_%d.png` if available).

## Flow

### 1. Build the request (Git Bash)
```bash
URLS=""
for f in "<img1>" "<img2>" "<img3>"; do
  URLS="$URLS\"data:image/png;base64,$(base64 -w0 "$f")\","
done
printf '{"image_urls":[%s],"ai_model":"latest","topology":"triangle","target_polycount":2000,"should_remesh":true,"should_texture":true,"enable_pbr":false,"remove_lighting":true,"symmetry_mode":"auto","target_formats":["glb"]}' "${URLS%,}" > request.json
```
Humanoids: add `"pose_mode":"a-pose"`.

### 2. Create task / 3. Poll / 4. Download
```bash
curl -s https://api.meshy.ai/openapi/v1/multi-image-to-3d -X POST \
  -H "Authorization: Bearer ${MESHY_API_KEY}" -H 'Content-Type: application/json' -d @request.json
curl -s https://api.meshy.ai/openapi/v1/multi-image-to-3d/<task_id> -H "Authorization: Bearer ${MESHY_API_KEY}"
curl -L -o "<work_dir>/<name>.glb" "<model_urls.glb>"
```
Tell the user it spends Meshy credits before the first run. Poll about every 15 s (background), states as in `image-to-3d`.

### 5. Import, cleanup, export
Follow steps 5 and 6 of the `image-to-3d` skill exactly (own collection, decimate to ≤2,500 tris, flat shading,
roughness 1 / metallic 0, textures down to 512 px Closest, pivot at ground, real size from
`GDD/MonsterArtPrompts.md` §0.4, screenshot for the user, then FBX to `Assets/Art/Monsters/<Name>/`).

## Errors
400 bad image count/format · 402 no credits · 429 rate limit · FAILED → `task_error.message`.
