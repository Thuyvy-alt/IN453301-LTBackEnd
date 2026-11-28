# Kiểm thử REST API bằng `curl` — EduHub mini

Trước khi chạy các lệnh dưới đây, khởi động API tại `http://localhost:5000` và đảm bảo đã nạp `sql/01-schema.sql` cùng `sql/02-seed.sql` vào PostgreSQL.

> **Lưu ý trên Windows PowerShell:** khi gọi `curl.exe` với chuỗi JSON, cần escape dấu nháy kép bên trong (`-d '{\"memberId\": 3}'`) hoặc dùng Git Bash / WSL với cú pháp chuẩn như bên dưới.

## 1. Xem danh sách đăng ký của một khoá học (`GET`)

- **Mã trạng thái dự kiến:** `200 OK`

```bash
curl -i http://localhost:5000/api/v1/courses/1/registrations
```

## 2. Tạo đăng ký mới (`POST`)

- **Mã trạng thái dự kiến:** `201 Created` (với dữ liệu seed ban đầu, thành viên `3` chưa đăng ký khoá `2`, phiếu tạo mới sẽ có `id = 7`, `status = "pending"`)

```bash
curl -i -X POST http://localhost:5000/api/v1/courses/2/registrations \
  -H "Content-Type: application/json" \
  -d '{"memberId": 3}'
```

### Kiểm thử trường hợp lỗi trùng đăng ký (gọi lại lần 2)

- **Mã trạng thái dự kiến:** `409 Conflict` (`Content-Type: application/problem+json`)

```bash
curl -i -X POST http://localhost:5000/api/v1/courses/2/registrations \
  -H "Content-Type: application/json" \
  -d '{"memberId": 3}'
```

## 3. Xác nhận đăng ký (`PATCH`)

- **Mã trạng thái dự kiến:** `200 OK` (chuyển phiếu đăng ký `id = 7` từ `pending` sang `confirmed`)

```bash
curl -i -X PATCH http://localhost:5000/api/v1/courses/2/registrations/7 \
  -H "Content-Type: application/json" \
  -d '{"status": "confirmed"}'
```

## 4. Huỷ đăng ký (`PATCH`)

- **Mã trạng thái dự kiến:** `200 OK` (chuyển phiếu đăng ký `id = 2` của khoá `2` sang `cancelled`)

```bash
curl -i -X PATCH http://localhost:5000/api/v1/courses/2/registrations/2 \
  -H "Content-Type: application/json" \
  -d '{"status": "cancelled"}'
```
