# EduHub.Api — Ch03B (solution)

Bản mẫu chương 3 phần B môn **IN4533 — Lập trình Back End**: thêm **cache** (IMemoryCache, Redis, Output Caching), **API Client có resilience**, **xác thực + phân quyền** (Identity, JWT, Role, Policy, CORS) vào `EduHub.Api` của [Ch03A](../../ch03a/solution/README.md). Slide: `01_Slides/ch03b-cache-auth-broker/slides.html`.

Công nghệ: .NET 10 · EF Core 10 + Npgsql · `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0 · `Microsoft.Extensions.Http.Resilience` 10.11 · `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0 · `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0 · Scalar · `dotnet-ef` 10.0 (công cụ cục bộ).

## Yêu cầu

- .NET SDK 10.
- PostgreSQL 14 trở lên và Redis 7. Chưa có thì chạy `docker compose up -d` (PostgreSQL cổng 5432, CSDL `eduhub_ch03b`; Redis cổng 6379).

## Chạy

```bash
docker compose up -d
dotnet run                # Development: tự áp dụng migration, nạp dữ liệu mẫu, tạo role và tài khoản Admin mẫu
```

- API: `http://localhost:5081` · Scalar: `http://localhost:5081/scalar/v1`.
- Tài khoản Admin mẫu (chỉ Development, cấu hình ở `Seed:Admin`): `admin@eduhub.local` / `Admin@12345`.
- Đổi cấu hình bằng biến môi trường, không sửa bí mật thật vào tệp commit: `ConnectionStrings__Default`, `Redis__ConnectionString`, `Jwt__SecretKey` (≥ 32 ký tự; ngoài Development bắt buộc phải có).
- Cổng Redis khác 6379: `export Redis__ConnectionString=localhost:6380`.

Thử nhanh:

```bash
curl -s http://localhost:5081/api/courses/catalog
curl -s -X POST http://localhost:5081/api/auth/login -H 'Content-Type: application/json' \
     -d '{"email":"admin@eduhub.local","password":"Admin@12345"}'            # {"token":"...","expiresAt":"..."}
curl -s -X POST http://localhost:5081/api/courses -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
     -d '{"title":"Docker cơ bản","capacity":30,"fee":500000}'
curl -s http://localhost:5081/api/weather                                    # gọi API thời tiết giả cục bộ
scripts/smoke.sh                                                             # 68 kiểm tra tự động, cần API đang chạy ở Development
```

## Migration

```bash
dotnet tool restore
dotnet dotnet-ef migrations add <Tên>
dotnet dotnet-ef database update
```

Có hai migration: `InitialCreate` (bảng của Ch03A) và `AddIdentity` (bảng `AspNetUsers`, `AspNetRoles`, ...).

## Cấu trúc (phần mới so với Ch03A)

```
Caching/       CachePolicies: tên policy và tag của Output Cache
Security/      AuthPolicies: tên policy phân quyền và tên chính sách CORS
Services/      ICourseCache + CourseCache (T1, T2), ITokenService + TokenService (T5)
Weather/       WeatherClient (typed client) và record của JSON (T4)
FakeWeather/   API thời tiết giả chạy cùng ứng dụng, chỉ Development (/fake-weather/...)
Diagnostics/   SqlCommandCounter + /api/diagnostics/cache: đếm câu SQL để smoke.sh chứng minh cache hit không chạm CSDL
Data/          thêm ApplicationUser, IdentitySeeder; AppDbContext kế thừa IdentityDbContext
Controllers/   thêm AuthController, WeatherController; [Authorize] và Output Cache trên các controller cũ
```

## Các endpoint mới và đã đổi

| Method | URI | Quyền | Mã |
|---|---|---|---|
| POST | `/api/auth/register` | công khai | 201 (role Member), 400, 409 |
| POST | `/api/auth/login` | công khai | 200 (token), 400, 401 |
| GET | `/api/auth/me` | đăng nhập | 200, 401 |
| GET | `/api/courses/catalog` | công khai, Output Cache 60 s + `Cache-Control: public,max-age=30` | 200 |
| GET | `/api/courses`, `/api/courses/{id}` | công khai, cache Redis / IMemoryCache | 200, 400, 404 |
| POST, PUT | `/api/courses` | policy `AdminOnly` | 201/200, 400, 401, 403, 404, 409 |
| DELETE | `/api/courses/{id}` | policy `CanDeleteCourses` (claim `Permission = courses.delete`) | 204, 401, 403, 404, 409 |
| GET, POST | `/api/members` | `AdminOnly` | như Ch03A + 401, 403 |
| POST, PATCH | đăng ký | đăng nhập | như Ch03A + 401 |
| GET | `/api/courses/{id}/registrations` | `AdminOnly` | 200, 401, 403, 404 |
| GET | `/api/weather` | công khai | 200, 502, 503, 504 |
| GET | `/api/diagnostics/cache`, `/fake-weather/*` | chỉ Development | — |

## Điểm đáng chú ý

- **Cache-aside và invalidation:** đọc thì tìm cache trước; ghi CSDL xong mới xoá cache. `RegisteredCount` nằm trong chi tiết và danh sách khoá học nên đăng ký mới cũng xoá cache.
- **Redis và khoá phiên bản:** danh sách khoá học có khoá riêng cho từng (search, page, size); thay đổi một khoá phiên bản duy nhất làm mọi danh sách cũ hết giá trị, không cần quét khoá. Redis lỗi thì API vẫn chạy (đọc CSDL, ghi log cảnh báo; mỗi lần mất khoảng 5 giây chờ kết nối vì `ConnectTimeout` mặc định).
- **Output Cache và CORS:** `UseOutputCache` đứng sau `UseCors` và `UseAuthorization`; policy có `SetVaryByHeader("Origin")` để header CORS của origin này không bị phát lại cho origin khác. `[ResponseCache]` chỉ sinh header, trình duyệt giữ bản sao tới 30 giây mà server không xoá được.
- **Resilience:** `AddStandardResilienceHandler` (timeout từng lần, retry mũ có jitter, circuit breaker, timeout tổng). Trong Development các ngưỡng nhỏ (1 s, 3 s, mạch nghỉ 3 s) để thử nhanh; `appsettings.json` giữ số thực tế. POST/PUT/DELETE không bị retry.
- **JWT:** access token sống 30 phút, chứa role và claim; khoá ký từ cấu hình; `ClockSkew` 1 phút; `AddIdentityCore` (không cookie). Sai email và sai mật khẩu cùng nhận một câu trả lời 401.
- **CORS:** chỉ origin `http://localhost:5173` (front-end IN4529); `UseCors` đứng trước `UseAuthentication` nên phản hồi 401 vẫn mang header CORS.
- Danh sách nhiệm vụ và tiêu chí chấm: xem `TASKS.md`. Message broker (mục 3.13) là Challenge T7, solution không cài sẵn.
