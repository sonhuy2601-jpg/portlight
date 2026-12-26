# Portlight 0.9.2 cho Windows x64

## Khi Portlight 0.9.0 báo “NCM did not come up”

Bản 0.9.0 có thể hiện dòng này khi hết thời gian chờ rút cáp, chờ cắm lại hoặc chờ thiết bị mạng USB hoạt động. Thời gian phiên bao gồm cả lúc xin quyền và chờ người dùng. Chỉ nhìn thời gian không đủ để xác định bước lỗi.

1. Mở **Diagnostics** trong bản đang dùng. Nếu có yêu cầu khôi phục, kết nối lại thiết bị ban đầu và hoàn tất **Restore** trước khi cập nhật. Thoát bằng **Exit** ở khay hệ thống.
2. Cài **Portlight-x64.msi** trên máy thử. Đây là bản thử nghiệm chưa ký số. Kiểm tra góc dưới bên trái hiển thị **v0.9.2**. Giữ nguyên Internet qua Ethernet và để Windows Sharing thủ công ở trạng thái tắt.
3. Đợi sao lưu và đồng bộ hoàn tất. Đóng Apple Devices và iTunes. Kết nối trực tiếp iPhone đã mở khóa bằng cáp dữ liệu. Nếu máy tính đã được tin cậy thì không cần đặt lại quyền.
4. Nếu **Devices** vẫn báo **WinUSB candidate**, hãy thử trước với ô **Allow a USB mode request** được chọn và ô **Allow temporary Apple filter...** bỏ chọn. Bấm **Save profile** rồi chọn **Dashboard → Start sharing**. Cách này không thay đổi cấu hình trình điều khiển. Yêu cầu đổi chế độ USB vẫn có thể làm gián đoạn đồng bộ.
5. Giữ nguyên cáp khi thấy **Waiting for the USB network adapter**. Đợi tối đa khoảng 40 giây. Nếu thấy **Sharing active**, tạm tắt Wi-Fi và dữ liệu di động trên iPhone rồi dùng **Diagnostics → Test device** để kiểm tra. Bật lại các kết nối thường dùng sau khi thử.
6. Nếu phần mềm dừng, hãy xem **Connection history → Outcome** mới nhất. Chỉ cần gửi dòng này, gồm tên bước và mã lỗi nếu có. Không cần gửi số sê-ri.

## Nếu đã cho phép thay đổi cấu hình USB nâng cao

Tùy chọn thứ hai là thử nghiệm, có thể thay đổi tạm thời bộ lọc và cấu hình USB. Chỉ sử dụng khi có phương án khôi phục. Nếu ứng dụng yêu cầu, hãy thực hiện đúng thứ tự bên dưới trong vòng một phút.

* **Unplug the USB cable now** — Rút cáp và đợi thông báo đổi.
* **Reconnect the same device now** — Cắm lại đúng iPhone vào cổng USB cũ.
* **Device detected · checking USB** — Giữ máy mở khóa và để nguyên cáp.

Sau khi dừng và khôi phục xong, cắm lại cáp một lần để Windows nạp lại trình điều khiển. Nếu hiện **Recovery pending**, dùng **Diagnostics → Restore**. Không tự xóa driver hay sửa Registry.

Việc kết nối Internet qua USB trên iPhone 13 chạy iOS 26.1 vẫn cần kiểm chứng trên máy thật.
