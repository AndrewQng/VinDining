using System.Security.Claims;
using API.Services.Interfaces;

namespace API.Services;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid? UserId
    {
        get
        {
            var userIdStr = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? _httpContextAccessor.HttpContext?.User?.FindFirstValue("sub")
                ?? _httpContextAccessor.HttpContext?.User?.FindFirstValue("userId");

            return Guid.TryParse(userIdStr, out var id) ? id : null;
        }
    }

    public string? Email => _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.Email);

    public string? Role => Roles.FirstOrDefault();

    public IEnumerable<string> Roles => GetAuthenticatedRoles(_httpContextAccessor.HttpContext?.User);

    public static IEnumerable<string> GetAuthenticatedRoles(ClaimsPrincipal? principal)
    {
        if (principal == null)
            return Enumerable.Empty<string>();

        return principal.Identities
            .Where(identity => identity.IsAuthenticated)
            .SelectMany(identity => identity.Claims.Where(claim =>
                claim.Type == identity.RoleClaimType ||
                claim.Type == ClaimTypes.Role ||
                claim.Type == "role"))
            .Select(claim => claim.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    public bool IsAuthenticated => _httpContextAccessor.HttpContext?.User?.Identities.Any(i => i.IsAuthenticated) ?? false;
}
