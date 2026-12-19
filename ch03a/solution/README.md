# EduHub.Api — Ch03A (solution)

Bản mẫu chương 3 phần A môn **IN4533 — Lập trình Back End**: Web API bằng **ASP.NET Core (Controller-based) trên .NET 10**, **EF Core 10 + PostgreSQL**. Dữ liệu `members`, `courses`, `registrations` khớp với [Bài tập 02](../../../02_Bai-tap/bai-tap-02-csdl-api.html).

Công nghệ: .NET 10 · EF Core 10.0 + `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0 · `Microsoft.AspNetCore.OpenApi` 10.0 · Scalar.AspNetCore 3.3 · `dotnet-ef` 10.0 (công cụ cục bộ).

## Yêu cầu

- .NET SDK 10.
- PostgreSQL 14 trở lên. Chưa có thì chạy `docker compose up -d` (tạo CSDL `eduhub`, người dùng và mật khẩu `postgres`, cổng 5432).

## Chạy

```bash
dotnet run                # môi trường Development: tự áp dụng migration và nạp dữ liệu mẫu
```

- API: `http://localhost:5080` · tài liệu thử API (Scalar): `http://localhost:5080/scalar/v1` · tệp OpenAPI: `http://localhost:5080/openapi/v1.json`.
- Chuỗi kết nối nằm trong `appsettings.json`. Dùng CSDL khác thì đặt biến môi trường, không sửa mật khẩu thật vào tệp commit:
  `export ConnectionStrings__Default="Host=localhost;Port=5432;Database=eduhub;Username=postgres;Password=postgres"`.
- Chạy `dotnet run` khi chưa có CSDL: EF Core tự tạo CSDL `eduhub` rồi áp dụng migration.

Thử nhanh (sau khi `dotnet run`, cửa sổ khác):

```bash
curl -i http://localhost:5080/api/courses
curl -i -X POST http://localhost:5080/api/courses -H "Content-Type: application/json" \
     -d '{"title":"Web","capacity":0,"fee":10}'          # 400 application/problem+json
scripts/smoke.sh                                         # 39 kiểm tra tự động, cần API đang chạy ở Development
```

## Migration

```bash
dotnet tool restore                          # cài dotnet-ef 10 theo .config/dotnet-tools.json (một lần)
dotnet dotnet-ef migrations add <Tên>        # sinh migration sau khi sửa Entity hoặc cấu hình
dotnet dotnet-ef database update             # áp dụng lên CSDL
dotnet dotnet-ef migrations script           # xem SQL
```

Migration `InitialCreate` đã có trong `Migrations/`.

## Cấu trúc

```
Controllers/   nhận request, trả JSON và mã trạng thái (không chạm DbContext)
Dtos/          Request DTO (Data Annotations) và Response DTO
Services/      nghiệp vụ, ServiceResult (NotFound/Conflict) — không biết HTTP
Domain/        Course, Member, Registration, IClock — lõi, không phụ thuộc EF Core
Data/          AppDbContext, Configurations (Fluent API), CourseRepository, DbSeeder
Mapping/       Entity <-> DTO (viết tay)
Middleware/    RequestTimingMiddleware
Migrations/    do dotnet ef sinh ra
scripts/       smoke.sh
```

Quy tắc phụ thuộc: `Controllers → Services → Data/Domain`; `Domain` không phụ thuộc ai.

## Các endpoint

| Method | URI | Mã |
|---|---|---|
| GET | `/api/courses?search=&page=1&size=10` | 200, 400 |
| GET | `/api/courses/{id}` | 200, 404 |
| POST | `/api/courses` | 201, 400, 409 (trùng tên) |
| PUT | `/api/courses/{id}` | 200, 400, 404, 409 |
| DELETE | `/api/courses/{id}` | 204, 404, 409 (còn đăng ký) |
| GET, POST | `/api/members` · GET `/api/members/{id}` | 200, 201, 400, 404, 409 (trùng email) |
| GET | `/api/courses/{courseId}/registrations?status=` | 200, 404 |
| POST | `/api/courses/{courseId}/registrations` | 201, 400, 404, 409 (đã đăng ký hoặc hết chỗ) |
| PATCH | `/api/registrations/{id}` (`{"status":"confirmed"}` hoặc `"cancelled"`) | 200, 400, 404, 409 |

## Điểm đáng chú ý

- Lỗi nào cũng là `application/problem+json`: 400 do `[ApiController]` tự sinh, 404 và 409 do `ResultExtensions`, 500 do `UseExceptionHandler`.
- Danh sách khoá học đếm số đăng ký bằng **một** câu SQL (truy vấn con tương quan), không phải một truy vấn cho mỗi khoá (xem log SQL khi chạy ở Development).
- `registrations.Status` lưu chuỗi chữ thường (`pending`, `confirmed`, `cancelled`) và có `CHECK`; khoá ngoại `Restrict`; `UNIQUE (CourseId, MemberId)` là chốt chặn cuối cho đăng ký trùng khi hai request đến cùng lúc.
- Danh sách tác vụ và tiêu chí chấm: xem `TASKS.md`.
