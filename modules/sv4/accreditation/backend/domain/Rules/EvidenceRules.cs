using System.Text.RegularExpressions;
using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

public static partial class EvidenceRules
{
    public const int MaxTitle = 300;
    public const int MaxSummary = 4000;

    // SAR evidence codes such as "H4.04.02.01" or "MC-2.3/05": letters, digits and . - _ /, up to 60 characters.
    [GeneratedRegex(@"^[A-Z0-9](?:[A-Z0-9._/\-]{0,58}[A-Z0-9])?$")]
    private static partial Regex CodePattern();

    // Null for an empty code; upper-case and trimmed otherwise. Returns false for a malformed code.
    public static bool TryNormalizeCode(string? raw, out string? code)
    {
        code = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim().ToUpperInvariant();
        return code is null || CodePattern().IsMatch(code);
    }

    public static bool IsLive(Evidence evidence) =>
        evidence.Status is EvidenceCodes.Statuses.Active or EvidenceCodes.Statuses.Temporary;

    // Layer 2 stays untouched: the claim keeps its text, only layer 3 swaps the temporary excerpt for the real record.
    // Moved edges are unconfirmed so a reviewer checks that the new record really supports the claim.
    // The excerpt leaves the live code index here; the caller stores SupersededById once the replacement has an id.
    public static void Supersede(Evidence excerpt, Evidence replacement, DateTime now)
    {
        if (excerpt.Kind != EvidenceCodes.Kinds.SarExcerpt || excerpt.Status != EvidenceCodes.Statuses.Temporary)
            throw new InvalidOperationException("Only a temporary SAR excerpt can be superseded.");
        if (replacement.Kind == EvidenceCodes.Kinds.SarExcerpt || !IsLive(replacement))
            throw new InvalidOperationException("A SAR excerpt is replaced by live document or LMS evidence.");
        if (excerpt.AccreditationId != replacement.AccreditationId)
            throw new InvalidOperationException("Evidence of another accreditation round cannot replace this excerpt.");
        CopyLinks(excerpt, replacement, EvidenceCodes.Relations.Cited, now);
        excerpt.Status = EvidenceCodes.Statuses.Superseded;
        excerpt.UpdatedAt = now;
    }

    // Regenerated LMS data replaces the previous frozen copy of the same source and scope.
    // Edges move to the new copy unconfirmed: the data changed, so a reviewer looks again.
    public static void Refresh(Evidence previous, Evidence replacement, DateTime now)
    {
        if (previous.Kind != EvidenceCodes.Kinds.LmsData || replacement.Kind != EvidenceCodes.Kinds.LmsData
            || previous.LmsSource != replacement.LmsSource || previous.Status != EvidenceCodes.Statuses.Active)
            throw new InvalidOperationException("Only active LMS data of the same source can be refreshed.");
        if (previous.AccreditationId != replacement.AccreditationId)
            throw new InvalidOperationException("LMS data of another accreditation round cannot be refreshed here.");
        CopyLinks(previous, replacement, EvidenceCodes.Relations.Matched, now);
        previous.Status = EvidenceCodes.Statuses.Superseded;
        previous.UpdatedAt = now;
    }

    // Frozen evidence is content-addressed: the same SHA-256 means nothing to regenerate.
    public static bool SameContent(Evidence previous, string sha256) =>
        string.Equals(previous.Sha256?.Trim(), sha256, StringComparison.OrdinalIgnoreCase);

    private static void CopyLinks(Evidence from, Evidence to, string claimRelation, DateTime now)
    {
        foreach (var link in from.ClaimLinks)
            if (to.ClaimLinks.All(l => l.ClaimId != link.ClaimId))
                to.ClaimLinks.Add(new ClaimEvidenceLink { ClaimId = link.ClaimId, Relation = claimRelation,
                    Source = EvidenceCodes.LinkSources.Rule, Confirmed = false, CreatedAt = now });
        foreach (var link in from.RequirementLinks)
            if (to.RequirementLinks.All(l => l.RequirementId != link.RequirementId))
                to.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = link.RequirementId,
                    Source = link.Source, Confirmed = false, CreatedAt = now });
    }
}
