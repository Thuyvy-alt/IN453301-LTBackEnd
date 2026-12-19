using System.ComponentModel.DataAnnotations;

namespace EduHub.Api.Dtos;

/// <summary>Response DTO: the stored fields of a course.</summary>
public record CourseDto(int Id, string Title, int Capacity, decimal Fee);

/// <summary>Response DTO: a course plus the number of active (non-cancelled) registrations.</summary>
public record CourseDetailDto(int Id, string Title, int Capacity, decimal Fee, int RegisteredCount);

/// <summary>Request DTO for POST /api/courses.</summary>
public class CreateCourseRequest
{
    [Required, StringLength(200, MinimumLength = 3)]
    public string Title { get; set; } = "";

    [Range(1, 500)]
    public int Capacity { get; set; }

    [Range(typeof(decimal), "0", "100000000")]
    public decimal Fee { get; set; }
}

/// <summary>Request DTO for PUT /api/courses/{id}.</summary>
public class UpdateCourseRequest
{
    [Required, StringLength(200, MinimumLength = 3)]
    public string Title { get; set; } = "";

    [Range(1, 500)]
    public int Capacity { get; set; }

    [Range(typeof(decimal), "0", "100000000")]
    public decimal Fee { get; set; }
}
