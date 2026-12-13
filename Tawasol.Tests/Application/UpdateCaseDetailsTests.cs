using Moq;
using Tawasol.Application.Features.Cases.Commands.UpdateCaseDetails;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// تعديل الحالة من شاشة الحكيم: العنوان والوصف، وكل واحد فيهم لوحده
public class UpdateCaseDetailsTests
{
    private const string OriginalTitle = "عنوان الحالة";
    private const string OriginalDescription = "الوصف الأصلي";

    private static Case NewCase()
    {
        var @case = new Case(OriginalTitle, OriginalDescription, null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static UpdateCaseDetailsCommandHandler BuildHandler(Case @case)
    {
        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        return new UpdateCaseDetailsCommandHandler(
            cases.Object, Mock.Of<IUnitOfWork>(), Mock.Of<ICaseUpdateService>());
    }

    [Fact]
    public async Task The_description_can_be_edited_on_its_own_and_the_title_stays()
    {
        var @case = NewCase();

        var result = await BuildHandler(@case).Handle(
            new UpdateCaseDetailsCommand(@case.Id, null, "قصة الحالة الجديدة", Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("قصة الحالة الجديدة", @case.Description);
        Assert.Equal(OriginalTitle, @case.Title);
    }

    [Fact]
    public async Task The_title_can_still_be_edited_on_its_own_and_the_description_stays()
    {
        var @case = NewCase();

        var result = await BuildHandler(@case).Handle(
            new UpdateCaseDetailsCommand(@case.Id, "عنوان جديد", null, Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("عنوان جديد", @case.Title);
        Assert.Equal(OriginalDescription, @case.Description);
    }

    [Fact]
    public async Task Both_fields_are_updated_together()
    {
        var @case = NewCase();

        var result = await BuildHandler(@case).Handle(
            new UpdateCaseDetailsCommand(@case.Id, "عنوان جديد", "وصف جديد", Guid.NewGuid()), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("عنوان جديد", @case.Title);
        Assert.Equal("وصف جديد", @case.Description);
    }

    [Fact]
    public async Task A_request_with_no_fields_is_refused()
    {
        var @case = NewCase();

        var result = await BuildHandler(@case).Handle(
            new UpdateCaseDetailsCommand(@case.Id, null, null, Guid.NewGuid()), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(UpdateCaseDetailsCommandHandler.NothingToUpdate, result.Errors!);
        Assert.Equal(OriginalTitle, @case.Title);
        Assert.Equal(OriginalDescription, @case.Description);
    }

    [Fact]
    public void The_description_is_trimmed()
    {
        var @case = NewCase();

        @case.UpdateDescription("  وصف فيه مسافات على الأطراف  ");

        Assert.Equal("وصف فيه مسافات على الأطراف", @case.Description);
    }

    [Fact]
    public void An_empty_description_is_refused()
    {
        var @case = NewCase();

        Assert.Throws<DomainException>(() => @case.UpdateDescription("   "));
        Assert.Equal(OriginalDescription, @case.Description);
    }

    [Fact]
    public void The_description_can_be_exactly_the_limit()
    {
        var @case = NewCase();
        var text = new string('ن', Case.MaxDescriptionLength);

        @case.UpdateDescription(text);

        Assert.Equal(Case.MaxDescriptionLength, @case.Description.Length);
    }

    [Fact]
    public void A_description_longer_than_the_limit_is_refused()
    {
        var @case = NewCase();
        var tooLong = new string('ن', Case.MaxDescriptionLength + 1);

        Assert.Throws<DomainException>(() => @case.UpdateDescription(tooLong));
        Assert.Equal(OriginalDescription, @case.Description);
    }
}
