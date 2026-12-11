using Tawasol.Application.Features.Cases.Commands.RejectCase;
using Xunit;

namespace Tawasol.Tests.Application;

// سبب الرفض إجباري ومفصّل، والسبب بيروح للمستفيد في إشعار
public class RejectCaseCommandValidatorTests
{
    private static RejectCaseCommand Command(string reason) =>
        new(Guid.NewGuid(), reason, Guid.NewGuid());

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("مش مناسب")]
    public void Rejects_an_empty_or_short_reason(string reason)
    {
        var result = new RejectCaseCommandValidator().Validate(Command(reason));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(RejectCaseCommand.Reason));
    }

    [Fact]
    public void Accepts_a_detailed_reason()
    {
        var result = new RejectCaseCommandValidator().Validate(
            Command("المستفيد مش من سكان القرية والبحث الميداني أكد كده"));

        Assert.True(result.IsValid);
    }
}
