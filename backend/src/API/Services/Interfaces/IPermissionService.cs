namespace API.Services.Interfaces;

public interface IPermissionService
{
    Task<bool> HasPermissionAsync(
        IEnumerable<string> roles,
        string permission,
        CancellationToken cancellationToken = default);
}
