using ObeAunQa.Modules.Accreditation.Infrastructure;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class SarPipelineTests
{
    [Theory]
    [InlineData("III. Khoa học máy tính - Self-Assessment Report.docx (1).pdf", "sar.pdf")]
    [InlineData("Báo cáo tự đánh giá.DOCX", "sar.docx")]
    [InlineData("sar.md", "sar.md")]
    [InlineData("no-extension", "sar")]
    public void Sends_an_ascii_name_that_keeps_the_extension(string fileName, string expected)
    {
        Assert.Equal(expected, PythonSarPipeline.TransportName(fileName));
    }
}
