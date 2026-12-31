using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace StockAgent;

/// <summary>
/// Stands in for the company's identity provider and for the check a web application does on each request.
/// The signing key is random for each process and is never stored. A real application would let ASP.NET Core
/// validate tokens from the identity provider instead.
/// </summary>
public sealed class DemoLogin
{
    public const string RolesClaim = "roles";

    private const string Issuer = "demo-identity-provider";
    private const string Audience = "stock-agent";

    private readonly SymmetricSecurityKey _key = new(RandomNumberGenerator.GetBytes(32));

    public string IssueToken(UserRole role, DateTime expiresUtc) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity([new Claim(RolesClaim, role.ToString())]),
            IssuedAt = expiresUtc.AddHours(-1),
            NotBefore = expiresUtc.AddHours(-1),
            Expires = expiresUtc,
            SigningCredentials = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256),
        });

    /// <summary>The role comes only from a valid token. Anything else is a visitor.</summary>
    public async Task<UserRole> ReadRoleAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return UserRole.Visitor;
        }

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = Issuer,
            ValidAudience = Audience,
            IssuerSigningKey = _key,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        });

        return result.IsValid && result.ClaimsIdentity.HasClaim(RolesClaim, nameof(UserRole.Attendant))
            ? UserRole.Attendant
            : UserRole.Visitor;
    }
}
