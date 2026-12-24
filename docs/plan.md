# XưởngSố: MES mini cho xưởng may (C# / .NET)

Spec để giao cho agent làm trong một lần. Viết ngày 10/12/2026.

Mục tiêu: một dự án C# nhỏ nhưng giải quyết đúng việc nhà máy cần.

Quy tắc cho agent:
- Viết mới hoàn toàn. Dữ liệu demo tự tạo.
- Mỗi bài toán ở mục 2 chỉ được coi là xong khi các test chấp nhận của nó (mục 5) pass.
- Không tự đánh dấu xong nếu còn test đỏ hoặc test bị skip.

---

## 1. Công nghệ

| Phần | Dùng |
|---|---|
| Runtime | .NET 10 (LTS), C# mới nhất, `Nullable` bật, `TreatWarningsAsErrors` |
| API | ASP.NET Core Web API (controllers), ProblemDetails cho mọi lỗi, OpenAPI |
| CSDL | SQL Server 2022 (Docker), EF Core + migrations |
| Báo cáo | Dapper + 1 SQL view (`vw_HourlyOutput`) + 1 stored procedure (`sp_PayrollForPeriod`) |
| Auth | ASP.NET Core Identity + JWT; phân quyền theo **permission** (policy), role chỉ là nhóm quyền |
| Realtime | SignalR hub `/hubs/production` |
| Việc nền | `BackgroundService`: tổng hợp sản lượng theo giờ, cảnh báo đơn trễ |
| Validate | FluentValidation |
| Excel / PDF | ClosedXML (import/export), QuestPDF (phiếu lương) |
| Frontend | React + TypeScript + Vite, Ant Design, TanStack Query, `@microsoft/signalr` |
| Test backend | xUnit, FluentAssertions, **Testcontainers.MsSql** (DB thật), `WebApplicationFactory` |
| Test E2E | Playwright (TypeScript) |
| Hạ tầng | Docker Compose (db, api, web), GitHub Actions chạy toàn bộ test |

Cấu trúc:

```
xuongso/
  src/XuongSo.Api/            # endpoints, auth, SignalR, DI
  src/XuongSo.Domain/         # entity + quy tắc nghiệp vụ (không phụ thuộc EF)
  src/XuongSo.Infrastructure/ # EF Core, Dapper, Excel, PDF, audit interceptor
  tests/XuongSo.UnitTests/
  tests/XuongSo.IntegrationTests/   # Testcontainers SQL Server
  web/                         # React
  web/e2e/                     # Playwright
  seed/                        # file Excel mẫu + seeder
  docker-compose.yml
  docs/decisions.md            # các quyết định kỹ thuật và lý do
```

## 2. Các vấn đề doanh nghiệp cần giải quyết

Mỗi mục: vấn đề thật ở xưởng → hệ thống phải làm gì → quy tắc bắt buộc.

### P1. Không biết đơn hàng đang ở đâu, có kịp hạn giao không
- Lệnh sản xuất (WorkOrder) cho một mã hàng, số lượng, hạn giao, chuyền. Chia thành **bó** (Bundle), mỗi bó có mã QR.
- Tiến độ = sản lượng đạt của **công đoạn cuối** / số lượng đơn. Hiện % theo từng công đoạn.
- Dự báo trễ: tốc độ trung bình 3 ngày gần nhất × số ngày còn lại < số còn thiếu → đánh dấu `AtRisk`.

### P2. Sản lượng ghi giấy, cuối ngày mới biết, hay sai
- Tổ trưởng quét QR bó, chọn công đoạn + công nhân, nhập số đạt và số lỗi.
- Quy tắc:
  - Tổng số đạt của một công đoạn trên một bó ≤ số lượng bó.
  - Công đoạn sau không vượt công đoạn trước (cấu hình `EnforceSequence`, mặc định bật).
  - Công nhân phải đang hoạt động và thuộc đúng chuyền của lệnh.
  - Hai người sửa cùng một dòng: optimistic concurrency (`RowVersion`), người sau nhận 409.
- Dashboard cập nhật qua SignalR trong vòng 2 giây sau khi ghi.

### P3. Tính lương khoán sai, công nhân khiếu nại
- Lương khoán = Σ (số đạt **đã duyệt** × đơn giá công đoạn) trong kỳ.
- Quản đốc duyệt sản lượng theo ngày. Kế toán khóa kỳ lương.
- Quy tắc:
  - Dòng đã duyệt hoặc thuộc kỳ đã khóa: không sửa, không xoá. Muốn sửa phải tạo **dòng điều chỉnh** (số âm/dương, bắt buộc có lý do), dòng này rơi vào kỳ đang mở.
  - Phiếu lương truy ngược được từng bó / công đoạn tạo ra tiền.

### P4. Xuất vật tư vượt định mức, thất thoát
- Định mức (BOM): vật tư / sản phẩm + % hao hụt.
- Phiếu xuất kho cho lệnh sản xuất. Tổng xuất cho lệnh > định mức × SL × (1 + hao hụt) → phiếu `Pending`, cần quyền `inventory.approve-overissue`.
- Tồn kho không được âm. Duyệt phiếu và trừ tồn nằm trong **một transaction**.

### P5. Hàng lỗi không biết do đâu
- Ghi mã lỗi + số lượng gắn với dòng sản lượng (bó, công đoạn, công nhân).
- Báo cáo Pareto lỗi theo công đoạn và theo công nhân, lọc theo ngày/chuyền/đơn.

### P6. Ai sửa số liệu, lúc nào, không ai biết
- Phân quyền theo permission, kiểm tra ở API (không chỉ ẩn nút trên UI).
- Vai trò mẫu: Admin, Quản đốc, Tổ trưởng, Thủ kho, Kế toán. Tổ trưởng chỉ thấy và ghi cho **chuyền của mình**.
- Audit log tự động qua EF Core `SaveChangesInterceptor`: entity, id, hành động, JSON cũ/mới, người, thời điểm, lý do.
- Danh mục xoá mềm; dữ liệu sản xuất không bao giờ xoá cứng.

### P7. Sếp vẫn cần Excel
- Import Excel: mã hàng + quy trình công đoạn (SAM, đơn giá), công nhân, định mức. Báo lỗi theo **số dòng** khi file sai, không import một nửa.
- Export Excel: báo cáo sản lượng ngày, lương kỳ. PDF: phiếu lương từng công nhân.

### P8. Hiệu suất chuyền
- Hiệu suất = Σ(SAM × số đạt) / (số công nhân × phút làm việc) theo giờ và theo ngày, đọc từ `vw_HourlyOutput`.
- `BackgroundService` ghi bảng tổng theo giờ mỗi 5 phút; endpoint báo cáo đọc bảng tổng, không quét bảng chi tiết.

Không làm: kế toán, mua hàng, MRP, kết nối máy thật.

## 3. Mô hình dữ liệu (lõi)

```
Line(Id, Name)
Worker(Id, Code, Name, LineId, IsActive)
Product(Id, Code, Name, IsDeleted)
Operation(Id, ProductId, Seq, Name, SamMinutes, PieceRate)
Material(Id, Code, Name, Unit, OnHand)
BomLine(ProductId, MaterialId, QtyPerUnit, WastePct)
WorkOrder(Id, Code, ProductId, Qty, DueDate, LineId, Status)
Bundle(Id, WorkOrderId, No, Qty, QrCode)
OutputEntry(Id, BundleId, OperationId, WorkerId, GoodQty, DefectQty, WorkDate,
            Status[Open|Approved], AdjustsEntryId?, Reason?, RecordedBy, RowVersion)
DefectEntry(Id, OutputEntryId, DefectCode, Qty)
StockIssue(Id, WorkOrderId, MaterialId, Qty, Status[Draft|Pending|Approved|Rejected], ApprovedBy?)
PayPeriod(Id, FromDate, ToDate, LockedAt?, LockedBy?)
HourlyOutput(LineId, Hour, GoodQty, EarnedMinutes, Headcount)
AuditLog(Id, Entity, EntityId, Action, OldJson, NewJson, UserId, At, Reason?)
Identity tables + Permission, RolePermission
```

Index tối thiểu: `OutputEntry(WorkDate, BundleId)`, `OutputEntry(WorkerId, WorkDate)`, `Bundle(QrCode)` unique, `HourlyOutput(LineId, Hour)` unique.

## 4. Dữ liệu demo (seeder, chạy được lặp lại)

- 3 chuyền, 40 công nhân, 2 mã hàng × 15–25 công đoạn, 5 vật tư có định mức.
- 4 lệnh sản xuất: 1 đúng tiến độ, 1 `AtRisk`, 1 đã xong, 1 mới tạo.
- 10 ngày sản lượng có lỗi rải rác; 1 kỳ lương đã khóa, 1 kỳ đang mở.
- Tài khoản: `admin`, `quandoc`, `totruong1` (chuyền 1), `thukho`, `ketoan`, cùng mật khẩu demo ghi trong README (chỉ dùng cho demo).
- File Excel mẫu trong `seed/` (một file đúng, một file có lỗi ở dòng 7 để test import).

## 5. Cách agent kiểm tra (test chấp nhận)

Agent chạy theo thứ tự này. Tất cả phải xanh mới được báo xong.

```bash
dotnet build -warnaserror
dotnet test tests/XuongSo.UnitTests
dotnet test tests/XuongSo.IntegrationTests        # cần Docker: Testcontainers tự bật SQL Server
docker compose up -d --build && ./scripts/smoke.sh  # gọi API thật, in PASS/FAIL từng bước
cd web && npm ci && npm run build && npx playwright test
```

### 5.1 Test tích hợp (xUnit + Testcontainers + WebApplicationFactory, gọi HTTP thật)

Tên test viết như câu nghiệp vụ. Danh sách bắt buộc:

| Bài toán | Test |
|---|---|
| P1 | `Progress_uses_last_operation_good_qty` · `Order_marked_at_risk_when_pace_too_slow` |
| P2 | `Cannot_record_more_than_bundle_quantity` · `Later_operation_cannot_exceed_previous_when_sequence_enforced` · `Sequence_check_skipped_when_disabled` · `Inactive_worker_rejected` · `Worker_from_other_line_rejected` · `Concurrent_edit_returns_409` · `Recording_output_pushes_signalr_event` |
| P3 | `Payroll_counts_only_approved_output` · `Approved_entry_cannot_be_edited_or_deleted` · `Locked_period_rejects_edit` · `Adjustment_requires_reason_and_lands_in_open_period` · `Payslip_lines_trace_back_to_bundles` |
| P4 | `Issue_within_norm_auto_approved` · `Over_norm_issue_goes_pending` · `Pending_issue_needs_overissue_permission` · `Stock_never_negative` · `Approval_and_stock_deduction_are_atomic` (giả lập lỗi giữa chừng → tồn không đổi) |
| P5 | `Defect_pareto_groups_by_operation_and_worker` |
| P6 | `Endpoint_without_permission_returns_403` · `Team_lead_sees_only_own_line` · `Every_change_writes_audit_log_with_old_and_new` · `Catalog_delete_is_soft` |
| P7 | `Valid_excel_imports_all_rows` · `Invalid_excel_reports_row_number_and_imports_nothing` · `Daily_report_export_opens_in_closedxml_with_expected_totals` · `Payslip_pdf_generated_non_empty` |
| P8 | `Efficiency_matches_hand_calculation` (dữ liệu cố định, kết quả tính tay ghi trong test) · `Hourly_aggregate_job_is_idempotent` · `Stored_procedure_payroll_matches_ef_calculation` |

Quy tắc test:
- Không mock DB. Mỗi lớp test dùng một DB riêng hoặc reset bằng Respawn.
- Không `Thread.Sleep`; chờ SignalR bằng `TaskCompletionSource` có timeout 5 s.
- Thời gian lấy qua `TimeProvider` để test được kỳ lương, dự báo trễ.

### 5.2 Unit test (Domain, không DB)
Quy tắc sản lượng, công thức lương, công thức hiệu suất, dự báo trễ, kiểm tra định mức: mỗi quy tắc có ca biên (0, đúng bằng giới hạn, vượt 1).

### 5.3 Smoke test (`scripts/smoke.sh`, chạy trên Docker Compose)
Đăng nhập `totruong1` → quét QR một bó → ghi sản lượng → đăng nhập `quandoc` → duyệt → đăng nhập `ketoan` → tính lương → kiểm tra số tiền khớp. Mỗi bước in `PASS`/`FAIL`, exit code ≠ 0 nếu có bước fail.

### 5.4 E2E Playwright (kịch bản demo)
1. `admin` import file Excel mẫu, thấy số dòng đã import.
2. `totruong1` ghi sản lượng một bó; tab thứ hai mở dashboard thấy con số tăng mà không cần reload.
3. `thukho` xuất vượt định mức → phiếu Pending; `quandoc` duyệt → tồn giảm.
4. `ketoan` khóa kỳ; `totruong1` sửa dòng cũ → thấy thông báo lỗi, không sửa được.
5. Chụp ảnh màn hình từng bước vào `docs/screenshots/` (dùng luôn cho README).

### 5.5 Kiểm tra cuối (agent tự đối chiếu)
- [ ] Mọi test ở 5.1 tồn tại đúng tên và pass, không có test skip.
- [ ] `docker compose up` trên máy sạch: web mở được, đăng nhập 5 tài khoản demo được.
- [ ] OpenAPI liệt kê mọi endpoint, mỗi endpoint có policy quyền.
- [ ] GitHub Actions xanh.
- [ ] README có: bảng bài toán (mục 2), ERD, ảnh chụp, cách chạy, tài khoản demo, ghi chú "dữ liệu hoàn toàn tự tạo".
- [ ] `docs/decisions.md` giải thích: vì sao permission thay vì role, vì sao điều chỉnh thay vì sửa, vì sao RowVersion, vì sao Dapper + view cho báo cáo, vì sao bảng tổng theo giờ.
