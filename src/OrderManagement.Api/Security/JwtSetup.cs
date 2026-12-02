using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace OrderManagement.Api.Security;

/// <summary>JWT settings, bound from the <c>Auth</c> configuration section.</summary>
public sealed class JwtOptions
{
    public const string Section = "Auth";

    public string Issuer { get; set; } = "order-management";

    public string Audience { get; set; } = "order-management-api";

    /// <summary>
    /// HMAC key, at least 32 bytes. Required outside Development, from a secret store or environment variable,
    /// never from a committed file. In Development, when absent, a random key is generated at startup, which is
    /// enough because the same process issues (dev token endpoint) and validates the tokens.
    /// </summary>
    public string? SigningKey { get; set; }
}

public static class Claims
{
    /// <summary>The customer a token acts as. Every customer-facing rule compares against it.</summary>
    public const string CustomerId = "customer_id";

    public const string Role = "role";

    public const string AdminRole = "admin";

    public const string CustomerRole = "customer";
}

public static class JwtSetup
{
    public static SymmetricSecurityKey ResolveSigningKey(JwtOptions options, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        if (!string.IsNullOrWhiteSpace(options.SigningKey))
        {
            var bytes = Encoding.UTF8.GetBytes(options.SigningKey);
            return bytes.Length >= 32
                ? new SymmetricSecurityKey(bytes)
                : throw new InvalidOperationException("Auth:SigningKey must be at least 32 bytes.");
        }

        return environment.IsDevelopment()
            ? new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64))
            : throw new InvalidOperationException("Auth:SigningKey is required outside Development.");
    }

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var options = configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
        var key = ResolveSigningKey(options, environment);
        services.AddSingleton(new TokenSigning(options.Issuer, options.Audience, key));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = options.Issuer,
                    ValidAudience = options.Audience,
                    IssuerSigningKey = key,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                    RoleClaimType = Claims.Role,
                };
            });

        // Secure by default: every endpoint needs a valid token unless it explicitly allows anonymous access.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }
}

/// <summary>What the dev token endpoint needs to sign tokens the API accepts.</summary>
public sealed record TokenSigning(string Issuer, string Audience, SecurityKey Key);
