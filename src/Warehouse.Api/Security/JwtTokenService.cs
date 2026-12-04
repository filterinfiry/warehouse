using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Warehouse.Api.Data;
using Warehouse.Shared;

namespace Warehouse.Api.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Key { get; set; } = "";
    public string Issuer { get; set; } = "warehouse-api";
    public string Audience { get; set; } = "warehouse-client";
    public int ExpiryHours { get; set; } = 12;
}

/// <summary>Emite tokens JWT firmados (HMAC-SHA256) para los usuarios autenticados.</summary>
public class JwtTokenService
{
    private readonly JwtOptions _opt;

    public JwtTokenService(IConfiguration config)
    {
        _opt = config.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(_opt.Key) || Encoding.UTF8.GetByteCount(_opt.Key) < 32)
            throw new InvalidOperationException("Falta 'Jwt:Key' o es demasiado corta (mínimo 32 bytes).");
    }

    public JwtOptions Options => _opt;

    public (string Token, DateTime ExpiresUtc) Issue(UserEntity user)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.Username),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("role_id", ((int)user.Role).ToString()),
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opt.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddHours(_opt.ExpiryHours);

        var token = new JwtSecurityToken(
            issuer: _opt.Issuer,
            audience: _opt.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
