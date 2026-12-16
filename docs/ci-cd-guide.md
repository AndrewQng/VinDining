# Hướng dẫn CI/CD & Branch Protection

Tài liệu mô tả kiến trúc pipeline GitHub Actions (`.github/workflows/ci-cd.yml`), cấu hình Container Registry và các bước bật Branch Protection Rule cho nhánh `main`.

## 1. Kiến trúc Pipeline

```text
push / pull_request (main) / workflow_dispatch
   │
   ├──▶ Backend CI (Build, Test & Coverage)   [ubuntu-latest, .NET 9.0.x]
   │       └─ dotnet restore -> build Release -> test + Cobertura + TRX -> Artifact + Summary
   │
   └──▶ Frontend CI (Lint, Typecheck, Test & Build)   [ubuntu-latest, Node 22]
           └─ npm ci -> oxlint -> tsc -b -> vitest run -> vite build
                 │
                 ▼ (needs: [backend-ci, frontend-ci], chỉ chạy khi push vào main)
           CD Docker Publish (GHCR)
              ├─ ghcr.io/andrewqng/vindining-backend:latest & sha-<short>
              └─ ghcr.io/andrewqng/vindining-frontend:latest & sha-<short>
                 │
                 ▼ (needs: [cd-docker], chỉ chạy khi push vào main)
           CD Deploy to VPS (SSH -> /opt/vindining)
              └─ scp docker-compose.prod.yml -> docker compose pull & up -d -> healthcheck /api/health
```

- Hai job CI chạy song song để rút ngắn thời gian phản hồi trên mỗi Pull Request.
- `concurrency` tự hủy các lượt chạy cũ trên cùng Pull Request khi có commit mới, nhưng giữ `cancel-in-progress: false` trên `main` để không gián đoạn quá trình đóng gói Docker image.
- Workflow `.github/workflows/rbac-migration.yml` tiếp tục chạy độc lập trên `windows-2022` với SQL Server LocalDB mỗi khi có thay đổi trong `backend/src/API/Data/**`.

## 2. Lựa chọn Container Registry (GHCR vs Docker Hub)

Pipeline mặc định đẩy image lên **GitHub Container Registry (`ghcr.io`)**:

- Sử dụng `secrets.GITHUB_TOKEN` có sẵn của GitHub Actions với quyền tối thiểu (`contents: read`, `packages: write`), không cần tạo hay lưu mật khẩu/PAT bên ngoài.
- Tên owner được chuyển về chữ thường (`andrewqng`) để đáp ứng chuẩn đặt tên OCI của GHCR.
- Dùng `docker/build-push-action@v6` với cache layer trên GitHub Actions (`type=gha`) tách riêng theo `scope=backend` và `scope=frontend`.

### Chuyển sang Docker Hub (tùy chọn)

Nếu muốn đẩy image sang Docker Hub thay cho GHCR:

1. Thêm 2 Repository Secrets tại **Settings → Secrets and variables → Actions**: `DOCKERHUB_USERNAME` và `DOCKERHUB_TOKEN`.
2. Trong job `cd-docker` của `.github/workflows/ci-cd.yml`, bỏ `registry: ghcr.io` ở bước `docker/login-action@v3` và thay `username`/`password` bằng `secrets.DOCKERHUB_USERNAME` và `secrets.DOCKERHUB_TOKEN`.
3. Đổi `images:` trong 2 bước `docker/metadata-action@v5` sang `${{ secrets.DOCKERHUB_USERNAME }}/vindining-backend` và `${{ secrets.DOCKERHUB_USERNAME }}/vindining-frontend`.

## 3. Triển khai tự động lên VPS (`cd-deploy`)

Job `cd-deploy` chạy tự động sau khi `cd-docker` đẩy image mới lên GHCR:

- **Repository Secrets bắt buộc** (**Settings → Secrets and variables → Actions**):
  - `DEPLOY_HOST`: địa chỉ IP/hostname VPS (`103.75.185.94`)
  - `DEPLOY_PORT`: cổng SSH (`24700`)
  - `DEPLOY_USER`: tài khoản SSH (`root`)
  - `DEPLOY_SSH_KEY`: private key SSH (ed25519) khớp với public key trong `~/.ssh/authorized_keys` trên VPS
- **Cấu hình trên VPS (`/opt/vindining`)**:
  - `docker-compose.prod.yml` được đồng bộ tự động từ repository (chạy `vindining-api` và `vindining-web` từ GHCR, kết nối SQL Server từ xa qua `DB_CONNECTION_STRING` trong `.env` để tiết kiệm RAM trên VPS).
  - `/opt/vindining/.env` lưu bí mật chạy production (`chmod 600`, không commit lên Git).
  - Cổng phục vụ mặc định: Web + API/SignalR proxy tại `http://103.75.185.94:3000`, Swagger/API trực tiếp tại `http://103.75.185.94:5159`.

## 4. Hướng dẫn bật Branch Protection Rule trên nhánh `main` (HITL)

Tài khoản cộng tác viên chỉ có quyền ghi mã nguồn, nên chủ repository (`AndrewQng`) thực hiện thao tác một lần trên GitHub:

1. Mở repository trên GitHub → **Settings** → **Branches** → **Add branch protection rule** (hoặc **Rulesets** → **New branch ruleset** cho nhánh `main`).
2. Nhập **Branch name pattern**: `main`.
3. Bật **Require a pull request before merging** (khuyến nghị yêu cầu ít nhất 1 approval).
4. Bật **Require status checks to pass before merging** và **Require branches to be up to date before merging**.
5. Tìm và chọn đúng 2 status check bắt buộc của workflow `CI/CD`:
   - `Backend CI (Build, Test & Coverage)`
   - `Frontend CI (Lint, Typecheck, Test & Build)`
6. Tùy chọn: giữ nguyên hoặc thêm `migrate-and-seed` từ workflow `RBAC migration on SQL Server` nếu muốn chặn merge khi migration chưa chạy qua LocalDB (lưu ý check này chỉ kích hoạt khi sửa `backend/src/API/Data/**`).
7. Bật **Do not allow bypassing the above settings** nếu muốn áp dụng cho cả quản trị viên, sau đó nhấn **Create** / **Save changes**.
