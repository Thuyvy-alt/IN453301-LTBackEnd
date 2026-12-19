using System.Security.Claims;
using System.Text;
using EduHub.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace EduHub.Api.Services;

public class TokenService(IConfiguration config, UserManager<ApplicationUser> users) : ITokenService
{
    // TODO(ch3b-T5): build and sign the access token.
    //   1. claims: ClaimTypes.NameIdentifier (user.Id), ClaimTypes.Email, ClaimTypes.Name, one ClaimTypes.Role per role
    //      (await users.GetRolesAsync(user)) and the user's own claims (await users.GetClaimsAsync(user)), e.g. Permission.
    //   2. key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:SecretKey"])); the secret is configuration, never code.
    //   3. expires = DateTime.UtcNow.AddMinutes(config.GetValue("Jwt:ExpiresMinutes", 30)): short-lived.
    //   4. SecurityTokenDescriptor { Subject, Issuer = config["Jwt:Issuer"], Audience = config["Jwt:Audience"], Expires,
    //      SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256) }, then
    //      new JsonWebTokenHandler().CreateToken(descriptor) (namespace Microsoft.IdentityModel.JsonWebTokens).
    //   Return new TokenResult(token, expires).
    public async Task<TokenResult> CreateAccessTokenAsync(ApplicationUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Email, user.Email!),
            new(ClaimTypes.Name, user.UserName!),
        };
        foreach (var role in await users.GetRolesAsync(user))
            claims.Add(new Claim(ClaimTypes.Role, role));
        claims.AddRange(await users.GetClaimsAsync(user));

        var secret = config["Jwt:SecretKey"] ?? throw new InvalidOperationException("Jwt:SecretKey is not configured.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));

        var expires = DateTime.UtcNow.AddMinutes(config.GetValue("Jwt:ExpiresMinutes", 30));
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = config["Jwt:Issuer"],
            Audience = config["Jwt:Audience"],
            Expires = expires,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };

        return new TokenResult(new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
