-- sql/01-schema.sql
-- Tạo lược đồ cơ sở dữ liệu cho hệ thống EduHub mini

DROP TABLE IF EXISTS registrations CASCADE;
DROP TABLE IF EXISTS courses CASCADE;
DROP TABLE IF EXISTS members CASCADE;

-- Bảng thành viên
CREATE TABLE members (
    id        INT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    full_name VARCHAR(100) NOT NULL,
    email     VARCHAR(150) NOT NULL UNIQUE
);

-- Bảng khoá học
CREATE TABLE courses (
    id       INT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    title    VARCHAR(150) NOT NULL,
    capacity INT NOT NULL CHECK (capacity > 0)
);

-- Bảng phiếu đăng ký khoá học
CREATE TABLE registrations (
    id         INT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    member_id  INT NOT NULL REFERENCES members(id) ON DELETE CASCADE,
    course_id  INT NOT NULL REFERENCES courses(id) ON DELETE CASCADE,
    status     VARCHAR(20) NOT NULL DEFAULT 'pending'
               CHECK (status IN ('pending', 'confirmed', 'cancelled')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_registrations_member_course UNIQUE (member_id, course_id)
);
