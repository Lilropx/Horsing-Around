# SFX: thả file vào đúng thư mục là game tự dùng

Định dạng: .wav / .ogg / .mp3. Mỗi thư mục có thể chứa NHIỀU file, game bốc ngẫu nhiên mỗi lần phát.
Thư mục còn trống thì game dùng âm tổng hợp tạm bằng code (nghe "robot" nhưng đủ để test).
Game TỰ SƠ CHẾ file lúc chạy (Scripts/Audio/SfxProcessor.cs, file gốc giữ nguyên), nên file tải từ video về vẫn dùng được:
- Cắt khoảng lặng đầu / cuối, chuẩn hoá âm lượng, trộn về mono cho âm 3D.
- Thư mục "1 tiếng" (Footsteps, Creaks, Knocks, Whispers, Rooms, Locked, Pop) được TÁCH thành từng tiếng riêng
  (vd. 1 đoạn đi bộ -> từng bước chân), mỗi lần phát bốc ngẫu nhiên 1 tiếng.
- Thư mục lặp (Loops, Doors/Creak, Lights/Buzz) được nối đuôi vào đầu cho lặp liền mạch.
- Tiếng nền liên tục đặt nhầm vào thư mục tiếng 1 lần (Rooms/...) sẽ bị bỏ qua kèm cảnh báo trong Console.

| Thư mục | Dùng cho | Gợi ý từ khoá tìm trên mạng |
|---|---|---|
| Ambience/Loops/Base | Tiếng nền lặp cả nhà (ù, gió rít nhẹ) | "haunted house ambience loop", "room tone drone" |
| Ambience/Loops/&lt;Theme&gt; | Tiếng lặp riêng khi đứng trong loại phòng đó (Bathroom, Kitchen, Bedroom, LivingRoom, Hallway, Storage, Utility, Foyer, Study, Dining) | "water drip loop", "fridge hum loop", "old clock ticking" |
| Ambience/Creaks | Gỗ kẽo kẹt ở phòng bên cạnh | "wood creak", "floorboard creak" |
| Ambience/Footsteps | 1 tiếng bước chân (game tự ghép thành chuỗi bước đi) | "footstep wood single", "footstep floorboard" |
| Ambience/Knocks | Gõ / đập tường, cửa | "knock on wall", "distant bang" |
| Ambience/Whispers | Thì thầm sát tai khi sanity thấp | "creepy whisper", "ghost whisper" |
| Ambience/Rooms/&lt;Theme&gt; | Tiếng một lần riêng theo phòng (vd. Kitchen: bát đĩa lạch cạch) | "dish clatter", "pipe groan" |
| Doors/Creak | Cửa kẽo kẹt khi kéo / đẩy (nên LẶP được) | "door creak slow" |
| Doors/Slam | Cửa đóng sầm / bị quái phá mở | "door slam" |
| Doors/Locked | Lắc cửa chính khi chưa đủ việc | "locked door rattle" |
| Lights/Buzz | Điện rè khi đèn chập chờn (LẶP được) | "electric buzz flicker" |
| Lights/Pop | Bóng đèn nổ vỡ | "light bulb pop", "glass break small" |
| Monsters/... | Xem mục "Quái vật" bên dưới (mỗi hành động 1 thư mục) | |
| Hallucinations | Tiếng rít khi bóng ma ảo giác tan biến | "ghost hiss", "reverse whisper" |

Sau khi thêm file mới trong lúc Unity đang mở, bấm Play lại là được (không cần build lại gì).

## Người chơi (Audio/Player/...)

Tiếng của việc người chơi làm phát ở chỗ xảy ra (đinh, ván, vết bẩn...) nên khi chơi online người khác ở gần cũng nghe.
Thư mục "tách" = thả 1 đoạn ghi âm nhiều tiếng cũng được, game tự cắt thành từng tiếng và bốc ngẫu nhiên.

| Thư mục | Khi nào phát | Xử lý | Gợi ý từ khoá |
|---|---|---|---|
| Player/Footsteps/Walk | Mỗi bước khi đi bộ | tách | "footstep wood walk" |
| Player/Footsteps/Run | Mỗi bước khi chạy | tách | "footstep wood run" |
| Player/Footsteps/Crouch | Mỗi bước khi ngồi đi chậm (rất nhỏ) | tách | "footstep sneak soft" |
| Player/Movement/Jump | Bật nhảy | tách | "jump grunt", "cloth whoosh" |
| Player/Movement/Land | Tiếp đất (rơi càng cao càng to) | tách | "body land wood floor" |
| Player/Movement/Breath | Hết sức (thở dốc) | cắt lặng | "out of breath panting" |
| Player/Body/Hurt | Bị thương | tách | "pain grunt male" |
| Player/Tools/HammerSwing | Vung búa / búa tạ | tách | "swing whoosh" |
| Player/Tools/HammerHit | Búa đập trúng đồ vật thường | tách | "hammer hit wood" |
| Player/Tools/Mop | Đang lau vết bẩn (~3 lần/giây) | tách | "mop floor scrub", "scrubbing" |
| Player/Tools/StainCleaned | Vết bẩn sạch hẳn | cắt lặng | "sparkle", "clean ding" |
| Player/Repairs/Nail | Mỗi cú đóng đinh | tách | "hammer nail" |
| Player/Repairs/NailDone | Đóng xong 1 cây đinh | cắt lặng | "nail final hit", "ding" |
| Player/Repairs/BoardHit | Búa đập vào ván bít cửa sổ | tách | "wood crack", "plank hit" |
| Player/Repairs/BoardOff | Ván bung ra | cắt lặng | "wood plank break off" |
| Player/Repairs/GlassInstall | Lắp kính xong | cắt lặng | "glass pane place", "window install" |
| Player/Repairs/PanelPlace | Đặt tấm tường vào lỗ | cắt lặng | "drywall place", "board place" |
| Player/Repairs/PanelDone | Đóng đủ đinh, tấm tường chắc | cắt lặng | "task complete ding" |
| Player/Repairs/WallHit | Búa tạ đập tường chắn | tách | "sledgehammer wall hit" |
| Player/Repairs/WallBreak | Tường chắn vỡ | cắt lặng | "wall break crumble" |
| Player/Items/Pickup | Nhặt đồ | tách | "pickup item" |
| Player/Items/Drop | Thả đồ | tách | "drop item" |
| Player/Items/Throw | Ném đồ | tách | "throw whoosh" |
| Player/Items/SwitchSlot | Đổi ô túi đồ | tách | "equip item", "holster" |
| Player/Items/Battery | Nhặt pin | cắt lặng | "battery insert", "click pickup" |
| Player/Interact/LightSwitch | Bật / tắt công tắc đèn | tách | "light switch click" |
| Player/Interact/FuseLever | Bắt đầu kéo cần cầu dao | cắt lặng | "breaker lever pull" |
| Player/Interact/PowerOn | Có điện lại | cắt lặng | "power on hum", "electricity restored" |
| Player/Interact/Flashlight | Bật / tắt đèn pin | tách | "flashlight click" |
| Player/Interact/HideIn | Chui vào tủ | cắt lặng | "wardrobe door open close" |
| Player/Interact/HideOut | Ra khỏi tủ | cắt lặng | "closet door creak" |

## Quái vật (Audio/Monsters/<Quái>/<Hành động>)

Mỗi hành động 1 thư mục. Thư mục có file thì game bốc ngẫu nhiên; trống thì dùng clip gán sẵn trên prefab (hoặc âm tổng hợp).
Khi chơi online, người khác cũng nghe đúng loại tiếng đó ở chỗ con quái.

| Thư mục | Khi nào phát | Gợi ý từ khoá |
|---|---|---|
| BakerCat/Presence | Lảng vảng gần người chơi (thở, gừ nhẹ) | "cat purr creepy", "cat breathing" |
| BakerCat/Meow | Kêu meo đòi chú ý | "cat meow" |
| BakerCat/Yowl | Gào to khi bị bỏ mặc (kéo quái khác tới) | "cat yowl", "cat scream" |
| BakerCat/Purr | Được vuốt ve | "cat purr" |
| BakerCat/Knead | Bắt đầu đè người chơi nhào bột | "cat attack", "claws scratching" |
| BakerCat/Hiss | Bị giãy thoát, bỏ chạy | "cat hiss" |
| BakerCat/Kill | Cảnh chết do mèo | "cat growl close" |
| BlindWorker/Presence | Lảng vảng gần (thở khò khè) | "zombie breathing" |
| BlindWorker/Hum | Tiếng ư ử LẶP khi đi tuần | "creepy humming loop" |
| BlindWorker/Footsteps | Mỗi bước chân (thả 1 đoạn đi bộ, game tự tách) | "heavy boots footsteps" |
| BlindWorker/Alert | Nghe thấy tiếng động / vươn tay tóm | "monster alert grunt" |
| BlindWorker/Sniff | Đứng nghe ngóng, đánh hơi | "sniffing" |
| BlindWorker/Grab | Tóm trúng người chơi | "monster grab", "bone crunch" |
| BlindWorker/Smash | Đập vỡ cửa sổ đã sửa | "glass smash hammer" |
| BlindWorker/Pickup | Nhặt đồ mang đi giấu | "pick up metal tool" |
| BlindWorker/Kill | Cảnh chết do thợ mù | "monster roar close" |
| FloorShark/Presence | Lảng vảng gần | "underground rumble" |
| FloorShark/Rumble | Ầm ì dưới sàn LẶP khi bơi | "earth rumble loop" |
| FloorShark/Breach | Trồi lên khỏi sàn | "wood floor burst" |
| FloorShark/Bite | Đớp người chơi | "shark bite", "chomp" |
| FloorShark/Kill | Cảnh chết do cá mập | "big chomp" |
| Shade/Presence | Lảng vảng khi đang săn | "dark entity breath" |
| Shade/Whisper | Thì thầm khi ở gần | "shadow whisper" |
| Shade/Appear | Hiện ra trong bóng tối | "ghost appear whoosh" |
| Shade/Banish | Bị đèn pin xua tan | "ghost dissipate hiss" |
| Shade/LightPop | Làm nổ / tắt đèn | "light bulb burst" |
| Shade/Kill | Cảnh chết do Shade | "ghost scream close" |

## Xe tải (Audio/Lobby/...)

| Thư mục | Khi nào phát | Gợi ý từ khoá |
|---|---|---|
| Lobby/Drive | Tiếng máy + đường LẶP khi xe đang chạy | "truck interior driving loop", "van engine idle loop" |
| Lobby/Bump | Xe xóc ổ gà | "car suspension bump", "metal rattle" |
| Lobby/Engine | Kéo cần lái (rồ máy) | "truck engine rev" |
| Lobby/Coffee | Máy pha cà phê | "coffee machine pour" |

## Radio trong xe tải (Audio/Radio)

Thả bài hát vào `Assets/Resources/Audio/Radio` (mp3 / ogg / wav, dài bao nhiêu cũng được). Thư mục này KHÔNG bị sơ chế
(giữ stereo, giữ nguyên chất lượng). Phát theo thứ tự tên file (đặt tên "01 ...", "02 ..." để sắp thứ tự), hết bài tự sang bài sau;
mỗi lần lên xe bắt đầu từ một bài ngẫu nhiên. Nhìn vào radio + [E]: tạm dừng / phát tiếp; 2 nút trên nóc: bài trước / bài sau.
Nhạc dài nên đặt Load Type = Streaming trong Inspector của file cho nhẹ bộ nhớ.

## File gốc đã cắt (Assets/Audio/_Originals)

Các file tải về được cắt thành từng tiếng .wav (vd `Walk_01.wav`... trong `Player/Footsteps/Walk`) cho khớp thời điểm phát trong game.
File gốc chuyển sang `Assets/Audio/_Originals/<cùng đường dẫn>` (ngoài Resources nên game không nạp) để cắt lại khi cần.
Muốn dùng lại file gốc: kéo nó về đúng thư mục trong Resources/Audio và xoá các file `_01.wav, _02.wav...` tương ứng.
