# EduHub.Api — Ch03A

Bài hoàn thiện chương 3 phần A môn **IN4533 — Lập trình Back End**: Web API bằng **ASP.NET Core (Controller-based) trên .NET 10**, **EF Core 10 + PostgreSQL**.

Công nghệ: .NET 10 · EF Core 10.0 + `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0 · `Microsoft.AspNetCore.OpenApi` 10.0 · Scalar.AspNetCore 3.3 · `dotnet-ef` 10.0 · xUnit + EF Core SQLite (`tests/EduHub.Api.Tests`).

## Yêu cầu

- .NET SDK 10.
- PostgreSQL 14 trở lên. Chưa có thì chạy `docker compose up -d` (tạo CSDL `eduhub`, người dùng và mật khẩu `postgres`, cổng 5432).

## Chạy ứng dụng

```bash
dotnet run                # môi trường Development: tự áp dụng migration và nạp dữ liệu mẫu
```

- API: `http://localhost:5080`
- Tài liệu thử API (Scalar): `http://localhost:5080/scalar/v1`
- Tệp OpenAPI: `http://localhost:5080/openapi/v1.json`
- Dùng CSDL khác bằng biến môi trường (không commit mật khẩu thật):
  ```bash
  export ConnectionStrings__Default="Host=localhost;Port=5432;Database=eduhub;Username=postgres;Password=postgres"
  ```

## Migration (T3)

Migration `InitialCreate` đã được tạo sẵn trong `Migrations/`. Nếu cần áp dụng thủ công lên CSDL trống:

```bash
dotnet tool restore
dotnet dotnet-ef database update
```

## Kiểm thử

### 1. Smoke test (`scripts/smoke.sh`, T1–T6)

Chạy API ở môi trường Development trên CSDL trống, sau đó ở cửa sổ khác:

```bash
scripts/smoke.sh          # 39 kiểm tra cho ch3a-T1 .. ch3a-T6
```

(Trên Windows Git Bash, nếu `/ucrt64/bin/curl` bị lỗi mã hóa ký tự tiếng Việt trên tham số dòng lệnh, chạy với `PATH="/c/Windows/System32:$PATH" ./scripts/smoke.sh`.)

### 2. Unit / Integration test xUnit (`ch3a-T7b`)

Dự án `tests/EduHub.Api.Tests` kiểm thử `RegistrationService` với `FakeClock` (`IClock`) trên SQLite in-memory (đăng ký hợp lệ, 404 thiếu khoá/thành viên, 409 trùng đăng ký, 409 hết chỗ, phiếu đã huỷ không chiếm chỗ, các chuyển trạng thái hợp lệ/bất hợp lệ, lọc danh sách theo `status`):

```bash
dotnet test tests/EduHub.Api.Tests
```

## Cấu trúc

```
Controllers/   nhận request, trả JSON/ProblemDetails và mã trạng thái (không chạm DbContext)
Dtos/          Request DTO (Data Annotations) và Response DTO
Services/      nghiệp vụ, ServiceResult (NotFound/Conflict) — không biết HTTP
Domain/        Course, Member, Registration, IClock — lõi, không phụ thuộc EF Core
Data/          AppDbContext, Configurations (Fluent API), CourseRepository, DbSeeder
Mapping/       Entity <-> DTO (viết tay)
Middleware/    RequestTimingMiddleware
Migrations/    InitialCreate do dotnet ef sinh ra
scripts/       smoke.sh
tests/         EduHub.Api.Tests (xUnit cho RegistrationService với IClock giả)
```

## Các endpoint

| Method | URI | Mã |
|---|---|---|
| GET | `/api/courses?search=&page=1&size=10` | 200, 400 |
| GET | `/api/courses/{id}` | 200, 404 |
| POST | `/api/courses` | 201, 400, 409 (trùng tên) |
| PUT | `/api/courses/{id}` | 200, 400, 404, 409 |
| DELETE | `/api/courses/{id}` | 204, 404, 409 (còn đăng ký) |
| GET, POST | `/api/members` · GET `/api/members/{id}` | 200, 201, 400, 404, 409 (trùng email) |
| GET | `/api/courses/{courseId}/registrations?status=` | 200, 400, 404 |
| POST | `/api/courses/{courseId}/registrations` | 201, 400, 404, 409 (đã đăng ký hoặc hết chỗ) |
| PATCH | `/api/registrations/{id}` (`{"status":"confirmed"}` hoặc `"cancelled"`) | 200, 400, 404, 409 |
