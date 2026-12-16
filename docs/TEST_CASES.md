# Đặc tả test case của VinDining

Tài liệu này ghi lại các kịch bản kiểm thử nghiệp vụ và kỹ thuật của VinDining. Thành viên viết rõ điều kiện đầu vào, thao tác, kết quả mong đợi cùng các trường hợp biên hoặc lỗi tại đây trước khi giao AI viết hay cập nhật mã test tự động bằng xUnit, Vitest và Playwright.

## 1. Quy trình viết test

1. Khi thêm chức năng mới hoặc sửa lỗi, bổ sung dòng test case (`TC-<MODULE>-<NN>`) vào bảng tương ứng, ghi rõ kịch bản, đầu vào và kết quả kỳ vọng cho cả luồng chính, giá trị biên và trường hợp bị từ chối quyền.
2. Yêu cầu coding agent đọc `docs/TEST_CASES.md` và `CONTEXT.md` để viết hoặc cập nhật mã kiểm thử trong `backend/tests/UnitTests/`, `frontend/src/**/*.test.ts` hoặc `frontend/e2e/`.
3. Chạy kiểm thử tại máy (`dotnet test`, `npm --prefix frontend run test`) và xác nhận toàn bộ bài kiểm thử đều đạt trên GitHub Actions (`.github/workflows/ci-cd.yml`).

## 2. Phạm vi kiểm thử hiện tại

| Tầng kiểm thử | Công cụ | Vị trí | Số lượng | Chạy trong CI? |
| :--- | :--- | :--- | :--- | :---: |
| Backend Unit & Integration | xUnit, Moq, EF InMemory, `WebApplicationFactory` | `backend/tests/UnitTests/` (20 file test) | 150 tests (API coverage: 31.56% lines, 60.72% branches) | Có (`ci-cd.yml`) |
| RBAC SQL Server Migration | Windows LocalDB, `sqlcmd` | `.github/workflows/rbac-migration.yml` | 2 lần khởi động kiểm tra tính idempotent, 24 permissions và 48 grants | Có (PR sửa `Data/**`) |
| Frontend Unit | Vitest, jsdom | `frontend/src/**/*.test.ts` (4 file) | 47 tests (kèm `oxlint` và `tsc -b`) | Có (`ci-cd.yml`) |
| Frontend E2E & A11y | Playwright, `@axe-core/playwright` | `frontend/e2e/*.spec.ts` (9 file) | 9 bộ kịch bản theo vai trò, responsive và khả năng truy cập | Thủ công |
| API Regression & Load | Postman / Newman, k6 | `tests/api/` | 28 API requests (7 nhóm) và k6 30 VUs | Thủ công |

## 3. Danh mục test case chi tiết

### 3.1. Xác thực và trạng thái nhân sự (`TC-AUTH`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-AUTH-01` | Đăng nhập thành công với tài khoản hợp lệ | Username và mật khẩu đúng, tài khoản đang hoạt động | Trả về JWT Bearer hợp lệ, refresh token và đúng vai trò | `AuthServiceTests.cs` |
| `TC-AUTH-02` | Đăng nhập thất bại do sai mật khẩu, không tồn tại hoặc bị khóa | Sai mật khẩu, username không tồn tại hoặc `IsActive = false` | Ném `UnauthorizedAccessException` (`401`) và không cấp token | `AuthServiceTests.cs` |
| `TC-AUTH-03` | Khóa tạm tài khoản sau 5 lần đăng nhập sai liên tiếp | Nhập sai mật khẩu 5 lần liên tiếp | Khóa tài khoản 15 phút (`423 Locked`), cho đăng nhập lại khi hết thời gian khóa | `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-AUTH-04` | Làm mới token và lấy hồ sơ người dùng hiện tại | Refresh token hợp lệ hoặc JWT hợp lệ gọi `/api/auth/me` | Cấp cặp token mới; `/api/auth/me` trả đúng thông tin `StaffDto` | `AuthServiceTests.cs` |
| `TC-AUTH-05` | Chặn dùng `JWT_SECRET` mặc định ngoài môi trường Development | Chạy ở môi trường Production mà không đặt biến `JWT_SECRET` | Ưu tiên biến môi trường; từ chối fallback về secret mặc định ở Production | `AuthServiceTests.cs` |
| `TC-AUTH-06` | Quản lý khóa nhân viên khác và chặn tự khóa chính mình | Admin tắt `IsActive` của nhân viên khác, hoặc tắt `IsActive` của chính mình | Khóa người khác thành công và thu hồi phiên (ghi DB 1 lần); tự khóa bị chặn trước khi ghi | `StaffStatusTests.cs` |

### 3.2. Phân quyền động RBAC và bảo vệ dữ liệu (`TC-RBAC`)

Đối chiếu ma trận 24 quyền và 4 vai trò tại [docs/rbac-permissions.md](rbac-permissions.md).

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-RBAC-01` | Kiểm tra `PermissionService` và `PermissionAuthorizationHandler` | Tài khoản có quyền, thiếu quyền hoặc chưa đăng nhập | Có quyền thì cho qua (1 truy vấn mỗi request); thiếu quyền thì từ chối; ẩn danh không truy vấn DB | `PermissionServiceUnitTests.cs` |
| `TC-RBAC-02` | Thu hồi quyền động và giữ nguyên trạng thái khi reseed | Thu hồi 1 quyền trong DB khi JWT vẫn còn hạn, sau đó chạy lại seed | Request mới lập tức nhận `403`; quá trình reseed không khôi phục quyền đã thu hồi | `PermissionAuthorizationTests.cs` |
| `TC-RBAC-03` | Chặn truy cập ẩn danh (`401`) và sai vai trò (`403`) ở nhóm Auth và Policy | Gọi endpoint yêu cầu quyền khi thiếu token hoặc sai vai trò | Trả `401` (kèm `ApiErrorResponse` chuẩn) hoặc `403` đúng theo ma trận | `Rbac/RbacAuthAndPolicyIntegrationTests.cs` |
| `TC-RBAC-04` | Phân quyền đặt bàn, check-in, no-show, chuyển và gộp bàn | Waitstaff, Cashier, Expediter, Admin gọi các API bàn và đặt bàn | Waitstaff và Cashier được gọi `checkin`, `status`, `noshow`; chỉ Waitstaff và Admin được `transfer`, `merge`; Expediter nhận `403` | `Rbac/RbacReservationAndTableIntegrationTests.cs` |
| `TC-RBAC-05` | Phân quyền Order, Course Firing, KDS và quầy Pass | Waitstaff, Expediter, Cashier, Anonymous gọi API Order, KDS và Pass | KDS `kitchen/pending` mở `[AllowAnonymous]`; chỉ Waitstaff và Admin tạo, sửa, fire Order; chỉ Expediter và Admin được gọi `serve`, `remake`, `pass/history` | `Rbac/RbacOrderAndKitchenIntegrationTests.cs`, `OperationsOrderAndBillingTests.cs` |
| `TC-RBAC-06` | Phân quyền yêu cầu tính tiền và quyết toán hóa đơn | Waitstaff, Cashier, Expediter gọi `/api/invoices/*` | Chỉ Waitstaff và Admin gọi `request-checkout`; chỉ Cashier và Admin gọi `preview`, `settle`, `print` | `Rbac/RbacInvoiceAndBillingIntegrationTests.cs` |
| `TC-RBAC-07` | Phân quyền các API quản trị (`/api/admin/*`, `/api/reports/*`) | Anonymous, Waitstaff, Expediter, Cashier và Admin | Chỉ Admin nhận `200`; các vai trò khác nhận `403`; ẩn danh nhận `401` | `Rbac/RbacAdminAndManagementIntegrationTests.cs` |
| `TC-RBAC-08` | Ẩn thông tin nhạy cảm trên API sơ đồ bàn công khai | Người dùng ẩn danh và nhân viên có `reservation.read` gọi `GET /api/tables/{id}` | Ẩn danh không thấy chi tiết đặt bàn và nhân viên; nhân viên có quyền xem được đầy đủ | `TableControllerProjectionTests.cs` |
| `TC-RBAC-09` | Chạy migration và seed mặc định trên SQL Server thật | Khởi chạy API 2 lần liên tiếp trên LocalDB sạch | Có migration `20261209000000_AddRbacPermissions`, đủ 24 `Permissions` và 48 `RolePermissions` (Admin 24, Waitstaff 12, Expediter 4, Cashier 8) | `.github/workflows/rbac-migration.yml` |

### 3.3. Đặt bàn, đặt nhiều bàn, giữ chỗ và thanh toán cọc (`TC-RES`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-RES-01` | Tính tiền cọc đặt bàn tiêu chuẩn và đặt kèm Set Menu | Đặt 4 khách tiêu chuẩn (`500k/khách`) hoặc kèm Set Menu (`30% × giá Set × khách`) | Tính đúng số tiền cọc, lưu `PreOrderedTastingMenuId`, giữ chỗ 17 phút ở trạng thái `LockedForPayment` | `ReservationAndPaymentTests.cs`, `domain.test.ts` |
| `TC-RES-02` | Chống đặt trùng bàn đồng thời (Concurrency Lock) | 2 yêu cầu gửi song song cùng đặt 1 bàn hoặc 2 tổ hợp bàn có bàn trùng nhau | Chỉ 1 yêu cầu thành công; yêu cầu còn lại nhận `ConflictException` (`409`) và không xảy ra deadlock | `ReservationAndPaymentTests.cs` |
| `TC-RES-03` | Đặt nhiều bàn trong cùng phân khu (Multi-Table) | Chọn 2 đến 4 bàn cùng khu vực (tối đa 20 khách), hoặc chọn khác khu vực hay thiếu sức chứa | Hợp lệ thì tạo 1 `BookingCode` cùng `ReservationTables` và khóa nguyên tử; khác khu hoặc thiếu ghế bị từ chối | `ReservationAndPaymentTests.cs` |
| `TC-RES-04` | Xác thực chữ ký và số tiền VNPAY IPN / Query Callback | Callback hợp lệ, sai chữ ký HMAC, hoặc bị sửa `vnp_Amount` | Hợp lệ thì xác nhận cọc (`Confirmed`); sai chữ ký (`400`) hoặc lệch số tiền bị từ chối và không cập nhật đơn | `ReservationAndPaymentTests.cs`, `ReservationControllerTests.cs` |
| `TC-RES-05` | Xác minh chủ đơn đặt bàn và khóa endpoint `confirm-deposit` trực tiếp | Tra cứu hoặc hủy đơn bằng sai SĐT; gọi `confirm-deposit` ngoài `Development`/`Testing` | Kiểm tra SĐT chủ đơn trước khi trả dữ liệu hoặc hủy; `confirm-deposit` ngoài Dev/Test trả `401` | `ReservationControllerTests.cs` |
| `TC-RES-06` | Tự động nhả khóa giữ bàn khi quá hạn 17 phút | Đơn ở trạng thái `Pending` quá 17 phút chưa thanh toán cọc | `ExpiredReservationLockService` hủy đơn và giải phóng bàn nguyên tử | `ReservationAndPaymentTests.cs`, `domain.test.ts` |
| `TC-RES-07` | Chính sách hủy đặt bàn theo mốc 4 giờ và hoàn cọc ngoại lệ | Hủy trước từ 4 giờ trở lên, dưới 4 giờ, hoặc No-Show kèm Admin duyệt hay từ chối hoàn ngoại lệ | Trước `>= 4h` tự động hoàn 100%; dưới `4h` giữ cọc và chỉ hoàn khi Admin duyệt kèm lý do | `ReservationAndPaymentTests.cs`, `domain.test.ts` |
| `TC-RES-08` | Sinh mã VietQR chuẩn EMVCo / NAPAS 247 | Tạo QR động (có số tiền và nội dung tiếng Việt có dấu) và QR tĩnh (không có số tiền) | Mã CRC-16/CCITT-FALSE đúng (`29B1`), bỏ dấu tiếng Việt, đúng định dạng TLV động (`010212`) và tĩnh (`010211`) | `frontend/src/lib/vietqr.test.ts` |

### 3.4. Check-in, Order, Course Firing, bếp KDS, quầy Pass và QR E-Menu (`TC-ORD`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-ORD-01` | Check-in đơn đặt trước có Set Menu và đoàn nhiều bàn | Check-in đơn có `PreOrderedTastingMenuId` hoặc gộp nhiều bàn | Chuyển toàn bộ bàn sang `Occupied`, tự tạo 1 Order chung tại bàn chính và bắn ngay Course 1 | `ClosedLoopIntegrationTests.cs`, `ReservationAndPaymentTests.cs` |
| `TC-ORD-02` | Tạo Order và cơ chế Course Firing | Waitstaff gửi đơn gồm Appetizer, Beverage, MainCourse, Dessert | Course 1 (`Appetizer` và `Beverage`) chuyển sang `Preparing`; Course 2 và 3 giữ `Hold` đến khi gọi `FireCourse` | `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-ORD-03` | Xác nhận ra món (`Served`), làm lại (`Remake`) và cảnh báo SLA | Expediter đánh dấu `Remake` rồi `Served`; thời gian nấu đạt 80% hoặc vượt 100% Prep SLA | `Remake` đẩy món lên ưu tiên trên KDS; `Served` hoàn tất món; SLA phân loại đúng `normal`, `warning`, `overdue` | `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-ORD-04` | Chặn mở QR E-Menu và gọi phục vụ khi bàn chưa Check-in | Quét QR bàn đang `Available` hoặc `Reserved`, so với bàn đang `Occupied` | Bàn chưa check-in bị chặn; bàn `Occupied` mở thực đơn chỉ xem và cho phép gửi yêu cầu phục vụ | `OperationsOrderAndBillingTests.cs` |
| `TC-ORD-05` | Chuyển bàn (`TransferTable`) và xóa cache khi cập nhật thực đơn | Waitstaff chuyển Order sang bàn trống phù hợp; Admin đổi trạng thái hết món | Chuyển bàn nguyên tử tránh deadlock; đổi trạng thái món làm mới cache ngay lập tức | `OperationsOrderAndBillingTests.cs` |

### 3.5. Hóa đơn, cấn trừ cọc và khảo sát sau bữa ăn (`TC-INV`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-INV-01` | Tính phí dịch vụ 5%, VAT 10% trên (Subtotal + Phí) và cấn trừ cọc | Bàn B05: Subtotal `7.200.000 ₫`, cọc `2.160.000 ₫` | Phí dịch vụ `360.000 ₫`, VAT `756.000 ₫`, tổng `8.316.000 ₫`, còn phải trả `6.156.000 ₫` | `InvoiceAmountsTests.cs`, `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-INV-02` | Quy tắc chi tiêu tối thiểu khi tiền cọc lớn hơn hoặc bằng tổng hóa đơn | Bàn B04: tổng `277.200 ₫`, cọc `1.000.000 ₫` | `AmountDue` chặn ở `0 ₫` theo công thức `MAX(0, Total - Deposit)`, không âm | `InvoiceAmountsTests.cs`, `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-INV-03` | Chặn yêu cầu thanh toán khi chưa có món `Served` hoặc còn món dở dang | Bàn còn món `Hold`/`Preparing` hoặc có 0 món `Served` | Từ chối xuất tạm tính và từ chối chốt hóa đơn | `OperationsOrderAndBillingTests.cs`, `ClosedLoopIntegrationTests.cs` |
| `TC-INV-04` | Luồng HTTP khép kín từ Đặt bàn, Check-in, Phục vụ, Quyết toán đến Đánh giá | Chạy toàn bộ chuỗi API qua `WebApplicationFactory` | Hóa đơn có `IsPaid = true`, bàn chuyển sang `Cleaning`, sinh `SurveyToken`, nhận Feedback hợp lệ và ghi nhận doanh thu | `ClosedLoopIntegrationTests.cs` |

### 3.6. Tầng dữ liệu, Middleware và giao diện Frontend (`TC-DATA` và `TC-FE`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-DATA-01` | Ràng buộc EF Core Schema, khóa ngoại, unique index và cascade delete | Khởi tạo `ApplicationDbContext`, chạy CRUD và xóa Reservation/Order | Đủ 15 entity nghiệp vụ cùng Identity và RBAC, tự gán `CreatedAt`, cascade đúng quan hệ | `DbContextModelTests.cs`, `DbContextCrudTests.cs`, `DomainEntityTests.cs` |
| `TC-DATA-02` | `DatabaseSeeder` chỉ nạp dữ liệu nền sạch | Chạy `SeedAsync` trên DB trống và DB đã có dữ liệu nền cũ | Nạp đúng 15 bàn `Available`, 9 món, 4 Set Menu, 4 tài khoản và 0 đơn mẫu | `DatabaseSeederTests.cs` |
| `TC-DATA-03` | Chuẩn hóa ngoại lệ HTTP tại `GlobalExceptionMiddleware` | Ném `ValidationException`, `ArgumentException`, `UnauthorizedAccessException`, `ForbiddenException`, `KeyNotFoundException`, `ConflictException`, `DbUpdateConcurrencyException` | Trả đúng mã HTTP (`400`, `401`, `403`, `404`, `409`, `500`) với payload JSON lỗi chuẩn | `GlobalExceptionMiddlewareTests.cs` |
| `TC-FE-01` | Chuẩn hóa Envelope API, lỗi `423` và ánh xạ Enum giữa BE và FE | Response bọc `ApiResponseEnvelope`, lỗi `423` kèm `lockedUntil`, các Enum trạng thái | Tự bóc vỏ payload, tính đúng thời gian khóa và ánh xạ chính xác Enum sang kiểu FE | `frontend/src/services/api/normalize.test.ts` |
| `TC-FE-02` | Bố cục sơ đồ phòng ăn G1.2 trên Desktop ngang và Mobile xoay dọc | Render Sảnh chính 4×2 kèm số ghế đúng sức chứa trên desktop và điện thoại | Vẽ đúng 1 ghế cho mỗi chỗ ngồi, xoay dọc gọn trong khung trên mobile không cần cuộn | `frontend/src/components/floor-plan/guestRoomLayout.test.ts` |

### 3.7. Kiểm thử E2E (Playwright) và kiểm thử API / tải (`TC-E2E` và `TC-API`)

Playwright E2E nằm tại `frontend/e2e/` gồm 9 file kịch bản:

- `guest.spec.ts`: đặt bàn kèm Set Menu và VNPAY, tra cứu và hủy đơn ở hai mốc `>= 4h` và `< 4h`, mở QR E-Menu, gọi phục vụ, gửi đánh giá và đổi giao diện sáng/tối.
- `bookingPicker.spec.ts` và `bookingStability.spec.ts`: kiểm tra sơ đồ bàn hiển thị trọn khung, xoay dọc trên mobile, điều hướng bằng bàn phím và giữ bố cục ổn định không giật nhảy.
- `waitstaff.spec.ts`: đăng nhập, check-in khách đặt trước và walk-in, chặn món hết hàng, tạo và thêm Order, Course Firing, chuyển bàn, chặn thanh toán khi chưa ra món và nhận thông báo QR thời gian thực.
- `passAndKds.spec.ts`: đồng bộ thời gian thực giữa KDS và quầy Pass, xác nhận ra món, yêu cầu làm lại đẩy vào làn `Làm lại`, phân trang KDS không có nút sửa dữ liệu và chặn Waitstaff gọi API Pass (`403`).
- `cashier.spec.ts`: hàng đợi thanh toán, kiểm tra tạm tính B05 và B04 (`0 ₫`), quyết toán chuyển bàn sang `Cleaning`, xem hóa đơn trong ngày và check-in tại quầy.
- `manager.spec.ts`: đổi trạng thái hết món theo thời gian thực, tạo Set Menu, kéo thả sơ đồ bàn và QR, duyệt hoặc từ chối hoàn cọc, tạo và khóa tài khoản, lọc báo cáo và xuất Excel.
- `a11y.spec.ts` và `responsive.spec.ts`: quét khả năng truy cập bằng `@axe-core/playwright` ở cả giao diện sáng/tối và kiểm tra bố cục trên độ rộng từ `360px` đến `1920px`.

Postman / Newman và k6 nằm tại `tests/api/`:

- Bộ Postman gồm 28 API requests chia thành 7 nhóm (`01 - Health & Public Menu` đến `07 - Admin & RBAC Security`), xem chi tiết tại [tests/api/README.md](../tests/api/README.md).
- Kịch bản k6 Load Test chạy đỉnh 30 VUs trong khoảng 40 giây với ngưỡng `p(95) < 500ms`, `http_req_failed < 1%` và `checks > 99%`.
