# Kiểm thử backend và đo code coverage

Từ thư mục gốc của VinDining, chạy toàn bộ solution bằng .NET SDK hỗ trợ `net9.0`. Các ca mới dùng xUnit, Moq và dữ liệu riêng cho từng test. Không cần khởi động API hoặc SQL Server.

```powershell
dotnet test backend/Restaurant.sln --collect:"XPlat Code Coverage" --results-directory backend/TestResults
```

Sau khi test kết thúc, xem số ca pass/fail/skip trong terminal. Phần `Attachments` in đường dẫn chính xác tới `coverage.cobertura.xml` của lần chạy. Trong PowerShell, có thể đọc nhanh tỷ lệ dòng và nhánh đã chạy của assembly API bằng đường dẫn đó.

```powershell
$reportPath = Read-Host "Đường dẫn coverage.cobertura.xml trong Attachments"
[xml]$report = Get-Content -LiteralPath $reportPath -Raw
$report.coverage.packages.package |
    Where-Object name -eq 'API' |
    Select-Object name, 'line-rate', 'branch-rate'
```

| Nhóm test | Hành vi được kiểm tra |
| --- | --- |
| `InvoiceAmountsTests` | Phí dịch vụ 5%, VAT 10% trên tiền món cộng phí, làm tròn đến đồng và số còn phải trả khi cọc bằng hoặc vượt tổng. |
| `StaffStatusTests` | Khóa tài khoản nhân viên thu hồi phiên và ghi một lần. Quản lý tự khóa bị từ chối trước khi ghi. Mỗi ca dùng một kho EF InMemory riêng. |
| `ReservationControllerTests` | Kiểu DTO và HTTP 200/201, callback sai chữ ký trả 400, mã đặt bàn không tồn tại được middleware chuyển thành phản hồi JSON 404. |
