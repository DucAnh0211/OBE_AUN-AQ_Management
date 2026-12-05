using ObeAunQa.Modules.Accreditation.Domain.Entities;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class EvidenceRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 21, 8, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(" h4.04.02.01 ", "H4.04.02.01")]
    [InlineData("MC-2.3/05", "MC-2.3/05")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Codes_are_trimmed_and_upper_cased(string? raw, string? expected)
    {
        Assert.True(EvidenceRules.TryNormalizeCode(raw, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData("H4 04")]
    [InlineData("-H4")]
    [InlineData("H4.")]
    [InlineData("Mã-4")]
    public void Malformed_codes_are_rejected(string raw) => Assert.False(EvidenceRules.TryNormalizeCode(raw, out _));

    [Fact]
    public void A_real_document_replaces_the_excerpt_and_takes_over_its_edges_unconfirmed()
    {
        var excerpt = Excerpt();
        excerpt.ClaimLinks.Add(new ClaimEvidenceLink { ClaimId = 7, Relation = EvidenceCodes.Relations.Excerpt, Source = EvidenceCodes.LinkSources.Rule });
        excerpt.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = 42, Source = EvidenceCodes.LinkSources.Llm, Confirmed = true, ConfirmedBy = 1 });
        var document = Document();
        document.RequirementLinks.Add(new RequirementEvidenceLink { RequirementId = 42, Source = EvidenceCodes.LinkSources.Manual, Confirmed = true, ConfirmedBy = 2 });

        EvidenceRules.Supersede(excerpt, document, Now);

        Assert.Equal(EvidenceCodes.Statuses.Superseded, excerpt.Status);
        Assert.Equal(Now, excerpt.UpdatedAt);
        var claim = Assert.Single(document.ClaimLinks);
        Assert.Equal((7L, EvidenceCodes.Relations.Cited, false), (claim.ClaimId, claim.Relation, claim.Confirmed));
        // The reviewer's own edge to 4.2 is kept as it was; it is not duplicated or downgraded.
        var requirement = Assert.Single(document.RequirementLinks);
        Assert.Equal((EvidenceCodes.LinkSources.Manual, true), (requirement.Source, requirement.Confirmed));
        // The claim side (layer 2) is untouched: the excerpt keeps its own edge as history.
        Assert.Single(excerpt.ClaimLinks);
    }

    [Fact]
    public void Only_a_live_temporary_excerpt_of_the_same_round_can_be_replaced()
    {
        Assert.Throws<InvalidOperationException>(() => EvidenceRules.Supersede(Document(), Document(), Now));
        var used = Excerpt();
        used.Status = EvidenceCodes.Statuses.Superseded;
        Assert.Throws<InvalidOperationException>(() => EvidenceRules.Supersede(used, Document(), Now));
        Assert.Throws<InvalidOperationException>(() => EvidenceRules.Supersede(Excerpt(), Excerpt(), Now));
        var disabled = Document();
        disabled.Status = EvidenceCodes.Statuses.Disabled;
        Assert.Throws<InvalidOperationException>(() => EvidenceRules.Supersede(Excerpt(), disabled, Now));
        var otherRound = Document();
        otherRound.AccreditationId = 2;
        Assert.Throws<InvalidOperationException>(() => EvidenceRules.Supersede(Excerpt(), otherRound, Now));
    }

    private static Evidence Excerpt() => new() { Id = 10, AccreditationId = 1, Code = "H4.04.01.01", Title = "Quy định đánh giá",
        Kind = EvidenceCodes.Kinds.SarExcerpt, Status = EvidenceCodes.Statuses.Temporary, ExcerptText = "SAR: ..." };

    private static Evidence Document() => new() { AccreditationId = 1, Code = "H4.04.01.01", Title = "Quy chế đánh giá học phần",
        Kind = EvidenceCodes.Kinds.Document, Status = EvidenceCodes.Statuses.Active, DocumentId = Guid.NewGuid() };
}
