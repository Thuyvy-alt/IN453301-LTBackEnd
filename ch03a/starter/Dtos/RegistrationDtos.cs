using System.ComponentModel.DataAnnotations;
using EduHub.Api.Domain;

namespace EduHub.Api.Dtos;

public record RegistrationDto(
    int Id, int MemberId, string MemberName, int CourseId, RegistrationStatus Status, DateTime RegisteredAt);

public class CreateRegistrationRequest
{
    [Range(1, int.MaxValue)]
    public int MemberId { get; set; }
}

public class UpdateRegistrationStatusRequest
{
    [Required]
    public RegistrationStatus? Status { get; set; }
}
