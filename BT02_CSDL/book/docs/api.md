# Thiết kế REST API — EduHub mini (`registrations`)

Tài liệu thiết kế các endpoint cho tài nguyên **registrations** (phiếu đăng ký khoá học) theo chuẩn RESTful API: URI dùng danh từ số nhiều, không chứa động từ, sử dụng đúng HTTP method, mã trạng thái HTTP và định dạng lỗi **Problem Details (RFC 9457)**.

## 2.1. Bảng thiết kế các chức năng của `registrations`

| STT | Chức năng | Method | URI | Request Body | Mã thành công | Các mã lỗi có thể gặp |
|---|---|---|---|---|---|---|
| 1 | Xem danh sách đăng ký của một khoá học | `GET` | `/api/v1/courses/{courseId}/registrations` | *(Không có)* | `200 OK` | `400 Bad Request` (`courseId` không hợp lệ), `404 Not Found` (không tìm thấy khoá học) |
| 2 | Tạo đăng ký | `POST` | `/api/v1/courses/{courseId}/registrations` | `{ "memberId": 3 }` | `201 Created` | `400 Bad Request` (dữ liệu đầu vào không hợp lệ), `404 Not Found` (không tìm thấy khoá học hoặc thành viên), `409 Conflict` (thành viên đã đăng ký khoá học này trước đó hoặc khoá học đã đủ sĩ số) |
| 3 | Xác nhận đăng ký | `PATCH` | `/api/v1/courses/{courseId}/registrations/{registrationId}` | `{ "status": "confirmed" }` | `200 OK` | `400 Bad Request` (trạng thái không hợp lệ), `404 Not Found` (không tìm thấy phiếu đăng ký của khoá học), `409 Conflict` (phiếu không ở trạng thái `pending` hoặc khoá học đã đủ sĩ số) |
| 4 | Huỷ đăng ký | `PATCH` | `/api/v1/courses/{courseId}/registrations/{registrationId}` | `{ "status": "cancelled" }` | `200 OK` | `400 Bad Request` (trạng thái không hợp lệ), `404 Not Found` (không tìm thấy phiếu đăng ký của khoá học), `409 Conflict` (phiếu đã ở trạng thái `cancelled` trước đó) |

> **Ghi chú thiết kế:**
> Toàn bộ URI sử dụng danh từ số nhiều (`/courses`, `/registrations`) và không chứa động từ (`/confirm`, `/cancel`).
> Việc xác nhận và huỷ đăng ký được mô hình hoá thành thao tác cập nhật trạng thái tài nguyên (`PATCH`) với trường `status` nhận giá trị `confirmed` hoặc `cancelled`.

---

## 2.2. Request và Response mẫu cho chức năng Tạo đăng ký

### Request mẫu

```http
POST /api/v1/courses/2/registrations HTTP/1.1
Host: localhost:5000
Content-Type: application/json

{
  "memberId": 3
}
```

### Response thành công (`201 Created`)

```http
HTTP/1.1 201 Created
Content-Type: application/json; charset=utf-8
Location: /api/v1/courses/2/registrations/7

{
  "id": 7,
  "memberId": 3,
  "courseId": 2,
  "status": "pending"
}
```

### Response lỗi trùng đăng ký (`409 Conflict` — Problem Details RFC 9457)

```http
HTTP/1.1 409 Conflict
Content-Type: application/problem+json; charset=utf-8

{
  "type": "https://eduhub.local/problems/duplicate-registration",
  "title": "Duplicate registration",
  "status": 409,
  "detail": "Thành viên có mã 3 đã đăng ký khoá học có mã 2 trước đó.",
  "instance": "/api/v1/courses/2/registrations"
}
```
