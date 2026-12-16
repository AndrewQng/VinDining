# VinDining — Test Case Specification (Test-Case-First)

Tài liệu đặc tả các **Test Case nghiệp vụ và kỹ thuật** của VinDining. Đây là nguồn tham chiếu để thành viên viết rõ kịch bản cần kiểm thử (điều kiện đầu vào, thao tác, kết quả kỳ vọng, biên/lỗi) **trước khi** giao AI sinh hoặc cập nhật mã kiểm thử tự động (xUnit, Vitest, Playwright).

---

## 1. Quy trình viết Test (Test-Case-First với AI)

1. **Định nghĩa test case trước**: Khi thêm chức năng mới hoặc sửa lỗi, bổ sung dòng mới (`TC-<MODULE>-<NN>`) vào bảng bên dưới gồm: kịch bản, điều kiện/input và kết quả mong đợi (bao gồm cả happy path, biên và negative/RBAC case).
2. **Giao AI sinh mã test từ đặc tả**: Yêu cầu coding agent đọc `docs/TEST_CASES.md` cùng `CONTEXT.md` để viết hoặc cập nhật test trong `backend/tests/UnitTests/`, `frontend/src/**/*.test.ts`, hoặc `frontend/e2e/`.
3. **Xác minh tự động**: Chạy test tại local (`dotnet test`, `npm --prefix frontend run test`) và kiểm tra pass toàn bộ trên GitHub Actions (`.github/workflows/ci-cd.yml`).

---

## 2. Tổng quan phạm vi kiểm thử hiện tại

| Tầng kiểm thử | Công cụ | Vị trí | Số lượng | Chạy trong CI? |
| :--- | :--- | :--- | :--- | :---: |
| Backend Unit & Integration | xUnit, Moq, EF InMemory, `WebApplicationFactory` | `backend/tests/UnitTests/` (20 file test) | **150 tests** (API coverage: 31.56% lines, 60.72% branches) | Có (`ci-cd.yml`) |
| RBAC SQL Server Migration | Windows LocalDB + `sqlcmd` | `.github/workflows/rbac-migration.yml` | 2 lần khởi động kiểm tra idempotent + 24 permissions / 48 grants | Có (PR sửa `Data/**`) |
| Frontend Unit | Vitest + jsdom | `frontend/src/**/*.test.ts` (4 file) | **47 tests** (+ `oxlint` & `tsc -b`) | Có (`ci-cd.yml`) |
| Frontend E2E & A11y | Playwright + `@axe-core/playwright` | `frontend/e2e/*.spec.ts` (9 file) | 9 bộ kịch bản theo vai trò, responsive & a11y | Thủ công |
| API Regression & Load | Postman / Newman + k6 | `tests/api/` | 28 API requests (7 nhóm) + k6 30 VUs | Thủ công |

---

## 3. Danh mục Test Cases chi tiết

### 3.1. Xác thực & Trạng thái nhân sự (`TC-AUTH`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-AUTH-01` | Đăng nhập thành công bằng tài khoản hợp lệ | Username + mật khẩu đúng, tài khoản đang hoạt động | Trả JWT Bearer hợp lệ, refresh token và đúng vai trò | `AuthServiceTests.cs` |
| `TC-AUTH-02` | Đăng nhập thất bại (sai mật khẩu / không tồn tại / bị khóa) | Mật khẩu sai, username không tồn tại hoặc `IsActive = false` | Ném `UnauthorizedAccessException` (`401`), không cấp token | `AuthServiceTests.cs` |
| `TC-AUTH-03` | Khóa tạm tài khoản sau 5 lần đăng nhập sai liên tiếp | Nhập sai mật khẩu 5 lần liên tiếp | Tài khoản bị khóa 15 phút (`423 Locked`), mở lại sau khi hết hạn khóa | `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-AUTH-04` | Làm mới token & lấy hồ sơ người dùng hiện tại | Refresh token hợp lệ / JWT hợp lệ gọi `/api/auth/me` | Cấp cặp token mới; trả đúng thông tin `StaffDto` | `AuthServiceTests.cs` |
| `TC-AUTH-05` | Chặn fallback `JWT_SECRET` mặc định ngoài môi trường Development | Chạy với môi trường Production không cấu hình biến môi trường `JWT_SECRET` | Ưu tiên biến môi trường; từ chối fallback secret mặc định ở Production | `AuthServiceTests.cs` |
| `TC-AUTH-06` | Quản lý khóa nhân viên khác & chặn tự khóa chính mình | Admin tắt `IsActive` của nhân viên khác; Admin tắt `IsActive` của chính mình | Khóa người khác thành công và thu hồi phiên (ghi DB 1 lần); tự khóa bị từ chối trước khi ghi | `StaffStatusTests.cs` |

### 3.2. Phân quyền động RBAC & Bảo vệ dữ liệu (`TC-RBAC`)

Đối chiếu ma trận 24 quyền × 4 vai trò tại [docs/rbac-permissions.md](rbac-permissions.md).

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-RBAC-01` | Kiểm tra `PermissionService` & `PermissionAuthorizationHandler` | User có quyền, không có quyền, hoặc chưa đăng nhập | Có quyền -> cho qua (1 truy vấn/request); thiếu quyền -> từ chối; ẩn danh -> không truy vấn DB | `PermissionServiceUnitTests.cs` |
| `TC-RBAC-02` | Thu hồi quyền động & bảo toàn khi reseed | Thu hồi 1 quyền trong DB khi JWT còn hạn, chạy lại seed | Request mới lập tức bị từ chối (`403`); reseed không khôi phục quyền đã thu hồi | `PermissionAuthorizationTests.cs` |
| `TC-RBAC-03` | Chặn truy cập ẩn danh (`401`) và sai vai trò (`403`) trên nhóm Auth & Policy | Gọi endpoint cần quyền không có token hoặc sai vai trò | Trả `401` (kèm `ApiErrorResponse` chuẩn) hoặc `403` đúng ma trận | `Rbac/RbacAuthAndPolicyIntegrationTests.cs` |
| `TC-RBAC-04` | Phân quyền đặt bàn, check-in, no-show, chuyển/gộp bàn | Waitstaff, Cashier, Expediter, Admin gọi các API bàn & đặt bàn | Waitstaff & Cashier được `checkin`/`status`/`noshow`; chỉ Waitstaff/Admin được `transfer`/`merge`; Expediter bị `403` | `Rbac/RbacReservationAndTableIntegrationTests.cs` |
| `TC-RBAC-05` | Phân quyền Order, Course Firing, KDS & Quầy Pass | Waitstaff, Expediter, Cashier, Anonymous gọi API Order/KDS/Pass | KDS `kitchen/pending` mở `[AllowAnonymous]`; chỉ Waitstaff/Admin tạo/sửa/fire Order; chỉ Expediter/Admin được `serve`/`remake`/`pass/history` | `Rbac/RbacOrderAndKitchenIntegrationTests.cs`, `OperationsOrderAndBillingTests.cs` |
| `TC-RBAC-06` | Phân quyền yêu cầu tính tiền & quyết toán hóa đơn | Waitstaff vs Cashier vs Expediter gọi `/api/invoices/*` | Chỉ Waitstaff/Admin gọi `request-checkout`; chỉ Cashier/Admin gọi `preview`/`settle`/`print` | `Rbac/RbacInvoiceAndBillingIntegrationTests.cs` |
| `TC-RBAC-07` | Phân quyền các API quản trị (`/api/admin/*`, `/api/reports/*`) | Anonymous, Waitstaff, Expediter, Cashier vs Admin | Chỉ Admin trả `200`; các vai trò khác trả `403`, ẩn danh trả `401` | `Rbac/RbacAdminAndManagementIntegrationTests.cs` |
| `TC-RBAC-08` | Che thông tin nhạy cảm trên API sơ đồ bàn công khai | Anonymous vs nhân viên có `reservation.read` gọi `GET /api/tables/{id}` | Anonymous bị ẩn chi tiết đặt bàn và nhân viên; nhân viên có quyền thấy đầy đủ | `TableControllerProjectionTests.cs` |
| `TC-RBAC-09` | Áp dụng migration & seed mặc định trên SQL Server thật | Khởi chạy API 2 lần liên tiếp trên LocalDB sạch | Có migration `20261209000000_AddRbacPermissions`, đúng 24 `Permissions` và 48 `RolePermissions` (Admin 24, Waitstaff 12, Expediter 4, Cashier 8) | `.github/workflows/rbac-migration.yml` |

### 3.3. Đặt bàn, Đặt nhiều bàn, Giữ chỗ & Thanh toán cọc (`TC-RES`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-RES-01` | Tính tiền cọc đặt bàn tiêu chuẩn & đặt kèm Set Menu | Đặt 4 khách tiêu chuẩn (`500k/khách`) hoặc kèm Set Menu (`30% × giá Set × khách`) | Tính đúng số tiền cọc, lưu `PreOrderedTastingMenuId`, giữ chỗ 17 phút (`LockedForPayment`) | `ReservationAndPaymentTests.cs`, `domain.test.ts` |
| `TC-RES-02` | Chống đặt trùng bàn đồng thời (Concurrency Lock) | 2 yêu cầu song song đặt cùng 1 bàn hoặc 2 tổ hợp bàn giao nhau | Chỉ 1 yêu cầu thành công; yêu cầu còn lại bị từ chối `ConflictException` (`409`), không deadlock | `ReservationAndPaymentTests.cs` |
| `TC-RES-03` | Đặt nhiều bàn trong cùng khu vực (Multi-Table) | Đoàn chọn 2–4 bàn cùng phân khu (tối đa 20 khách) hoặc chọn khác phân khu / thiếu sức chứa | Hợp lệ -> tạo 1 `BookingCode` + `ReservationTables`, khóa nguyên tử; khác khu hoặc thiếu ghế -> bị từ chối | `ReservationAndPaymentTests.cs` |
| `TC-RES-04` | Xác thực chữ ký & số tiền VNPAY IPN / Query Callback | Callback hợp lệ vs sai chữ ký HMAC vs bị sửa `vnp_Amount` | Hợp lệ -> xác nhận cọc (`Confirmed`); sai chữ ký (`400`) hoặc lệch số tiền -> từ chối, không cập nhật đơn | `ReservationAndPaymentTests.cs`, `ReservationControllerTests.cs` |
| `TC-RES-05` | Chặn xác minh chủ sở hữu & khóa endpoint confirm-deposit trực tiếp | Tra cứu/hủy đặt bàn sai SĐT; gọi `confirm-deposit` ngoài `Development`/`Testing` | Chuyển tiếp kiểm tra SĐT chủ đơn; `confirm-deposit` ngoài Dev/Test bị từ chối `401` | `ReservationControllerTests.cs` |
| `TC-RES-06` | Tự động nhả khóa giữ bàn quá hạn 17 phút | Đơn `Pending` quá 17 phút chưa thanh toán cọc | Background worker / `ExpiredReservationLockService` hủy đơn và giải phóng bàn nguyên tử | `ReservationAndPaymentTests.cs`, `domain.test.ts` |
| `TC-RES-07` | Chính sách hủy đặt bàn theo mốc 4 giờ & hoàn cọc ngoại lệ | Hủy trước `>= 4h` vs `< 4h` vs No-Show + Admin duyệt/từ chối hoàn ngoại lệ | `>= 4h` tự động hoàn 100%; `< 4h` giữ cọc (chỉ hoàn khi Admin duyệt kèm lý do) | `ReservationAndPaymentTests.cs`, `domain.test.ts` |
| `TC-RES-08` | Sinh mã VietQR chuẩn EMVCo / NAPAS 247 | Tạo QR động (có số tiền + nội dung tiếng Việt có dấu) và QR tĩnh (không số tiền) | CRC-16/CCITT-FALSE đúng (`29B1`), bỏ dấu tiếng Việt, đúng định dạng TLV động (`010212`) / tĩnh (`010211`) | `frontend/src/lib/vietqr.test.ts` |

### 3.4. Check-in, Order, Course Firing, Bếp KDS, Quầy Pass & QR E-Menu (`TC-ORD`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-ORD-01` | Check-in đơn đặt trước có Set Menu & đoàn nhiều bàn | Check-in đơn có `PreOrderedTastingMenuId` hoặc nhiều bàn | Chuyển toàn bộ bàn sang `Occupied`, tự tạo 1 Order chung tại bàn chính, bắn ngay Course 1 | `ClosedLoopIntegrationTests.cs`, `ReservationAndPaymentTests.cs` |
| `TC-ORD-02` | Tạo Order & cơ chế Course Firing | Waitstaff gửi đơn gồm Appetizer, Beverage, MainCourse, Dessert | Course 1 (`Appetizer` + `Beverage`) vào `Preparing`; Course 2/3 giữ `Hold` cho đến khi gọi `FireCourse` | `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-ORD-03` | Xác nhận ra món (`Served`), Làm lại (`Remake`) & cảnh báo SLA | Expediter đánh dấu `Remake` rồi `Served`; thời gian nấu đạt 80% / > 100% Prep SLA | `Remake` đẩy món ưu tiên trên KDS; `Served` hoàn tất món; SLA phân loại đúng `normal` / `warning` / `overdue` | `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-ORD-04` | Chặn mở QR E-Menu & gọi phục vụ khi bàn chưa Check-in | Quét QR bàn đang `Available`/`Reserved` vs bàn đang `Occupied` | Bàn chưa mở bị chặn; bàn `Occupied` mở thực đơn chỉ xem và cho phép gửi yêu cầu phục vụ | `OperationsOrderAndBillingTests.cs` |
| `TC-ORD-05` | Chuyển bàn (`TransferTable`) & cập nhật thực đơn xóa cache | Waitstaff chuyển Order sang bàn trống phù hợp; Admin đổi trạng thái hết món | Chuyển bàn nguyên tử chống deadlock; đổi món làm mới cache ngay lập tức | `OperationsOrderAndBillingTests.cs` |

### 3.5. Hóa đơn, Cấn trừ cọc & Khảo sát sau bữa ăn (`TC-INV`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-INV-01` | Tính phí dịch vụ 5%, VAT 10% trên (Subtotal + Phí) và cấn trừ cọc | Ví dụ B05: Subtotal `7.200.000 ₫`, cọc `2.160.000 ₫` | Phí `360.000 ₫`, VAT `756.000 ₫`, Tổng `8.316.000 ₫`, Còn phải trả `6.156.000 ₫` | `InvoiceAmountsTests.cs`, `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-INV-02` | Quy tắc chi tiêu tối thiểu khi cọc lớn hơn hoặc bằng tổng hóa đơn | Ví dụ B04: Tổng `277.200 ₫`, cọc `1.000.000 ₫` | `AmountDue` làm tròn/chặn ở `0 ₫` (`MAX(0, Total - Deposit)`), không âm | `InvoiceAmountsTests.cs`, `OperationsOrderAndBillingTests.cs`, `domain.test.ts` |
| `TC-INV-03` | Chặn yêu cầu thanh toán khi chưa có món `Served` hoặc còn món dở dang | Bàn có món `Hold`/`Preparing` hoặc 0 món `Served` | Từ chối xuất tạm tính / chốt hóa đơn | `OperationsOrderAndBillingTests.cs`, `ClosedLoopIntegrationTests.cs` |
| `TC-INV-04` | Vòng đời khép kín HTTP từ Đặt bàn -> Check-in -> Phục vụ -> Quyết toán -> Đánh giá | Chạy toàn bộ API qua `WebApplicationFactory` | Hóa đơn `IsPaid = true`, bàn sang `Cleaning`, sinh `SurveyToken`, gửi Feedback hợp lệ, ghi nhận doanh thu | `ClosedLoopIntegrationTests.cs` |

### 3.6. Tầng dữ liệu, Middleware & Giao diện Frontend (`TC-DATA` & `TC-FE`)

| ID | Kịch bản kiểm thử | Đầu vào / Điều kiện | Kết quả kỳ vọng | File kiểm thử |
| :--- | :--- | :--- | :--- | :--- |
| `TC-DATA-01` | Ràng buộc EF Core Schema, khóa ngoại, unique index & cascade delete | Khởi tạo `ApplicationDbContext`, chạy CRUD & xóa Reservation/Order | Đủ 15 entity nghiệp vụ + Identity/RBAC, tự gán `CreatedAt`, cascade đúng quan hệ | `DbContextModelTests.cs`, `DbContextCrudTests.cs`, `DomainEntityTests.cs` |
| `TC-DATA-02` | `DatabaseSeeder` chỉ nạp dữ liệu nền sạch | Chạy `SeedAsync` trên DB trống và DB có dữ liệu nền cũ | Nạp 15 bàn `Available`, 9 món, 4 Set Menu, 4 tài khoản, 0 đơn mẫu | `DatabaseSeederTests.cs` |
| `TC-DATA-03` | Chuẩn hóa mọi ngoại lệ HTTP tại `GlobalExceptionMiddleware` | Ném `ValidationException`, `ArgumentException`, `UnauthorizedAccessException`, `ForbiddenException`, `KeyNotFoundException`, `ConflictException`, `DbUpdateConcurrencyException`... | Trả đúng mã HTTP (`400`/`401`/`403`/`404`/`409`/`500`) với payload JSON lỗi chuẩn | `GlobalExceptionMiddlewareTests.cs` |
| `TC-FE-01` | Chuẩn hóa Envelope API, lỗi `423` và mapping Enum BE <-> FE | Response bọc `ApiResponseEnvelope`, lỗi `423` kèm `lockedUntil`, các Enum trạng thái | Tự bóc vỏ payload, tính đúng thời gian khóa, ánh xạ chính xác Enum sang kiểu FE | `frontend/src/services/api/normalize.test.ts` |
| `TC-FE-02` | Bố cục sơ đồ phòng ăn G1.2 (Desktop ngang & Mobile xoay dọc) | Render Sảnh chính 4×2 kèm số ghế đúng sức chứa trên desktop và điện thoại | Vẽ đúng 1 ghế/chỗ ngồi, xoay dọc gọn khung trên mobile không cần cuộn | `frontend/src/components/floor-plan/guestRoomLayout.test.ts` |

### 3.7. Kiểm thử E2E (Playwright) & Kiểm thử API / Tải (`TC-E2E` & `TC-API`)

- **Playwright E2E (`frontend/e2e/`, 9 file)**:
  - `guest.spec.ts`: Đặt bàn + Set Menu + VNPAY, tra cứu/hủy `>= 4h` & `< 4h`, QR E-Menu + gọi phục vụ, gửi đánh giá, đổi theme sáng/tối.
  - `bookingPicker.spec.ts` & `bookingStability.spec.ts`: Sơ đồ bàn hiển thị trọn khung, xoay dọc mobile, điều hướng bàn phím, cố định bố cục không giật nhảy.
  - `waitstaff.spec.ts`: Đăng nhập, Check-in đặt trước & Walk-in, chặn món hết hàng, tạo/thêm Order, Course Firing, chuyển bàn, chặn thanh toán khi chưa ra món, nhận thông báo QR real-time.
  - `passAndKds.spec.ts`: Đồng bộ real-time KDS + Pass, xác nhận ra món, yêu cầu làm lại đẩy vào làn `Làm lại`, phân trang KDS không nút sửa dữ liệu, chặn Waitstaff gọi API Pass (`403`).
  - `cashier.spec.ts`: Hàng đợi thanh toán, tạm tính B05 & B04 (`0 ₫`), quyết toán chuyển bàn sang `Cleaning`, hóa đơn hôm nay, check-in tại quầy.
  - `manager.spec.ts`: Đổi trạng thái hết món real-time, tạo Set Menu, kéo-thả sơ đồ bàn & QR, duyệt/từ chối hoàn cọc, tạo/khóa tài khoản, lọc báo cáo & xuất Excel.
  - `a11y.spec.ts` & `responsive.spec.ts`: Quét truy cập `@axe-core/playwright` (sáng/tối) và kiểm tra bố cục trên các kích thước `360px`–`1920px`.
- **Postman / Newman & k6 (`tests/api/`)**:
  - 28 API requests theo 7 nhóm (`01 - Health & Public Menu` đến `07 - Admin & RBAC Security`), chi tiết tại [tests/api/README.md](../tests/api/README.md).
  - k6 Load Test (đỉnh 30 VUs trong ~40 giây): `p(95) < 500ms`, `http_req_failed < 1%`, `checks > 99%`.
