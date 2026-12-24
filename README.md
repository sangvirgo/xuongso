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

## API sản xuất

Cấu hình SQL Server bằng `ConnectionStrings__Production`. Dùng EF CLI 10 để áp dụng migration:

```sh
dotnet ef database update --project src/XuongSo.Infrastructure --startup-project src/XuongSo.Api
```

Các endpoint sản xuất dùng JWT từ issuer cấu hình qua `Authentication__Authority` và
`Authentication__Audience`. Token cần `sub`, permission `production.read` hoặc
`production.write` và phạm vi `line_id` hoặc `production_scope=all`.

| Phương thức | Đường dẫn |
| --- | --- |
| GET | `/api/production/bundles/by-qr/{qrCode}` |
| GET | `/api/production/orders/{id}/progress` |
| GET | `/api/production/output/{entryId}` |
| POST | `/api/production/output` |
| PUT | `/api/production/output/{entryId}` |
| SignalR | `/hubs/production` |

Khi sửa sản lượng, gửi `output` và `rowVersion` (Base64) từ lần ghi trước. Dashboard gọi
`SubscribeToLine(lineId)` và nghe sự kiện `OutputChanged` để tải lại tiến độ.

Identity, dữ liệu demo, test tích hợp và các phần P3–P8 đang chờ triển khai.

## API lương khoán

| Phương thức | Đường dẫn | Quyền |
| --- | --- | --- |
| POST | `/api/payroll/periods` | `payroll.manage-periods` |
| PUT | `/api/payroll/periods/{id}/lock` | `payroll.manage-periods` |
| POST | `/api/payroll/approvals` | `payroll.approve-output` |
| POST | `/api/payroll/output/{id}/adjustments` | `payroll.adjust-output` |
| GET | `/api/payroll/periods/{periodId}/workers/{workerId}/payslip` | `payroll.read` |
