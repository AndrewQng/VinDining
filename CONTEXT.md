# VinDining — Domain Context & Ubiquitous Language

Tài liệu định nghĩa ngôn ngữ chung (Ubiquitous Language) và quy tắc nghiệp vụ cốt lõi cho hệ thống Quản lý nhà hàng Fine Dining **VinDining**.

## Language

**Guest**:
Thực khách đặt bàn trực tuyến (không cần tài khoản) hoặc dùng bữa tại nhà hàng, bao gồm cả khách đến trực tiếp (walk-in).
_Tránh dùng_: Client, User, Account, Khách vãng lai

**Reservation**:
Lịch đặt bàn trước của Thực khách cho một ngày, khung giờ phục vụ (thời lượng mặc định 120 phút), phân khu (`MainHall`, `VIP`, `Balcony`), số lượng khách (1–20 khách) và từ 1 đến 4 bàn trong cùng phân khu (`ReservationTables`). Tra cứu hoặc hủy bằng `BookingCode` kèm số điện thoại đã đăng ký.
_Tránh dùng_: Booking, Appointment, Lịch hẹn

**Deposit**:
Khoản tiền cọc bắt buộc phải thanh toán trước qua VNPAY hoặc VietQR trong thời hạn giữ chỗ **17 phút** (15 phút thanh toán + 2 phút ân hạn) để xác nhận giữ bàn:
- Đặt bàn tiêu chuẩn: `500.000 ₫ × số khách`.
- Đặt kèm Set Menu: `30% × giá Set Menu × số khách`.
- Khách walk-in không cần đặt cọc.
_Tránh dùng_: Pre-auth, Down-payment, Tiền ứng

**Table**:
Vị trí bàn ăn vật lý trong nhà hàng với sức chứa, phân khu (`MainHall`, `VIP`, `Balcony`), tọa độ sơ đồ (`PosX`, `PosY`), mã QR định danh và 6 trạng thái thời gian thực: `Available`, `LockedForPayment`, `Reserved`, `Occupied`, `PaymentPending`, `Cleaning`.
_Tránh dùng_: Seat, Spot, Chỗ ngồi

**MenuItem**:
Món ăn hoặc đồ uống riêng lẻ kèm đơn giá và định mức thời gian chế biến (Prep SLA), có thể gọi lẻ trong thực đơn A La Carte hoặc đóng vai trò món thành phần trong `TastingMenu`. Ghi chú món ăn là văn bản tự do thuần túy (`Ghi chú`), không có trường hay cảnh báo dị ứng.
_Tránh dùng_: Đĩa, Món con

**TastingMenu**:
Gói thực đơn trải nghiệm trọn gói (Set Menu) gồm các Course cố định với giá trọn gói theo khách; có thể đặt trước ngay khi tạo Reservation hoặc gọi tại bàn.
_Tránh dùng_: Combo, Set meal, Suất ăn

**Course**:
Phân đoạn món ăn theo trình tự phục vụ Fine Dining (`Appetizer` / Khai vị, `MainCourse` / Món chính, `Dessert` / Tráng miệng, `Beverage` / Đồ uống). Toàn bộ đồ uống đi cùng lượt đầu (`Course 1`).
_Tránh dùng_: Phần ăn, Mâm, Đợt món

**CourseFiring**:
Lệnh kích hoạt chế biến phân đoạn món kế tiếp do Waitstaff phát đi trên Mobile POS dựa trên nhịp dùng bữa thực tế của Guest (thường khi khách dùng 60–70% Course hiện tại).
_Tránh dùng_: Hối bếp, Báo nấu, Next dish

**Order**:
Đơn gọi món đang hoạt động gắn liền với một bàn chính đang phục vụ (`Occupied`). Chỉ do Waitstaff khởi tạo và cập nhật (hoặc tự động khởi tạo kèm Course 1 khi check-in đơn đặt trước Set Menu).
_Tránh dùng_: Cart, Purchase, Giỏ hàng

**KitchenKDS**:
Màn hình điều phối chế biến gắn tường tại bếp (`/kds`), không yêu cầu đăng nhập, chỉ hiển thị rảnh tay (Hands-free) các vé món qua SignalR và bộ đếm SLA (cảnh báo ở 80%, quá hạn trên 100%). Bếp không thao tác đổi trạng thái dữ liệu trên KDS (chỉ có nút phân trang khi đầy bảng).
_Tránh dùng_: Kitchen Printer, Máy in bếp, Màn hình chạm bếp

**CashierPrinter**:
Máy in nhiệt khổ 80mm đặt tại quầy Thu ngân để in phiếu tạm tính và hóa đơn kèm mã VietQR thanh toán và mã QR khảo sát sau bữa ăn.
_Tránh dùng_: Máy in hóa đơn tại bàn, POS printer tại bàn

**EMenu**:
Giao diện Web chỉ xem (View-Only) mở trên điện thoại của Guest khi quét mã QR tại bàn (`/menu/:qrCode`). Chỉ mở khóa khi bàn ở trạng thái `Occupied` hoặc `PaymentPending`; hiển thị Set Menu, A La Carte (đồng bộ trạng thái tạm hết món theo thời gian thực) và 3 nút yêu cầu hỗ trợ (`Gọi phục vụ`, `Châm nước`, `Đổi dụng cụ`). Guest không thể tự gửi Order xuống bếp từ EMenu.
_Tránh dùng_: Digital Display cố định tại bàn, Tablet gắn chết tại bàn

**NoShow**:
Trạng thái Reservation bị đánh dấu khi Guest không có mặt sau **15 phút ân hạn** kể từ giờ hẹn, do Waitstaff, Cashier hoặc Admin chủ động xác nhận (không tự động hủy để giữ linh hoạt khi khách báo trễ), dẫn đến tịch thu Deposit và giải phóng các bàn liên quan.
_Tránh dùng_: Bùng bàn, Hủy muộn, Quá giờ

**Cancellation**:
Yêu cầu hủy Reservation trước khi check-in. Hủy trước giờ hẹn tối thiểu **4 giờ** được hoàn 100% Deposit tự động; hủy dưới **4 giờ** sẽ giữ lại 100% Deposit (Admin có thể xét duyệt hoàn cọc ngoại lệ trong trường hợp bất khả kháng).
_Tránh dùng_: Xóa lịch, Rút cọc

**Staff**:
Nhân sự nội bộ xác thực bằng JWT Bearer và phân quyền động theo catalog 24 quyền RBAC trong CSDL, gồm đúng 4 vai trò:
- **Waitstaff** (Phục vụ): Sơ đồ bàn, check-in/walk-in, độc quyền tạo/cập nhật Order, kích hoạt `CourseFiring`, đổi/gộp bàn, yêu cầu thanh toán và xử lý thông báo từ quầy Pass / QR E-Menu.
- **Expediter** (Điều phối viên quầy Pass): Kiểm soát chất lượng đĩa món tại quầy Pass, có thẩm quyền xác nhận ra món (`Served`) hoặc yêu cầu làm lại (`Remake`), xem lịch sử ra món.
- **Cashier** (Thu ngân): Check-in tại quầy, quản lý hàng đợi thanh toán, in phiếu tạm tính 80mm, quyết toán Invoice và cập nhật trạng thái bàn sau thanh toán.
- **Admin** (Quản lý / hiển thị `Manager` trên hồ sơ UI): Toàn quyền quản trị thực đơn, sơ đồ bàn & mã QR, duyệt hoàn cọc ngoại lệ, quản lý tài khoản nhân sự, xem báo cáo doanh thu và phản hồi khách hàng.
_Tránh dùng_: Host, Server, Waiter, Chef, Bartender, Checkfood, Tiếp thực

**Remake**:
Lệnh yêu cầu bếp chế biến lại món ăn do Expediter kích hoạt tại quầy Pass kèm lý do khi đĩa món chưa đạt chuẩn chất lượng. Món được đẩy vào làn ưu tiên `Làm lại` trên KDS.
_Tránh dùng_: Nấu lại, Sửa món, Trả đĩa

**Invoice**:
Chứng từ quyết toán cuối cùng cho một Order sau khi khách dùng bữa, gồm:
- `Subtotal`: Tổng tiền các món đã phục vụ (`Served`).
- `ServiceCharge`: `5% × Subtotal`.
- `VatAmount`: `10% × (Subtotal + ServiceCharge)`.
- `TotalAmount`: `Subtotal + ServiceCharge + VatAmount`.
- `AmountDue`: `MAX(0, TotalAmount - DeductedDeposit)` (tiền cọc là mức chi tối thiểu, không hoàn tiền thừa tại bàn nếu hóa đơn nhỏ hơn tiền cọc).

## Relationships

- Một **Reservation** thuộc về một **Guest**, giữ từ 1 đến 4 **Table** trong cùng phân khu (`ReservationTables`, với 1 bàn chính) và chỉ có đúng 1 **Deposit**.
- Một **Reservation** chuyển từ `Pending` sang `Confirmed` khi **Deposit** được xác nhận thành công qua VNPAY IPN hoặc VietQR callback trong vòng 17 phút; quá 17 phút đơn bị hủy hết hạn và các bàn liên quan được giải phóng nguyên tử.
- Khi check-in **Reservation**, tất cả các bàn thuộc đơn chuyển sang `Occupied` và dùng chung 1 **Order** (và 1 **Invoice** cấn trừ 1 **Deposit**) gắn tại bàn chính. Nếu đơn có đặt trước **TastingMenu**, hệ thống tự động tạo Order và bắn ngay Course 1 xuống bếp.
- Một **Order** chỉ khởi tạo/cập nhật bởi **Waitstaff** (hoặc tự động khi check-in Set Menu). Đồ uống được gom vào **Course 1**; các Course tiếp theo giữ ở `Hold` cho đến khi Waitstaff phát tín hiệu **CourseFiring**.
- Chỉ **Expediter** (hoặc **Admin**) xác nhận `Served` hoặc kích hoạt **Remake** tại quầy Pass; xác nhận ra món gửi thông báo thời gian thực cho Waitstaff.
- Trước khi chốt **Invoice**, Waitstaff yêu cầu thanh toán (`Table` chuyển sang `PaymentPending`, khóa sửa Order) và phải có món đã phục vụ, không còn món dở dang ở trạng thái `Hold` hoặc `Preparing`.
- Sau khi **Cashier** quyết toán **Invoice**, hệ thống sinh `SurveyToken` cho khảo sát sau bữa ăn và chuyển **Table** sang `Cleaning`; nhân viên chuyển bàn về `Available` sau khi dọn xong.

## Flagged Rules & Decisions

- **Bị loại bỏ hoàn toàn (không bao giờ bổ sung)**: quầy Bar / Bartender; trường hoặc cảnh báo dị ứng thực phẩm; màn hình cố định tại bàn (`TableDisplay`, theo ADR 0004); khách tự đặt món từ QR E-Menu; máy in giấy trong bếp; tài khoản đăng nhập cho khách (Zero Onboarding).
- **Khách đến trực tiếp (Walk-in)**: Vẫn là thực thể **Guest**. **Waitstaff** hoặc **Cashier** mở bàn trực tiếp từ trạng thái `Available` sang `Occupied` không cần `Reservation` hay `Deposit`.
- **Chi tiêu tối thiểu (Minimum Spend)**: Nếu tổng hóa đơn thấp hơn khoản cọc đã nộp, số tiền còn phải trả là `0 ₫` (`MAX(0, Total - Deposit)`), không phát sinh hoàn cọc thừa tại bàn.
- **Đặt nhiều bàn (Multi-Table)**: Hỗ trợ tối đa 4 bàn cùng phân khu cho đoàn tới 20 khách, dùng khóa bi quan theo thứ tự `TableId` tăng dần (`TableConcurrencyLock`) để chống deadlock.
