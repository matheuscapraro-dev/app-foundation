
namespace Foundation.Identity;

/// <param name="Current">É a sessão deste navegador.</param>
public sealed record SessionResponse(
    Guid Id,
    string AuthMethod,
    string TenantName,
    string? IpAddress,
    string? UserAgent,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    bool Current);
