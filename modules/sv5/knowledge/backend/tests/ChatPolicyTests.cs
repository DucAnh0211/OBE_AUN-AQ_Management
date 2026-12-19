using System.Text.Json;
using ObeAunQa.Modules.Knowledge.Application;
namespace ObeAunQa.Modules.Knowledge.Tests;

public sealed class ChatPolicyTests
{
    [Theory]
    [InlineData("school_admin", "student_transcript", true)]
    [InlineData("admin", "offering_grades", true)]
    [InlineData("lecturer", "offering_grades", true)]
    [InlineData("lecturer", "student_transcript", false)]
    [InlineData("lecturer", "my_transcript", false)]
    [InlineData("student", "my_outcomes", true)]
    [InlineData("student", "my_transcript", true)]
    [InlineData("student", "my_offerings", true)]
    [InlineData("lecturer", "my_offerings", false)]
    [InlineData("admin", "my_offerings", false)]
    [InlineData("student", "offering_grades", false)]
    [InlineData("student", "outcome_summary", false)]
    [InlineData("student", "student_transcript", false)]
    [InlineData("guest", "programs", false)]
    [InlineData("student", "sql", false)]
    public void ToolsFollowTheRole(string role, string tool, bool allowed) =>
        Assert.Equal(allowed, ChatRolePolicy.CanUseTool(role, tool));

    [Fact]
    public void EveryRoleReadsCurriculumButNoUnknownRoleDoes()
    {
        foreach (var role in new[] { "admin", "school_admin", "lecturer", "student" })
            Assert.All(ChatRolePolicy.CurriculumTools, tool => Assert.True(ChatRolePolicy.CanUseTool(role, tool)));
        Assert.False(ChatRolePolicy.CanUseTool("", "programs"));
    }

    [Fact]
    public void PrivacyStripsPersonalAndAccountFieldsAtAnyDepth()
    {
        var raw = JsonSerializer.SerializeToElement(new
        {
            student = new { studentCode = "2051012345", fullName = "Lan", userId = 42, email = "lan@uni.edu.vn" },
            lecturers = new[] { new { fullName = "Nam", Email = "nam@uni.edu.vn", phoneNumber = "0912345678" } },
            items = new[] { new { courseId = 3, versionId = 1, updatedBy = 5 } },
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var text = ChatPrivacy.Sanitize(raw).GetRawText();
        foreach (var hidden in new[] { "lan@uni.edu.vn", "nam@uni.edu.vn", "0912345678", "\"userId\"", "\"updatedBy\"" })
            Assert.DoesNotContain(hidden, text);
        foreach (var kept in new[] { "2051012345", "\"fullName\":\"Lan\"", "\"courseId\":3", "\"versionId\":1" })
            Assert.Contains(kept, text);
    }
}
