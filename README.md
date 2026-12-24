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
