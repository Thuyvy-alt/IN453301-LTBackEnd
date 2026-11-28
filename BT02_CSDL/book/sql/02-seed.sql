-- sql/02-seed.sql
-- Dữ liệu mẫu: tối thiểu 4 thành viên, 3 khoá học và 6 phiếu đăng ký
-- Có đủ 3 trạng thái (pending, confirmed, cancelled)
-- Có ít nhất 1 thành viên chưa đăng ký khoá nào (thành viên số 5)
-- Có ít nhất 1 khoá học chưa có phiếu đăng ký nào (khoá học số 4)

INSERT INTO members (full_name, email) VALUES
    ('Nguyễn Văn An', 'an.nguyen@eduhub.vn'),
    ('Trần Thị Bình', 'binh.tran@eduhub.vn'),
    ('Lê Minh Châu', 'chau.le@eduhub.vn'),
    ('Phạm Quốc Dũng', 'dung.pham@eduhub.vn'),
    ('Võ Thị Hạnh', 'hanh.vo@eduhub.vn');

INSERT INTO courses (title, capacity) VALUES
    ('Lập trình Back End với ASP.NET Core', 30),
    ('Cơ sở dữ liệu PostgreSQL thực hành', 25),
    ('Thiết kế RESTful API chuẩn công nghiệp', 20),
    ('Docker và triển khai ứng dụng Web', 15);

INSERT INTO registrations (member_id, course_id, status) VALUES
    (1, 1, 'confirmed'),
    (1, 2, 'pending'),
    (2, 1, 'confirmed'),
    (2, 3, 'cancelled'),
    (3, 1, 'confirmed'),
    (4, 3, 'pending');
