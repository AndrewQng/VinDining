# Kiểm thử Backend & Đo Code Coverage

Bộ kiểm thử backend gồm **20 file test (150 ca kiểm thử xUnit)** dùng Moq, EF Core InMemory và `WebApplicationFactory`. Không cần khởi động API hoặc SQL Server để chạy bộ test này.

> **Quy trình Test-Case-First**: Trước khi thêm hoặc sửa test tự động, cập nhật trước kịch bản test case (ID, đầu vào, kết quả kỳ vọng) tại [docs/TEST_CASES.md](../../../docs/TEST_CASES.md).

## Chạy kiểm thử & thu thập coverage

Từ thư mục gốc của repository:

```bash
# Chạy nhanh toàn bộ 150 tests
dotnet test backend/Restaurant.sln --nologo -v minimal

# Chạy kèm Cobertura coverage (giống GitHub Actions CI)
dotnet test backend/Restaurant.sln \
  --collect:"XPlat Code Coverage" \
  --results-directory backend/TestResults
```

Đọc nhanh tỷ lệ line/branch coverage của assembly `API` (PowerShell):

```powershell
$reportPath = Read-Host "Đường dẫn coverage.cobertura.xml trong Attachments"
[xml]$report = Get-Content -LiteralPath $reportPath -Raw
$report.coverage.packages.package |
    Where-Object name -eq 'API' |
    Select-Object name, 'line-rate', 'branch-rate'
```

## Danh sách các nhóm kiểm thử (20 file / 150 tests)

| File kiểm thử | Phạm vi kiểm tra |
| :--- | :--- |
| `AuthServiceTests.cs` | Đăng nhập JWT, mật khẩu sai, tài khoản khóa/không tồn tại, refresh token, `JWT_SECRET` production guard. |
| `StaffStatusTests.cs` | Khóa tài khoản nhân viên thu hồi phiên (ghi DB 1 lần); chặn quản lý tự khóa chính mình. |
| `PermissionServiceUnitTests.cs` | Kiểm tra `PermissionService` và `PermissionAuthorizationHandler`, cache theo phạm vi HTTP request. |
| `PermissionAuthorizationTests.cs` | Thu hồi quyền động phản ánh ngay trên JWT đang dùng; reseed không khôi phục quyền đã thu hồi. |
| `Rbac/RbacAuthAndPolicyIntegrationTests.cs` | Kiểm thử tích hợp HTTP `401`/`403` cho xác thực và policy chung (`RbacWebApplicationFactory`). |
| `Rbac/RbacReservationAndTableIntegrationTests.cs` | Ma trận quyền RBAC cho đặt bàn, check-in, no-show, chuyển/gộp bàn. |
| `Rbac/RbacOrderAndKitchenIntegrationTests.cs` | Ma trận quyền RBAC cho tạo/sửa Order, Course Firing, KDS ẩn danh và quầy Pass (`serve`/`remake`). |
| `Rbac/RbacInvoiceAndBillingIntegrationTests.cs` | Ma trận quyền RBAC tách biệt `invoice.request` (Waitstaff) với `invoice.read`/`print`/`settle` (Cashier). |
| `Rbac/RbacAdminAndManagementIntegrationTests.cs` | Ma trận quyền RBAC cho các API quản trị thực đơn, sơ đồ bàn, nhân sự, hoàn cọc và báo cáo. |
| `TableControllerProjectionTests.cs` | Ẩn chi tiết đặt bàn/nhân viên với khách ẩn danh và hiển thị đủ cho nhân viên có `reservation.read`. |
| `ReservationAndPaymentTests.cs` | Cọc tiêu chuẩn & Set Menu, đặt nhiều bàn cùng khu, khóa đồng thời chống deadlock, VNPAY IPN, hết hạn 17 phút, hủy 4 giờ. |
| `ReservationControllerTests.cs` | Mã HTTP `200`/`201`/`400`/`401`/`404`, kiểm tra SĐT chủ đơn, chặn `confirm-deposit` ngoài Dev/Test, sai chữ ký callback. |
| `OperationsOrderAndBillingTests.cs` | Luồng Order, Course Firing, Pass RBAC, Remake, SLA, QR E-Menu/ServiceCall, khóa đăng nhập và cấn trừ cọc. |
| `InvoiceAmountsTests.cs` | Phí dịch vụ 5%, VAT 10% trên (Subtotal + Phí), làm tròn VNĐ và quy tắc `MAX(0, Total - Deposit)`. |
| `ClosedLoopIntegrationTests.cs` | Kiểm thử tích hợp khép kín HTTP từ đặt bàn, check-in Set Menu tự tạo Order, thanh toán đến khảo sát đánh giá. |
| `DatabaseSeederTests.cs` | Xác minh `DatabaseSeeder` chỉ nạp dữ liệu nền sạch (15 bàn, 9 món, 4 Set Menu, 4 nhân viên, 0 đơn mẫu). |
| `DbContextModelTests.cs` | Kiểm tra ánh xạ bảng EF Core, khóa ngoại, unique index và composite performance index. |
| `DbContextCrudTests.cs` | Kiểm tra thao tác CRUD, tự động điền `CreatedAt`, cascade delete và luồng dữ liệu Set Menu/hủy/hoàn cọc. |
| `DomainEntityTests.cs` | Kiểm tra giá trị khởi tạo mặc định của các Domain Entity. |
| `GlobalExceptionMiddlewareTests.cs` | Ánh xạ mọi ngoại lệ nghiệp vụ và đồng thời sang đúng mã HTTP JSON (`400`/`401`/`403`/`404`/`409`/`500`). |
