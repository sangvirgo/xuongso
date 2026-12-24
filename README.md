<div align="center">

<img src="docs/images/hero.png" alt="XưởngSố: trang tổng quan với thành phẩm, hiệu suất chuyền và lệnh có nguy cơ trễ" width="100%">

<h1>XưởngSố</h1>

**Hệ thống điều hành sản xuất (MES) thu nhỏ cho xưởng may**<br>
Theo dõi xưởng theo thời gian thực, ghi sản lượng theo bó, xuất vật tư và tính lương khoán.

[![Acceptance checks](https://github.com/sangvirgo/xuongso/actions/workflows/ci.yml/badge.svg)](https://github.com/sangvirgo/xuongso/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![SQL Server 2022](https://img.shields.io/badge/SQL_Server-2022-344D7F)
![React 19](https://img.shields.io/badge/React-19-20232A?logo=react&logoColor=61DAFB)
![TypeScript 5.9](https://img.shields.io/badge/TypeScript-5.9-3178C6?logo=typescript&logoColor=white)
![Docker Compose](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)

[Chạy thử](#chạy-thử) · [Màn hình](#màn-hình) · [Điểm kỹ thuật](#điểm-kỹ-thuật) · [Kiến trúc](#kiến-trúc) · [Kiểm thử](#kiểm-thử)

</div>

> Dữ liệu của dự án hoàn toàn tự tạo.

## Cập nhật trực tiếp

Tổ trưởng ghi sản lượng ở một tab, bảng tiến độ ở tab khác tự cập nhật qua SignalR.

![Ghi 6 sản phẩm ở tab bên trái, tiến độ May thân ở tab bên phải tăng từ 82% lên 88%](docs/images/live-update.gif)

## Màn hình

<table>
  <tr>
    <td width="50%"><img src="docs/images/inventory.png" alt="Phiếu xuất vải vượt định mức đang chờ quản đốc duyệt"></td>
    <td width="50%"><img src="docs/images/payroll.png" alt="Danh sách kỳ lương và phiếu lương từng bó"></td>
  </tr>
  <tr>
    <td><b>Kho vật tư.</b> Phiếu vượt định mức phải chờ quản đốc duyệt, duyệt xong mới trừ tồn.</td>
    <td><b>Lương khoán.</b> Mỗi dòng tiền truy ngược được về bó hàng và công đoạn.</td>
  </tr>
  <tr>
    <td><img src="docs/images/reports.png" alt="Báo cáo hiệu suất chuyền theo ngày"></td>
    <td><img src="docs/images/import-error.png" alt="Nhập Excel báo lỗi ở dòng 7"></td>
  </tr>
  <tr>
    <td><b>Báo cáo.</b> Hiệu suất chuyền theo ngày và giờ, lỗi theo công đoạn và công nhân.</td>
    <td><b>Nhập Excel.</b> Chỉ rõ dòng sai, và không nhập dòng nào nếu tệp có lỗi.</td>
  </tr>
</table>

Tổ trưởng dùng được ngay trên điện thoại tại chuyền:

![Tiến độ, ghi sản lượng và báo cáo trên điện thoại](docs/images/mobile.png)

Ảnh từng bước do Playwright chụp nằm trong [docs/screenshots](docs/screenshots/).

## Bài toán

| Bài toán | Luồng trong ứng dụng |
| --- | --- |
| **Tổng quan xưởng** | Thành phẩm, tỷ lệ lỗi, hiệu suất, tốc độ đang làm so với tốc độ cần để kịp hạn |
| **Theo dõi đơn hàng** | Lệnh sản xuất, QR theo bó, tiến độ từng công đoạn, dự báo trễ |
| **Ghi sản lượng** | Ghi theo bó, công nhân và công đoạn, có kiểm tra số lượng |
| **Lương khoán** | Duyệt theo ngày, khóa kỳ, dòng điều chỉnh, phiếu lương truy ngược từng bó |
| **Xuất vật tư** | Định mức và hao hụt, đề nghị xuất, duyệt vượt định mức |
| **Theo dõi lỗi** | Mã lỗi theo dòng sản lượng và báo cáo Pareto |
| **Quyền và truy vết** | Phân quyền theo chức năng và theo chuyền, nhật ký cũ/mới, xóa mềm |
| **Excel và PDF** | Nhập danh mục theo lô, xuất báo cáo và phiếu lương |
| **Hiệu suất chuyền** | Phút chuẩn đạt so với phút làm việc thực tế |

## Điểm kỹ thuật

| Tình huống | Cách xử lý | Mã nguồn |
| --- | --- | --- |
| Hai người cùng ghi một bó | Khóa dòng bó bằng `UPDLOCK, HOLDLOCK` trước khi đọc tổng, nên không ghi vượt số lượng | [OutputWriter.cs](src/XuongSo.Infrastructure/Production/OutputWriter.cs) |
| Hai người cùng sửa một dòng | `RowVersion` phát hiện phiên bản cũ, API trả HTTP 409 | [OutputWriter.cs](src/XuongSo.Infrastructure/Production/OutputWriter.cs) |
| Khóa kỳ khi còn sản lượng chưa duyệt | Từ chối khóa. Kỳ đã khóa chỉ được bù bằng dòng điều chỉnh ở kỳ đang mở | [PayrollService.cs](src/XuongSo.Infrastructure/Payroll/PayrollService.cs) |
| Nhiều phiếu cùng xuất một vật tư | Trừ tồn và duyệt phiếu trong cùng transaction, tồn không âm | [InventoryWriter.cs](src/XuongSo.Infrastructure/Inventory/InventoryWriter.cs) |
| Truy vết thay đổi | EF Core interceptor lưu JSON trước/sau của dữ liệu nghiệp vụ | [AuditInterceptor.cs](src/XuongSo.Infrastructure/Security/AuditInterceptor.cs) |
| Dự báo trễ hạn | So tốc độ 3 ngày gần nhất với tốc độ cần, dùng chung quy tắc Domain với bảng tiến độ | [OverviewQueries.cs](src/XuongSo.Infrastructure/Reporting/OverviewQueries.cs) |
| Giả lập xưởng | `BackgroundService` ghi qua `OutputWriter`, nên vẫn chịu mọi khóa và quy tắc | [ShopFloorSimulator.cs](src/XuongSo.Api/Demo/ShopFloorSimulator.cs) |
| Báo cáo không quét lại dữ liệu gốc | Tác vụ nền cập nhật bảng tổng mỗi 5 phút, Dapper đọc kết quả | [ReportingRefresh.cs](src/XuongSo.Infrastructure/Reporting/ReportingRefresh.cs) |

Lý do chọn từng cách nằm trong [quyết định kỹ thuật](docs/decisions.md).

## Chạy thử

Chỉ cần Docker Compose. Từ thư mục gốc:

```sh
docker compose up -d --build
```

Mở **http://localhost:4173** và đăng nhập bằng mật khẩu chung `XuongSo-Demo!2026`.

Muốn xem xưởng tự chạy, bật chế độ giả lập rồi mở trang **Tổng quan** bằng tài khoản `quandoc`:

```sh
XUONGSO_SIMULATE=true docker compose up -d --build
```

Cứ 3 giây một lượt sản lượng được ghi qua đúng luồng nghiệp vụ thật, biểu đồ và danh sách tự cập nhật. Nút **Toàn màn hình** dùng cho màn hình treo tại xưởng.

| Tài khoản | Vai trò | Thử ngay |
| --- | --- | --- |
| `totruong1` | Tổ trưởng chuyền 1 | Ghi sản lượng cho bó `DEMO-NEW-01` |
| `thukho` | Thủ kho | Xuất 150 m vải cotton cho `DEMO-NEW` để tạo phiếu chờ duyệt |
| `quandoc` | Quản đốc | Duyệt phiếu xuất và sản lượng trong ngày |
| `ketoan` | Kế toán | Xem phiếu lương, tải PDF, khóa kỳ |
| `admin` | Quản trị | Nhập [Excel hợp lệ](seed/catalog-valid.xlsx) hoặc [Excel lỗi dòng 7](seed/catalog-invalid-row7.xlsx) |

API ở http://localhost:8080, tài liệu OpenAPI ở http://localhost:8080/openapi/v1.json.
Tắt bằng `docker compose down`, thêm `-v` để xóa cả dữ liệu demo.

<details>
<summary>Cấu hình và tệp mẫu khác</summary>

- Migration và dữ liệu mẫu được tạo tự động trên database mới. Cấu hình và mật khẩu mặc định chỉ dành cho demo cục bộ.
- Có thể đặt `XUONGSO_DEMO_PASSWORD`, `XUONGSO_SIGNING_KEY` và `XUONGSO_SQL_PASSWORD` trước khi khởi tạo lần đầu.
- Đổi cổng bằng `XUONGSO_API_PORT` và `XUONGSO_WEB_PORT`.
- Có thêm [Excel công nhân](seed/workers-valid.xlsx) và [Excel định mức](seed/bom-valid.xlsx). Nhập mã hàng mẫu trước khi nhập định mức mẫu.

</details>

## Kiến trúc

```mermaid
flowchart LR
    web["React + Ant Design"] -->|"REST, JWT"| api["ASP.NET Core API"]
    api -.->|"SignalR"| web
    api --> domain["Domain<br/>quy tắc tính toán"]
    api --> infra["Infrastructure<br/>EF Core, Dapper"]
    infra --> domain
    infra --> db[("SQL Server 2022")]
    worker["Tác vụ nền trong API<br/>tổng hợp mỗi 5 phút"] --> infra
```

| Thư mục | Nội dung |
| --- | --- |
| `src/XuongSo.Domain` | Quy tắc sản lượng, định mức, lương và hiệu suất, không phụ thuộc database |
| `src/XuongSo.Infrastructure` | EF Core, migration, transaction, báo cáo, Excel và PDF |
| `src/XuongSo.Api` | Controller, phân quyền, SignalR, tác vụ nền |
| `web` | Giao diện React, TypeScript |
| `tests` | Unit test và integration test |

<details>
<summary>ERD rút gọn</summary>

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

</details>

## Kiểm thử

| Bộ kiểm tra | Số lượng | Phạm vi |
| --- | ---: | --- |
| Unit test | 32 | Quy tắc tính toán trong Domain |
| Integration test | 36 | API và SQL Server thật qua Testcontainers |
| Smoke test | 9 bước | Từ quét bó đến phiếu lương trên Docker Compose |
| Playwright | 3 kịch bản | Nhập Excel, ghi sản lượng và khóa kỳ, xuất vượt định mức |

GitHub Actions chạy cùng bộ kiểm tra khi push lên `main`, khi mở pull request hoặc theo yêu cầu.

<details>
<summary>Chạy trên máy</summary>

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

Chụp lại ảnh trong README bằng `npm run screenshots` trong thư mục `web`, cần thêm `ffmpeg`.

Chạy Playwright trên dữ liệu demo mới vì các kịch bản thêm bản ghi và khóa kỳ lương.

</details>

## Tài liệu

[Đặc tả](docs/plan.md) · [Quyết định kỹ thuật](docs/decisions.md) · [Hướng dẫn cho agent](AGENTS.md)
