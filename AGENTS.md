# Hướng dẫn cho agent

XưởngSố là MES thu nhỏ cho xưởng may: ASP.NET Core (.NET 10), SQL Server 2022, React + Ant Design.
Đọc [README](README.md) để nắm nghiệp vụ và [quyết định kỹ thuật](docs/decisions.md) trước khi sửa phần ghi dữ liệu.

## Chạy app

```sh
docker compose up -d --build     # giao diện :4173, API :8080
docker compose down              # thêm -v sẽ xóa dữ liệu demo, hỏi người dùng trước
```

`XUONGSO_SIMULATE=true` bật tác vụ tự ghi sản lượng. Mặc định tắt, và không bật khi chạy test.

Tài khoản và mật khẩu demo nằm trong README.

## Sau khi sửa giao diện

```sh
cd web
npm ci
npx tsc -b
npm run screenshots              # kiểm tra bố cục rồi chụp lại docs/images
npm run screenshots -- --check   # chỉ kiểm tra bố cục
```

Script chạy Playwright ẩn trên một stack Compose riêng (cổng 14173 và 18080) rồi tự dọn, không đụng dữ liệu demo đang có.
Nó mở mọi trang của 5 tài khoản ở 3 cỡ màn hình và dừng nếu thấy trang tràn ngang, chữ bị cắt, nút dính nhau, ngày chưa định dạng, lỗi JavaScript hoặc HTTP.

1. Script báo lỗi thì sửa giao diện trong `web/src`, không nới điều kiện kiểm tra.
2. Chạy lại đến khi qua.
3. Mở từng ảnh trong `docs/images` để xem bằng mắt, rồi commit ảnh cùng thay đổi giao diện.

Cần Docker, Node 22, `ffmpeg` và Chromium của Playwright (`npx playwright install chromium`) hoặc Google Chrome cài sẵn.

## Kiểm thử

```sh
dotnet build -warnaserror
dotnet test tests/XuongSo.UnitTests
dotnet test tests/XuongSo.IntegrationTests   # cần Docker
./scripts/smoke.sh                           # cần app đang chạy
cd web && npx playwright test                # cần app với dữ liệu demo mới
```

Smoke test và Playwright thêm bản ghi, Playwright còn khóa kỳ lương. Chạy chúng trên stack riêng:

```sh
XUONGSO_API_PORT=18080 XUONGSO_WEB_PORT=14173 docker compose -p xuongso-e2e up -d --build
API_URL=http://127.0.0.1:18080 ./scripts/smoke.sh
(cd web && WEB_URL=http://127.0.0.1:14173 npx playwright test)
docker compose -p xuongso-e2e down -v
```

Đặt `PLAYWRIGHT_CHANNEL=chrome` để dùng Chrome cài sẵn. Playwright ghi ảnh từng bước vào `docs/screenshots`.

## Quy ước

- Chữ trên giao diện viết bằng tiếng Việt. Mã lỗi API giữ nguyên, dịch trong `messageOf` ở `web/src/api.ts`.
- Ngày hiển thị qua `dateLabel` và `hourLabel`.
- Ghi sản lượng, lương và kho phải giữ khóa SQL và transaction hiện có. Thay đổi ở đó cần integration test.
- Biểu đồ dùng component trong `web/src/charts.tsx`. Màu theo chuyền, không đổi khi lọc.
- Migration dùng cột vừa thêm phải tách thành lệnh `Sql()` riêng, vì SQL Server biên dịch cả batch trước khi chạy.
- Không commit `.env`, khóa hoặc dữ liệu thật.
