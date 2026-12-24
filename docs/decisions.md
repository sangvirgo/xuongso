# Quyết định kỹ thuật

## Ghi sản lượng

SQL Server khóa dòng bó trong transaction trước khi đọc tổng sản lượng. Các lượt ghi trên cùng bó đi lần lượt, kể cả khi chúng thêm hai dòng mới khác nhau. `RowVersion` bảo vệ riêng trường hợp hai người sửa cùng một dòng từ cùng phiên bản. API trả HTTP 409 khi phiên bản đã cũ.

API gửi sự kiện SignalR sau khi transaction commit. Client nhận ID dòng sản lượng và ID bó trong nhóm của chuyền để tải lại tiến độ. Nếu gửi sự kiện lỗi, giao dịch đã commit vẫn trả kết quả ghi thành công và API ghi log lỗi.

## Tiến độ và phạm vi truy cập

Sản lượng đạt ở công đoạn cuối quyết định tiến độ đơn hàng. Tốc độ dự báo dùng ba ngày lịch, gồm ngày hiện tại. Ngày hiện tại mặc định tính theo múi giờ Việt Nam.

API đọc và API ghi có permission riêng. Token cũng phải chỉ định phạm vi toàn xưởng hoặc một chuyền cụ thể. Truy vấn API và nhóm SignalR cùng áp dụng phạm vi này. Ở bước này, API nhận JWT từ issuer được cấu hình. Identity và quy trình cấp JWT nội bộ nằm trong phần triển khai tiếp theo.

## Lương khoán

Duyệt sản lượng theo ngày và chuyền. Tại thời điểm duyệt, hệ thống lưu đơn giá để thay đổi danh mục sau này không làm thay đổi số tiền của kỳ cũ. Phiếu lương lấy các dòng đã duyệt và chỉ rõ bó, công đoạn cùng số tiền từng dòng.

Dòng điều chỉnh giữ liên kết với dòng gốc và dùng đơn giá gốc nếu đã chốt. Khoản điều chỉnh chỉ được ghi vào ngày thuộc kỳ đang mở và cần lý do. Kỳ khóa giữ nguyên các dòng gốc để có thể đối chiếu.
