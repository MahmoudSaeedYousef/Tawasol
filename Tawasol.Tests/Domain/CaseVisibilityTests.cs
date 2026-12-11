using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Xunit;

namespace Tawasol.Tests.Domain;

// ملاحظة الإقفال داخلية: للحكيم والباحث بس، وبتتشال من الرد نفسه لغيرهما.
public class CaseVisibilityTests
{
    [Fact]
    public void The_completion_note_is_removed_for_other_viewers()
    {
        var dto = new CaseResponseDto { CompletionNote = "ملاحظة داخلية للحكيم" };

        CaseVisibility.Mask(dto);

        Assert.Null(dto.CompletionNote);
    }

    [Theory]
    [InlineData("Hakim", true)]
    [InlineData("Researcher", true)]
    [InlineData("GeneralUser", false)]
    [InlineData(null, false)]
    public void Only_the_hakim_and_the_researcher_see_internal_values(string? role, bool expected)
    {
        Assert.Equal(expected, CaseVisibility.SeesRealValues(role));
    }
}
