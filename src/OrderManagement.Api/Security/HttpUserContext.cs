using OrderManagement.Application.Abstractions.Security;

namespace OrderManagement.Api.Security;

/// <summary>Reads the caller's identity from the validated access token.</summary>
internal sealed class HttpUserContext(IHttpContextAccessor accessor) : IUserContext
{
    public string? CustomerId => accessor.HttpContext?.User.FindFirst(Claims.CustomerId)?.Value;

    public bool IsAdmin => accessor.HttpContext?.User.IsInRole(Claims.AdminRole) ?? false;
}
