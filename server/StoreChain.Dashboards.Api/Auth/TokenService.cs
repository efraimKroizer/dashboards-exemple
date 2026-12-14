using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StoreChain.Dashboards.Api.Data;
using StoreChain.Dashboards.Api.Options;

namespace StoreChain.Dashboards.Api.Auth;

/// <summary>Issues the application's own JWT after the Google / Microsoft identity was verified.</summary>
public sealed class TokenService(IOptions<AuthOptions> options)
{
    public const string Audience = "storechain-dashboards-client";

    public static SymmetricSecurityKey SigningKey(AuthOptions o)
    {
        if (string.IsNullOrWhiteSpace(o.JwtSigningKey) || Encoding.UTF8.GetByteCount(o.JwtSigningKey) < 32)
            throw new InvalidOperationException("Auth:JwtSigningKey must be set to a secret of at least 32 bytes.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.JwtSigningKey));
    }

    public (string Token, DateTimeOffset ExpiresAt) Issue(AppUser user)
    {
        var o = options.Value;
        var expires = DateTimeOffset.UtcNow.AddHours(Math.Max(1, o.JwtLifetimeHours));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = o.JwtIssuer,
            Audience = Audience,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity(new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim("role", user.Role.ToString()),
            }),
            SigningCredentials = new SigningCredentials(SigningKey(o), SecurityAlgorithms.HmacSha256),
        };
        return (new JsonWebTokenHandler().CreateToken(descriptor), expires);
    }
}
