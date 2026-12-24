# XưởngSố

MES mini cho xưởng may bằng ASP.NET Core, SQL Server và React. Dữ liệu của dự án hoàn toàn tự tạo.

| Bài toán | Luồng trong ứng dụng |
| --- | --- |
| P1 · Theo dõi đơn hàng | Lệnh sản xuất, QR theo bó, tiến độ từng công đoạn, dự báo trễ |
| P2 · Ghi sản lượng | Ghi theo bó, công nhân và công đoạn, kiểm tra số lượng, RowVersion và SignalR |
| P3 · Lương khoán | Duyệt theo ngày, khóa kỳ, dòng điều chỉnh, phiếu lương truy ngược từng bó |
| P4 · Xuất vật tư | Định mức và hao hụt, đề nghị xuất, duyệt vượt định mức, trừ tồn trong transaction |
| P5 · Theo dõi lỗi | Mã lỗi theo dòng sản lượng và báo cáo Pareto |
| P6 · Quyền và truy vết | Identity, JWT, permission policy, phạm vi chuyền, audit cũ/mới và xóa mềm |
| P7 · Excel và PDF | Nhập danh mục theo lô, báo số dòng lỗi, xuất báo cáo và phiếu lương |
| P8 · Hiệu suất chuyền | SQL view, Dapper, bảng tổng giờ và stored procedure tính lương |

## Ảnh màn hình

Ảnh do Playwright chụp khi chạy kịch bản demo.

| Tiến độ cập nhật trực tiếp | Phiếu xuất vượt định mức chờ duyệt |
| --- | --- |
| ![Tiến độ sản xuất](docs/screenshots/02-live-production.png) | ![Phiếu chờ duyệt](docs/screenshots/03-issue-pending.png) |
| **Kỳ lương đã khóa** | **Từ chối sửa sản lượng trong kỳ khóa** |
| ![Kỳ lương đã khóa](docs/screenshots/04-pay-period-locked.png) | ![Từ chối sửa](docs/screenshots/05-edit-rejected.png) |

## Chạy demo

Cần Docker Compose và SQL Server 2022 container tương thích với máy. Từ thư mục gốc:

```sh
docker compose up -d --build
```

- Giao diện tại http://localhost:4173
- API tại http://localhost:8080, OpenAPI tại http://localhost:8080/openapi/v1.json
- Compose áp dụng migration và tạo dữ liệu mẫu trên database mới. Cấu hình và mật khẩu mặc định dành cho demo cục bộ.

| Tài khoản | Vai trò |
| --- | --- |
| `admin` | Quản trị và nhập Excel |
| `quandoc` | Duyệt sản lượng, điều chỉnh và duyệt xuất vượt định mức |
| `totruong1` | Xem và ghi sản lượng chuyền 1 |
| `thukho` | Lập phiếu xuất và xem tồn |
| `ketoan` | Quản lý kỳ lương và xuất phiếu lương |

Mật khẩu demo chung là `XuongSo-Demo!2026`. Có thể đặt `XUONGSO_DEMO_PASSWORD`,
`XUONGSO_SIGNING_KEY` và `XUONGSO_SQL_PASSWORD` trước khi khởi tạo lần đầu.

Có thể dùng mã bó `DEMO-NEW-01` để thử ghi sản lượng trên chuyền 1. Dùng
[Excel mã hàng mẫu](seed/catalog-valid.xlsx) để nhập sản phẩm mới hoặc
[Excel lỗi mẫu](seed/catalog-invalid-row7.xlsx) để kiểm tra thông báo dòng 7.
Có thêm [Excel công nhân](seed/workers-valid.xlsx) và [Excel định mức](seed/bom-valid.xlsx).
Nhập mã hàng mẫu trước khi nhập định mức mẫu.

## ERD rút gọn

```mermaid
erDiagram
    LINE ||--o{ WORKER : "phân công"
    LINE ||--o{ WORK_ORDER : "sản xuất"
    LINE ||--o{ HOURLY_OUTPUT : "tổng theo giờ"
    PRODUCT ||--o{ WORK_ORDER : "mã hàng"
    PRODUCT ||--o{ OPERATION : "quy trình"
    PRODUCT ||--o{ BOM_LINE : "định mức"
    MATERIAL ||--o{ BOM_LINE : "vật tư"
    MATERIAL ||--o{ STOCK_ISSUE : "xuất kho"
    WORK_ORDER ||--o{ STOCK_ISSUE : "yêu cầu"
    WORK_ORDER ||--o{ BUNDLE : "chia bó"
    BUNDLE ||--o{ OUTPUT_ENTRY : "ghi nhận"
    WORKER ||--o{ OUTPUT_ENTRY : "thực hiện"
    OPERATION ||--o{ OUTPUT_ENTRY : "công đoạn"
    OUTPUT_ENTRY ||--o{ DEFECT_ENTRY : "lỗi"
    OUTPUT_ENTRY o|--o{ OUTPUT_ENTRY : "dòng điều chỉnh"
    ROLE ||--o{ ROLE_PERMISSION : "cấp quyền"
    PERMISSION ||--o{ ROLE_PERMISSION : "quyền"
```

Kỳ lương gồm các dòng đã duyệt có ngày sản xuất trong khoảng ngày của kỳ.
Audit log lưu loại bản ghi, khóa và JSON trước/sau mỗi thay đổi nghiệp vụ.

## Nghiệm thu

Cần .NET 10 SDK, Node 22, Docker, `jq` và `curl`:

```sh
dotnet build -warnaserror
dotnet test tests/XuongSo.UnitTests
dotnet test tests/XuongSo.IntegrationTests
docker compose up -d --build
./scripts/smoke.sh
cd web
npm ci
npm run build
npx playwright install chromium
npx playwright test
```

Chạy Playwright trên dữ liệu demo mới vì các kịch bản thêm bản ghi và khóa kỳ lương.
Playwright ghi [ảnh từng bước](docs/screenshots/) sau khi thực thi.
GitHub Actions có workflow **Acceptance checks** chạy cùng bộ kiểm tra khi push lên `main`, khi mở pull request hoặc theo yêu cầu.
Xem [đặc tả](docs/plan.md) và [quyết định kỹ thuật](docs/decisions.md).
