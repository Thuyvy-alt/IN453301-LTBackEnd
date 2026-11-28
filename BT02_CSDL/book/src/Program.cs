using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();

var connectionString =
    Environment.GetEnvironmentVariable("EDUHUB_CONNECTION_STRING")
    ?? builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Chưa cấu hình chuỗi kết nối PostgreSQL (ConnectionStrings:DefaultConnection hoặc EDUHUB_CONNECTION_STRING).");

var app = builder.Build();

app.UseExceptionHandler(exceptionApp =>
{
    exceptionApp.Run(async context =>
    {
        var exceptionFeature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
        if (exceptionFeature?.Error is BadHttpRequestException badRequest)
        {
            await Results.Problem(
                detail: badRequest.Message,
                instance: context.Request.Path,
                statusCode: badRequest.StatusCode,
                title: "Bad Request",
                type: "https://eduhub.local/problems/bad-request").ExecuteAsync(context);
            return;
        }

        await Results.Problem(
            detail: "Đã xảy ra lỗi không mong muốn trong quá trình xử lý yêu cầu.",
            instance: context.Request.Path,
            statusCode: StatusCodes.Status500InternalServerError,
            title: "Internal Server Error").ExecuteAsync(context);
    });
});
app.UseStatusCodePages();

// Helper trả về Problem Details theo chuẩn RFC 9457 (application/problem+json)
static IResult Problem(
    HttpContext context,
    int statusCode,
    string type,
    string title,
    string detail) =>
    Results.Problem(
        detail: detail,
        instance: context.Request.Path,
        statusCode: statusCode,
        title: title,
        type: type);

static async Task<int?> GetCourseCapacityAsync(NpgsqlConnection conn, int courseId)
{
    const string sql = "SELECT capacity FROM courses WHERE id = @courseId;";
    await using var cmd = new NpgsqlCommand(sql, conn);
    cmd.Parameters.AddWithValue("@courseId", courseId);
    var result = await cmd.ExecuteScalarAsync();
    return result is null ? null : Convert.ToInt32(result);
}

static async Task<bool> MemberExistsAsync(NpgsqlConnection conn, int memberId)
{
    const string sql = "SELECT EXISTS (SELECT 1 FROM members WHERE id = @memberId);";
    await using var cmd = new NpgsqlCommand(sql, conn);
    cmd.Parameters.AddWithValue("@memberId", memberId);
    var result = await cmd.ExecuteScalarAsync();
    return result is true;
}

// 1. Xem danh sách đăng ký của một khoá học
app.MapGet("/api/v1/courses/{courseId:int}/registrations", async (HttpContext context, int courseId) =>
{
    if (courseId <= 0)
    {
        return Problem(
            context,
            StatusCodes.Status400BadRequest,
            "https://eduhub.local/problems/invalid-course-id",
            "Invalid course ID",
            "Mã khoá học (courseId) phải là số nguyên dương.");
    }

    await using var conn = new NpgsqlConnection(connectionString);
    await conn.OpenAsync();

    var capacity = await GetCourseCapacityAsync(conn, courseId);
    if (capacity is null)
    {
        return Problem(
            context,
            StatusCodes.Status404NotFound,
            "https://eduhub.local/problems/course-not-found",
            "Course not found",
            $"Không tìm thấy khoá học có mã {courseId}.");
    }

    const string sql = """
        SELECT r.id, r.member_id, m.full_name, m.email, r.course_id, r.status, r.created_at
        FROM registrations r
        JOIN members m ON m.id = r.member_id
        WHERE r.course_id = @courseId
        ORDER BY r.id ASC;
        """;

    await using var cmd = new NpgsqlCommand(sql, conn);
    cmd.Parameters.AddWithValue("@courseId", courseId);

    var danhSach = new List<RegistrationDetailDto>();
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        danhSach.Add(new RegistrationDetailDto(
            Id: reader.GetInt32(0),
            MemberId: reader.GetInt32(1),
            FullName: reader.GetString(2),
            Email: reader.GetString(3),
            CourseId: reader.GetInt32(4),
            Status: reader.GetString(5),
            CreatedAt: reader.GetFieldValue<DateTimeOffset>(6)));
    }

    return Results.Ok(danhSach);
});

// 2. Tạo đăng ký mới cho một khoá học
app.MapPost("/api/v1/courses/{courseId:int}/registrations", async (
    HttpContext context,
    int courseId,
    CreateRegistrationRequest request) =>
{
    if (courseId <= 0 || request.MemberId <= 0)
    {
        return Problem(
            context,
            StatusCodes.Status400BadRequest,
            "https://eduhub.local/problems/invalid-input",
            "Invalid registration input",
            "courseId và memberId phải là số nguyên dương.");
    }

    await using var conn = new NpgsqlConnection(connectionString);
    await conn.OpenAsync();

    var capacity = await GetCourseCapacityAsync(conn, courseId);
    if (capacity is null)
    {
        return Problem(
            context,
            StatusCodes.Status404NotFound,
            "https://eduhub.local/problems/course-not-found",
            "Course not found",
            $"Không tìm thấy khoá học có mã {courseId}.");
    }

    if (!await MemberExistsAsync(conn, request.MemberId))
    {
        return Problem(
            context,
            StatusCodes.Status404NotFound,
            "https://eduhub.local/problems/member-not-found",
            "Member not found",
            $"Không tìm thấy thành viên có mã {request.MemberId}.");
    }

    const string countSql = """
        SELECT COUNT(*)
        FROM registrations
        WHERE course_id = @courseId AND status <> 'cancelled';
        """;
    await using (var countCmd = new NpgsqlCommand(countSql, conn))
    {
        countCmd.Parameters.AddWithValue("@courseId", courseId);
        var activeCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
        if (activeCount >= capacity.Value)
        {
            return Problem(
                context,
                StatusCodes.Status409Conflict,
                "https://eduhub.local/problems/course-full",
                "Course capacity reached",
                $"Khoá học có mã {courseId} đã đủ sĩ số tối đa ({capacity.Value}).");
        }
    }

    const string insertSql = """
        INSERT INTO registrations (member_id, course_id)
        VALUES (@memberId, @courseId)
        RETURNING id, member_id, course_id, status;
        """;

    try
    {
        await using var insertCmd = new NpgsqlCommand(insertSql, conn);
        insertCmd.Parameters.AddWithValue("@memberId", request.MemberId);
        insertCmd.Parameters.AddWithValue("@courseId", courseId);

        await using var reader = await insertCmd.ExecuteReaderAsync();
        await reader.ReadAsync();

        var created = new RegistrationDto(
            Id: reader.GetInt32(0),
            MemberId: reader.GetInt32(1),
            CourseId: reader.GetInt32(2),
            Status: reader.GetString(3));

        return Results.Created($"/api/v1/courses/{courseId}/registrations/{created.Id}", created);
    }
    catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
    {
        return Problem(
            context,
            StatusCodes.Status409Conflict,
            "https://eduhub.local/problems/duplicate-registration",
            "Duplicate registration",
            $"Thành viên có mã {request.MemberId} đã đăng ký khoá học có mã {courseId} trước đó.");
    }
});

// 3 & 4. Xác nhận hoặc huỷ phiếu đăng ký theo trạng thái mới
app.MapPatch("/api/v1/courses/{courseId:int}/registrations/{registrationId:int}", async (
    HttpContext context,
    int courseId,
    int registrationId,
    UpdateRegistrationStatusRequest request) =>
{
    var targetStatus = request.Status?.Trim().ToLowerInvariant();
    if (courseId <= 0 || registrationId <= 0 || (targetStatus is not ("confirmed" or "cancelled")))
    {
        return Problem(
            context,
            StatusCodes.Status400BadRequest,
            "https://eduhub.local/problems/invalid-status",
            "Invalid registration update",
            "courseId, registrationId phải là số nguyên dương và status chỉ nhận 'confirmed' hoặc 'cancelled'.");
    }

    await using var conn = new NpgsqlConnection(connectionString);
    await conn.OpenAsync();

    const string selectSql = """
        SELECT r.member_id, r.status, c.capacity
        FROM registrations r
        JOIN courses c ON c.id = r.course_id
        WHERE r.id = @registrationId AND r.course_id = @courseId;
        """;

    int memberId;
    string currentStatus;
    int capacity;

    await using (var selectCmd = new NpgsqlCommand(selectSql, conn))
    {
        selectCmd.Parameters.AddWithValue("@registrationId", registrationId);
        selectCmd.Parameters.AddWithValue("@courseId", courseId);

        await using var reader = await selectCmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return Problem(
                context,
                StatusCodes.Status404NotFound,
                "https://eduhub.local/problems/registration-not-found",
                "Registration not found",
                $"Không tìm thấy phiếu đăng ký có mã {registrationId} trong khoá học {courseId}.");
        }

        memberId = reader.GetInt32(0);
        currentStatus = reader.GetString(1);
        capacity = reader.GetInt32(2);
    }

    if (currentStatus == targetStatus)
    {
        return Problem(
            context,
            StatusCodes.Status409Conflict,
            "https://eduhub.local/problems/invalid-state-transition",
            "Invalid state transition",
            $"Phiếu đăng ký {registrationId} đã ở trạng thái '{currentStatus}'.");
    }

    if (targetStatus == "confirmed" && currentStatus == "cancelled")
    {
        return Problem(
            context,
            StatusCodes.Status409Conflict,
            "https://eduhub.local/problems/invalid-state-transition",
            "Invalid state transition",
            $"Không thể xác nhận phiếu đăng ký {registrationId} đã bị huỷ.");
    }

    if (targetStatus == "confirmed")
    {
        const string confirmedCountSql = """
            SELECT COUNT(*)
            FROM registrations
            WHERE course_id = @courseId AND status = 'confirmed';
            """;
        await using var countCmd = new NpgsqlCommand(confirmedCountSql, conn);
        countCmd.Parameters.AddWithValue("@courseId", courseId);
        var confirmedCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
        if (confirmedCount >= capacity)
        {
            return Problem(
                context,
                StatusCodes.Status409Conflict,
                "https://eduhub.local/problems/course-full",
                "Course capacity reached",
                $"Khoá học có mã {courseId} đã đủ số lượng học viên được xác nhận ({capacity}).");
        }
    }

    const string updateSql = """
        UPDATE registrations
        SET status = @status
        WHERE id = @registrationId AND course_id = @courseId
        RETURNING id, member_id, course_id, status;
        """;

    await using var updateCmd = new NpgsqlCommand(updateSql, conn);
    updateCmd.Parameters.AddWithValue("@status", targetStatus);
    updateCmd.Parameters.AddWithValue("@registrationId", registrationId);
    updateCmd.Parameters.AddWithValue("@courseId", courseId);

    await using var updateReader = await updateCmd.ExecuteReaderAsync();
    await updateReader.ReadAsync();

    var updated = new RegistrationDto(
        Id: updateReader.GetInt32(0),
        MemberId: updateReader.GetInt32(1),
        CourseId: updateReader.GetInt32(2),
        Status: updateReader.GetString(3));

    return Results.Ok(updated);
});

app.Run();

public sealed record CreateRegistrationRequest(int MemberId);
public sealed record UpdateRegistrationStatusRequest(string? Status);
public sealed record RegistrationDto(int Id, int MemberId, int CourseId, string Status);
public sealed record RegistrationDetailDto(
    int Id,
    int MemberId,
    string FullName,
    string Email,
    int CourseId,
    string Status,
    DateTimeOffset CreatedAt);
