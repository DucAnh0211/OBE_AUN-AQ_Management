namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

public static class ProgramAccreditationRules
{
    // A round opened for the dossier (SAR, evidence) before any result exists; it has no validity or verdict yet.
    public const string InProgress = "in_progress";
    public const string SelfAssessed = "self_assessed";
    public const string Accredited = "accredited";
    public const string NotMet = "not_met";
    public const string Expired = "expired";

    public static readonly string[] Statuses = [InProgress, SelfAssessed, Accredited, NotMet];

    // Expiry is derived from the date, so a stored record never goes stale.
    public static string Effective(string status, DateOnly? validUntil, DateOnly today) =>
        status == Accredited && validUntil is { } until && until < today ? Expired : status;
}
