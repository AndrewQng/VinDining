# VinDining API Test & Load Test Guide

Bộ kiểm thử API tự động cho backend ASP.NET Core (.NET 9) của VinDining, phục vụ kiểm tra hồi quy chức năng, kiểm thử phân quyền RBAC và đo tải hiệu năng.

## 1. Cấu trúc thư mục

```text
tests/api/
├── postman/
│   ├── VinDining.postman_collection.json        # Bộ Postman Collection v2.1.0 (7 module, 28 requests)
│   └── VinDining.local.postman_environment.json # Environment cấu hình cho môi trường local
├── k6/
│   └── load-test.js                             # Script k6 Load Test (warm-up -> 30 VUs -> ramp-down)
└── README.md                                    # Tài liệu hướng dẫn chạy test
```

## 2. Tài khoản demo được seed sẵn

Mật khẩu chung cho toàn bộ tài khoản seed trong `DatabaseSeeder.cs`: `VinDining@2026`.

| Username | Vai trò (Role) | Họ tên | Mục đích sử dụng trong test |
| :--- | :--- | :--- | :--- |
| `long.dh` | `Admin` | Đỗ Hoàng Long | Đăng nhập lấy `token` / `adminToken` chạy full luồng & endpoint quản trị |
| `mai.tt` | `Waitstaff` | Trần Thị Mai | Đăng nhập lấy `waitstaffToken` kiểm tra negative RBAC (`403 Forbidden`) |
| `quan.lm` | `Expediter` | Lê Minh Quân | Tài khoản điều phối ra món tại quầy Pass |
| `ha.pt` | `Cashier` | Phạm Thu Hà | Tài khoản thu ngân xử lý tạm tính và quyết toán hóa đơn |

> **Lưu ý**: Đảm bảo Backend API đang chạy tại `http://localhost:5159` (`dotnet run --project backend/src/API`) và SQL Server đã được seed dữ liệu trước khi chạy test.

## 3. Chạy API Test bằng Postman GUI

1. Mở ứng dụng **Postman**.
2. Chọn **Import** và nạp cả 2 file trong `tests/api/postman/`:
   - `VinDining.postman_collection.json`
   - `VinDining.local.postman_environment.json`
3. Ở góc trên bên phải, chọn Environment **VinDining Local**.
4. Nhấn chuột phải vào collection **VinDining API Test Collection** -> chọn **Run collection**.
5. Giữ nguyên thứ tự các thư mục từ `01` đến `07` (để token, `tableId`, `menuItemId`, `bookingCode`, `orderId`, `orderItemId` tự động truyền nối tiếp) và nhấn **Run VinDining API Test Collection**.

## 4. Chạy headless qua Newman CLI

Có thể chạy trực tiếp bằng `npx` mà không cần cài đặt global:

```bash
npx newman run tests/api/postman/VinDining.postman_collection.json \
  -e tests/api/postman/VinDining.local.postman_environment.json
```

Nếu API chạy trên port khác (ví dụ `http://localhost:5000`), override biến môi trường `baseUrl`:

```bash
npx newman run tests/api/postman/VinDining.postman_collection.json \
  -e tests/api/postman/VinDining.local.postman_environment.json \
  --env-var "baseUrl=http://localhost:5000"
```

## 5. Cài đặt và chạy k6 Load Test

### Cài đặt k6
- **Windows (winget)**: `winget install Grafana.k6`
- **macOS (Homebrew)**: `brew install k6`
- **Ubuntu/Debian**: xem hướng dẫn chính thức từ Grafana k6 (`apt` repository) hoặc dùng Docker `grafana/k6`.

### Chạy script Load Test

Chạy mặc định (`BASE_URL=http://localhost:5159`, đỉnh `30 VUs` trong ~40 giây):

```bash
k6 run tests/api/k6/load-test.js
```

Override URL, số lượng VU hoặc tài khoản đăng nhập trong `setup()`:

```bash
k6 run -e BASE_URL=http://localhost:5159 -e K6_VUS=50 \
  -e STAFF_USERNAME=long.dh -e STAFF_PASSWORD=VinDining@2026 \
  tests/api/k6/load-test.js
```

### Cách đọc chỉ số kết quả quan trọng
- `http_req_duration` (`p(95)<500`): 95% số request phải có thời gian phản hồi dưới `500ms`.
- `http_req_failed` (`rate<0.01`): Tỉ lệ request lỗi HTTP/mạng phải dưới `1%`.
- `checks` (`rate>0.99`): Tỉ lệ assertion `check(...)` đạt yêu cầu (status 200, JSON hợp lệ, < 500ms) phải trên `99%`.

## 6. Tổng hợp các module và kiểm thử

| Thư mục / Nhóm | Endpoints kiểm thử | Kiểm tra chính (Assertions) |
| :--- | :--- | :--- |
| `01 - Health & Public Menu` | `GET /api/health`, `GET /api/menu/categories`, `GET /api/menu/tasting-menus` | Status `200`, schema JSON, `status == "Online"`, lưu `menuItemId` khả dụng |
| `02 - Auth` | `POST /api/auth/login` (Admin, Waitstaff, sai mật khẩu), `GET /api/auth/me` | Status `200`/`401`, lưu JWT vào `token`/`adminToken`/`waitstaffToken`, kiểm tra `ApiErrorResponse` |
| `03 - Tables` | `GET /api/tables`, `GET /api/tables/{{tableId}}` | Status `200`, danh sách bàn, lưu `tableId` đang `Available` |
| `04 - Reservations` | `GET /api/reservations/available-tables`, `POST /api/reservations`, `GET /api/reservations/{{bookingCode}}`, `POST /confirm-deposit`, `POST /cancel` | Dynamic `reservationTime` (+24h), status `201`/`200`, lưu `bookingCode` & `reservationId`, xác nhận cọc & hoàn tiền khi hủy |
| `05 - Orders` | `GET /api/orders/kitchen/pending`, `POST /api/orders`, `POST /api/orders/{{orderId}}/fire-course`, `PATCH /api/orders/{{orderId}}/items/{{orderItemId}}/serve` | Status `201`/`200`, lưu `orderId` & `orderItemId`, bắn món và cập nhật trạng thái `Served` |
| `06 - Invoices` | `GET /api/invoices/preview/{{tableId}}`, `GET /api/invoices`, `POST /api/invoices/settle`, `PATCH /api/tables/{{tableId}}/status` | Status `200`, kiểm tra `subtotal`/`serviceCharge`/`vatAmount`/`finalAmount`, quyết toán `isPaid: true` và reset bàn về `Available` |
| `07 - Admin & RBAC Security` | `GET /api/admin/menu-items`, `/staff`, `/refunds`, `/reports/dashboard`, negative `401` (no auth) & `403` (Waitstaff token) | Status `200` với Admin, `401` khi thiếu token, `403` khi dùng `waitstaffToken` |
