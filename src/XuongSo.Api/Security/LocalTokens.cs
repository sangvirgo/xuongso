using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using XuongSo.Infrastructure.Security;

namespace XuongSo.Api.Security;

internal sealed class LocalTokens(IConfiguration configuration, TimeProvider clock)
{
    public string Issuer => configuration["Authentication:Issuer"] ?? "xuongso";
    public string Audience => configuration["Authentication:Audience"] ?? "xuongso-web";

    public SymmetricSecurityKey? SigningKey
    {
        get
        {
            var value = configuration["Authentication:SigningKey"];
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }

            var bytes = Encoding.UTF8.GetBytes(value);
            if (bytes.Length < 32)
            {
                throw new InvalidOperationException("Authentication:SigningKey must contain at least 32 bytes.");
            }

            return new SymmetricSecurityKey(bytes);
        }
    }

    public string Create(AppUser user, IReadOnlyCollection<string> permissions, DateTimeOffset expires)
    {
        var key = SigningKey ?? throw new InvalidOperationException("Local JWT signing is not configured.");
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new("preferred_username", user.UserName!)
        };
        claims.AddRange(permissions.Select(permission => new Claim("permission", permission)));
        claims.Add(user.LineId is int lineId
            ? new Claim("line_id", lineId.ToString(CultureInfo.InvariantCulture))
            : new Claim("production_scope", "all"));

        var token = new JwtSecurityToken(Issuer, Audience, claims, clock.GetUtcNow().UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
