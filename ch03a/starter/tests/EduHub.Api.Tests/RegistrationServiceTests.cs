using EduHub.Api.Data;
using EduHub.Api.Domain;
using EduHub.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EduHub.Api.Tests;

public class RegistrationServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly FakeClock _clock;
    private readonly RegistrationService _service;

    public RegistrationServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();

        _clock = new FakeClock(new DateTime(2026, 10, 1, 8, 30, 0, DateTimeKind.Utc));
        _service = new RegistrationService(_db, _clock);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task RegisterAsync_ValidRequest_CreatesPendingWithClockTimestamp()
    {
        var course = new Course { Title = "ASP.NET Core", Capacity = 2, Fee = 1_000_000m };
        var member = new Member { FullName = "Nguyen Van A", Email = "a@dthu.edu.vn" };
        _db.Courses.Add(course);
        _db.Members.Add(member);
        await _db.SaveChangesAsync();

        var result = await _service.RegisterAsync(course.Id, member.Id);

        Assert.Equal(ErrorKind.None, result.Error);
        Assert.NotNull(result.Value);
        Assert.Equal(RegistrationStatus.Pending, result.Value!.Status);
        Assert.Equal(_clock.UtcNow, result.Value.RegisteredAt);
        Assert.Equal("Nguyen Van A", result.Value.MemberName);
    }

    [Fact]
    public async Task RegisterAsync_MissingCourseOrMember_ReturnsNotFound()
    {
        var course = new Course { Title = "C#", Capacity = 5, Fee = 500_000m };
        var member = new Member { FullName = "Tran Thi B", Email = "b@dthu.edu.vn" };
        _db.Courses.Add(course);
        _db.Members.Add(member);
        await _db.SaveChangesAsync();

        var missingCourse = await _service.RegisterAsync(999, member.Id);
        var missingMember = await _service.RegisterAsync(course.Id, 999);

        Assert.Equal(ErrorKind.NotFound, missingCourse.Error);
        Assert.Equal(ErrorKind.NotFound, missingMember.Error);
    }

    [Fact]
    public async Task RegisterAsync_DuplicateMember_ReturnsConflict()
    {
        var course = new Course { Title = "Database", Capacity = 5, Fee = 500_000m };
        var member = new Member { FullName = "Le Minh C", Email = "c@dthu.edu.vn" };
        _db.Courses.Add(course);
        _db.Members.Add(member);
        await _db.SaveChangesAsync();

        var first = await _service.RegisterAsync(course.Id, member.Id);
        var duplicate = await _service.RegisterAsync(course.Id, member.Id);

        Assert.Equal(ErrorKind.None, first.Error);
        Assert.Equal(ErrorKind.Conflict, duplicate.Error);
    }

    [Fact]
    public async Task RegisterAsync_CourseAtFullCapacity_ReturnsConflict()
    {
        var course = new Course { Title = "Limited Course", Capacity = 1, Fee = 500_000m };
        var m1 = new Member { FullName = "Member One", Email = "m1@dthu.edu.vn" };
        var m2 = new Member { FullName = "Member Two", Email = "m2@dthu.edu.vn" };
        _db.Courses.Add(course);
        _db.Members.AddRange(m1, m2);
        await _db.SaveChangesAsync();

        var first = await _service.RegisterAsync(course.Id, m1.Id);
        var second = await _service.RegisterAsync(course.Id, m2.Id);

        Assert.Equal(ErrorKind.None, first.Error);
        Assert.Equal(ErrorKind.Conflict, second.Error);
    }

    [Fact]
    public async Task RegisterAsync_CancelledRegistrationDoesNotConsumeCapacity()
    {
        var course = new Course { Title = "Freed Slot", Capacity = 1, Fee = 500_000m };
        var m1 = new Member { FullName = "Member One", Email = "m1@dthu.edu.vn" };
        var m2 = new Member { FullName = "Member Two", Email = "m2@dthu.edu.vn" };
        _db.Courses.Add(course);
        _db.Members.AddRange(m1, m2);
        await _db.SaveChangesAsync();

        var first = await _service.RegisterAsync(course.Id, m1.Id);
        await _service.ChangeStatusAsync(first.Value!.Id, RegistrationStatus.Cancelled);

        var second = await _service.RegisterAsync(course.Id, m2.Id);

        Assert.Equal(ErrorKind.None, second.Error);
        Assert.Equal(RegistrationStatus.Pending, second.Value!.Status);
    }

    [Theory]
    [InlineData(RegistrationStatus.Pending, RegistrationStatus.Confirmed, ErrorKind.None)]
    [InlineData(RegistrationStatus.Pending, RegistrationStatus.Cancelled, ErrorKind.None)]
    [InlineData(RegistrationStatus.Confirmed, RegistrationStatus.Cancelled, ErrorKind.None)]
    [InlineData(RegistrationStatus.Confirmed, RegistrationStatus.Pending, ErrorKind.Conflict)]
    [InlineData(RegistrationStatus.Cancelled, RegistrationStatus.Confirmed, ErrorKind.Conflict)]
    [InlineData(RegistrationStatus.Cancelled, RegistrationStatus.Pending, ErrorKind.Conflict)]
    [InlineData(RegistrationStatus.Pending, RegistrationStatus.Pending, ErrorKind.Conflict)]
    public async Task ChangeStatusAsync_EnforcesAllowedTransitions(
        RegistrationStatus initial, RegistrationStatus target, ErrorKind expectedError)
    {
        var course = new Course { Title = "Transitions", Capacity = 5, Fee = 100_000m };
        var member = new Member { FullName = "Tester", Email = "tester@dthu.edu.vn" };
        var reg = new Registration
        {
            Course = course,
            Member = member,
            Status = initial,
            RegisteredAt = _clock.UtcNow,
        };
        _db.Registrations.Add(reg);
        await _db.SaveChangesAsync();

        var result = await _service.ChangeStatusAsync(reg.Id, target);

        Assert.Equal(expectedError, result.Error);
        if (expectedError == ErrorKind.None)
            Assert.Equal(target, result.Value!.Status);
    }

    [Fact]
    public async Task GetByCourseAsync_FiltersByStatusAndReturnsNotFoundForMissingCourse()
    {
        var course = new Course { Title = "Filter Course", Capacity = 5, Fee = 100_000m };
        var m1 = new Member { FullName = "Alpha", Email = "alpha@dthu.edu.vn" };
        var m2 = new Member { FullName = "Beta", Email = "beta@dthu.edu.vn" };
        _db.Registrations.AddRange(
            new Registration { Course = course, Member = m1, Status = RegistrationStatus.Pending, RegisteredAt = _clock.UtcNow },
            new Registration { Course = course, Member = m2, Status = RegistrationStatus.Confirmed, RegisteredAt = _clock.UtcNow });
        await _db.SaveChangesAsync();

        var missing = await _service.GetByCourseAsync(999, null);
        var confirmed = await _service.GetByCourseAsync(course.Id, RegistrationStatus.Confirmed);

        Assert.Equal(ErrorKind.NotFound, missing.Error);
        Assert.Equal(ErrorKind.None, confirmed.Error);
        var item = Assert.Single(confirmed.Value!);
        Assert.Equal("Beta", item.MemberName);
    }

    private sealed class FakeClock(DateTime utcNow) : IClock
    {
        public DateTime UtcNow { get; } = utcNow;
    }
}
