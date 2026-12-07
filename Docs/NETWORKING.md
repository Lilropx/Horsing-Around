# Multiplayer — bản ghi quyết định (decision record)

## 1. Phiên bản (trích từ file)

- `ProjectSettings/ProjectVersion.txt`: `m_EditorVersion: 6000.3.17f1`
- `Packages/manifest.json`:
  - `"com.unity.netcode.gameobjects": "2.14.0"`
  - `"com.unity.services.multiplayer": "2.5.1"`
  - `"com.unity.services.vivox": "16.13.0"`
  - `"com.unity.multiplayer.playmode": "2.0.2"` (chỉ để test 2 người chơi trong Editor)
- `Packages/packages-lock.json`: `"com.unity.transport": { "version": "2.7.4"`, `"com.unity.services.authentication": { "version": "3.9.1"`,
  `"com.unity.services.core": { "version": "1.19.1"`

## 2. Yêu cầu (người dùng chọn)

- Phạm vi thử nghiệm: **nền tảng + voice** — mọi người vào CÙNG một căn nhà, thấy nhau (capsule), proximity voice.
  Quái + nhiệm vụ + đồ vật chạy trên máy host; chỉ host bị quái đuổi; client thấy quái của host (proxy) và đi lại.
- Kết nối: **mã phòng qua Internet**.
- Co-op tin cậy, tối đa 4 người, không cần chống gian lận, không cần dự đoán / rollback.

## 3. Lựa chọn

| Quyết định | Chọn | Yêu cầu quyết định |
|---|---|---|
| Stack | Netcode for GameObjects (NGO) | Dự án GameObject, không cần prediction / rollback / lag compensation (co-op đi lại, quái do host chạy) |
| Topology | Listen server (host là 1 người chơi) | Co-op bạn bè ≤ 4 người, không có ngân sách server riêng |
| Authority | Host quyết định thế giới (quái); mỗi người chơi là owner capsule của mình (NetworkTransform `AuthorityMode = Owner`) | Mỗi giá trị 1 người ghi: vị trí / hướng nhìn / đèn pin do chủ capsule ghi, quái do host ghi |
| Session | Multiplayer Services Session API: `CreateSessionAsync(...WithRelayNetwork())`, `JoinSessionByCodeAsync` | "Mã phòng qua Internet" -> Relay đi xuyên NAT. Dùng Session API thay vì connector vì menu dựng bằng code và seed nhà phải đi kèm phiên |
| Khởi động netcode | Default network handler của Multiplayer Services (gọi `NetworkManager.StartHost/StartClient`) | Theo tài liệu: không tự gọi StartHost/Shutdown; rời phòng bằng `ISession.LeaveAsync` |
| Đồng bộ căn nhà | Seed + độ khó là **session property** (`seed`, `diff`); mỗi máy tự sinh nhà bằng `LevelGenerator.Generate(seed, diff)` (xác định theo seed) | Nhà sinh thủ tục: gửi seed rẻ hơn gửi cả nhà; state late-join đọc từ session |
| Scene | NGO scene management: host `NetworkManager.SceneManager.LoadScene`, client tự theo | Late join được đồng bộ scene tự động |
| Voice | Vivox positional channel (`JoinPositionalChannelAsync`), kênh theo `session.Id` | "Proximity chat" = âm lượng theo khoảng cách |

Ngân sách: 4 người; ~4 capsule + ≤ 6 proxy quái; tick 30 Hz; mỗi client < 20 KB/s game + voice Vivox (~ 3-5 KB/s mỗi người nói).

## 4. Replication

| State | Người ghi | Cách gửi | Hiển thị cục bộ |
|---|---|---|---|
| Vị trí + hướng capsule | Owner | NetworkTransform (Owner, pos xyz + rot y, nội suy) | Capsule, mặt nạ ngẩng / cúi |
| Ngẩng / cúi đầu, đèn pin bật, đang trốn, đã chết, tên, id đăng nhập | Owner | `NetworkVariable` (Owner write) | Đầu xoay, đèn spot, ẩn capsule, nằm gục, bảng tên, chấm "đang nói" |
| Vị trí quái | Host | NetworkTransform (Server) trên `NetMonsterProxy` | Model quái đã gỡ AI ở client |
| Loại quái, đang hiện, độ sâu model, tốc độ | Host | `NetworkVariable` (Server write) | Bật / tắt model, cá mập lặn / trồi, Animator `Speed` |
| Seed + độ khó nhà | Host | Session property | `LevelGenerator` sinh nhà |

## 5. Lifecycle

- Host: Main Menu -> Host -> tạo phòng (Relay) -> tải ProcGenTest qua NGO -> spawn capsule của mình khi scene tải xong.
- Client: nhập mã -> vào phòng -> NGO đồng bộ scene -> chờ seed -> sinh nhà -> host spawn capsule cho client khi client tải xong
  (`OnSceneEvent` LoadComplete / SynchronizeComplete).
- Rời phòng / chết / thắng khi online: `ISession.LeaveAsync` rồi về Main Menu. Host rời -> phòng đóng -> client về Main Menu kèm thông báo.

## 5b. Giai đoạn 2 — co-op đầy đủ

**Định danh vật thể thế giới (WorldRegistry).** Nhà sinh theo seed nên mọi máy có cùng cây scene. Ngay khi sinh xong
(`LevelGenerator.Generated`), mỗi máy liệt kê các loại vật thể cần đồng bộ (Dirt, WindowBoard, NailPoint, BreakableWall,
Repairable, WallSlot, DragDoor, BatteryPickup, HidingSpot, PickableItem) theo **đường dẫn chỉ số con trong cây scene**
(không phụ thuộc vật lý) -> mỗi vật có ID giống nhau trên mọi máy. Vật sinh lúc chạy (bùn của thợ mù) nhận ID do host cấp.

**Sự kiện thế giới (NetWorld, NGO named message `HA.World`).** Host là nguồn sự thật:
client gửi YÊU CẦU, host áp dụng rồi PHÁT cho mọi client (client áp dụng lại với cờ `Replaying`).
Nhiệm vụ / tiền tự cộng giống nhau vì mọi máy chạy cùng chuỗi sự kiện.

| Thứ | Người ghi | Cách |
|---|---|---|
| Đóng đinh, cạy ván, đập tường | Host | Yêu cầu từ búa -> host áp dụng -> phát |
| Lau vết bẩn | Host | Client báo lượng lau (gộp 0.15 s) + tự làm mờ trước (không tự xoá); host phát độ bẩn còn lại |
| Lắp kính, lắp tấm tường | Host | Yêu cầu kèm ID món đang cầm -> host kiểm tra -> phát (mọi máy xoá món đó) |
| Cửa kéo | Người đang làm cửa chuyển động (kéo / đẩy / quái phá) | Gửi góc ~15 lần/s khi đang chuyển động; máy khác bám theo |
| Điện (cầu dao, công tắc, đèn bị tắt, bóng vỡ) | Host | Host phát TOÀN BỘ trạng thái điện mỗi khi đổi; client đoán trước rồi bị ghi đè |
| Đèn chập chờn, bóng nổ | Host | Sự kiện theo chỉ số đèn |
| Pin | Người nhặt | Báo host, host phát xoá |
| Đồ nhặt được | Đang cầm: người cầm; nằm tự do: host (vật lý chạy ở host) | Xin nhặt -> host duyệt; host gửi vị trí đồ đang chuyển động (~10 lần/s); thả = gửi tư thế + vận tốc cho host |
| Thắng (ra cửa trước) | Host | Yêu cầu -> host kiểm tra `CanLeave` -> phát thắng cho cả phòng |
| Vào muộn | Host | Client sinh nhà xong thì xin ảnh chụp trạng thái; host gửi toàn bộ trạng thái hiện tại |

**Quái đuổi mọi người (PlayerTarget).** Mỗi người chơi trên host là một `PlayerTarget`: người chơi của host (cục bộ)
và capsule của từng client (từ xa: vị trí, sống / chết, đang trốn ở tủ nào, chảy máu, đèn pin, sanity đọc từ
NetworkVariable của capsule). `MonsterTargeting` chọn mục tiêu gần nhất (giữ mục tiêu khi đang đuổi). Gây sát thương,
mèo đè (thanh giãy), hút pin, giảm sanity, thông báo: gửi RPC tới máy của người đó. Tiếng ồn và giọt máu của client
được chuyển về host để quái nghe / đánh hơi. Vuốt mèo từ client: RPC lên host.

**Bóng quái ở client:** đồng bộ thêm trạng thái Animator (hash state), âm thanh (tên clip), mức đe doạ + người bị nhắm
(ChaseIndicator của client), tiếng ồn khi gần (MonsterPresence chạy ở client).

**Chết khi online:** chỉ người đó dừng; thế giới (quái) vẫn chạy cho người khác. Host chết vẫn giữ phòng mở.

## 5d. Việc vặt (bóng đèn, ván sàn kêu, túi rác, tường bong tróc)

- Lớp chung `ChoreTask` (Scripts/Renovation): trạng thái chỉ là 1 số nguyên `State` (0..Steps). WorldRegistry có loại mới `Chore`.
- Gameplay gọi `Advance(item)` -> `NetWorld.ChoreStep`: chơi đơn áp dụng ngay; client gửi `ChoreReq(id, itemId)`; host kiểm tra
  (`HostCanAdvance`), huỷ món bị tiêu hao (bóng đèn, túi rác), tăng State rồi phát `ChoreState(id, state, itemId)` (State tuyệt đối,
  nhận trùng không sao). Ảnh chụp trạng thái có thêm State của mọi việc vặt.
- Ván sàn kêu dùng đường `Damage` sẵn có (búa); khi đang Replaying thì `ChoreStep` bỏ qua để không cộng 2 lần.
- Thùng rác: chỉ host bắt túi rơi vào (vật lý đồ ở host là chuẩn).
- Bóng đèn: `PowerSystem.FixBulb`; `ReadState` giờ cũng lắp lại bóng đã được thay ở host. Bóng mới vỡ lại -> nhiệm vụ lùi (mọi máy tự phát hiện qua `PowerChanged`).

## 5c. Xe tải (phòng chờ) + đồ ném gây choáng

- Scene `Lobby` (dựng bởi `Tools > Horsing Around > Build Lobby Scene`). Host tạo phòng -> mọi người vào xe tải trước.
- Op mới của "HA.World": `LobbyState` (host -> client: 3 hợp đồng seed/độ khó + thẻ đang chọn; gửi khi client Hello và mỗi
  lần đổi), `LobbySelect` (client -> host: bầu chọn thẻ), `Contract` (host -> client: seed/độ khó trước khi nạp nhà).
- Client nạp scene xe tải TRONG lúc bắt tay (phiên chưa bật) -> NetWorld chờ `Online` rồi mới dựng registry + gửi Hello.
- Kéo cần: host `NetSession.StartJob` (lưu seed vào session property + NGO LoadScene nhà). Xong việc (thắng / thua):
  host `ReturnToLobby` (thử lại tới 10 s nếu NGO đang bận sự kiện scene khác).
- Đồ ném (`StunThrowable`): host kiểm tra trúng (quét theo quãng bay + OnCollisionEnter), `PlayerTarget.Stun` ->
  `NetPlayerAvatar.StunRpc` tới người bị trúng; trạng thái choáng (NetworkVariable owner-write) để máy khác vẽ sao + lắc.
- Lỗ thủng lớn ở lối đi (`WallBreach`): chỉ vá được khi các phòng phía sau xong việc + không còn ai ở đó (host xét).

## 6. Chưa làm (để giai đoạn sau)

- (Giai đoạn 1 -> đã làm ở giai đoạn 2: quái đuổi mọi người, đồng bộ đồ vật / cửa / điện / nhiệm vụ.)
- Ảo giác của Shade (bóng ma, tiếng bước chân sau lưng) chỉ chạy cho host.
- Mảnh tường vỡ, ván rơi, mảnh kính: vật lý trang trí, mỗi máy tự mô phỏng (không đồng bộ vị trí).
- (Đã làm: xong màn -> cả phòng về xe tải, chọn hợp đồng tiếp.)
- Host rời phòng = phòng đóng (không chuyển host).
- Capsule không va chạm vật lý với nhau.
- Voice không bị tường chắn (Vivox chỉ tính khoảng cách).

## 7. Kiểm chứng (2026-12-06, sau lần sửa code cuối)

Multiplayer Play Mode, scenario `Assets/Settings/PlayMode/CoopTest.asset`: Editor chính = host, virtual player
`Player 2` (tiến trình riêng, `Library/VP/mppm158f5b46`) = client. Đọc trạng thái bằng `script eval` trên từng tiến trình
(bản pipeline này không có nhóm lệnh `netcode.gameobjects`).

| Kiểm tra | Host | Client |
|---|---|---|
| Tạo / vào phòng qua Relay | `code=RHFLHW ... scene=ProcGenTest` | `inSession=True host=False ... seed=10655421 scene=ProcGenTest genSeed=10655421 rooms=13` |
| Cùng một căn nhà | `layoutHash=5740362887162539579 rooms=13` | `layoutHash=5740362887162539579 rooms=13` |
| Kết nối NGO | `isHost=True clients=2 localId=0` | `isHost=False localId=1` |
| Capsule | `avatars=2` (Player 2 hiện, của mình ẩn) | `avatars=2` (Player 1 hiện, của mình ẩn) |
| Quái | `realMonsters=2 proxies=2` | `realMonsters=0 proxies=2 proxyVisuals=2`, vị trí khớp host, `scripts=0 colliders=0` |
| Sự kiện gameplay: dịch chuyển người chơi | host tới (6.0, 2.0) -> client thấy capsule `owner=0 pos=(6.0, …, 2.0)` | client tới (-18, 6) -> host thấy `owner=1 pos=(-18.0, …, 6.0)` |
| Voice (Vivox positional) | `channels=horsing_…(2 participants)`, thấy id client | `channels=horsing_…(2 participants)`, thấy id host |
| Tắt / bật mic | | `muted=True afterUnmute=False` |
| Đèn pin đồng bộ | `remote … flashLight=True` khi client bật | |
| Client rời phòng | `clients=1 avatars=1` | `scene=Main Menu inSession=False listening=False voice=False timeScale=1` |
| Vào lại (late join) | | `avatars=2 proxies=2 voice=True` |
| Host rời phòng | `scene=Main Menu` | `scene=Main Menu msg=Lost connection to the host`, panel CO-OP tự mở kèm lý do |
| Độ trễ (UnityTransport simulator 150 ms ± 30, mất 2 %) | thấy capsule client tới đúng (2.50, 0.08, 1.40) | `rtt=121ms` |
| Chơi đơn không đổi | `netSession=False monsters=2 pausedTimeScale=0 afterClose=1` | |

Console: 0 lỗi trên cả hai tiến trình. Còn 1 cảnh báo của chính package khi rời phòng:
`[Multiplayer]: GameObjectsNetcodeNetworkHandler.StopAsync: Failed to stop session: session was never started.`
(handler đã tự dừng mạng trước khi `LeaveAsync` gọi dừng lần nữa - không ảnh hưởng).

### Giai đoạn 2 (cùng ngày, MPPM host + 1 client, đọc trạng thái bằng script eval trên từng tiến trình)

| Kiểm tra | Host | Client |
|---|---|---|
| Vào muộn: host lau sạch vết #0, cạy ván #0, ngắt cầu dao, hất búa trước khi client vào | `Dirt=2/3 Board=5/6 Item=8/8 Door=6/6 Nail=4/4 dirt0=gone board0Removed=True power=False item0=(-3.07, 0.04, -2.42) money=10 clean_dirt:1/3` | giống hệt từng giá trị |
| Client lau vết #1 | `money=20 clean_dirt:2/3` | `money=20 clean_dirt:2/3` |
| Client cạy hết ván + lắp kính đang cầm | `repaired=1 money=95 fix_windows:1/2` | `repaired=1 money=95 fix_windows:1/2` |
| Client lắp tấm tường + đóng đinh | `slot=Secured install_panels:1/1 money=70` | giống |
| Bùn thợ mù sinh lúc chạy | `clean_dirt:2/8` | `clean_dirt:2/8` |
| Client ném tấm kính (host mô phỏng) | `pos=(-1.54, 0.30, -3.40) kin=False` | `pos=(-1.54, 0.30, -3.40) kin=True` |
| Client nhặt chổi | thấy trên tay capsule: `heldId=1 itemParent=Hand` | `held=ScrubBrush` |
| Client đẩy cửa #4 | `-86.8` | `-86.9` |
| Client khôi phục điện, tắt đèn 1 phòng | `power=True OFF rooms: 05_Room_Bedroom` | giống |
| Tiếng ồn client -> quái host | `hostHeardClientNoise=3` | |
| Thợ mù giết client | `avatar1 dead=True workerEnabled=True hostSession=True` | `dead=True cause=Grabbed by the Blind Worker endScreen=True inSession=True` |
| Client ra cửa khi đủ chỉ tiêu (thắng cả đội) | `ended=True endScreen=True` | `ended=True endScreen=True` |
| Chơi đơn | `Shade target=local BlindWorker target=local netActive=False dirt 1.00->0.75 pauseTS=0` | |

Console sau lần sửa cuối: 0 lỗi, 0 cảnh báo của game trên cả hai tiến trình. Đã sửa trong lúc test: cảnh báo "Setting velocity of a
kinematic body" khi client nhặt đồ; hàng đợi gói tin của transport 128 -> 512 (tràn khi nhiều sự kiện dồn cùng lúc).

Chưa chạy được trong test tự động (căn nhà test không có / không kích hoạt): mèo đè + giãy từ xa + vuốt mèo từ client,
cá mập lần theo vệt máu của client, Shade bị đèn pin client chiếu. Code đi chung đường RPC đã kiểm chứng ở trên (Damage / Kill).

Chưa kiểm chứng được trong test tự động: âm thanh nói thật qua micro (chấm "đang nói" dựa vào `SpeechDetected` của Vivox) -
cần 2 người thử thật.

## 5e. Chết khi chơi online: dead cam + biên bản cả đội

- `NetPlayerAvatar` có thêm NetworkVariable `deathInfo` (owner ghi "nguyên nhân|nơi" lúc chết, tự xoá khi sống lại).
- `GameFlow`: mình chết mà còn đồng đội sống -> sau cảnh chết bật `Spectator` (dead cam), con quái vừa giết được thả cho săn tiếp.
  Biên bản tai nạn chỉ hiện khi MỌI capsule trong phòng đều chết (mỗi máy tự kiểm tra), liệt kê từng người: tên, lý do, nơi;
  số liệu việc / tiền / thời gian lấy lúc cả đội gục. Đồng đội rời nhà thành công thì người đã chết cũng nhận màn hình thắng.
- Dead cam: xoay quanh (chuột, lăn chuột zoom, không xuyên tường) hoặc nhìn qua mắt người đó (ẩn capsule của họ);
  chuột trái / E: người kế, chuột phải / Q: người trước, Space / C: đổi chế độ (V là phím mic).
- Tiếng quái lấy từ thư mục `Audio/Monsters/<quái>/<hành động>`: host gửi "@<thư mục>" qua SoundRpc, client tự bốc 1 file trong cùng thư mục.

## 5f. Thân vật lý, xác, bánh quy, ngăn kéo, cấp đội

- Capsule đồng đội (máy khác) có CapsuleCollider layer Player + Rigidbody kinematic: người chơi chặn nhau, chặn cửa, đồ ném trúng người.
- Chết: mỗi máy tự sinh XÁC rigidbody (đẩy được) từ capsule; vị trí xác có thể lệch nhau giữa các máy khi bị đẩy (không đồng bộ).
- Chết vì Baker Cat ("biscuit" trong lý do): xác là bánh quy gừng (Resources/Death/Biscuit). Đồng đội [E] ăn -> EatBiscuitRpc (gửi chủ bánh)
  -> NetworkVariable biscuitEaten -> mọi máy xoá bánh. Người-bánh nhìn từ cái bánh (Spectator chế độ bánh), vẫn nói được; bị ăn -> dead cam.
- Ngăn kéo / cánh tủ: WorldRegistry Kind.Storage, Op.Storage (máy nào mở thì gửi, host chuyển tiếp), có trong ảnh chụp trạng thái.
- Cấp đội (GameSession.JobLevel = 1 + số việc xong): host gửi kèm Op.Contract (+ thuộc tính phòng "lvl") để mọi máy sinh cùng loại việc.
