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
    /// <summary>Create an account with the Member role.</summary>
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
        var created = await users.CreateAsync(user, request.Password);   // Identity hashes the password
        if (!created.Succeeded)
        {
            // Weak password and similar rules: report them as 400 validation errors on the right field.
            foreach (var error in created.Errors)
                ModelState.AddModelError(error.Code.StartsWith("Password") ? nameof(request.Password) : error.Code, error.Description);
            return ValidationProblem(ModelState);
        }

        await users.AddToRoleAsync(user, IdentitySeeder.MemberRole);
        var dto = new UserDto(user.Id, email, user.FirstName, user.LastName, [IdentitySeeder.MemberRole]);
        return Created($"/api/auth/me", dto);
    }

    /// <summary>Check email and password, then issue a JWT access token.</summary>
    [HttpPost("login")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        // Wrong email and wrong password get the same answer, so an attacker cannot tell which emails exist.
        if (user is null || !await users.CheckPasswordAsync(user, request.Password))
            return Problem(title: "Unauthorized", detail: "Wrong email or password.",
                statusCode: StatusCodes.Status401Unauthorized);

        var token = await tokens.CreateAccessTokenAsync(user);
        return Ok(new TokenResponse(token.Token, token.ExpiresAt));
    }

    /// <summary>Who am I? Reads the identity from the validated token.</summary>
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
