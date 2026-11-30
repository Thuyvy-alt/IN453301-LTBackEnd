# IN453301 – Bài tập 02: EduHub mini — Cơ sở dữ liệu PostgreSQL và REST API

## Thông tin sinh viên

- **Họ và tên:** `NGUYỄN THÚY VY`
- **MSSV:** `0024418327`
- **Học phần:** Lập trình Back End (`IN453301`)
- **Học kỳ:** Học kỳ 1, năm học 2026 – 2027

---

## Cấu trúc thư mục

```text
IN4533-BT02-<MSSV>/
├── sql/
│   ├── 01-schema.sql       # Tạo 3 bảng members, courses, registrations và các ràng buộc
│   ├── 02-seed.sql         # Dữ liệu mẫu (5 thành viên, 4 khoá học, 6 phiếu đăng ký)
│   └── 03-queries.sql      # 3 câu truy vấn SQL kèm chú thích
├── docs/
│   ├── api.md              # Bảng thiết kế REST API và JSON mẫu (RFC 9457)
│   ├── requests.md         # Các lệnh curl kiểm thử API và mã trạng thái dự kiến
│   └── images/             # Ảnh chụp màn hình kết nối PostgreSQL và kết quả gọi thử API
├── src/
│   ├── EduHubApi.csproj    # Dự án ASP.NET Core Minimal API (.NET 10 + Npgsql)
│   ├── Program.cs          # Cài đặt 4 endpoint của registrations
│   ├── appsettings.json    # Cấu hình mẫu (không chứa mật khẩu thật)
│   └── Properties/
│       └── launchSettings.json
└── README.md
```

---

## Phần 1: Cách cài đặt và kết nối PostgreSQL

### Cách đã cài đặt

- Cài đặt trực tiếp **PostgreSQL 18** trên Windows (thư mục công cụ CLI: `C:\Program Files\PostgreSQL\18\bin`, công cụ sử dụng: `psql`, `pg_ctl`, `createdb`).
- Tạo cơ sở dữ liệu `eduhub` trên cổng mặc định `5432` và kết nối bằng `psql`:

```powershell
psql -h localhost -p 5432 -U postgres -d eduhub
```

### Nạp lược đồ, dữ liệu mẫu và chạy truy vấn

```powershell
psql -h localhost -p 5432 -U postgres -d eduhub -f sql/01-schema.sql
psql -h localhost -p 5432 -U postgres -d eduhub -f sql/02-seed.sql
psql -h localhost -p 5432 -U postgres -d eduhub -f sql/03-queries.sql
```

Ảnh chụp màn hình kết nối và chạy SQL thành công: [`docs/images/01-psql-connection.png`](docs/images/01-psql-connection.png)

---

## Phần 2 & 3: Cách chạy ASP.NET Core Minimal API và kiểm thử

### 1. Cấu hình chuỗi kết nối (không lưu mật khẩu thật vào Git)

Thiết lập biến môi trường `EDUHUB_CONNECTION_STRING` (hoặc tạo tệp cục bộ `src/appsettings.Development.json`, đã được liệt kê trong `.gitignore`):

```powershell
$env:EDUHUB_CONNECTION_STRING = "Host=localhost;Port=5432;Database=eduhub;Username=postgres;Password=<MAT_KHAU_CUA_BAN>"
```

### 2. Chạy ứng dụng Minimal API

```powershell
dotnet run --project src/EduHubApi.csproj --urls http://localhost:5000
```

### 3. Kiểm thử bằng `curl`

Xem đầy đủ các lệnh kiểm thử và mã trạng thái dự kiến trong [`docs/requests.md`](docs/requests.md).

Ví dụ gọi thử nhanh:

```bash
curl -i http://localhost:5000/api/v1/courses/1/registrations
curl -i -X POST http://localhost:5000/api/v1/courses/2/registrations \
  -H "Content-Type: application/json" -d '{"memberId": 3}'
```

Ảnh chụp màn hình kết quả gọi thử API: [`docs/images/02-api-curl-test.png`](docs/images/02-api-curl-test.png)
