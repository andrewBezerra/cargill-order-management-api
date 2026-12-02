using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Security;
using OrderManagement.Domain.Common;
using Claims = OrderManagement.Api.Security.Claims;

namespace OrderManagement.Api.Endpoints;

/// <summary>
/// Issues test tokens. Mapped only in Development: it stands in for an identity provider so the API can be tried
/// locally, and it does not exist in any other environment.
/// </summary>
public static class DevTokenEndpoints
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    public static IEndpointRouteBuilder MapDevTokenEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/dev/token", IssueToken)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimiting.DevTokenPolicy)
            .WithTags("Development")
            .WithName("IssueDevToken")
            .WithSummary("Issue a test access token (Development only)")
            .WithDescription("Returns a JWT for a customer, or for an administrator when role is 'admin'. Use it with the Authorize button.");
        return app;
    }

    internal static Results<Ok<DevTokenResponse>, ProblemHttpResult> IssueToken(DevTokenRequest request, TokenSigning signing, TimeProvider clock)
    {
        var isAdmin = string.Equals(request.Role, Claims.AdminRole, StringComparison.Ordinal);
        if (!isAdmin && !Identifier.IsValid(request.CustomerId))
        {
            return Error.Validation(new Dictionary<string, string[]>
            {
                ["customerId"] = ["customerId is required for a customer token (letters, digits, '-' or '_')."],
            }).ToProblem();
        }

        var now = clock.GetUtcNow();
        var claims = new List<Claim>
        {
            new("sub", isAdmin ? "admin" : request.CustomerId!),
            new(Claims.Role, isAdmin ? Claims.AdminRole : Claims.CustomerRole),
        };
        if (!isAdmin)
        {
            claims.Add(new Claim(Claims.CustomerId, request.CustomerId!));
        }

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = signing.Issuer,
            Audience = signing.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + Lifetime).UtcDateTime,
            SigningCredentials = new SigningCredentials(signing.Key, SecurityAlgorithms.HmacSha256),
        });

        return TypedResults.Ok(new DevTokenResponse(token, "Bearer", (int)Lifetime.TotalSeconds));
    }
}

/// <param name="CustomerId">Customer the token acts as, such as <c>CUST-1001</c>. Ignored for admin tokens.</param>
/// <param name="Role"><c>customer</c> (default) or <c>admin</c>.</param>
public sealed record DevTokenRequest(string? CustomerId, string? Role);

/// <param name="AccessToken">The JWT, to send as <c>Authorization: Bearer &lt;token&gt;</c>.</param>
/// <param name="TokenType">Always <c>Bearer</c>.</param>
/// <param name="ExpiresIn">Lifetime in seconds.</param>
public sealed record DevTokenResponse(string AccessToken, string TokenType, int ExpiresIn);
