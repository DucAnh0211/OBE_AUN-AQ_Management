using ObeAunQa.Modules.Accreditation.Application;
using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class GapAnalysisTests
{
    private static readonly GapCriterion[] Criteria = [new(1, "1", 1, "Kết quả học tập mong đợi"), new(4, "4", 4, "Đánh giá người học")];
    private static readonly SarFrameworkRequirement[] Requirements =
    [
        new(1, "1", 1, 11, "1.1", 1, "ELO"), new(1, "1", 1, 12, "1.2", 2, "CLO–PLO"),
        new(4, "4", 4, 41, "4.1", 1, "Đa dạng phương pháp"), new(4, "4", 4, 42, "4.2", 2, "Quy định đánh giá"),
    ];
    private static readonly EvidenceExpectationInfo[] Expectations =
    [
        new(1, 1, "1", "Programme and course specifications", "lms_data", "plo_catalog", 18, 1),
        new(2, 1, "1", "Stakeholder input", "document", null, 18, 2),
        new(3, 4, "4", "Programme and courses specifications", "lms_data", "assessment_scheme", 27, 1),
    ];

    private static GapEvidence Evidence(long id, string kind, string status = "active", string? lms = null, params (long Requirement, bool Confirmed)[] links) =>
        new(id, kind, status, lms, links.Select(l => new GapLink(l.Requirement, l.Confirmed)).ToArray());

    private static GapClaim Claim(long id, string status, long[] requirements, params (long Evidence, bool Confirmed)[] links) =>
        new(id, status, requirements, links.Select(l => new GapLink(l.Evidence, l.Confirmed)).ToArray());

    [Fact]
    public void Four_states_from_the_three_layer_graph()
    {
        var evidence = new[]
        {
            Evidence(100, "document", links: [(41, false)]),           // 4.1: data only, unreviewed
            Evidence(101, "lms_data", lms: "plo_catalog"),             // linked to 1.1 through the claim
            Evidence(102, "sar_excerpt", "temporary"),                 // 1.2: the SAR's own quote, not real evidence
            Evidence(103, "document", "disabled", links: [(42, true)]), // 4.2: a disabled record does not count
        };
        var claims = new[]
        {
            Claim(1, "accepted", [11], (101, true)),
            Claim(2, "proposed", [12], (102, false)),
            Claim(3, "rejected", [42], (103, true)),
        };
        var (summary, criteria) = GapAnalysis.Build(Criteria, Requirements, Expectations, claims, evidence);
        var status = criteria.SelectMany(c => c.Requirements).ToDictionary(r => r.Code, r => r.Status);
        Assert.Equal(EvidenceGapRules.Covered, status["1.1"]);
        Assert.Equal(EvidenceGapRules.SarOnly, status["1.2"]);
        Assert.Equal(EvidenceGapRules.DataOnly, status["4.1"]);
        Assert.Equal(EvidenceGapRules.Empty, status["4.2"]); // rejected claim and disabled document are ignored
        Assert.Equal((4, 1, 1, 1, 1, 25.0m), (summary.Requirements, summary.Covered, summary.SarOnly, summary.DataOnly, summary.Empty, summary.CompletionRate));
        Assert.Equal((2, 1, 1, 1, 1), (summary.Claims, summary.Documents, summary.LmsData, summary.Excerpts, summary.PendingReview));
        var r12 = criteria[0].Requirements.Single(r => r.Code == "1.2");
        Assert.Equal((1, 0, 1), (r12.Claims, r12.AcceptedClaims, r12.Excerpts));
    }

    [Fact]
    public void Unconfirmed_real_evidence_keeps_a_claimed_requirement_at_sar_only()
    {
        var (summary, criteria) = GapAnalysis.Build(Criteria, Requirements, Expectations,
            [Claim(1, "proposed", [11], (100, false))], [Evidence(100, "document", links: [(11, false)])]);
        var r11 = criteria[0].Requirements[0];
        Assert.Equal((EvidenceGapRules.SarOnly, 1, 2), (r11.Status, r11.Documents, r11.PendingReview));
        Assert.Equal(2, summary.PendingReview);
    }

    [Fact]
    public void Expectations_report_lms_presence_and_leave_documents_to_a_reviewer()
    {
        var (_, criteria) = GapAnalysis.Build(Criteria, Requirements, Expectations, [],
            [Evidence(100, "lms_data", lms: "plo_catalog"), Evidence(101, "lms_data", "superseded", "assessment_scheme")]);
        Assert.Equal(["present", "manual"], criteria[0].Expectations.Select(e => e.Status));
        Assert.Equal(["missing"], criteria[1].Expectations.Select(e => e.Status)); // superseded copy is not live
        Assert.Equal(["4.1", "4.2"], criteria[1].Requirements.Select(r => r.Code));
    }
}
