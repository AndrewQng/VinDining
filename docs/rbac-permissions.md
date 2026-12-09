# Ma trận quyền RBAC

Tài liệu này chuẩn hóa các quyền nghiệp vụ của nhân viên nội bộ theo vai trò trong API và catalog quyền được thực thi từ dữ liệu DB. Bảng dưới là ma trận quyền mặc định; `Admin` mặc định được cấp toàn bộ quyền. JWT claim dùng `Admin`; `Manager` chỉ xuất hiện ở `userProfile` và được `PermissionService` chuẩn hóa về `Admin` để tương thích, không phải một tập quyền riêng.

## Ma trận quyền

Ký hiệu `✓` là được cấp; `—` là không thuộc phạm vi vai trò. Admin được cấp mọi quyền.

| Quyền | Ý nghĩa ngắn | Admin | Waitstaff | Expediter | Cashier |
| --- | --- | :---: | :---: | :---: | :---: |
| `order.read` | Đọc order | ✓ | ✓ | ✓ | ✓ |
| `table.checkin` | Check-in bàn | ✓ | ✓ | — | ✓ |
| `table.status` | Xem/cập nhật trạng thái bàn | ✓ | ✓ | — | ✓ |
| `reservation.read` | Xem đặt bàn | ✓ | ✓ | — | ✓ |
| `reservation.noshow` | Ghi nhận khách vắng | ✓ | ✓ | — | ✓ |
| `table.transfer` | Chuyển bàn | ✓ | ✓ | — | — |
| `table.merge` | Gộp bàn | ✓ | ✓ | — | — |
| `order.create` | Tạo order | ✓ | ✓ | — | — |
| `order.update` | Sửa order | ✓ | ✓ | — | — |
| `course.fire` | Kích hoạt course | ✓ | ✓ | — | — |
| `servicecall.handle` | Xử lý gọi phục vụ | ✓ | ✓ | — | — |
| `invoice.request` | Gửi yêu cầu tính tiền | ✓ | ✓ | — | — |
| `item.serve` | Xác nhận ra món | ✓ | — | ✓ | — |
| `item.remake` | Yêu cầu làm lại món | ✓ | — | ✓ | — |
| `pass.read` | Xem quầy Pass | ✓ | — | ✓ | — |
| `invoice.read` | Xem hóa đơn | ✓ | — | — | ✓ |
| `invoice.print` | In phiếu tạm tính | ✓ | — | — | ✓ |
| `invoice.settle` | Tất toán hóa đơn | ✓ | — | — | ✓ |
| `menu.manage` | Quản trị thực đơn | ✓ | — | — | — |
| `staff.manage` | Quản trị nhân sự | ✓ | — | — | — |
| `table.configure` | Cấu hình sơ đồ bàn | ✓ | — | — | — |
| `refund.manage` | Quản lý hoàn tiền | ✓ | — | — | — |
| `report.read` | Xem báo cáo | ✓ | — | — | — |
| `feedback.read` | Xem phản hồi | ✓ | — | — | — |

## Nguyên tắc cấp quyền

- Quyền dùng chung tối thiểu là `order.read`; mọi vai trò nhân viên được đọc order.
- Theo ma trận của #4, Waitstaff và Cashier cùng có quyền vận hành bàn/đặt bàn ở mức cần thiết (`table.checkin`, `table.status`, `reservation.read`, `reservation.noshow`), nhưng chỉ Waitstaff thao tác luồng phục vụ và order; chỉ Cashier thao tác in và tất toán hóa đơn. Expediter không có quyền xem danh sách đặt bàn hoặc ghi nhận no-show; Cashier không có quyền `invoice.request`.
- Các controller đã dùng policy theo catalog quyền (`[Authorize(Policy = "Permission:<code>")]`); phạm vi thực thi hiện tại được siết theo ma trận bốn vai trò này.
- Expediter chỉ nhận quyền tại quầy Pass (`pass.read`, `item.serve`, `item.remake`), không nhận quyền tạo/sửa order hay thu ngân.
- Nhóm quản trị (`menu.manage`, `staff.manage`, `table.configure`, `refund.manage`, `report.read`, `feedback.read`) chỉ dành cho Admin. Mã `Manager` trong API được ánh xạ về Admin để duy trì tương thích.
- Khách tra cứu hoặc hủy đặt bàn bằng mã đặt bàn và số điện thoại đã đăng ký. API xác nhận cọc trực tiếp cũng đối chiếu số điện thoại trước khi cập nhật bản ghi và chỉ hoạt động ở môi trường `Development`/`Testing`.
- Màn hình KDS Bếp gắn tường (`/kds`) sử dụng `GET /api/orders/kitchen/pending` ở chế độ `[AllowAnonymous]` theo thiết kế không đăng nhập; lịch sử quầy Pass (`GET /api/orders/pass/history`) và các thao tác ra món/làm lại vẫn yêu cầu quyền `pass.read` / `item.serve` / `item.remake`.
- Sơ đồ và thông tin cơ bản của bàn được cung cấp công khai. API chỉ trả thông tin đặt bàn kèm theo cho nhân viên có `reservation.read`, và thông tin đơn món cho nhân viên có `order.read`.
- Ma trận mô tả phạm vi nghiệp vụ; policy ở controller và kiểm tra quyền trong service vẫn là lớp thực thi cuối cùng. Permission lookup chỉ cache grant của role trong một HTTP request; request tiếp theo đọc lại các grant đã commit trong DB, ngay cả khi dùng cùng JWT. Quyền mặc định/seed chỉ là giá trị khởi tạo; reseed không khôi phục các liên kết quyền đã bị thu hồi sau khi restart.

## Căn cứ

- [Báo cáo phân tích hệ thống, §1.2](Diagram/BAO_CAO_PHAN_TICH_HE_THONG.md#12-ma-trận-phân-quyền-chức-năng-rbac): vai trò và phạm vi use case.
- `backend/src/API/Controllers`: các thuộc tính `[Authorize(Policy = "Permission:<code>")]` trên Order, Table, Reservation, Invoice, ServiceCall và các nhóm quản trị.
- `backend/src/API/Services/PermissionService.cs` và `backend/src/API/Authorization/PermissionAuthorization.cs`: JWT claim là `Admin`; `userProfile` hiển thị `Manager` cho Admin; `Manager` được chuẩn hóa về `Admin` khi tra cứu policy.
- `backend/src/API/Models/Enums/StaffRole.cs` và `backend/src/API/Program.cs`: enum vai trò và xử lý bí danh `Manager`.
