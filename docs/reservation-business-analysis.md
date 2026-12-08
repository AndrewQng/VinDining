# Phân tích lại nghiệp vụ Đặt bàn & Luồng Đặt nhiều bàn (VinDining)

Tài liệu này rà soát toàn bộ nghiệp vụ đặt bàn hiện tại của VinDining (Issue `#13` / Jira `VIN-58`), đối chiếu với mô hình vận hành của các nền tảng đặt bàn Fine Dining thực tế (**OpenTable**, **Toast Tables / Toast POS**, **Resy OS**), và chốt thiết kế kỹ thuật cho luồng **đặt nhiều bàn (Multi-Table / Table Combination)** trên cả Backend và Frontend.

---

## 1. Thực trạng nghiệp vụ & các điểm nghẽn hiện tại

### 1.1. Cấu hình bàn thực tế của nhà hàng
Theo `DatabaseSeeder.cs`, nhà hàng hiện có 15 bàn chia làm 3 khu vực:
- **Sảnh chính (`MainHall`)**: 8 bàn (`B01`–`B08`), sức chứa 2–8 ghế (tổng 36 ghế, bàn đơn lớn nhất 8 ghế).
- **Phòng VIP (`VIP`)**: 3 bàn (`V01`–`V03`), sức chứa 6–10 ghế (tổng 24 ghế, bàn đơn lớn nhất 10 ghế).
- **Ban công (`Balcony`)**: 4 bàn (`C01`–`C04`), sức chứa 2–4 ghế (tổng 12 ghế, bàn đơn lớn nhất 4 ghế).

### 1.2. Các điểm nghẽn phát hiện từ code BE & FE
1. **Ràng buộc cứng 1 đơn đặt bàn = 1 bàn (`Reservation.TableId`)**:
   - Entity `Reservation` chỉ có duy nhất một khóa ngoại `TableId`, và `ReservationService.CreateReservationAsync` từ chối ngay khi `table.Capacity < dto.PartySize`.
   - Hệ quả thực tế:
     - Nhóm **6 khách** muốn ngồi khu **Ban công** (bàn đơn lớn nhất 4 ghế) bị báo *"Hết bàn"* dù `C03 (4) + C04 (4) = 8 ghế` đang trống.
     - Nhóm **10 khách** muốn ngồi **Sảnh chính** (bàn đơn lớn nhất 8 ghế) bị báo *"Hết bàn"* dù `B06 (6) + B07 (6) = 12 ghế` đang trống.
     - Nhóm **> 10 khách** (11–20 khách) hoàn toàn không thể đặt trực tuyến vì `BookingStepTimeZone.tsx` giới hạn `MAX_PARTY = 10` và không có bàn đơn nào > 10 ghế.
     - Khách muốn chủ động đặt **2 bàn cạnh nhau** (ví dụ 2 gia đình đi chung 6–8 khách muốn ngồi `B03 + B04`) phải tạo 2 đơn riêng lẻ, nhận 2 mã `BookingCode`, thanh toán cọc 2 lần và dễ bị mất 1 bàn trong lúc thanh toán bàn kia.
2. **Xung đột trạng thái bàn (`TableStatus`) vs khung giờ đặt (`ReservationTime`)**:
   - `TableStatus` (`Available`, `LockedForPayment`, `Reserved`, `Occupied`, `Cleaning`, `PaymentPending`) là trạng thái mặt sàn thời gian thực, trong khi một bàn trong ngày có thể phục vụ nhiều ca (`18:00`, `18:30`, `19:00`, `19:30`, `20:00`, thời lượng mặc định `120` phút).
   - Khi nhiều bàn cùng thuộc một đơn đặt, mọi thao tác khóa giữ chỗ (`17` phút), xác nhận cọc (`VNPAY IPN`), hủy đơn, quá hạn giữ chỗ (`ExpiredReservationLockService`), đánh dấu `No-Show` (`15` phút ân hạn), hoàn cọc ngoại lệ (`RefundService`) và nhận bàn (`CheckInReservationAsync`) phải xử lý **nguyên tử (atomic)** trên toàn bộ tập bàn của đơn, tránh tình trạng khóa/mở sót bàn phụ.
3. **Check-in & gom hóa đơn cho đoàn nhiều bàn**:
   - `TableService.CheckInReservationAsync` hiện kiểm tra `table.Capacity < reservation.PartySize` trên một bàn duy nhất và chỉ chuyển trạng thái 1 bàn sang `Occupied`.
   - Khi đoàn nhiều bàn đến check-in, lễ tân/thu ngân cần 1 thao tác duy nhất để chuyển **tất cả các bàn thuộc đơn** sang `Occupied`, đồng thời gắn đơn phục vụ (`Order`) vào **bàn chính** để khách dùng chung 1 hóa đơn và cấn trừ 1 khoản cọc duy nhất.

---

## 2. Đối chiếu mô hình thực tế (OpenTable, Toast Tables, Resy OS)

Tham khảo tài liệu vận hành chính thức từ 3 hệ thống đặt bàn nhà hàng phổ biến:
- **OpenTable** (*Managing Table Combinations*, *Turn Times*, *Cancellations & No-shows*):
  - Không cho ghép bàn khác khu vực / khác loại (`Table Type`, ví dụ không ghép `Indoor` với `Outdoor`).
  - Ưu tiên xếp bàn đơn trước; chỉ dùng tổ hợp ghép bàn khi cần thiết. Khi 1 bàn thành phần đã bị đặt, mọi tổ hợp chứa bàn đó lập tức không khả dụng.
  - Thời lượng phục vụ (`Turn Time`) neo theo **giờ đặt dự kiến** để không làm xô lệch các ca kế tiếp.
- **Toast Tables & Toast POS** (*Schedules*, *Deposits*, *Managing Tables*):
  - Tách biệt hoàn toàn **tồn kho đặt chỗ theo khung giờ** (Service Period + Turn Time) với **trạng thái mặt sàn trực tiếp** trên POS (`Available → Seated → Ordered → Paid → Dirty`).
  - Tiền cọc tính theo đầu người (`Per-Guest Deposit`) hoặc mức đoàn lớn, thu một lần khi đặt và tự động cấn trừ vào hóa đơn chung (`Held Check`) khi check-in.
  - Quy tắc ân hạn phổ biến là **15 phút** sau giờ hẹn trước khi giải phóng bàn.
- **Resy OS** (*Combination Tables*, *Flexible Seating*, *Large Party Cancellation Fees*):
  - Trên timeline và sơ đồ bàn, nếu bất kỳ bàn thành phần nào trong nhóm ghép đã có lịch trùng giờ thì cả tổ hợp bị khóa khỏi khung giờ đó.
  - Chuyển đổi trạng thái vi phạm (`No-Show` / hủy muộn) cần có dấu vết xác nhận rõ ràng của nhân viên thay vì âm thầm mất dấu.

---

## 3. Thiết kế nghiệp vụ đặt bàn & đặt nhiều bàn cho VinDining

### 3.1. Mô hình dữ liệu (tương thích ngược 100%)
Giữ nguyên `Reservation.TableId` làm **bàn chính (Primary Table)** để không phá vỡ các luồng `Order`, `Invoice`, `Feedback` và các test hiện có; bổ sung bảng trung gian `ReservationTables`:

| Cột | Kiểu | Ý nghĩa |
| :--- | :--- | :--- |
| `ReservationId` | `Guid` (PK, FK → `Reservations`) | Đơn đặt bàn |
| `TableId` | `Guid` (PK, FK → `Tables`) | Bàn được phân bổ trong đơn |
| `IsPrimary` | `bool` | Đánh dấu bàn chính (khớp `Reservation.TableId`) |

- Migration tự động backfill toàn bộ các bản ghi `Reservations` cũ vào `ReservationTables` với `IsPrimary = 1`.
- Mọi truy vấn kiểm tra trùng lịch (`GetAvailableSlotGroupsAsync`, `GetAvailableTimeSlotsAsync`, `CreateReservationAsync`, `ProcessVnPayIpnDetailedAsync`, `ResolveSafeTableStatusAfterReleaseAsync`, `AdminTableService`, `TableService`) đều kiểm tra trên **cả `Reservation.TableId` lẫn `ReservationTables`**.

### 3.2. Quy tắc chọn nhiều bàn (Multi-Table Rules)
1. **Cùng khu vực (`Same Zone`)**: Tất cả bàn trong 1 đơn đặt bàn bắt buộc thuộc cùng một `TableZone` (`MainHall`, `VIP` hoặc `Balcony`).
2. **Giới hạn số bàn trực tuyến**: Tối đa **4 bàn / đơn đặt trực tuyến** (`1 <= TableIds.Count <= 4`) và số bàn không vượt quá số khách (`TableIds.Count <= PartySize`). Đoàn lớn hơn (> 20 khách hoặc > 4 bàn) liên hệ trực tiếp quản lý để xếp tiệc.
3. **Tổng sức chứa hợp lệ**: $\sum \text{Capacity} \ge \text{PartySize}$.
4. **Quy mô đoàn hỗ trợ trực tuyến**: Mở rộng từ `1–10` khách lên **`1–20` khách**.
5. **Chế độ chọn bàn thông minh trên FE**:
   - **Mặc định (1 bàn)**: Nếu khu vực còn bàn đơn đủ sức chứa cho `PartySize`, khách chọn 1 bàn như bình thường; có thêm công tắc **"Đặt nhiều bàn / Ghép bàn"** nếu khách chủ động muốn tách/ghép nhiều bàn cạnh nhau.
   - **Tự động kích hoạt chế độ ghép bàn**: Nếu không có bàn đơn nào đủ chỗ (ví dụ 6 khách ở Ban công, hoặc 12 khách ở Sảnh chính) nhưng tổng sức chứa các bàn trống trong khu vực (tối đa 4 bàn) đủ chỗ, giao diện tự động mở chế độ chọn nhiều bàn và cung cấp nút **"Gợi ý ghép bàn"** (chọn tổ hợp ít bàn nhất, ít dư ghế nhất và gần nhau nhất theo tọa độ `(PosX, PosY)`).

### 3.3. Khóa nguyên tử, Đặt cọc & Chống Deadlock
- **Khóa đồng thời (`TableConcurrencyLock.AcquireManyAsync`)**: Toàn bộ tập `TableId` trong đơn được sắp xếp tăng dần theo `Guid` trước khi acquire `SemaphoreSlim`, đảm bảo **không bao giờ xảy ra deadlock** ngay cả khi 2 khách cùng đặt hai tổ hợp bàn giao nhau (ví dụ khách A đặt `B03 + B04`, khách B đặt `B04 + B05`).
- **1 mã đặt bàn – 1 khoản cọc duy nhất**:
  - Đặt bàn thường: `500.000 VNĐ × PartySize`.
  - Đặt kèm Set Menu: `30% × Giá Set Menu × PartySize`.
  - Thời hạn giữ chỗ thanh toán: **17 phút** áp dụng đồng bộ lên toàn bộ các bàn trong đơn.
- **Tách biệt trạng thái mặt sàn & khung giờ**:
  - Chỉ gắn `TableStatus = LockedForPayment` / `Reserved` lên mặt sàn khi đơn rơi vào cửa sổ phục vụ gần (trong 12 giờ tới hoặc trong ngày).
  - Các đơn đặt cho ngày khác không làm khóa bàn của ngày hôm nay; việc kiểm tra trống/bận dựa hoàn toàn vào giao nhau khung giờ `[ReservationTime, ReservationTime + DurationMinutes)`.

### 3.4. Vòng đời đơn đặt bàn, Hủy, No-Show & Check-in nhiều bàn
- **Hủy đơn (`CancelReservationAsync`)**:
  - Hủy trước giờ hẹn $\ge 4$ tiếng: hoàn `100%` cọc qua VNPAY.
  - Hủy $< 4$ tiếng: cảnh báo mất cọc (chỉ hủy khi khách xác nhận `ConfirmForfeit = true`).
  - Tự động giải phóng trạng thái an toàn (`ResolveSafeTableStatusAfterReleaseAsync`) và phát sự kiện SignalR cho **tất cả các bàn** trong đơn.
- **Vắng mặt (`MarkNoShowAsync`)**:
  - Chỉ cho phép sau **15 phút ân hạn** kể từ `ReservationTime`; tịch thu cọc và giải phóng đồng loạt mọi bàn thuộc đơn.
- **Hết hạn giữ chỗ (`ExpiredReservationLockService`)**:
  - Sau 17 phút chưa thanh toán cọc, worker quét và giải phóng nguyên tử toàn bộ các bàn trong đơn.
- **Check-in nhận bàn (`TableService.CheckInReservationAsync`)**:
  - Thu ngân / Phục vụ tra cứu bằng `BookingCode` hoặc SĐT (bấm từ bất kỳ bàn nào thuộc đơn).
  - Hệ thống khóa đồng thời toàn bộ bàn của đơn, kiểm tra tổng sức chứa $\sum \text{Capacity} \ge \text{PartySize}$ và đảm bảo không bàn nào đang `Occupied` / `PaymentPending` / `Cleaning`.
  - Chuyển **tất cả bàn trong đơn** sang `Occupied`, phân bổ `CurrentGuestCount` tương ứng và phát SignalR cho từng bàn.
  - Nếu có đặt trước Set Menu, hệ thống tự động mở **1 `Order` duy nhất trên bàn chính** (chứa đủ suất cho toàn đoàn `PartySize`), đảm bảo 1 hóa đơn & 1 lần cấn trừ tiền cọc.

---

## 4. Kế hoạch triển khai Code (BE + FE)

### Backend (.NET / EF Core)
1. Thêm entity `ReservationTable`, cấu hình `ReservationTableConfiguration`, cập nhật `Reservation`, `Table`, `ApplicationDbContext`, `IApplicationDbContext`, và tạo EF Core Migration kèm SQL backfill.
2. Cập nhật `ReservationDtos.cs`: thêm `TableIds` vào `CreateReservationDto`; thêm `TableIds`, `TableNumbers`, `CombinedCapacity` vào `ReservationDetailDto`; thêm `IsCombinable` vào `SlotTableAvailabilityDto` và `TotalAvailableCapacity`, `CanAccommodateParty` vào `AvailableSlotGroupDto`.
3. Cập nhật `ReservationService.cs`, `ExpiredReservationLockService.cs`, `RefundService.cs`, `TableService.cs`, `AdminTableService.cs` để hỗ trợ đầy đủ khóa đa bàn, kiểm tra trùng lịch đa bàn, hiển thị sơ đồ bàn (`GetFloorPlanAsync`, `GetTableByIdAsync`) và check-in đa bàn.
4. Bổ sung unit tests trong `ReservationAndPaymentTests.cs` cho luồng đặt nhiều bàn (tạo đơn, khóa nguyên tử, trùng bàn thành phần, sai khu vực, IPN xác nhận, hủy đơn, hết hạn 17 phút, check-in nhiều bàn).

### Frontend (React / TypeScript)
1. Cập nhật `types/reservation.ts` và `services/api/normalize.ts` cho các trường đa bàn (`tableIds`, `tableNumbers`, `combinedCapacity`, `isCombinable`, `canAccommodateParty`).
2. Cập nhật `bookingState.ts`, `BookingStepTimeZone.tsx` (hỗ trợ đến 20 khách, đếm khả năng đáp ứng theo cả bàn đơn & ghép bàn), `BookingStepTable.tsx`, `GuestRoomPlan.tsx` (chế độ chọn nhiều bàn + gợi ý tổ hợp tối ưu + thanh tiến độ số ghế), `BookingSummaryCard.tsx`, `BookingPage.tsx`.
3. Cập nhật `LookupReservationPage.tsx`, `CheckInLookupPage.tsx`, `CheckInSheet.tsx`, `CashierCheckInPage.tsx` hiển thị rõ danh sách bàn đã đặt (ví dụ `B03 + B04 · 8 ghế`) và hỗ trợ check-in đoàn nhiều bàn mượt mà.
