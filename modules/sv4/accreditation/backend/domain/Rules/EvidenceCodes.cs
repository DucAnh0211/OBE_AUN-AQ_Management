namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// Fixed vocabularies of the three-layer evidence graph:
// layer 1 AUN requirement → layer 2 SAR claim → layer 3 evidence, plus a direct layer 1 → 3 link.
public static class EvidenceCodes
{
    public static class Kinds
    {
        public const string LmsData = "lms_data";       // generated from the academic (QLHT) module
        public const string Document = "document";      // real uploaded document
        public const string SarExcerpt = "sar_excerpt"; // temporary evidence quoted from the SAR, to be replaced
        public static readonly string[] All = [LmsData, Document, SarExcerpt];
        // Search filter only, not a stored kind: real evidence (documents and LMS data), without temporary SAR excerpts.
        public const string Real = "real";
    }

    public static class Statuses
    {
        public const string Temporary = "temporary";   // only sar_excerpt
        public const string Active = "active";
        public const string Superseded = "superseded";
        public const string Disabled = "disabled";
        public static readonly string[] All = [Temporary, Active, Superseded, Disabled];
    }

    // Academic data the system can export as frozen evidence. Matches the claim "lms_topics" enum of the AI service.
    public static class LmsSources
    {
        public const string PloCatalog = "plo_catalog";
        public const string CloPloMatrix = "clo_plo_matrix";
        public const string CourseList = "course_list";
        public const string AssessmentScheme = "assessment_scheme";
        public const string OutcomeSnapshot = "outcome_snapshot";
        public const string GpaSummary = "gpa_summary";
        public static readonly string[] All = [PloCatalog, CloPloMatrix, CourseList, AssessmentScheme, OutcomeSnapshot, GpaSummary];
    }

    // uploaded → (outline read) outlined → (mapping confirmed by a person) cutting → sectioned ⇄ extracting (AI per requirement).
    public static class SarStatuses
    {
        public const string Uploaded = "uploaded";
        public const string Outlined = "outlined";
        public const string Cutting = "cutting";
        public const string Sectioned = "sectioned";
        public const string Extracting = "extracting";
        public const string Failed = "failed";
        public static readonly string[] All = [Uploaded, Outlined, Cutting, Sectioned, Extracting, Failed];
        public static readonly string[] Running = [Uploaded, Cutting, Extracting];
        public static readonly string[] Ready = [Sectioned, Extracting];
    }

    // Where an outline node of the SAR belongs in AUN-QA.
    public static class OutlineKinds
    {
        public const string Requirement = "requirement";
        public const string Criterion = "criterion"; // the introduction of a criterion
        public const string Merge = "merge"; // part of the node above (a caption, a sub-heading)
        public const string None = "none"; // outside the criteria: overview, analysis, appendices
        public static readonly string[] All = [Requirement, Criterion, Merge, None];
    }

    public static class OutlineSources
    {
        public const string Bookmark = "bookmark";
        public const string Heading = "heading";
        public const string Detected = "detected";
        public static readonly string[] All = [Bookmark, Heading, Detected];
    }

    public static class BlockKinds
    {
        public const string Text = "text";
        public const string Table = "table";
        public const string Image = "image";
        public static readonly string[] All = [Text, Table, Image];
    }

    // AI claim extraction of one section, requested by a person.
    public static class SectionClaimStatuses
    {
        public const string Queued = "queued";
        public const string Running = "running";
        public const string Done = "done";
        public const string Failed = "failed";
        public static readonly string[] All = [Queued, Running, Done, Failed];
    }

    public static class ClaimStatuses
    {
        public const string Proposed = "proposed";
        public const string Accepted = "accepted";
        public const string Rejected = "rejected";
        public static readonly string[] All = [Proposed, Accepted, Rejected];
    }

    // claim → evidence: cited by the SAR, matched against LMS data, or the claim's own temporary excerpt.
    public static class Relations
    {
        public const string Cited = "cited";
        public const string Matched = "matched";
        public const string Excerpt = "excerpt";
        public static readonly string[] All = [Cited, Matched, Excerpt];
    }

    // Who created an edge.
    public static class LinkSources
    {
        public const string Section = "section";         // requirement–claim from the SAR heading
        public const string Rule = "rule";                // deterministic matching (citation code)
        public const string LmsRule = "lms_rule";         // requirement–evidence from the LMS source catalogue
        public const string Expectation = "expectation";  // requirement–evidence from an AUN evidence expectation
        public const string Llm = "llm";
        public const string Manual = "manual";
        public static readonly string[] RequirementClaim = [Section, Llm, Manual];
        public static readonly string[] ClaimEvidence = [Rule, Llm, Manual];
        public static readonly string[] RequirementEvidence = [Expectation, LmsRule, Llm, Manual];
    }

    public static class ExpectationKinds
    {
        public static readonly string[] All = [Kinds.Document, Kinds.LmsData];
    }

    // AI SAR check of one requirement against its rubric. no_section: the SAR has no part for it (every checkpoint missing, no LLM).
    public static class CheckStatuses
    {
        public const string Running = "running";
        public const string Done = "done";
        public const string Failed = "failed";
        public const string NoSection = "no_section";
        public static readonly string[] All = [Running, Done, Failed, NoSection];
    }

    // Verdict on one checkpoint. "unclear" is the AI's only: it said yes without a verbatim quote, so a person decides.
    public static class FindingStatuses
    {
        public const string Addressed = "addressed";
        public const string Partial = "partial";
        public const string Missing = "missing";
        public const string Unclear = "unclear";
        public static readonly string[] Ai = [Addressed, Partial, Missing, Unclear];
        public static readonly string[] Reviewer = [Addressed, Partial, Missing];
    }

    // Document types of evidence; matches the "docType" enum of the AI service.
    public static class DocTypes
    {
        public static readonly string[] All = ["decision_regulation", "programme_spec", "syllabus", "meeting_minutes", "survey_feedback",
            "report", "exam_rubric", "plan", "statistics", "other"];
    }

    public static class EvidenceAiStatuses
    {
        public const string Done = "done";
        public const string Failed = "failed";
        public const string Skipped = "skipped"; // an image: no text for the model to read
        public static readonly string[] All = [Done, Failed, Skipped];
    }

    // LLM-backed operations recorded in ai_usage.
    public static class AiOperations
    {
        public const string Claims = "claims";
        public const string Rubric = "rubric";
        public const string Evidence = "evidence";
        public const string Suggestions = "suggestions";
        public const string Report = "report";
        public static readonly string[] All = [Claims, Rubric, Evidence, Suggestions, Report];
    }

    // SQL literal list for CHECK constraints, e.g. "'a', 'b'".
    public static string Sql(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v}'"));
}
