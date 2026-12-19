using System.Security.Claims;
using EduHub.Api.Data;
using EduHub.Api.Dtos;
using EduHub.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace EduHub.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(UserManager<ApplicationUser> users, ITokenService tokens) : ControllerBase
{
    // TODO(ch3b-T5): register.
    //   - email = request.Email.Trim().ToLowerInvariant(); if users.FindByEmailAsync(email) finds one -> 409 Problem Details.
    //   - create ApplicationUser { UserName = email, Email = email, FirstName, LastName } with users.CreateAsync(user, request.Password)
    //     (Identity hashes the password). If it fails (weak password...) add each error to ModelState under the field
    //     "Password" and return ValidationProblem(ModelState) -> 400 problem+json.
    //   - users.AddToRoleAsync(user, IdentitySeeder.MemberRole); return 201 with a UserDto (Created("/api/auth/me", dto)).
    [HttpPost("register")]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email) is not null)
            return Problem(title: "Conflict", detail: $"The email '{email}' is already registered.",
                statusCode: StatusCodes.Status409Conflict);

        var user = new ApplicationUser
        {
            UserName = email, Email = email,
            FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(),
        };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            foreach (var error in created.Errors)
                ModelState.AddModelError(error.Code.StartsWith("Password") ? nameof(request.Password) : error.Code, error.Description);
            return ValidationProblem(ModelState);
        }

        await users.AddToRoleAsync(user, IdentitySeeder.MemberRole);
        var dto = new UserDto(user.Id, email, user.FirstName, user.LastName, [IdentitySeeder.MemberRole]);
        return Created("/api/auth/me", dto);
    }

    // TODO(ch3b-T5): login. FindByEmailAsync + CheckPasswordAsync. Wrong email and wrong password must give the SAME 401
    //   Problem Details (do not reveal which emails exist). On success: tokens.CreateAccessTokenAsync(user) and
    //   Ok(new TokenResponse(token.Token, token.ExpiresAt)).
    [HttpPost("login")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !await users.CheckPasswordAsync(user, request.Password))
            return Problem(title: "Unauthorized", detail: "Wrong email or password.",
                statusCode: StatusCodes.Status401Unauthorized);

        var token = await tokens.CreateAccessTokenAsync(user);
        return Ok(new TokenResponse(token.Token, token.ExpiresAt));
    }

    // TODO(ch3b-T5): [Authorize] this action, then return Ok(new MeDto(userId, email, roles, isAdmin)) read from the validated
    //   token (User.FindFirstValue(ClaimTypes.NameIdentifier), User.FindAll(ClaimTypes.Role), User.IsInRole("Admin")).
    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<MeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Me()
    {
        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        return Ok(new MeDto(User.FindFirstValue(ClaimTypes.NameIdentifier), User.FindFirstValue(ClaimTypes.Email),
            roles, User.IsInRole(IdentitySeeder.AdminRole)));
    }
}
