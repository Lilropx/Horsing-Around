# NPC hướng dẫn (Supervisor) – thêm animation

Model: `Assets/NewCharacter36 applyvVerCutcolorONE.blend` (armature `Body.001`, xương gốc `hips`, mặt nhìn +Z / phía trước).
Prefab: `Assets/Resources/Characters/GuideNPC.prefab` (dựng bằng **Tools > Horsing Around > Build Guide NPC**).
Chưa có animation thì game tự tạo dáng bằng code (hạ tay, thở, giơ tay phải chỉ). Có clip thì clip thay thế.

## Cần 2 animation

| Tên action / clip | Lặp | Độ dài | Ghi chú |
|---|---|---|---|
| `Idle` | Có (khung đầu = khung cuối) | 3–5 giây | Đứng yên tại chỗ |
| `Point` | Không | 2–2.5 giây | Giơ tay phải chỉ rồi hạ về dáng idle |

Yêu cầu kỹ thuật chung:
- Dùng **đúng armature `Body.001` của model này** (giữ nguyên tên xương), không đổi tỉ lệ.
- **Tại chỗ** (không di chuyển `hips` theo phương ngang, không root motion), mặt luôn nhìn về phía trước (+Y trong Blender = trước của model).
- 30 fps. Khung đầu và khung cuối của `Point` nên gần giống `Idle` để chuyển mượt.
- Đầu sẽ được game xoay thêm để nhìn người chơi -> không cần quay đầu nhiều trong clip.

## Prompt cho công cụ tạo animation bằng AI (text-to-motion)

**Idle**
```
Idle animation, in place, looping seamlessly (first frame equals last frame), 4 seconds at 30 fps.
A friendly, slightly tired office supervisor in a cardigan and skirt standing upright, facing forward.
Relaxed posture: arms hanging naturally at the sides with a slight bend at the elbows, hands relaxed.
Subtle breathing in the chest and shoulders, a small weight shift from one leg to the other around the middle,
an occasional tiny head tilt. No walking, no turning, no root motion. Keep both feet planted.
```

**Point**
```
Pointing gesture animation, in place, not looping, 2.4 seconds at 30 fps.
Start from a relaxed standing idle pose facing forward (arms at the sides).
0.0–0.5 s: raise the RIGHT arm and point with the index finger toward the front-right at about chest-to-head height,
the torso turns slightly (about 15 degrees) toward the pointed direction, left hand stays relaxed.
0.5–1.6 s: hold the point with a small emphatic "over there" bob of the hand, friendly confident expression.
1.6–2.4 s: lower the arm smoothly and return exactly to the relaxed idle pose.
Feet stay planted, no root motion, no walking.
```

(Muốn bản thân thiện / hài hơn: thêm "slightly exaggerated cartoon style" vào cuối mỗi prompt.)

## Đưa animation vào game

**Cách 1 (khuyên dùng) – làm trong chính file .blend**
1. Mở `NewCharacter36 applyvVerCutcolorONE.blend` bằng Blender, chọn armature `Body.001`.
2. Tạo 2 action tên `Idle` và `Point` (Action Editor), bật Fake User (biểu tượng khiên) cho cả hai, lưu file.
3. Quay lại Unity (tự import lại) -> **Tools > Horsing Around > Build Guide NPC**. Thông báo sẽ ghi `clips: idle=Idle point=Point`.

**Cách 2 – file FBX riêng**
1. Xuất từ Blender FBX chỉ gồm armature + action (Bake Animation, không kèm mesh cũng được), giữ tên xương.
2. Đặt vào `Assets/Resources/Guide/` với tên chứa `idle` và `point` (vd `Guide_Idle.fbx`, `Guide_Point.fbx`).
3. Trong Inspector của FBX: Rig = Generic, Animation: tick Loop Time cho Idle.
4. Bấm Play là game tự dùng (không cần dựng lại prefab).

Âm thanh khi nói chuyện với NPC: thả file vào `Assets/Resources/Audio/NPC/Talk`.
