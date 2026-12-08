namespace API.Services.Interfaces;

public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? Email { get; }
    string? Role { get; }
    IEnumerable<string> Roles => string.IsNullOrWhiteSpace(Role) ? Enumerable.Empty<string>() : new[] { Role! };
    bool IsAuthenticated { get; }
}
