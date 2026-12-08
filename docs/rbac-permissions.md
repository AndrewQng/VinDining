# Ma trận quyền RBAC

Tài liệu này chuẩn hóa các quyền nghiệp vụ của nhân viên nội bộ theo vai trò trong API. `Admin` là vai trò có toàn bộ quyền. JWT claim dùng `Admin`; `Manager` chỉ xuất hiện ở `userProfile` và là giá trị role đầu vào được chấp nhận để tương thích, không phải một tập quyền riêng.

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
- Theo ma trận đề xuất của #5, Waitstaff và Cashier cùng có quyền vận hành bàn/đặt bàn ở mức cần thiết (`table.checkin`, `table.status`, `reservation.read`, `reservation.noshow`), nhưng chỉ Waitstaff thao tác luồng phục vụ và order; chỉ Cashier thao tác in và tất toán hóa đơn. Expediter không có quyền xem danh sách đặt bàn hoặc ghi nhận no-show; Cashier không có quyền `invoice.request`.
- Trạng thái hiện tại của controller còn rộng hơn ma trận đề xuất: `ReservationController` cho phép Expediter xem danh sách/ghi nhận no-show và `InvoiceController` cho phép Cashier gửi request-checkout. Đây là các khác biệt #5 sẽ được siết theo catalog quyền.
- Expediter chỉ nhận quyền tại quầy Pass (`pass.read`, `item.serve`, `item.remake`), không nhận quyền tạo/sửa order hay thu ngân.
- Nhóm quản trị (`menu.manage`, `staff.manage`, `table.configure`, `refund.manage`, `report.read`, `feedback.read`) chỉ dành cho Admin. Mã `Manager` trong API được ánh xạ về Admin để duy trì tương thích.
- Ma trận mô tả phạm vi nghiệp vụ; `[Authorize]` ở controller và kiểm tra quyền trong service vẫn là lớp thực thi cuối cùng.

## Căn cứ

- [Báo cáo phân tích hệ thống, §1.2](Diagram/BAO_CAO_PHAN_TICH_HE_THONG.md#12-ma-trận-phân-quyền-chức-năng-rbac): vai trò và phạm vi use case.
- `backend/src/API/Controllers`: các thuộc tính `[Authorize(Roles = ...)]` trên Order, Table, Reservation, Invoice, ServiceCall và nhóm Admin.
- `backend/src/API/Services/AuthService.cs` (dòng 98–113): JWT claim là `Admin`; `userProfile` hiển thị `Manager` cho Admin. Role input `Manager` được chấp nhận và ánh xạ tương thích; các thuộc tính `[Authorize]` hiện cũng chấp nhận chuỗi `Manager` ở những endpoint tương ứng.
- `backend/src/API/Models/Enums/StaffRole.cs` và `backend/src/API/Program.cs`: enum vai trò và xử lý bí danh `Manager`.
