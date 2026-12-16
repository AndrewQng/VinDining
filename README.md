# VinDining - Restaurant Management & Reservation System

[![CI/CD](https://github.com/AndrewQng/VinDining/actions/workflows/ci-cd.yml/badge.svg?branch=main)](https://github.com/AndrewQng/VinDining/actions/workflows/ci-cd.yml)

Hệ thống quản lý và đặt bàn nhà hàng Fine Dining cho môn **Chuyên đề Tổng Hợp (CDTH)**, hỗ trợ đặt bàn trực tuyến (cọc VNPAY), sơ đồ bàn real-time, gọi món tại bàn và thanh toán/thống kê.

## Công nghệ sử dụng

- **Backend**: ASP.NET Core Web API (.NET 9), Entity Framework Core 9, SQL Server, ASP.NET Core Identity + JWT Bearer, SignalR, VNPAY, Swagger/OpenAPI.
- **Frontend**: React, TypeScript, Vite, Tailwind CSS, TanStack Query, Zustand, Axios, `@microsoft/signalr`.
- **Mobile**: Capacitor Android (`mobile/`).
- **DevOps**: Docker Compose, GitHub Actions CI/CD (GHCR).

## Cấu trúc thư mục

```text
VinDining/
├── backend/
│   ├── src/API/            # ASP.NET Core 9 Web API (Controllers, Data, Services, Hubs)
│   └── tests/UnitTests/    # xUnit & Integration Tests
├── frontend/               # React + TypeScript + Tailwind CSS
├── mobile/                 # Capacitor Android wrapper
├── docs/                   # Tài liệu kiến trúc & hướng dẫn CI/CD
└── docker-compose.yml
```

## Chức năng cốt lõi

1. **Phân quyền nhân sự (RBAC)**: JWT Bearer cho `Admin`, `Waitstaff`, `Expediter`, `Cashier`; khách đặt bàn không cần tài khoản.
2. **Đặt bàn & Cọc VNPAY**: Chọn khu vực (`MainHall`, `VIP`, `Balcony`), thanh toán cọc và tự động hủy đơn quá hạn 15 phút.
3. **Sơ đồ bàn Real-time & Gọi món**: Cập nhật trạng thái bàn qua SignalR, tạo đơn tại bàn, điều phối món ở quầy Pass.
4. **Thanh toán & Báo cáo**: Tính phí dịch vụ (5%), VAT (10%), cấn trừ tiền cọc và thống kê doanh thu.

## Chạy hệ thống bằng Docker Compose

Yêu cầu: Docker Desktop hoặc Docker Engine + Docker Compose v2.

```bash
cp .env.example .env   # Tuỳ chọn: chỉnh cổng, mật khẩu DB, JWT secret
docker compose up -d --build
```

Sau khi chạy, `api` tự động chạy EF Core Migrations và seed dữ liệu mẫu:

- **Frontend Web**: `http://localhost:3000`
- **Swagger UI**: `http://localhost:5159/swagger`
- **API Health**: `http://localhost:5159/api/health`
- **SQL Server**: `localhost:1433`

**Tài khoản demo** (mật khẩu chung: `VinDining@2026`):
`long.dh` (Admin), `mai.tt` (Waitstaff), `quan.lm` (Expediter), `ha.pt` (Cashier).

Lệnh quản lý container:

```bash
docker compose ps        # Kiểm tra trạng thái
docker compose logs -f   # Xem log
docker compose down      # Dừng container (giữ dữ liệu volume)
docker compose down -v   # Dừng và xóa volume dữ liệu
```

## CI/CD

- **CI (`.github/workflows/ci-cd.yml`)**: Tự động chạy trên `push` / `pull_request` vào `main` — kiểm tra Backend (`dotnet build`, `dotnet test` + coverage) và Frontend (`lint`, `tsc -b`, `npm test`, `npm run build`).
- **CD**: Khi merge vào `main`, tự động build và push Docker image lên GHCR (`ghcr.io/andrewqng/vindining-backend`, `ghcr.io/andrewqng/vindining-frontend`), sau đó tự động SSH triển khai `docker-compose.prod.yml` lên VPS (`http://103.75.185.94:3000`).
- **RBAC Migration Check (`.github/workflows/rbac-migration.yml`)**: Kiểm tra migration với SQL Server LocalDB khi thay đổi `backend/src/API/Data/**`.
- Chi tiết cấu hình nhánh `main` và Docker Hub xem tại [docs/ci-cd-guide.md](docs/ci-cd-guide.md).
