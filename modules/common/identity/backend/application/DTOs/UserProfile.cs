namespace ObeAunQa.Modules.Identity;

public sealed record UserProfile(
    long Id,
    string Email,
    string FullName,
    string Role,
    string Status,
    bool MustChangePassword,
    DateTime? LastLoginAt,
    DateTime CreatedAt, long? UniversityId = null,
    /// <summary>Generated lecturer or student code; null for administrators and unlinked student accounts.</summary>
    string? Code = null);
