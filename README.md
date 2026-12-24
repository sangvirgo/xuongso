# XưởngSố

MES mini cho xưởng may bằng C# và ASP.NET Core. Dữ liệu demo của dự án hoàn toàn tự tạo.

## Chạy bộ khung

Cần SDK .NET 10. Từ thư mục gốc, chạy:

```sh
dotnet build -warnaserror
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/XuongSo.Api -- --urls http://localhost:5080
```

- `GET /health/live` kiểm tra tiến trình API.
- `GET /openapi/v1.json` trả về OpenAPI trong môi trường Development.

Xem [đặc tả và tiêu chí nghiệm thu](docs/plan.md).

## Tiến độ

- Phase 1 thiết lập solution .NET 10, API controllers, ProblemDetails và OpenAPI.
- Phase 2 thêm quy tắc Domain và unit test cho P1–P2. Phần này tính tiến độ theo công đoạn cuối, dự báo trễ theo ba ngày lịch gồm hôm nay, giới hạn sản lượng từng bó và kiểm tra thứ tự công đoạn khi ghi hoặc sửa.

API sản xuất, lưu SQL Server, RowVersion, SignalR và test tích hợp P1–P2 sẽ được nối ở bước tiếp theo. Các mục P3–P8 nằm trong đặc tả.
