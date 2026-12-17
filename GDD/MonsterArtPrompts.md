# Horsing Around — Prompt tạo model & animation quái vật (bản chi tiết)

Tài liệu này dùng để tự tạo model + animation (AI hoặc làm tay) cho 9 quái, khớp với code hiện có.
**Prompt viết bằng tiếng Anh** (các công cụ AI hiểu tốt hơn), giải thích bằng tiếng Việt.

---

## 0. Cách dùng & thông số chung

### 0.1 Quy trình gợi ý
| Bước | Công cụ gợi ý | Ghi chú |
|---|---|---|
| Model | Meshy, Tripo, Rodin (text/image → 3D) | Dán **Style block** + **Model prompt**. Nên tạo ảnh concept trước (Midjourney / GPT image) rồi image→3D cho đúng dáng |
| Dọn model | Blender | Giảm tris, sửa pivot, đặt tên theo bảng "Tên bắt buộc" |
| Rig | Mixamo (người), Blender Rigify / AccuRIG, hoặc rig tay (sinh vật) | Người = Humanoid, sinh vật = Generic |
| Animation | Mixamo (clip cơ bản người), **Cascadeur** (vật lý, tự cân trọng tâm), Blender, hoặc text-to-motion (Meshy Animate, DeepMotion SayMotion) | Dán **Motion prompt** của từng clip. Clip AI ra thường "trôi", cần chỉnh theo bảng thời gian (keyframes) bên dưới |
| Xuất | FBX 7.4, Y-up, scale 1 = 1 m, Apply Transform | Mỗi clip 1 take, tên đúng như bảng |

### 0.2 Hướng phong cách: "dễ thương trước, rợn sau" (học từ R.E.P.O)
Bản trước mô tả quá nhiều chi tiết kinh dị (da sáp, mắt đen kín, ngón dài…) nên AI ra model "kinh dị thật". Quái R.E.P.O (con vịt Apex Predator, các quái thú nhồi bông) đáng sợ theo kiểu khác:

1. **Trông như đồ chơi rẻ tiền / thú nhồi bông cũ**: hình khối to, tròn, đơn giản như ghép từ khối hộp/viên nang. Mặt chỉ là **2 chấm mắt đen + mõm/mỏ đơn giản**, không có nếp nhăn, gân, răng, da thịt.
2. **Lowpoly thật sự**: 800–2.500 tris, **thấy rõ cạnh đa giác** (flat/hard shading), tay chân là **các khúc rời** nối nhau (như hình mẫu chó của bạn: chân là ống + bàn chân hộp).
3. **Tỷ lệ "chibi"**: đầu to (≈ 35–45% chiều cao), thân bầu, chân ngắn mập, mắt to và đặt **xa nhau, hơi lệch** → vừa ngố vừa hơi "sai sai".
4. **Texture bẩn, cũ, độ phân giải thấp**: màu phẳng + noise bẩn, vết ố, bạc màu, như đồ chơi để lâu trong kho (256–512 px, lọc Point hoặc Bilinear). Không vẽ chi tiết lông, không PBR bóng loáng.
5. **Cái rợn đến từ hành vi và "dạng thứ 2"**, không phải từ ngoại hình thường. Mỗi quái có 1 bộ phận **giấu sẵn** (hàm to, răng, mắt thật) chỉ lộ ra khi tức giận, như vịt R.E.P.O há đầu. Model mặc định phải **dễ thương 100%**.
6. **Một chi tiết "lạc quẻ" nhỏ** là đủ: một mắt to hơn, đường khâu lệch, cười hơi quá rộng.

> Mẹo: AI 3D (Meshy/Tripo) bám theo **ảnh concept** tốt hơn chữ. Hãy tạo ảnh concept trước bằng prompt 2D bên dưới mỗi quái (dạng "turnaround, white background"), chọn ảnh ưng ý rồi mới image→3D. Trong Meshy chọn **Art style: Cartoon / Low-poly**, **Target polycount: Low**, tắt PBR.

### 0.2a Style block (dán đầu mọi prompt model)
```
Cute low-poly creature for a co-op comedy-horror indie game, in the style of cheap old toys and dusty stuffed animals:
very simple chunky shapes built from rounded boxes and capsules, big head (about 40% of total height), round body,
short stubby limbs made of separate segments, small simple face: two black bead eyes set wide apart and a simple snout or beak,
innocent and goofy expression, slightly off-model and a bit lopsided, visible polygon edges, flat shading,
800 to 2,500 triangles, low-resolution hand-painted texture (512x512) with flat muted colors, dirt smudges, faded patches,
stains and worn edges like a toy left in an attic for years, no fur strands, no realistic skin, no wrinkles, no veins,
no visible teeth, no blood, not scary, matte, game-ready, single UV set, real-world scale in meters,
pivot at ground center, facing +Z, neutral rest pose.
```

### 0.2b Negative prompt (ô "Negative" trong Meshy/Tripo/ảnh concept)
```
realistic, photoreal, high poly, detailed fur, detailed skin, wrinkles, veins, gore, blood, sharp teeth, creepy smile,
horror face, glowing eyes, subsurface skin, muscular anatomy, glossy PBR, intricate details, noisy topology
```

### 0.2c "Dạng giận" (tuỳ chọn nhưng nên có)
Làm **thêm 1 mesh riêng, ẩn mặc định**, tên `Model/AngryForm` (ví dụ hàm há to đầy răng gỗ, mắt thật trong miệng). Mình sẽ cho script bật nó khi quái chuyển sang săn/tấn công, kèm 1 clip `Transform` (0,4–0,6 s, có rung lắc, phồng to 10–20%). Như vậy lúc bình thường vẫn cute, lúc tấn công mới rợn.

### 0.3 Quy tắc để chuyển động "thật" (áp dụng mọi clip)
1. **Có trọng lượng**: mỗi bước chân phải có pha *chạm đất → nhún xuống (down) → đẩy lên (up)*. Hông/thân hạ thấp nhất ngay sau khi chân chạm đất.
2. **Chuẩn bị & quán tính**: mọi đòn/nhảy có *anticipation* (lùi/gồng 0,1–0,3 s) trước, và *follow-through* (vung quá rồi kéo về) sau.
3. **Chuyển động thứ cấp trễ 2–4 frame**: đuôi, râu, tay áo, vải, tai luôn chậm hơn thân.
4. **Không đối xứng hoàn hảo**: hai bên lệch nhau vài frame / vài độ; idle có thở + dịch trọng tâm nhẹ, không đứng cứng.
5. **Không trượt chân**: clip di chuyển làm **in-place** (game đẩy bằng NavMesh) nhưng **độ dài sải chân phải khớp tốc độ** trong bảng (công thức: *quãng đường 1 chu kỳ = tốc độ × thời gian chu kỳ*). Mình sẽ chỉnh tốc độ phát clip trong Animator.
6. **30 fps**, loop: frame cuối = frame đầu (khi xuất, bỏ frame cuối để không giật).
7. **Đầu ổn định**: con vật & người khi đi đầu lắc rất ít so với thân (mắt "khoá" mục tiêu).
8. **Event**: các frame có ghi `EVENT:` cần đặt Animation Event cùng tên (hoặc ghi lại số frame cho mình).
9. **Chuyển động "đồ chơi" khi bình thường**: nhún nảy, squash & stretch nhẹ (5–10%), lạch bạch, đầu lắc lư như bobblehead. Đây là chỗ tạo vẻ dễ thương.
10. **Khi giận thì đổi hẳn nhịp**: nhanh, giật cục, ít nảy, thân hạ thấp. **Sự tương phản** giữa 2 kiểu chuyển động chính là chỗ gây sợ (con vịt R.E.P.O lạch bạch dễ thương, rồi lao đi cực nhanh khi bị chọc).

### 0.4 Kích thước thật trong game
Người chơi cao **≈ 1,0 m**. Quái cao/to hơn người chơi nhiều là cố ý.

| Quái | Kích thước | Tốc độ (m/s) |
|---|---|---|
| Baker Cat | cao ~1,9 m (tính cả mũ), dài ~2,4 m | đi 2,2 · chạy 5,0 |
| Shade | cao ~2,1 m | săn 5,5 · hiện hình 0,6 s |
| Giant Roach | dài ~1,7 m, cao ~0,65 m | bò 1,4 · chạy 6,2 · bay 10 (2,6 s) |
| Blind Worker | cao ~2,35 m | tuần 1,6 · điều tra 3,0 · lao 6,5 |
| Floor Shark | dài ~3,7 m (vây cao ~0,6 m) | lượn 2,2 · bám 3,8 · đuổi 6,0 |
| Dust Bunny | đường kính 0,2–0,35 m / cục | lăn 2,4 · chạy 4,5 |
| Lamp Moth | sải cánh 0,16 m / con, bầy ~1 m | trôi 1,8 · bay 5,0 |
| Nosy Neighbor | cao ~1,75 m, mắt ở 1,55 m | đứng yên ngoài cửa sổ |
| Sheet Lurker | nằm 1,0 × 0,9 × 0,85 m · đứng 1,4 m | bò 1,6 |

### 0.5 Texture: lấy ở đâu, làm thế nào
Kiểu R.E.P.O = **màu phẳng + 1 lớp bẩn chồng lên**, không cần texture chi tiết. Cách nhanh nhất:
1. Trong Blender/Substance tô **màu phẳng** cho từng vùng (thân, bụng, mõm, mắt) trên UV.
2. Chồng 1–2 lớp **grunge/dirt/stain** (chế độ Multiply hoặc Overlay, 20–40%) rồi bake ra 1 ảnh **512×512**.
3. Giảm độ bão hoà, thêm "bạc màu" ở chỗ nhô ra (mũi, đỉnh đầu, đầu gối).

Nguồn texture miễn phí, dùng thương mại được (CC0). Nhớ kiểm tra giấy phép trên từng trang:

| Cần | Nguồn | Từ khoá tìm |
|---|---|---|
| Lớp bẩn / ố / bạc màu | [ambientCG](https://ambientcg.com), [Poly Haven](https://polyhaven.com) | `grunge`, `dirt`, `stain`, `smudge`, `scratches` |
| Vải nỉ, vải bố, ga trải (thú nhồi bông, tấm phủ) | ambientCG, Poly Haven | `fabric`, `felt`, `canvas`, `linen` |
| Nhựa cũ (đồ chơi vịt, gián nhựa) | ambientCG | `plastic`, `painted plastic` |
| Gỗ, gỉ sét (cá mập sàn, xà beng) | ambientCG, Poly Haven | `wood floor`, `planks`, `rust`, `painted metal` |
| Texture nhỏ kiểu đồ hoạ cũ, hợp lowpoly | [OpenGameArt — CC0 textures](https://opengameart.org/content/cc0-textures) | `tiny texture`, `low poly`, `hand painted` |

Texture từ ambientCG/Poly Haven là ảnh chụp độ phân giải cao: **chỉ dùng làm lớp bẩn mờ chồng lên màu phẳng**, thu nhỏ xuống 512 px, đừng dán nguyên lên model (sẽ ra "thật" quá).

---

## A. 4 QUÁI MỚI

### A1. Bụi Bông (Dust Bunny) — Dễ — **CHỈ VFX (không cần model)**
Game dùng 3–5 cục bụi lăn theo bầy, mỗi cục có 2 mắt. Bạn chỉ cần làm texture:

**Texture 1 — lông bụi (flipbook 4×4 = 16 frame, 512×512, nền trong suốt, loop 12 fps)**
```
Sprite sheet, 4x4 grid, 16 frames, transparent background, front view of a single cute round dust bunny clump:
a soft grey fluffy ball like a pom-pom with two big black bead eyes and a tiny dot mouth, a few stray hairs and a crumb stuck on top,
simple cartoon shapes, flat colors, soft fuzzy edge with alpha falloff, the ball gently squashes and stretches like breathing,
seamless loop, flat lighting, no shadow, game VFX texture, cute, not scary.
```
**Texture 2 — "phụt bụi" khi bị lau tan (flipbook 4×4, 512×512, không loop, 24 fps)**
```
Sprite sheet 4x4, 16 frames, transparent background, a puff of grey dust exploding outward from the center:
frame 1 tight dense ball, frames 2-6 rapid expansion with lint strands flying, frames 7-16 slow dissipating haze fading to zero alpha,
soft volumetric look, flat lighting, game VFX.
```
**Chuyển động (đã làm bằng code, chỉ để bạn biết hoặc nếu muốn làm tay)**
| Trạng thái | Mô tả thực tế |
|---|---|
| Lăn | Mỗi cục nảy nhẹ 2–3 cm, nén dẹt khi chạm sàn (scale Y 0,85 / XZ 1,1) rồi bật lại; các cục lệch pha nhau như đàn chuột |
| Hoảng (bị soi đèn) | Co cụm lại 0,1 s (anticipation) rồi bung ra mỗi cục một hướng, lông dựng (texture to ra 20%) |
| Bôi bẩn | Cục chính đè xuống sàn, xoay tại chỗ 1 vòng để lại vệt |

**Âm thanh**: `Monsters/DustBunny/Squeak` (chít khẽ như chuột con, 3–5 biến thể), `Monsters/DustBunny/Poof` (phụt + sột soạt).

---

### A2. Bướm Đèn (Lamp Moth) — Trung bình — **CHỈ VFX + lớp phủ màn hình**

**Sprite bướm (flipbook 8 frame trong 1 hàng, 1024×128, nền trong suốt, loop 24 fps)**
```
Sprite strip, 8 frames in one row, transparent background, a single cute chubby cartoon moth seen from directly above:
round fluffy cream body like a little cotton ball, two big black bead eyes, short fluffy feather antennae,
simple rounded wings in pale cream with two soft brown spots, flat colors with a little dust texture,
frames show one full wingbeat cycle: wings fully up (edge-on, thin), sweeping down, fully spread flat, sweeping back up,
slight body bob, flat lighting, game VFX sprite.
```
**Lớp che màn hình khi bị bám (6 ảnh riêng, 1024×1024, nền trong suốt)**
```
Close-up of a chubby cartoon moth squished against a camera lens, fluffy round cream body, big black bead eyes looking in,
wings partially spread, soft blurry edges fading to transparent, flat colors with dust, funny and slightly annoying, not gross,
6 variations with different angles and sizes.
```
**Chuyển động thực tế (để mình chỉnh code theo)**
- Bay đêm của bướm thật: **không bay thẳng** — đường bay zig-zag giật cục, đổi hướng 3–6 lần/giây, lên xuống thất thường.
- Khi bị đèn hút: lượn **xoáy ốc** quanh nguồn sáng, bán kính thu nhỏ dần.
- Khi bám mặt: các con bò lổm ngổm, thỉnh thoảng một con vỗ cánh phành phạch.
- Khi bị phủi: bung toả + rơi phấn cánh lấp lánh.

**Âm thanh**: `Monsters/LampMoth/Flutter` (vo ve cánh dày, loop, nhiều lớp), `Monsters/LampMoth/Swarm` (vo ve dồn dập lúc lao tới).

---

### A3. Hàng Xóm Tò Mò (Nosy Neighbor) — Dễ — **CẦN MODEL**
Chỉ đứng ngoài cửa sổ, người chơi thấy **từ hông trở lên** qua khung kính (khung từ 0,66 m đến 1,94 m tính từ sàn). Phần chân có thể rất đơn giản.

**Model prompt**
```
[Style block] + A goofy nosy old neighbor shaped like a cheap bobblehead toy, 1.75 m tall:
a huge round head (half of the visible upper body) on a slightly too long thin neck, two big black bead eyes set wide apart,
one eye a bit bigger than the other, round blob nose, a small flat polite smile, two tufts of white hair and a tiny comb-over,
big round ears. Simple boxy body in a faded mustard knitted cardigan (flat color with a painted knit pattern and one wrong button),
short mitten-like hands with chunky fingers, plain dark trousers and shoes (very low detail, rarely seen).
Expression: curious and a bit too interested, like a cartoon grandpa peeking. Separate eye meshes.
```
**Ảnh concept 2D (tạo trước rồi image→3D)**
```
Character turnaround sheet, front, side and back views, white background, a cute low-poly bobblehead old neighbor toy,
huge round head, wide-set black bead eyes, small polite smile, mustard cardigan, mitten hands, flat colors with dirt smudges,
PS2-era game character, simple shapes.
```
**Dạng giận `Model/AngryForm`** (lúc `Knock_Loud`): miệng mở thành một khe **rộng hết mặt**, trong miệng tối đen có 1 hàng răng nhỏ vuông như răng giả. Đầu phồng to 15%.
**Rig**: Humanoid (Mixamo được) + thêm xương `Neck2` (cổ dài cần 2 xương cổ) và 2 xương ngón dài.
**Tên bắt buộc** (script `NosyNeighborVisual`): `Model/Head` (xương/khớp đầu), `Model/HandL`, `Model/HandR` (tay áp kính), `Model/Fog` (giữ particle hơi thở).
Gốc model đặt ở chân; **mặt hướng +Z** (game xoay mặt vào nhà).

**Animation** (Humanoid, in-place, 30 fps)
| Clip | Loop | Thời lượng | Keyframes / mô tả |
|---|---|---|---|
| `Peek_Rise` | — | 1,6 s (48f) | f0: đang khom thấp, đầu dưới bậu cửa sổ (đầu ở 0,6 m). f0–30: **rướn lên rất chậm**, cổ duỗi trước, thân theo sau (cổ dẫn trước thân 6 frame). f30–40: dừng, đầu nghiêng 15° sang phải. f40–48: hai tay đưa lên áp vào kính, ngón tay xoè ra lần lượt từ ngón út đến ngón trỏ |
| `Peek_Idle` | ✓ | 6 s (180f) | Tay áp kính, gần như bất động. Thở chậm (ngực phồng 4 s/nhịp). Đầu **nghiêng qua lại rất chậm** (±12°, 1 chu kỳ 6 s), có 1 cú giật đầu nhỏ 3° ở f110. Chớp mắt 1 lần (f140–146), mí khép chậm hơn mở |
| `Peek_Track` | ✓ | 4 s | Như Idle nhưng đầu xoay theo hướng ngang (−40° → +40°) — mình sẽ dùng IK nhìn theo người chơi, nên clip chỉ cần thân ổn định + cổ mềm |
| `Tap_Warn` | — | 1,4 s (42f) | Tay phải nhấc khỏi kính (f0–8), ngón trỏ cong lại. Gõ 3 lần: chạm kính ở f12, f20, f28 (`EVENT: Tap` mỗi lần), mỗi cú gõ đầu nhích nhẹ theo. f28–42: tay áp lại kính, đầu nghiêng 20° kiểu "này..." |
| `Knock_Loud` | — | 2,0 s (60f) | Anticipation: f0–8 hai nắm tay rút về ngang vai, thân ngả ra sau. Đập 4 lần xen kẽ trái–phải: f10, f20, f30, f40 (`EVENT: Knock`), mỗi cú thân đổ về trước, vai nhún, đầu giật. Miệng **há rộng dần** tới cú thứ 4 (há quá cỡ người, hàm dài ra). f40–60: dừng, thở dốc (vai lên xuống nhanh) |
| `Duck_Away` | — | 0,5 s (15f) | Không chuẩn bị, **thụp xuống nhanh** (ease-in mạnh), tay trượt khỏi kính để lại vệt; ra khỏi khung ở f10 |
| `Fog_Breath` | ✓ | 4 s | (layer thêm) chỉ ngực + miệng: thở ra chậm vào kính. `EVENT: Exhale` ở f30 (mình bật hạt sương) |

**Âm thanh**: `Tap` (gõ móng tay vào kính), `Knock` (đập kính rung khung), `Breath` (thở khò khè sát kính).

---

### A4. Kẻ Dưới Tấm Phủ (Sheet Lurker) — Khó — **CẦN MODEL**
Lúc nằm giả làm **ghế bành phủ vải bụi** giữa các đồ phủ vải thật → silhouette phải giống hệt đồ phủ vải.

**Model prompt**
```
[Style block] + A shy ghost-like creature hiding under a dusty white furniture sheet, like a kid playing ghost.
At rest it looks exactly like an armchair covered with an old sheet (1.0 m wide, 0.9 m tall, 0.85 m deep):
a few big simple low-poly cloth folds draping to the floor, slightly yellowed, one patch and a couple of small holes, dust on top.
Only clue: two tiny black bead eyes peeking through a small hole near the top.
Under the hem, two short chubby grey arms with round mitten hands (each ~0.7 m, can stretch), no legs.
Silly and cute, like a sheet ghost costume. Separate meshes: Sheet (double-sided, low poly) and Arms.
```
**Ảnh concept 2D**
```
Turnaround sheet, white background, a cute low-poly sheet ghost shaped like an armchair covered with a dusty white cloth,
two small black bead eyes peeking through a hole, chubby grey mitten hands poking out from under the hem,
flat colors, dirt stains, PS2-era game prop-creature, simple big folds.
```
**Dạng giận `Model/AngryForm`** (lúc `Grab_Lunge` / `Reveal_Rise`): vải tốc lên lộ ra **một cái miệng tròn to như cửa hang** ở giữa thân, viền răng là các mép vải rách; mắt hạt to gấp đôi.
**Rig (Generic)**: `Root` → `Spine1` → `Spine2` → `Spine3` → `HeadUnderCloth`; vải có `Hem_F`, `Hem_B`, `Hem_L`, `Hem_R` (4 xương mép vải, mỗi xương 2 đốt); mỗi tay `Shoulder` → `Arm1` → `Arm2` → `Arm3` → `Hand` → 4 ngón × 3 đốt.
**Tên bắt buộc** (script `SheetLurkerVisual`): `Model/Sheet`, `Model/HandL`, `Model/HandR`, `Model/Mist`; giữ object `PullZone`.

**Animation** (Generic, 30 fps)
| Clip | Loop | Thời lượng | Keyframes / mô tả |
|---|---|---|---|
| `Disguise_Breathe` | ✓ | 5 s | Gần như bất động. Vải phồng lên 2 cm rồi xẹp, **hít vào nhanh (1,5 s), thở ra chậm (3,5 s)**. Mép vải gần sàn khẽ lay như có gió lùa |
| `Disguise_Twitch` | — | 1,2 s | Một cục gồ chạy dọc sống lưng từ dưới lên đầu (xương Spine lần lượt nhô lên lệch nhau 3 frame), dừng ở đầu 0,3 s rồi lặng. Mép vải phía trước rung nhẹ như ngón tay cựa |
| `Grab_Lunge` | — | 0,5 s (15f) | f0–3: anticipation — cả khối **co lại** 5%. f3–8: vải **bung lên** về phía người chơi, hai tay phóng ra từ dưới mép (tay dẫn trước, vải theo sau 2 frame). f8: `EVENT: GrabHit` (tay khép lại quanh mục tiêu). f8–15: kéo mục tiêu về, vải trùm xuống |
| `Grab_Hold` | ✓ | 1,0 s | Tay siết, vải trùm phần trên mục tiêu, thân **giật giằng co** ngẫu nhiên (biên độ nhỏ, 3–4 cú/giây, không đều nhịp). Ngón tay co duỗi lệch nhau |
| `Grab_Pulled` | — | 0,6 s | Bị đồng đội giật: cả khối giật lùi 0,3 m, tay **tuột ra từng ngón**, vải lật lên để lộ khoảng tối bên dưới 0,2 s |
| `Reveal_Rise` | — | 1,2 s (36f) | f0–10: dựng lên từ 0,9 m → 1,4 m, cột sống uốn cong từng đốt. f10–20: vải tốc lên, bật `AngryForm` (miệng tròn to giữa thân), `EVENT: Transform` ở f10. f20–30: rung lắc toàn thân (rít, `EVENT: Hiss` ở f20). f30–36: hạ thấp chuẩn bị bò |
| `Crawl` | ✓ | 1,0 s / chu kỳ | Bò bằng **2 tay xen kẽ**: tay trái vươn (f0) → bám sàn (f8, `EVENT: Hand`) → kéo thân (f8–15); tay phải lặp lại lệch 15 frame. Thân bị kéo giật từng nhịp, vải **lê dưới sàn và trễ 3–4 frame**. Sải 1 chu kỳ ≈ **1,6 m** (khớp tốc độ 1,6 m/s) |
| `Settle` | — | 1,5 s | Hạ xuống, tay rút vào dưới mép vải, vải phủ lại và **ổn định dần như vải thật** (vài nhịp lắc nhỏ giảm dần) về đúng dáng "ghế phủ vải" |
| `Flinch` | — | 0,4 s | Bị đồ ném trúng: giật nảy co lại 10%, một tay thò ra rồi rút vào ngay |

**Âm thanh**: `Breath` (thở dưới vải, rất khẽ), `Grab` (vải bung + tiếng rít), `Reveal`, `Crawl` (vải lê sột soạt + móng cào sàn).

---

## B. 5 QUÁI HIỆN CÓ — model mới & animation thực tế hơn

### B1. Baker Cat (Dễ) — mèo khổng lồ làm bánh, canh gác & báo động
**Model prompt**
```
[Style block] + A big chubby stuffed-toy cat baker (1.9 m tall including hat, 2.4 m long), shaped like an old plush toy:
round loaf-shaped body, big round head, small triangle ears, four short stubby tube legs with flat round paws (separate segments),
cream fabric color with simple ginger stripe patches painted on, a white belly patch, two black bead eyes set wide apart,
a small pink triangle nose and a tiny "w" cat mouth, three painted whisker lines per side (no 3D whiskers),
a tall floppy white chef hat slightly crooked, a flour-dusted apron, a thick simple tail made of 3 to 4 segments.
Visible stitch seams, faded fabric and flour stains. Looks like a sweet bakery mascot plushie.
```
**Ảnh concept 2D**
```
Character turnaround sheet, white background, a cute low-poly plush toy cat baker, loaf-shaped body, stubby legs,
black bead eyes, tiny w mouth, crooked chef hat, flour-stained apron, cream fabric with ginger stripe patches,
visible stitches, flat colors with dirt, PS2-era game character, simple chunky shapes.
```
**Dạng giận `Model/AngryForm`** (lúc báo động / `Hiss_Arch`): đầu **tách đôi theo đường khâu** ở miệng, mở ra cái mồm đỏ to bằng nửa đầu, bên trong là bông gòn và vài cái kim khâu làm răng. Hai mắt hạt vẫn ngây thơ (sự tương phản này là thứ gây rợn). Lông bông xù ra ở các đường khâu.
**Rig (Generic, chuẩn tứ chi)**: cột sống ≥ 4 xương, cổ 2, đuôi 6–8, tai 2 bên, hàm, mí mắt; xương phụ `FurBack` (dựng lông).
**Animation** (in-place)
| Clip | Loop | Thời lượng | Mô tả thực tế |
|---|---|---|---|
| `Idle_Sit` | ✓ | 6 s | Ngồi, thở bụng (3 s/nhịp), đuôi quất chậm ở chóp, tai xoay độc lập về phía tiếng động, chớp mắt chậm ("cat blink") |
| `Walk` | ✓ | 1,0 s | **Dáng đi mèo thật (lateral sequence)**: chân sau trái → chân trước trái → chân sau phải → chân trước phải. Vai nhô lên xuống luân phiên, đầu gần như đứng yên, đuôi cong chữ S trễ nhịp. Sải chu kỳ **2,2 m** |
| `Sprint` | ✓ | 0,45 s | **Phi nước đại xoay (rotary gallop)**: cột sống **gập lại** khi 4 chân chụm dưới bụng rồi **duỗi hết** khi bay; có pha cả 4 chân rời đất. Tai cụp ra sau, đuôi duỗi thẳng làm đối trọng. Sải ~2,25 m |
| `Hiss_Arch` | — | 1,5 s | Lưng **cong vồng**, đứng nghiêng ngang (khoe thân to), lông dựng (`FurBack` scale 1,3), đuôi phồng dựng ngược, tai cụp, há miệng rít (`EVENT: Hiss` f10), một chân trước nhấc lên doạ |
| `Knead` | ✓ | 1,2 s | "Nhồi bột": 2 chân trước ấn luân phiên xuống đống bụi, mắt lim dim, đuôi đứng yên |
| `Groom` | — | 3 s | Liếm chân trước rồi vuốt qua mặt 2 lần |
| `Yawn_Stretch` | — | 2,5 s | Duỗi người kiểu "cúi chào" (chân trước duỗi, mông chổng), ngáp lộ răng nanh |
| `Startle_Jump` | — | 0,8 s | Bật thẳng lên 0,5 m, **4 chân cứng đờ**, lông dựng, đáp xuống quay ngang |
| `Pet_React` | — | 1,5 s | Dụi đầu vào tay người chơi, mắt nhắm, đuôi dựng thẳng run run ở chóp (mèo vui) |
| `Transform` | — | 0,5 s | Bình thường → giận: f0–4 đứng sững, đầu nghiêng 20° (như "hả?"), f4–8 **rung lắc mạnh**, f8 `EVENT: Transform` bật `AngryForm`, đầu tách đôi há ra, thân phồng 15%, f8–15 khựng lại trong tư thế doạ |

### B2. Shade (Trung bình) — bóng tối săn người
**Model prompt**
```
[Style block] + A tall shy shadow creature like a living blanket of darkness, 2.1 m tall:
a simple tall rounded body like a black hooded ghost or a kid in a black blanket, slightly droopy, no visible legs (wavy hem),
two long noodle arms with round mitten hands, a big round head-hood with two large round white eyes (simple discs, emission),
no mouth. Matte flat black with a slight purple tint, soft low-poly wavy edges (separate cutout fringe mesh for wisps).
Shy and clumsy looking, like a shadow puppet.
```
**Ảnh concept 2D**
```
Turnaround sheet, white background, a cute low-poly shadow ghost, tall droopy black hooded body, big round white disc eyes,
long noodle arms with mitten hands, wavy hem, flat black with purple tint, simple shapes, PS2-era game creature.
```
**Dạng giận `Model/AngryForm`** (lúc `Roar` / `Hunt_Run`): dưới đôi mắt **xé ra một cái miệng răng cưa trắng** rộng hết thân, mắt co lại thành 2 chấm nhỏ. Thân cao thêm 20%.
**Animation**
| Clip | Loop | Thời lượng | Mô tả thực tế |
|---|---|---|---|
| `Manifest` | — | 0,6 s | Trồi lên từ vũng bóng dưới sàn: **tay chạm ra trước**, rồi đầu, rồi vai (không đứng thẳng lên đều) — giống người trèo khỏi hố. Khớp với `appearTime = 0,6 s` |
| `Roar` | — | 2,5 s | f0–15 hít vào (vai nhô, đầu ngửa), f15 `EVENT: Roar` miệng xé dọc mở to, thân **rung lắc** và khói bung ra, f50–75 hạ người, nhìn thẳng con mồi |
| `Hunt_Run` | ✓ | 0,6 s | Chạy **chồm gần 4 chân** (tay chạm đất mỗi 2 bước), thân đổ về trước 40°, chuyển động **giật cục như frame bị thiếu** (giữ pose 2 frame rồi nhảy) để ghê hơn. Sải 3,3 m |
| `Stalk` | ✓ | 2 s | Đi rón rén, đầu ngoẹo, ngón tay quệt dọc tường |
| `Recoil_Light` | — | 0,8 s | Bị chiếu đèn: co rúm, tay che mặt, lùi 2 bước, khói ở mép tan mạnh |
| `Abduct_Closet` | — | 2,0 s | Thò hai tay dài vào khe tủ, `EVENT: Grab` f20, kéo giật ra sau (cả thân ngả theo quán tính) |
| `Fade_Out` | — | 1,0 s | Tan từ chân lên thành khói, mắt tắt sau cùng |

### B3. Giant Roach (Dễ) — gián khổng lồ phục kích trên trần
**Model prompt**
```
[Style block] + A giant cheap toy cockroach like a wind-up tin or rubber toy, 1.7 m long, 0.65 m tall:
a smooth rounded oval shell in brown with a slightly shiny painted-plastic look and chipped paint, a round head with two big
black bead eyes and a tiny smile, two long wobbly antennae made of 4 segments each with a round ball at the tip,
six short stick legs with simple round feet (each leg 3 segments), two shell halves that can open (separate meshes) over
simple translucent-looking flat wings. A little wind-up key sticking out of its back. Goofy and toy-like.
```
**Ảnh concept 2D**
```
Turnaround sheet, white background, a cute low-poly toy cockroach, rounded brown shell with chipped paint, big black bead eyes,
tiny smile, wobbly antennae with ball tips, six stick legs, wind-up key on its back, flat colors, PS2-era game creature.
```
**Dạng giận `Model/AngryForm`** (lúc `Leap_Drop` / `Run`): đầu **bổ dọc thành 2 càng hàm** to như kìm, mặt trong đỏ, chìa khoá lên dây quay tít.
**Rig (Generic)**: thân 3 phần, 6 chân × (coxa, femur, tibia, tarsus), râu 2 × 4 xương, hàm 2, palps 2, cánh 2 cặp.
**Animation**
| Clip | Loop | Thời lượng | Mô tả thực tế |
|---|---|---|---|
| `Crawl` | ✓ | 0,4 s | **Dáng đi tam giác xen kẽ (alternating tripod)** của gián thật: [trước-trái, giữa-phải, sau-trái] chạm đất cùng lúc với nhau, nhóm còn lại nhấc lên, rồi đổi. Thân **lướt gần như không nhấp nhô**, chỉ lắc ngang nhẹ. Râu quét chậm độc lập. Sải 0,56 m |
| `Run` | ✓ | 0,18 s | Vẫn tripod nhưng nhanh; thân **nâng cao hơn**, chân trước gần như chạy bằng 4 chân sau (gián thật khi chạy rất nhanh). Sải 1,1 m. Thỉnh thoảng giật đổi hướng (`Scurry_Turn`) |
| `Scurry_Turn` | — | 0,25 s | Xoay 90° tại chỗ bằng cách đạp chân một bên |
| `Ceiling_Idle` | ✓ | 4 s | Bám ngược trần, chân bám chặt, chỉ râu và palps cử động; thỉnh thoảng 1 chân đổi chỗ bám |
| `Antenna_Sniff` | ✓ | 2 s | Đứng yên, hai râu quét lệch pha hình số 8, palps nhai nhai |
| `Leap_Drop` | — | 0,7 s | Từ trần: f0–6 co chân (anticipation), f6 buông, lật 180° trên không, xoè 6 chân + cánh hé, f18 `EVENT: Land` chạm đất nhún sâu |
| `Wing_Flight` | ✓ | 0,1 s | Cánh cứng mở, cánh màng vỗ rất nhanh (mình làm mờ bằng shader), chân duỗi buông thõng ra sau — **bay vụng về, chúi đầu** |
| `Flip_Stunned` | ✓ | 1,0 s | Lật ngửa, 6 chân **đạp loạn không đều**, râu quất, thân lắc trái phải tìm cách lật lại (khớp `flippedTime 4 s`) |
| `Flip_Recover` | — | 0,6 s | Dùng 1 cánh + chân một bên đẩy lật úp lại |

### B4. Blind Worker (Khó) — công nhân mù săn bằng âm thanh
**Model prompt**
```
[Style block] + A big clumsy construction worker shaped like a chunky action-figure toy, 2.35 m tall:
a wide barrel body, huge gorilla-like arms with big round fists, short legs, a small round head under an oversized yellow hard hat
that slides down over the eyes (that is why it is blind), only a big round nose and a wide flat mouth visible below the hat,
two big round ears sticking out. Orange hi-vis vest with reflective stripes over a grey jumpsuit, chunky boots.
Holds a big cartoon crowbar (separate prop mesh). Dusty, paint-chipped, goofy brute.
```
**Ảnh concept 2D**
```
Turnaround sheet, white background, a cute low-poly toy construction worker brute, barrel body, huge arms, tiny legs,
oversized yellow hard hat covering the eyes, big round nose and ears, orange hi-vis vest, cartoon crowbar,
flat colors with dust and chipped paint, PS2-era game character.
```
**Dạng giận `Model/AngryForm`** (lúc `Lunge_Run` / `Smash`): mũ bật hất lên để lộ **một con mắt to duy nhất đỏ ngầu** (lần đầu tiên thấy mặt nó), miệng há vuông.
**Rig**: Humanoid + `EarL`, `EarR` (2 xương mỗi bên), `Crowbar` socket ở tay phải.
**Animation**
| Clip | Loop | Thời lượng | Mô tả thực tế |
|---|---|---|---|
| `Patrol_Walk` | ✓ | 1,3 s | Đi **lết, chân kéo lê**, tay trái quờ quạng phía trước, đầu nghiêng một bên lắng nghe. Sải chu kỳ 2,1 m |
| `Investigate_Walk` | ✓ | 0,9 s | Bước dài dứt khoát, đầu hướng về nguồn âm, xà beng sẵn sàng. Sải 2,7 m |
| `Lunge_Run` | ✓ | 0,55 s | Chạy lao người, bước nặng (thân nhún sâu mỗi bước, `EVENT: Step`), xà beng giơ cao. Sải 3,6 m |
| `Freeze_Listen` | ✓ | 3 s | **Đứng sững**, nửa thân trước nghiêng tới, tay giơ lên ngang tai, tai giật giật, đầu xoay từng nấc nhỏ (không mượt) — người chơi phải thấy rõ "nó đang nghe" |
| `Smash` | — | 1,4 s | f0–12 anticipation: xà beng vung ngược ra sau, thân xoắn. f19 (**0,65 s**) `EVENT: Impact` đập xuống. f19–42 (**0,75 s**) follow-through: xà beng nảy lên, thân trì xuống, rồi kéo dậy |
| `Carry_Player` | ✓ | 1,3 s | Vác người chơi trên vai trái (đặt socket `CarrySocket`), đi nghiêng vì nặng |
| `Search_Pat` | — | 2,5 s | Sờ soạng dọc tường/tủ bằng hai tay, áp tai vào cửa tủ |
| `Decoy_Tired` | — | 2 s | Bị lừa nhiều lần: gầm gừ, đá văng thứ dưới chân, vai sụp |

### B5. Floor Shark (Trung bình) — cá mập bơi dưới sàn gỗ
**Model prompt**
```
[Style block] + A big chubby wooden toy shark that swims through floors, 3.7 m long, shaped like a carved painted wooden toy:
a fat rounded body made of 4 to 5 chunky segments (like a wooden pull-toy fish), a big triangular dorsal fin with a chipped notch,
pale blue-grey painted wood with faded paint and visible wood grain showing through, a white belly,
two small black bead eyes, a closed simple smiling mouth line, round pectoral fins, a cute forked tail.
Only the fin and top of the back are usually visible above the floor.
```
**Ảnh concept 2D**
```
Turnaround sheet, white background, a cute low-poly segmented wooden toy shark, chubby body, big fin, bead eyes,
closed smile, faded blue-grey paint over wood grain, white belly, flat colors, PS2-era game creature.
```
**Dạng giận `Model/AngryForm`** (lúc `Breach_Bite`): mõm **bật mở như nắp hộp** (bản lề ở sau đầu), bên trong là hàng răng bằng đinh gỉ và mảnh ván vỡ.
**Rig (Generic)**: cột sống 8–10 xương từ đầu tới đuôi, hàm, vây lưng 2, vây ngực 2 bên.
**Animation**
| Clip | Loop | Thời lượng | Mô tả thực tế |
|---|---|---|---|
| `Swim_Cruise` | ✓ | 1,0 s | **Kiểu bơi cá mập (carangiform)**: sóng chữ S chạy từ đầu ra đuôi, **biên độ nhỏ ở đầu (±3°), tăng dần tới đuôi (±25°)**; đầu gần như thẳng hướng. Vây lưng lắc nhẹ theo |
| `Swim_Chase` | ✓ | 0,45 s | Như trên nhưng nhịp đuôi gấp đôi, biên độ đuôi lớn hơn, thân hạ thấp hơn (vây lộ ít) |
| `Fin_Circle` | ✓ | 3 s | Lượn vòng quanh mục tiêu (mình xử lý quỹ đạo), clip chỉ cần thân **cong về một phía** liên tục |
| `Bump_Under` | — | 0,8 s | Húc từ dưới: thân ngóc lên, `EVENT: Bump` f12 (sàn phồng lên) |
| `Breach_Bite` | — | 1,0 s | f0–8 lặn xuống lấy đà, f8–14 **phóng lên** nửa thân, hàm há tối đa, f14 `EVENT: Bite` đớp, f14–30 rơi xuống nghiêng mình, đuôi quất |
| `Dive` | — | 0,6 s | Đầu chúi xuống trước, vây lưng chìm sau cùng |

---

## C. Gói âm thanh nên tìm kèm
| Đường dẫn Resources | Mô tả |
|---|---|
| `Monsters/DustBunny/Squeak`, `Poof` | chít khẽ; phụt bụi |
| `Monsters/LampMoth/Flutter`, `Swarm`, `Scatter` | vo ve loop; lao tới; bị phủi bung ra |
| `Monsters/NosyNeighbor/Tap`, `Knock`, `Breath` | gõ móng vào kính; đập kính; thở sát kính |
| `Monsters/SheetLurker/Breath`, `Grab`, `Pulled`, `Reveal`, `Crawl` | thở dưới vải; chụp; bị giật ra; rít; lê vải + cào sàn |

## D. Khi gửi lại cho mình
- FBX model + các clip (tên đúng bảng), texture PNG.
- Nếu có `Model/AngryForm`, giữ nó là object con riêng (mình sẽ bật/tắt bằng script) và gửi kèm clip `Transform`.
- Ghi số frame của các `EVENT` nếu chưa đặt event trong file.
- Mình sẽ: tạo Animator, nối tốc độ clip với tốc độ di chuyển, thay hình tạm, giữ đúng tên bộ phận cho các script `*Visual`.
