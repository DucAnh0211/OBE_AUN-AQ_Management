namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// Mapping of SAR outline nodes to AUN-QA, confirmed by a person before any content is cut.
public static class SarOutlineRules
{
    public const double HighConfidence = 0.8;

    // A place is a requirement (with its criterion), a criterion alone, or nothing for "merge" and "none".
    public static string? Problem(string? kind, long? criterionId, long? requirementId) => kind switch
    {
        EvidenceCodes.OutlineKinds.Requirement when criterionId is null || requirementId is null => "Chọn tiêu chí AUN-QA cho mục này.",
        EvidenceCodes.OutlineKinds.Criterion when criterionId is null || requirementId is not null => "Chọn tiêu chuẩn AUN-QA cho mục này.",
        EvidenceCodes.OutlineKinds.Merge or EvidenceCodes.OutlineKinds.None when criterionId is not null || requirementId is not null =>
            "Mục gộp vào mục trên hoặc không thuộc tiêu chí thì không chọn tiêu chí.",
        EvidenceCodes.OutlineKinds.Requirement or EvidenceCodes.OutlineKinds.Criterion or EvidenceCodes.OutlineKinds.Merge or EvidenceCodes.OutlineKinds.None => null,
        _ => "Loại ghép không hợp lệ.",
    };

    // Ready to cut when every node is reviewed and at least one carries the content of a criterion.
    public static string? NotReady(IReadOnlyCollection<string?> kinds)
    {
        if (kinds.Count == 0) return "SAR chưa có mục lục.";
        var open = kinds.Count(k => k is null);
        if (open > 0) return $"Còn {open} mục chưa xác nhận.";
        return kinds.Any(k => k is EvidenceCodes.OutlineKinds.Requirement or EvidenceCodes.OutlineKinds.Criterion)
            ? null : "Chưa có mục nào được ghép với tiêu chí AUN-QA.";
    }

    // Where a failed SAR continues. A partial cut never counts as finished: the cut stores its sections only as a whole run.
    public static string ResumeAt(bool hasSections, bool sectionsWaitForAi, IReadOnlyCollection<string?> kinds) =>
        hasSections ? (sectionsWaitForAi ? EvidenceCodes.SarStatuses.Extracting : EvidenceCodes.SarStatuses.Sectioned)
        : kinds.Count == 0 ? EvidenceCodes.SarStatuses.Uploaded
        : NotReady(kinds) is null ? EvidenceCodes.SarStatuses.Cutting
        : EvidenceCodes.SarStatuses.Outlined;

    public static string Sql(string kind, string criterion, string requirement) =>
        $"({kind} IS NULL AND {criterion} IS NULL AND {requirement} IS NULL)"
        + $" OR ({kind} = '{EvidenceCodes.OutlineKinds.Requirement}' AND {criterion} IS NOT NULL AND {requirement} IS NOT NULL)"
        + $" OR ({kind} = '{EvidenceCodes.OutlineKinds.Criterion}' AND {criterion} IS NOT NULL AND {requirement} IS NULL)"
        + $" OR ({kind} IN ('{EvidenceCodes.OutlineKinds.Merge}', '{EvidenceCodes.OutlineKinds.None}') AND {criterion} IS NULL AND {requirement} IS NULL)";
}
