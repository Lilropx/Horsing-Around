# Model người chơi: "Thợ đầu ngựa" + prompt animation

Dựa trên bản phác thảo: thân người, đầu ngựa đội mũ hoodie (tai thò ra), áo khoác rộng, đeo balo, quần yếm/quần thợ rộng, ủng, đuôi ngựa, cầm cưa tay.
Hướng đi cho hài hơn: **tỉ lệ "đầu bự" (bobblehead)** + **mặt ngựa ngơ ngác** + **đồ bảo hộ chắp vá**. Từ xa nhìn vẫn ra dáng thợ sửa nhà, nhìn gần thấy rất ngố.

## 1. Ý tưởng thiết kế (để bạn chỉnh nếu muốn)

| Phần | Bản phác thảo | Bản "hài" đề xuất |
|---|---|---|
| Tỉ lệ | Người thật, đầu ngựa vừa | Đầu ngựa **to ~1/3 chiều cao**, mõm dài quá cỡ, thân ngắn, chân ngắn, ủng to |
| Mặt | Ngựa bình thường | Mắt to tròn, mí sụp nửa chừng, **hai mắt hơi lệch hướng**; răng cửa to, có kẽ hở, luôn lộ ra; môi trên chảy xệ; lỗ mũi to phập phồng |
| Tai | Thò qua hoodie | Thò qua **2 lỗ cắt vụng trên mũ**, viền lỗ dán băng keo bạc, một tai dựng một tai cụp |
| Bờm | Không rõ | Bờm lòi ra trước trán như tóc mái rối, kẹp bằng **kẹp phơi đồ** |
| Áo | Hoodie/áo khoác rộng | Hoodie quá khổ, tay áo dài quá xắn lên, dây mũ dài lủng lẳng không đều |
| Balo | Balo nhỏ | Balo dán băng keo, cắm thước cuộn, **một củ cà rốt** thò ra |
| Quần | Quần thợ rộng | Quần yếm thợ, **thủng một lỗ sau mông cho đuôi**, quanh lỗ có miếng vá |
| Đuôi | Đuôi ngựa | Đuôi xù, buộc nơ bằng dây rút nhựa (cable tie) |
| Giày | Ủng | Ủng bảo hộ to, mũi ủng hơi giống móng ngựa |
| Phụ kiện | Cưa tay | Thắt lưng dụng cụ; tay cầm là **găng tay 4 ngón** kiểu hoạt hình (dễ rig) |

**Lưu ý cho game:**
- **Màu áo đổi theo người chơi:** game đang cho chọn 10 màu capsule. Áo hoodie phải là **material riêng tên `Body_Tint`**, texture màu xám nhạt/trắng để game nhân màu vào. Các phần khác (đầu ngựa, quần, ủng, balo) dùng material khác.
- **Không gắn vũ khí hay dụng cụ vào model**, vì đồ cầm tay do game gắn vào tay. Cái cưa trong phác thảo chỉ để làm ảnh concept.
- Nhìn từ góc nhìn thứ nhất sẽ không thấy đầu, nên đầu to không che camera.

## 2. Prompt tạo ảnh concept (text-to-image)

```
Full-body character turnaround sheet (front, side, back views), neutral A-pose, plain light grey background.
A goofy cartoon handyman with a human body and an oversized HORSE HEAD (bobblehead proportions, head is about one third
of total height). Long silly horse face, big round half-lidded derpy eyes slightly looking in different directions,
huge buck teeth with a gap always showing, droopy upper lip, big flaring nostrils.
He wears an oversized hoodie with the hood up; the horse ears poke out through two crudely cut holes patched with
silver duct tape, one ear upright and one ear floppy. Messy mane bangs stick out from the hood, held by a clothespin.
Sleeves too long and rolled up, uneven dangling hoodie strings. Baggy work overalls with a patched hole in the back for
a fluffy horse tail tied with a zip tie. Chunky safety boots with toes shaped a bit like hooves. Small duct-taped
backpack with a tape measure and a carrot sticking out, simple tool belt. Cartoon four-finger gloves.
Short stubby legs, slightly hunched clumsy posture. Stylized low-poly game art, clean flat colors, soft shading,
hoodie in plain white (to be recolored in game), horse head chestnut brown, overalls faded denim blue, boots yellow.
Funny but slightly creepy indie horror-comedy vibe. No weapon, no text, no logo.
```

Muốn sát bản phác thảo hơn: thêm `based on the attached sketch` và đính kèm ảnh phác thảo (nếu công cụ có image reference).

## 3. Prompt tạo model 3D (Meshy / Tripo / Rodin / Hunyuan3D...)

Tốt nhất là **image-to-3D**: tạo ảnh concept ở mục 2 trước (chọn ảnh mặt trước, A-pose), rồi đưa ảnh đó vào. Nếu chỉ có text-to-3D thì dùng prompt sau:

```
Stylized low-poly game character, A-pose, symmetrical, full body, game-ready.
Cartoon handyman with a human body and an oversized horse head (bobblehead proportions, head about 1/3 of height),
derpy half-lidded eyes, big buck teeth showing, horse ears poking through holes in a hoodie hood, messy mane bangs.
Oversized white hoodie, baggy denim work overalls, fluffy horse tail out of a patched hole at the back,
chunky yellow safety boots, small backpack, simple tool belt, four-finger cartoon gloves.
Clean topology, separate materials for hoodie / head / pants / boots / backpack, no weapon, no base, no props in hands.
```

Thông số kỹ thuật (điền vào ô settings hoặc ghi chú cho người làm):
- **8.000–15.000 tris**, 1 texture 2048 (hoặc tối đa 1 texture cho mỗi material), PBR đơn giản (không cần normal map chi tiết).
- **A-pose**, đứng trên gốc (0,0,0), mặt nhìn về **+Z trong Unity** (phía trước), cao khoảng **1.8 m** (game tự thu nhỏ).
- Material **`Body_Tint`** cho hoodie, màu trắng/xám nhạt.
- **Rig humanoid chuẩn Mixamo** (Hips, Spine, Spine1, Spine2, Neck, Head, các xương tay đến ngón, chân, bàn chân, ngón chân), cộng thêm xương phụ:
  - `Jaw`: há miệng khi người chơi nói (game sẽ điều khiển theo âm lượng mic).
  - `Ear_L` và `Ear_R`: tai vẫy.
  - `Tail_01` đến `Tail_04`: đuôi lắc.
- Nếu tool tự rig (Meshy, Tripo, Mixamo auto-rig) thì xương phụ có thể thiếu. Khi đó thêm bằng tay trong Blender: Jaw gắn vào Head, tai gắn vào Head, đuôi gắn vào Hips.

## 4. Danh sách animation cần

Người chơi chỉ thấy người khác ở **góc nhìn thứ ba**, nên đây là bộ animation toàn thân.
Các clip ở cột "Thân trên" chỉ cần cử động **từ hông trở lên**. Game sẽ trộn chúng lên trên dáng đi/chạy của chân (avatar mask).

| # | Clip | Loại | Lặp | Độ dài | Dùng khi |
|---|---|---|---|---|---|
| 1 | `Idle` | Toàn thân | Có | 4 s | Đứng yên |
| 2 | `Walk` | Toàn thân | Có | 1 s (1 chu kỳ) | Đi |
| 3 | `Walk_Back` | Toàn thân | Có | 1 s | Đi lùi |
| 4 | `Strafe_L` / `Strafe_R` | Toàn thân | Có | 1 s | Đi ngang (WASD) |
| 5 | `Run` | Toàn thân | Có | 0.7 s | Chạy (giữ Shift) |
| 6 | `Crouch_Idle` | Toàn thân | Có | 3 s | Ngồi xổm |
| 7 | `Crouch_Walk` | Toàn thân | Có | 1.2 s | Đi khom |
| 8 | `Jump` / `Fall` / `Land` | Toàn thân | Fall lặp | 0.3 / 0.5 / 0.4 s | Nhảy |
| 9 | `Hold_Small` | Thân trên | Có | 2 s | Cầm bóng đèn, pin, búa, đèn pin |
| 10 | `Carry_Big` | Thân trên | Có | 2 s | Bê tấm ván / panel bằng 2 tay |
| 11 | `Hammer` | Thân trên | Có | 0.6 s | Đóng đinh |
| 12 | `Scrub` | Thân trên | Có | 1 s | Lau sàn, cọ vết bẩn, lăn sơn |
| 13 | `Pickup` | Toàn thân | Không | 0.8 s | Nhặt đồ dưới đất |
| 14 | `Interact` | Thân trên | Không | 0.6 s | Mở ngăn kéo, bấm nút, vặn bóng đèn |
| 15 | `Throw` | Thân trên | Không | 0.7 s | Ném / thả đồ |
| 16 | `Hit_React` | Toàn thân | Không | 0.6 s | Bị quái đánh |
| 17 | `Eat` | Thân trên | Không | 2.5 s | Ăn bánh quy đồng đội |
| 18 | `Scared_Idle` | Toàn thân | Có | 3 s | Đứng yên khi quái ở gần (tuỳ chọn) |
| 19 | `Emote_Neigh` | Toàn thân | Không | 2 s | Emote hí (tuỳ chọn, cho vui) |
| 20 | `Death` | Toàn thân | Không | 1.5 s | Tuỳ chọn; game đã có ragdoll khi chết |

Bắt buộc tối thiểu: **1, 2, 5, 6, 7, 9, 11, 12**. Phần còn lại thêm dần.

Yêu cầu chung cho mọi clip:
- **Tại chỗ (in place)**: không root motion, vì game tự di chuyển nhân vật.
- 30 fps; clip lặp thì khung đầu phải bằng khung cuối.
- Cùng một skeleton. Nếu lấy từ Mixamo thì tick **In Place** và **không** kèm skin (Without Skin).
- Phong cách **hơi cường điệu kiểu hoạt hình**, vụng về; đầu nặng nên lắc lư theo quán tính.

## 5. Prompt animation (text-to-motion: Meshy Animate, Cascadeur, DeepMotion SayMotion, MotionGPT...)

Có thể thêm vào đầu mỗi prompt câu chung sau:
`Cartoon horse-headed handyman with an oversized heavy head, clumsy and goofy, slightly exaggerated, in place, no root motion, 30 fps.`

**1. Idle**
```
Idle, looping seamlessly, 4 seconds. Standing with a slight hunch, arms hanging loose, heavy head bobbing gently with each
breath. Around 1.5 s the character does a quick horse-like head toss to shake the mane out of its eyes, then around 3 s
stomps one boot lightly like a hoof and settles back. Feet stay planted.
```

**2. Walk**
```
Walk cycle, in place, looping, 1 second per cycle. Clumsy bouncy walk with short stubby steps, knees slightly bent,
big heavy head bobbing forward and back with every step like a horse, arms swinging loosely and a little too much.
```

**3. Walk_Back**
```
Walking backward cycle, in place, looping, 1 second. Cautious backward steps, torso leaning slightly forward,
head bobbing, arms slightly raised and nervous.
```

**4. Strafe_L / Strafe_R**
```
Side-step strafe to the LEFT (make a mirrored version for the RIGHT), in place, looping, 1 second.
Shuffling sideways crab-like steps, body facing forward, head bobbing, arms loose.
```

**5. Run**
```
Run cycle, in place, looping, 0.7 seconds. Panicked goofy sprint: high knees, arms flailing and pumping wildly,
torso leaning forward, the heavy head lagging and bouncing, almost galloping rhythm (slight skip in the stride).
```

**6. Crouch_Idle**
```
Crouching idle, looping, 3 seconds. Deep squat, hunched over, knees wide, hands near the knees,
head low and peeking left and right nervously, ears twitching.
```

**7. Crouch_Walk**
```
Crouch walk cycle, in place, looping, 1.2 seconds. Sneaking cartoon-style on tiptoes in a deep crouch,
exaggerated careful steps, elbows out, head low and bobbing slowly.
```

**8. Jump / Fall / Land**
```
Jump start, 0.3 s: quick crouch then push off, arms swing up.
Fall loop, 0.5 s looping: in the air, legs dangling and kicking a little, arms waving for balance, head tilted back.
Land, 0.4 s: heavy landing, knees bend deep, head dips forward from momentum, then recovers to standing.
```

**9. Hold_Small** (thân trên)
```
Upper body only, looping, 2 seconds. Right hand held in front of the chest at about waist-to-chest height as if
holding a small tool (hammer, light bulb or flashlight), elbow bent 90 degrees, left arm relaxed.
Gentle breathing sway. Legs neutral (will be masked).
```

**10. Carry_Big** (thân trên)
```
Upper body only, looping, 2 seconds. Carrying a wide wooden plank horizontally in front with both arms,
hands apart at shoulder width, elbows bent, torso leaning back slightly from the weight, head peeking to the side
over the load, small struggling wobble.
```

**11. Hammer** (thân trên)
```
Upper body only, looping, 0.6 seconds. Hammering a nail at chest height in front: right arm raises the hammer
overhead then swings down hard, left hand holds the nail in front, the heavy head nods with each hit.
Over-committed cartoon swing.
```

**12. Scrub** (thân trên)
```
Upper body only, looping, 1 second. Scrubbing / mopping in front: both hands on a long handle, pushing it forward
and back in a fast vigorous motion, shoulders and torso rocking, head bobbing along.
```

**13. Pickup**
```
Not looping, 0.8 seconds. From standing, bend down (knees and back) and grab something from the floor in front with
the right hand, then straighten back up and bring the hand to chest height. Clumsy, the head swings down first.
```

**14. Interact** (thân trên)
```
Upper body only, not looping, 0.6 seconds. Reach the right hand forward at chest height, grab and pull
(like opening a drawer or flipping a switch), then return to a relaxed pose.
```

**15. Throw** (thân trên)
```
Upper body only, not looping, 0.7 seconds. Underhand toss forward with the right hand, sloppy and lazy,
body twisting slightly, then back to neutral.
```

**16. Hit_React**
```
Not looping, 0.6 seconds. Getting hit from the front: whole body jolts backward, head whips back, ears flop,
arms fling up, one stumbling step back, then recovers to standing.
```

**17. Eat** (thân trên)
```
Upper body only, not looping, 2.5 seconds. Bring a cookie held in the right hand up to the long horse mouth,
three big exaggerated chomps with the jaw (head bobbing with each bite), a happy shoulder wiggle, wipe the mouth
with the back of the hand, return to neutral.
```

**18. Scared_Idle** (tuỳ chọn)
```
Looping, 3 seconds. Trembling standing pose, knees knocking together, hands clutched at the chest,
head darting left and right, ears flattened back.
```

**19. Emote_Neigh** (tuỳ chọn)
```
Not looping, 2 seconds. Rear back onto the toes with arms lifted like front hooves, head thrown back with mouth wide open
in a loud neigh, shake the head side to side, then drop back down onto both feet with a stomp.
```

**20. Death** (tuỳ chọn)
```
Not looping, 1.5 seconds. Dramatic cartoon death: stagger, spin halfway around, fall flat on the back with arms and legs
stiff in the air for a moment, then they flop down. Tongue out.
```

**Các cử động phụ không cần làm thành clip.** Game sẽ tự xử lý bằng code khi có xương phụ:
- Miệng (`Jaw`) mở/đóng theo âm lượng mic.
- Tai vẫy ngẫu nhiên.
- Đuôi lắc theo tốc độ chạy.
- Đầu ngước lên/cúi xuống theo hướng người chơi đang nhìn.

## 6. Đưa vào game

1. Model: xuất **FBX** (mesh + rig, A-pose) đặt vào `Assets/Resources/Characters/Player/HorsePlayer.fbx`.
2. Animation: mỗi clip 1 FBX đặt cùng thư mục (vd `HorsePlayer@Walk.fbx`), hoặc gộp hết làm action trong 1 file .blend.
3. Trong Inspector của tất cả FBX:
   - **Rig = Humanoid**, để clip từ Mixamo hay công cụ khác dùng chung được.
   - Tick **Loop Time** cho các clip lặp.
4. Báo mình khi đã có file. Mình sẽ làm phần còn lại:
   - Thay capsule bằng model.
   - Dựng Animator (locomotion blend theo tốc độ và hướng, layer thân trên theo đồ đang cầm).
   - Gắn màu áo, xương Jaw/tai/đuôi.
   - Đồng bộ trạng thái animation qua mạng.

## 7. Đã tích hợp (trạng thái hiện tại)

- **Prefab:** `Assets/Resources/Characters/HorsePlayer.prefab`, dựng từ `Assets/HorseHandyman_Animated.fbx`.
  - Sửa model hoặc animation xong thì chạy lại **Tools > Horsing Around > Build Horse Player**.
  - Builder tự đổi tên clip, bật lặp, thu model về cao 1 m.
- **Code:**
  - `Player/HorseAvatarRig.cs`: animation chạy bằng Playables, chia lớp chân, thân trên và hành động. Ngoài ra lo đầu nhìn theo, miệng nói, tai, đuôi, ổ cầm đồ, màu và đúc xác.
  - `Player/PlayerAnimEvents.cs`: gameplay gọi file này để báo hành động cho người khác thấy.
- **Cầm đồ (người khác thấy):** món đồ được xếp vào một trong các kiểu sau.
  - **Hand:** đồ nhỏ, cầm trong lòng bàn tay.
  - **Tool:** búa, búa tạ, con lăn sơn. Cán nằm trong tay, đầu búa chĩa lên và vung theo cổ tay.
  - **Mop:** cây lau. Đầu chĩa xuống sàn, cọ liên tục khi đang lau.
  - **Big:** panel, kính, ván, ván ép. Ôm 2 tay trước ngực.
  - **Hang:** túi rác, xách bên tay.
  - Đồ quá khổ so với người cao 1 m được thu nhỏ khi nằm trên tay, thả ra thì trả lại cỡ thật.
- **Màu:** chỉnh ở Main Menu > CO-OP, có ô xem trước 3D (kéo để xoay, bấm vào để hí).
  - **HOODIE:** 10 màu + AUTO.
  - **HORSE:** 8 bộ lông (đầu, mõm, bờm).
  - **OVERALLS:** 8 màu.
- **Phím [N]:** hí (emote). Âm thanh đặt vào `Assets/Resources/Audio/Player/Neigh`.
- **Chưa dùng:** clip `Jump` (đã có `Fall` + `Land`) và `Scared_Idle`.
