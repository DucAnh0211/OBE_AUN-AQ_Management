namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// UC24 gap status of one AUN-QA requirement in one accreditation round, from the three-layer graph:
//   covered   – the SAR claims it and real evidence (document or LMS data) is confirmed by a reviewer;
//   sar_only  – the SAR claims it but nothing real is confirmed yet (only excerpts, or unreviewed links);
//   data_only – the SAR is silent but real evidence exists: something the SAR could have said;
//   empty     – neither the SAR nor the data say anything.
public static class EvidenceGapRules
{
    public const string Covered = "covered";
    public const string SarOnly = "sar_only";
    public const string DataOnly = "data_only";
    public const string Empty = "empty";
    public static readonly string[] All = [Covered, SarOnly, DataOnly, Empty];

    public static string Classify(bool hasClaim, bool confirmedRealEvidence, bool anyRealEvidence) =>
        hasClaim ? (confirmedRealEvidence ? Covered : SarOnly) : (anyRealEvidence ? DataOnly : Empty);

    public static bool IsReal(string kind) => kind is EvidenceCodes.Kinds.Document or EvidenceCodes.Kinds.LmsData;

    public static bool IsLive(string status) => status is EvidenceCodes.Statuses.Active or EvidenceCodes.Statuses.Temporary;
}
