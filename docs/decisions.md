# Quyết định kỹ thuật

## Ghi sản lượng

SQL Server khóa dòng bó trong transaction trước khi đọc tổng sản lượng. Các lượt ghi trên cùng bó đi lần lượt, kể cả khi chúng thêm hai dòng mới khác nhau. `RowVersion` bảo vệ riêng trường hợp hai người sửa cùng một dòng từ cùng phiên bản. API trả HTTP 409 khi phiên bản đã cũ.

API gửi sự kiện SignalR sau khi transaction commit. Client nhận ID dòng sản lượng và ID bó trong nhóm của chuyền để tải lại tiến độ. Nếu gửi sự kiện lỗi, giao dịch đã commit vẫn trả kết quả ghi thành công và API ghi log lỗi.

## Tiến độ và phạm vi truy cập

Sản lượng đạt ở công đoạn cuối quyết định tiến độ đơn hàng. Tốc độ dự báo dùng ba ngày lịch, gồm ngày hiện tại. Ngày hiện tại mặc định tính theo múi giờ Việt Nam.

API đọc và API ghi có permission riêng. Token cũng phải chỉ định phạm vi toàn xưởng hoặc một chuyền cụ thể. Truy vấn API và nhóm SignalR cùng áp dụng phạm vi này. Identity xác thực tài khoản. API đưa các permission của nhóm quyền vào JWT có thời hạn và áp dụng policy ở từng endpoint. Tổ trưởng nhận claim chuyền từ tài khoản.

## Lương khoán

Duyệt sản lượng theo ngày và chuyền. Tại thời điểm duyệt, hệ thống lưu đơn giá để thay đổi danh mục sau này không làm thay đổi số tiền của kỳ cũ. Phiếu lương lấy các dòng đã duyệt và chỉ rõ bó, công đoạn cùng số tiền từng dòng.

Dòng điều chỉnh giữ liên kết với dòng gốc và dùng đơn giá gốc nếu đã chốt. Khoản điều chỉnh chỉ được ghi vào ngày thuộc kỳ đang mở và cần lý do. Kỳ khóa giữ nguyên các dòng gốc để có thể đối chiếu.

## Hiệu suất và bảng tổng

View `vw_HourlyOutput` nhóm sản lượng theo chuyền, ngày làm việc và giờ ghi theo giờ Việt Nam. Số phút chuẩn đạt bằng SAM nhân số đạt. Quản trị viên nhập số công nhân và phút làm việc thực tế cho từng chuyền, từng giờ. Tác vụ tổng hợp ghép hai nguồn vào bảng tổng. Hiệu suất ngày chia tổng phút chuẩn đạt cho tổng phút công nhân của các giờ có dữ liệu. Báo cáo hiển thị thiếu giờ làm nếu chưa nhập dữ liệu cho một giờ có sản lượng.

Tác vụ nền cập nhật bảng tổng mỗi 5 phút và tính lại trạng thái lệnh. Endpoint hiệu suất chỉ đọc bảng tổng. Dapper đọc kết quả đã tổng hợp và gọi `sp_PayrollForPeriod` cho báo cáo kỳ. Việc cập nhật cùng một dữ liệu nguồn cho cùng kết quả, kể cả khi chạy lại sau lỗi.

## Tổng quan và giả lập

Trang tổng quan lấy mọi số liệu trong một request qua Dapper `QueryMultiple`. Thành phẩm chỉ tính ở công đoạn cuối. Sản lượng và lỗi đọc từ dòng ghi nhận để cập nhật ngay, còn hiệu suất đọc bảng tổng theo giờ. Tổ trưởng chỉ nhận dữ liệu của chuyền mình.

Chế độ giả lập là một `BackgroundService` mặc định tắt. Mỗi lượt tạo scope riêng vì `DbContext` là scoped, và ghi qua `OutputWriter` như người dùng thật.

## Xuất kho và nhật ký

Các lần xuất cùng vật tư dùng chung khóa trên dòng vật tư để không đọc tồn hoặc tổng xuất đã cũ. Cập nhật tồn và phê duyệt phiếu được ghi trong cùng transaction. Interceptor lưu ảnh chụp trước/sau của dữ liệu nghiệp vụ trong transaction đó. Các trường xác thực như mật khẩu băm và token Identity nằm ngoài nhật ký nghiệp vụ.
