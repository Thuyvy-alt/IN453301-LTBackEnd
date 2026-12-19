using System.ComponentModel.DataAnnotations;
using EduHub.Api.Caching;
using EduHub.Api.Dtos;
using EduHub.Api.Security;
using EduHub.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace EduHub.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CoursesController : ControllerBase
{
    private readonly ICourseService _courses;
    private readonly IOutputCacheStore _outputCache;

    // TODO(ch3b-T3): inject IOutputCacheStore (constructor) so the write actions below can evict the cached catalog.
    public CoursesController(ICourseService courses, IOutputCacheStore outputCache)
    {
        _courses = courses;
        _outputCache = outputCache;
    }

    /// <summary>Id and title of every course. Cached on the server (Output Cache, tag "courses") and by the browser (Cache-Control).</summary>
    // TODO(ch3b-T3): [OutputCache(PolicyName = CachePolicies.Catalog)] for the server-side copy, and
    //   [ResponseCache(Duration = 30, Location = ResponseCacheLocation.Any)] so browsers and proxies may keep it 30 seconds
    //   (header Cache-Control: public,max-age=30). The policy itself is registered in Program.cs (T3).
    [HttpGet("catalog")]
    [OutputCache(PolicyName = CachePolicies.Catalog)]
    [ResponseCache(Duration = 30, Location = ResponseCacheLocation.Any)]
    [ProducesResponseType<IReadOnlyList<CatalogItemDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CatalogItemDto>>> Catalog()
        => Ok(await _courses.GetCatalogAsync());

    /// <summary>List courses (search by title, paged) with the number of active registrations.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CourseDetailDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<CourseDetailDto>>> GetAll(
        [FromQuery] string? search,
        [FromQuery, Range(1, 10_000)] int page = 1,
        [FromQuery, Range(1, 100)] int size = 10)
        => Ok(await _courses.GetAllAsync(search, page, size));

    [HttpGet("{id:int}")]
    [ProducesResponseType<CourseDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CourseDetailDto>> GetById(int id)
    {
        var dto = await _courses.GetAsync(id);
        return dto is null
            ? Problem(title: "Not Found", detail: $"Course {id} does not exist.", statusCode: StatusCodes.Status404NotFound)
            : Ok(dto);
    }

    // TODO(ch3b-T6): [Authorize(Policy = AuthPolicies.AdminOnly)] (401 without a token, 403 for a Member).
    // TODO(ch3b-T3): after a successful create, await _outputCache.EvictByTagAsync(CachePolicies.CoursesTag, ct)
    //   (add a CancellationToken parameter); the catalog must show the new course immediately.
    [HttpPost]
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [ProducesResponseType<CourseDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateCourseRequest request, CancellationToken ct)
    {
        var result = await _courses.CreateAsync(request);   // 400 is automatic when the DTO is invalid
        if (result.Error == ErrorKind.None) await _outputCache.EvictByTagAsync(CachePolicies.CoursesTag, ct);
        return this.ToActionResult(result,
            dto => CreatedAtAction(nameof(GetById), new { id = dto.Id }, dto));
    }

    // TODO(ch3b-T6): [Authorize(Policy = AuthPolicies.AdminOnly)].
    // TODO(ch3b-T3): evict the "courses" tag after a successful update.
    [HttpPut("{id:int}")]
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [ProducesResponseType<CourseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, UpdateCourseRequest request, CancellationToken ct)
    {
        var result = await _courses.UpdateAsync(id, request);
        if (result.Error == ErrorKind.None) await _outputCache.EvictByTagAsync(CachePolicies.CoursesTag, ct);
        return this.ToActionResult(result, dto => Ok(dto));
    }

    // TODO(ch3b-T6): [Authorize(Policy = AuthPolicies.CanDeleteCourses)] (the token must carry Permission = courses.delete).
    // TODO(ch3b-T3): evict the "courses" tag after a successful delete.
    [HttpDelete("{id:int}")]
    [Authorize(Policy = AuthPolicies.CanDeleteCourses)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var result = await _courses.DeleteAsync(id);
        if (result.Error == ErrorKind.None) await _outputCache.EvictByTagAsync(CachePolicies.CoursesTag, ct);
        return this.ToActionResult(result, _ => NoContent());
    }
}
