using API.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace API.Services;

/// <summary>Resolves database-backed permissions. The scoped cache is intentionally request-local.</summary>
public sealed class PermissionService : IPermissionService
{
    private readonly IApplicationDbContext _db;
    private readonly Dictionary<string, Task<HashSet<string>>> _permissionsByRole = new(StringComparer.OrdinalIgnoreCase);

    public PermissionService(IApplicationDbContext db) => _db = db;

    public async Task<bool> HasPermissionAsync(
        IEnumerable<string> roles,
        string permission,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(permission))
            return false;

        var requested = permission.Trim();
        foreach (var role in roles ?? Enumerable.Empty<string>())
        {
            var normalizedRole = NormalizeRole(role).ToUpperInvariant();
            if (normalizedRole.Length == 0)
                continue;

            if (!_permissionsByRole.TryGetValue(normalizedRole, out var loadTask))
            {
                loadTask = LoadPermissionsAsync(normalizedRole, cancellationToken);
                _permissionsByRole[normalizedRole] = loadTask;
            }

            if ((await loadTask.ConfigureAwait(false)).Contains(requested))
                return true;
        }

        return false;
    }

    private async Task<HashSet<string>> LoadPermissionsAsync(string role, CancellationToken cancellationToken)
    {
        var permissions = await _db.RolePermissions
            .AsNoTracking()
            .Where(x => x.Role.NormalizedName == role)
            .Select(x => x.Permission.Code)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);
    }

    internal static string NormalizeRole(string? role)
    {
        var normalized = role?.Trim();
        if (string.IsNullOrEmpty(normalized))
            return string.Empty;

        return string.Equals(normalized, "Manager", StringComparison.OrdinalIgnoreCase)
            ? "Admin"
            : normalized;
    }
}
