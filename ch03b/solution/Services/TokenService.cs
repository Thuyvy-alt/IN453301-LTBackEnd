using System.Security.Claims;
using System.Text;
using EduHub.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EduHub.Api.Services;

public class TokenService(IConfiguration config, UserManager<ApplicationUser> users) : ITokenService
{
    public async Task<TokenResult> CreateAccessTokenAsync(ApplicationUser user)
    {
        // 1. Claims: who the user is, which roles and which permissions they hold.
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Email, user.Email!),
            new(ClaimTypes.Name, user.UserName!),
        };
        foreach (var role in await users.GetRolesAsync(user))
            claims.Add(new Claim(ClaimTypes.Role, role));
        claims.AddRange(await users.GetClaimsAsync(user));   // e.g. Permission = courses.delete

        // 2. Signing key: a secret only the server knows. It comes from configuration, never from code.
        var secret = config["Jwt:SecretKey"] ?? throw new InvalidOperationException("Jwt:SecretKey is not configured.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));

        // 3. Short lifetime (default 30 minutes): a leaked token stops working soon.
        var expires = DateTime.UtcNow.AddMinutes(config.GetValue("Jwt:ExpiresMinutes", 30));
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = config["Jwt:Issuer"],
            Audience = config["Jwt:Audience"],
            Expires = expires,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };

        // 4. Sign and serialize to "xxxxx.yyyyy.zzzzz".
        return new TokenResult(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
