using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class SarOutlineRulesTests
{
    [Theory]
    [InlineData("requirement", 1L, 11L)]
    [InlineData("criterion", 1L, null)]
    [InlineData("merge", null, null)]
    [InlineData("none", null, null)]
    public void A_place_names_what_its_kind_needs(string kind, long? criterion, long? requirement) =>
        Assert.Null(SarOutlineRules.Problem(kind, criterion, requirement));

    [Theory]
    [InlineData("requirement", 1L, null)]
    [InlineData("criterion", null, null)]
    [InlineData("criterion", 1L, 11L)]
    [InlineData("merge", 1L, null)]
    [InlineData("maybe", null, null)]
    [InlineData(null, null, null)]
    public void A_place_that_does_not_fit_its_kind_is_refused(string? kind, long? criterion, long? requirement) =>
        Assert.NotNull(SarOutlineRules.Problem(kind, criterion, requirement));

    [Fact]
    public void An_outline_is_cut_only_when_every_node_is_reviewed_and_one_holds_a_criterion()
    {
        Assert.Contains("chưa có mục lục", SarOutlineRules.NotReady([]), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("2 mục", SarOutlineRules.NotReady(["requirement", null, null]));
        Assert.NotNull(SarOutlineRules.NotReady(["none", "merge"]));
        Assert.Null(SarOutlineRules.NotReady(["none", "criterion", "merge"]));
    }

    [Fact]
    public void A_failed_sar_continues_where_it_stopped()
    {
        Assert.Equal("uploaded", SarOutlineRules.ResumeAt(false, false, []));
        Assert.Equal("outlined", SarOutlineRules.ResumeAt(false, false, ["requirement", null]));
        Assert.Equal("cutting", SarOutlineRules.ResumeAt(false, false, ["requirement", "none"]));
        Assert.Equal("sectioned", SarOutlineRules.ResumeAt(true, false, ["requirement"]));
        Assert.Equal("extracting", SarOutlineRules.ResumeAt(true, true, ["requirement"]));  // sections still wait for the AI
    }
}
