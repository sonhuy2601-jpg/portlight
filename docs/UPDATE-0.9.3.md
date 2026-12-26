# Portlight 0.9.3 cho Windows x64

## Bản này sửa lỗi `OpenControl / WinUsbOpen (0x00000032)`

Trình điều khiển gốc `AppleUsb.inf` của Apple trên Windows 11 đặt bộ lọc `AppleUsbFilter.dll` (`WUDFRd`) phía trên `WinUSB` ở giao diện `MI_01` (`usbmux`). Bộ lọc này từ chối mở trực tiếp (`0x00000032` = `ERROR_NOT_SUPPORTED`) nếu không mở qua đường dẫn `\MUX1` và gửi lệnh điều khiển USB qua `IOCTL 0x002200A0`. Portlight 0.9.3 đã hỗ trợ trực tiếp giao thức này của driver Apple gốc mà không cần cài thêm `libusb0.sys`.

## Cách thử trên máy cây

1. Trên Portlight cũ (nếu đang chạy): mở **Diagnostics**, nếu thấy yêu cầu **Restore** thì cắm lại iPhone và khôi phục trước, sau đó thoát hẳn bằng **Exit** ở khay hệ thống.
2. Cài **Portlight-x64.msi** (bản thử nghiệm chưa ký số) → mở lên kiểm tra góc dưới bên trái hiện **`v0.9.3`**.
3. Đóng **Apple Devices** và **iTunes**. Mở khóa iPhone 13 và cắm cáp dữ liệu trực tiếp vào máy cây.
4. **Thử chế độ an toàn trước (chỉ tích ô 1):**
   - Vào **Settings** → tích **`Allow a USB mode request over an existing compatible driver`**, bỏ tích ô 2 → bấm **Save profile**.
   - Về **Dashboard → Start sharing**, giữ nguyên cáp và đợi tối đa 40 giây.
5. **Nếu báo `FindNcm / InactiveNcm` hoặc `FindNcm / NcmDriver`:**
   - Nghĩa là lệnh chuyển chế độ USB qua `\MUX1` đã thành công nhưng `AppleLowerFilter` chặn chọn cấu hình NCM hoặc Windows cần bật nhóm CDC.
   - Vào **Settings** → tích thêm ô 2 (**`Allow temporary Apple filter and USB configuration changes`**) → bấm **Save profile** → về **Dashboard → Start sharing** (không cần rút cáp trước).
   - Khi màn hình nhắc, làm đúng thứ tự trong vòng 1 phút:
     - **`Unplug the USB cable now`** → Rút cáp và đợi dòng chữ đổi.
     - **`Reconnect the same device now`** → Cắm lại vào đúng cổng USB cũ.
     - **`Device detected · checking USB`** / **`Waiting for the USB network adapter`** → Giữ máy mở khóa và để nguyên cáp tối đa 40 giây.
6. Nếu gặp lỗi ở bất kỳ bước nào, vào **Connection history** gửi đúng dòng **Outcome** mới nhất. Nếu hiện **Recovery pending**, dùng **Diagnostics → Restore**.
