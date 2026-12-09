# VinDining - Fine Dining Restaurant Management & Reservation System

[![CI/CD](https://github.com/AndrewQng/VinDining/actions/workflows/ci-cd.yml/badge.svg?branch=main)](https://github.com/AndrewQng/VinDining/actions/workflows/ci-cd.yml)

VinDining là hệ thống quản lý và đặt bàn nhà hàng Fine Dining cao cấp, được xây dựng theo chuẩn **Clean Architecture** trên nền tảng **.NET 9** (Backend) kết hợp với **React + TypeScript + Tailwind CSS** (Frontend). Dự án phục vụ cho môn **Chuyên đề Tổng Hợp (CDTH)** với độ phức tạp cao, tích hợp quản lý phân quyền, thanh toán cọc, sơ đồ bàn trực quan theo thời gian thực (Real-time Floor Plan) và quy trình gọi món/phục vụ Course Firing.

---

## 🏛️ Kiến trúc Hệ thống (System Architecture)

Dự án áp dụng mô hình **Clean Architecture** (phân tách 4 tầng độc lập) kết hợp **CQRS Pattern** nhằm đảm bảo tính phân tách trách nhiệm (Separation of Concerns), dễ bảo trì và mở rộng:

- `VinDining.Domain`: Core Entities, Enums, Value Objects, Domain Exceptions. Độc lập hoàn toàn với framework và CSDL bên ngoài.
- `VinDining.Application`: Xử lý Logic nghiệp vụ với MediatR (Commands/Queries), FluentValidation, Pipeline Behaviors (Validation, Logging, Transaction).
- `VinDining.Infrastructure`: Triển khai CSDL (EF Core 9, SQL Server), ASP.NET Core Identity, JWT Service, SignalR Hubs, Cổng thanh toán VNPAY.
- `VinDining.API`: RESTful Controllers, SignalR Endpoints, Global Exception Handling Middleware, Swagger/OpenAPI.

---

## 🚀 Công nghệ sử dụng (Technology Stack)

### Backend (.NET 9)
- **Framework**: ASP.NET Core Web API (.NET 9)
- **Architecture**: Clean Architecture + CQRS Pattern (MediatR)
- **Database & ORM**: Microsoft SQL Server + Entity Framework Core 9 (Code-First Migrations)
- **Authentication & Authorization**: ASP.NET Core Identity + JWT Bearer + Refresh Token + Role/Policy-based Access Control
- **Validation**: FluentValidation
- **Real-time**: ASP.NET Core SignalR (Sơ đồ bàn, thông báo trạng thái bếp/phục vụ)
- **Documentation**: Swagger / OpenAPI with JWT Authorization Support
- **Object Mapping**: Mapster / AutoMapper

### Frontend (React + TypeScript)
- **Core**: React 18/19, TypeScript, Vite
- **Styling**: Tailwind CSS (Thiết kế phong cách Dark Gold Luxury Fine Dining), Lucide Icons
- **State Management**:
  - **TanStack Query (React Query)**: Quản lý server state, caching, background refetching.
  - **Zustand**: Quản lý client global state (Auth, Order / đơn món, bộ lọc, trạng thái bàn).
- **Routing**: React Router v6+
- **HTTP Client**: Axios (với Request/Response Interceptors tự động refresh JWT token).
- **Real-time Client**: `@microsoft/signalr`

---

## 📂 Cấu trúc Thư mục (Directory Structure)

```
VinDining/
├── backend/
│   ├── VinDining.sln
│   └── src/
│       ├── VinDining.Domain/
│       ├── VinDining.Application/
│       ├── VinDining.Infrastructure/
│       └── VinDining.API/
├── frontend/
│   ├── src/
│   │   ├── assets/
│   │   ├── components/
│   │   ├── features/
│   │   ├── hooks/
│   │   ├── layouts/
│   │   ├── pages/
│   │   ├── services/
│   │   ├── stores/
│   │   └── types/
│   ├── index.html
│   ├── package.json
│   ├── tailwind.config.js
│   └── vite.config.ts
├── docs/
│   ├── adr/
│   └── agents/
├── CONTEXT.md
└── README.md
```

---

## 📋 Phân hệ Nghiệp vụ Cốt lõi (Core Business Modules)

1. **Xác thực & Phân quyền nhân sự nội bộ (Staff RBAC)**:
   - Phân quyền 4 vai trò nhân sự: Phục vụ bàn (Waitstaff), Điều phối viên (Expediter), Quản lý (Manager), Quản trị viên (Admin) bằng JWT Bearer Token.
   - Khách hàng sử dụng dịch vụ trực tiếp, không cần đăng ký tài khoản (Zero Onboarding).
2. **Quản lý Đặt bàn & Cọc trực tuyến (Reservation & Deposit)**:
   - Khách đặt bàn trực tuyến, chọn khu vực (MainHall, VIP, Balcony), tiệc và ca dùng bữa.
   - Tích hợp thanh toán cọc giữ chỗ qua VNPAY, quét tự động hủy đơn quá 15 phút không thanh toán và giải phóng bàn (BR-01).
3. **Sơ đồ bàn Real-time & Gọi món tại bàn (Floor Plan & Ordering)**:
   - Sơ đồ bàn trực quan cập nhật trạng thái Real-time qua SignalR: Available, LockedForPayment, Reserved, Occupied, Cleaning.
   - Phục vụ (Waitstaff) tạo đơn gọi món trên tablet, tự động bắn lệnh in nhiệt ESC/POS xuống các trạm bếp.
   - Điều phối viên (Expediter) kiểm tra tiêu chuẩn và cảnh báo dị ứng tại quầy Pass trước khi bấm xác nhận "Đã phục vụ" (Served - BR-04).
4. **Hóa đơn, Cấn trừ cọc & Thống kê (Billing & Settlement)**:
   - Tự động áp dụng phí dịch vụ (5%), VAT (10%) và cấn trừ chính xác khoản tiền cọc đã trả (BR-03).
   - Quản lý (Manager) xử lý các trường hợp ngoại lệ hoàn cọc/tịch thu cọc có lưu vết phê duyệt (BR-05).
   - Dashboard báo cáo doanh thu, tần suất lấp đầy bàn và hiệu suất phục vụ.

---

## 🐳 Chạy hệ thống bằng Docker Compose

### Yêu cầu
- Docker Desktop (Windows/macOS) hoặc Docker Engine + Docker Compose v2 (Linux).

### Cấu hình biến môi trường (tuỳ chọn)
Hệ thống đã cấu hình sẵn giá trị mặc định cho môi trường phát triển trong `docker-compose.yml`. Nếu muốn tuỳ chỉnh cổng hoặc mật khẩu/khóa bí mật, tạo file `.env` tại thư mục gốc từ `.env.example`:

```bash
cp .env.example .env
```

### Khởi chạy toàn bộ hệ thống

```bash
docker compose up --build
# Hoặc chạy nền:
docker compose up -d --build
```

Khi khởi chạy lần đầu, service `db` sẽ khởi tạo SQL Server, sau đó `api` tự động chạy EF Core Migrations và seed dữ liệu mẫu (`DatabaseSeeder`).

### Địa chỉ truy cập sau khi chạy
- **Frontend Web**: `http://localhost:3000`
- **Swagger UI**: `http://localhost:5159/swagger`
- **API Health**: `http://localhost:5159/api/health`
- **SQL Server**: `localhost:1433`

### Tài khoản demo được tự động seed
Mật khẩu chung cho tất cả tài khoản: `VinDining@2026`
- `long.dh`: Admin
- `mai.tt`: Waitstaff (Phục vụ bàn)
- `quan.lm`: Expediter (Điều phối viên)
- `ha.pt`: Cashier (Thu ngân)

### Kiến trúc container
- `db` (`mcr.microsoft.com/mssql/server:2022-latest`): SQL Server 2022, lưu dữ liệu bền vững vào named volume `vindining_sqlserver_data`.
- `api` (`backend/Dockerfile`): ASP.NET Core 9.0 Web API chạy cổng `8080` trong container (ánh xạ ra `5159`), kết nối `db` sau khi `db` đạt trạng thái `healthy`.
- `web` (`frontend/Dockerfile` + `frontend/nginx.conf`): React SPA build tĩnh phục vụ bởi Nginx cổng `80` (ánh xạ ra `3000`), reverse-proxy `/api/` và `/hubs/` (WebSocket SignalR) sang `http://api:8080`.
- Cả 3 service giao tiếp nội bộ qua custom bridge network `vindining_net`.

### Kiểm chứng dữ liệu bền vững & các lệnh thường dùng
- Kiểm tra trạng thái service: `docker compose ps`
- Xem log realtime: `docker compose logs -f`
- Dừng container nhưng **giữ nguyên dữ liệu** trên named volume `vindining_sqlserver_data`: `docker compose down`
- Dừng container và **xóa toàn bộ volume dữ liệu** để reset về trạng thái seed ban đầu: `docker compose down -v`

---

## ⚙️ Quy trình CI/CD & Bảo vệ nhánh (Branch Protection)

Hệ thống sử dụng GitHub Actions (`.github/workflows/ci-cd.yml`) để kiểm thử tự động và đóng gói Docker image:

- **CI song song (`push` & `pull_request` vào `main`)**:
  - `Backend CI (Build, Test & Coverage)`: chạy trên `ubuntu-latest` với .NET 9 (`dotnet restore`, `dotnet build --configuration Release`, `dotnet test --collect:"XPlat Code Coverage"`), kiểm tra tỷ lệ pass 100% + coverage của `API` và tải lên artifact `backend-test-results`.
  - `Frontend CI (Lint, Typecheck, Test & Build)`: chạy trên `ubuntu-latest` với Node 22 (`npm ci`, `npm run lint`, `npx tsc -b`, `npm test`, `npm run build`).
- **CD Docker Publish (`push` vào `main`, `needs: [backend-ci, frontend-ci]`)**:
  - `CD Docker Publish (GHCR)`: build và push `ghcr.io/andrewqng/vindining-backend` và `ghcr.io/andrewqng/vindining-frontend` (tag `latest` và `sha-<short>`) bằng `GITHUB_TOKEN` (quyền `packages: write`, không lưu mật khẩu/token cứng).
- **RBAC Migration Check (`.github/workflows/rbac-migration.yml`)**: chạy riêng trên `windows-2022` với SQL Server LocalDB khi có thay đổi trong `backend/src/API/Data/**`.

### Thiết lập Branch Protection Rule cho nhánh `main` (chủ repository thực hiện)

1. Mở **Settings → Branches → Add branch protection rule** trên GitHub và nhập pattern `main`.
2. Bật **Require a pull request before merging** và **Require status checks to pass before merging** (kèm **Require branches to be up to date before merging**).
3. Chọn bắt buộc các status checks: `Backend CI (Build, Test & Coverage)` và `Frontend CI (Lint, Typecheck, Test & Build)`.
4. Lưu quy tắc; xem thêm chi tiết chuyển đổi sang Docker Hub hoặc cấu hình nâng cao tại [docs/ci-cd-guide.md](docs/ci-cd-guide.md).
