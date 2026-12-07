# Ý tưởng nhiệm vụ renovation

## Đã đưa vào game (sinh ngẫu nhiên trong nhà, chạy cả online)

| Việc | Cách chơi | Số lượng (dễ → khó) | Tiền | Script |
|------|-----------|---------------------|------|--------|
| **Thay bóng đèn cháy** | Lấy bóng ở sảnh, nhìn lên đèn trần, [E]. Phòng / hành lang tối tới khi thay. Bóng mới vỡ lại thì phải thay tiếp | 1–3 | $20 / bóng | `BulbSocket` |
| **Ván sàn kêu** | Giẫm lên: kêu cót két + tiếng động bán kính 9 m (quái nghe thấy). Đóng búa 3 lần | 2–4 | $15 / tấm | `SqueakyBoard` |
| **Đổ rác** | Bê túi rác (nặng) trong các phòng về thùng rác ở sảnh, ném / thả vào | 2–4 túi | $10 / túi | `TrashBin` |
| **Sơn lại tường** | Cầm con lăn (2 cái ở sảnh), nhìn vào mảng tường bong tróc, [E] 6 lượt | 1–3 | $20 / mảng | `PaintPatch` |

- Prefab: `Assets/Resources/Chores` (dựng lại bằng `Tools > Horsing Around > Generate Chore Props`).
- Số lượng / tiền chỉnh ở `RenovationDirector` (mục "Việc vặt").

## Ý tưởng chưa làm

1. **Thông cống / bồn cầu**: dùng cây thông cống, nhấn theo nhịp. Ồn, nước bẩn tràn ra thành vết bẩn mới nếu làm hỏng.
2. **Thay ổ khoá / tay nắm cửa**: cửa không khoá được cho tới khi sửa. Sửa xong thì khoá cửa để cầm chân quái vài giây.
3. **Hàn ống nước rò**: nước nhỏ giọt tạo vũng trơn trượt (chạy bị trượt), và tiếng nhỏ giọt át tiếng bước chân quái.
4. **Gỡ mạng nhện / tổ chuột**: chổi quét trần. Đôi khi có chuột chạy ra, phát tiếng động kéo quái tới.
5. **Lắp lại tủ bếp / kệ**: ghép 2–3 mảnh theo đúng thứ tự và đóng vít. Có thể làm co-op (một người giữ, một người vít).
6. **Đặt bẫy chuột / bẫy cho mèo**: dụng cụ phòng thủ. Mèo Baker giẫm phải thì bị choáng, giống đồ ném.
7. **Hợp đồng đặc biệt trên xe tải**: "Chỉ dọn bếp", "Không được dùng đèn pin", "Thời gian gấp ×2 tiền".
8. **Nâng cấp xe tải**: tiền kiếm được dùng mua búa nhanh hơn, đèn pin pin lâu, thêm ô túi đồ (bảng trắng trong xe).

## Tiến trình theo cấp đội (đã làm)

Cấp đội = 1 + số căn nhà đã làm xong (hiện trên bảng trắng xe tải). Loại việc mở dần:

| Cấp | Mở thêm |
|-----|---------|
| 1 | Lau vết bẩn, thay bóng đèn |
| 2 | Đổ rác |
| 3 | Cửa sổ (cạy ván + lắp kính), ván sàn kêu |
| 4 | Sơn tường, vá lỗ tường vuông |
| 5 | Lỗ tường nhiều hình, tường chắn (búa tạ) |
| 6 | Lỗ thủng lớn ở lối đi |

Cấp vừa mở: số lượng ~50%, 2 cấp sau đủ. Bảng mở khoá ở `RenovationDirector` (các hằng `Unlock...`).
