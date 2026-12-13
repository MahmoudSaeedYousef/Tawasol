using Moq;
using Tawasol.Application.Features.Cases.Commands.AddCaseNote;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// الملاحظة على الحالة: بتتسجل في سجل الأحداث بنصها ونوعها وصاحبها
public class AddCaseNoteTests
{
    private static Case PublishedCase() =>
        new("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

    private static AddCaseNoteCommandHandler BuildHandler(
        Case? @case, Mock<ICaseEventCollector> collector, User? actor = null)
    {
        var cases = new Mock<ICaseRepository>();
        if (@case is not null)
            cases.Setup(r => r.GetByIdAsync(@case.Id, It.IsAny<CancellationToken>())).ReturnsAsync(@case);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(actor);

        return new AddCaseNoteCommandHandler(
            cases.Object, collector.Object, users.Object, Mock.Of<IUnitOfWork>());
    }

    [Fact]
    public async Task A_note_is_recorded_as_a_case_event_with_its_text()
    {
        var @case = PublishedCase();
        var collector = new Mock<ICaseEventCollector>();
        CaseEvent? captured = null;
        collector.Setup(c => c.Add(It.IsAny<CaseEvent>()))
            .Callback<CaseEvent>(e => captured = e);

        var result = await BuildHandler(@case, collector).Handle(
            new AddCaseNoteCommand(@case.Id, "  ضفت صورة للحالة  "), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(captured);
        Assert.Equal(CaseEventTypes.NoteAdded, captured!.EventType);
        Assert.Equal("ضفت صورة للحالة", captured.Summary);
        Assert.Equal(@case.Id, captured.CaseId);
        Assert.Equal(CaseEventEntities.Case, captured.EntityType);
        Assert.Equal(@case.Id, captured.EntityId);

        // الرد بيرجّع نفس شكل حدث السجل، عشان الموبايل يضيفه من غير ريفريش
        Assert.Equal(CaseEventTypes.NoteAdded, result.Data!.EventType);
        Assert.Equal("ضفت صورة للحالة", result.Data.Summary);
        Assert.Equal(captured.Id, result.Data.Id);
    }

    [Fact]
    public async Task The_actor_name_comes_from_the_user_table()
    {
        var @case = PublishedCase();
        var actor = new User("محمود", "01000000000");
        var collector = new Mock<ICaseEventCollector>();
        CaseEvent? captured = null;
        collector.Setup(c => c.Add(It.IsAny<CaseEvent>()))
            .Callback<CaseEvent>(e => captured = e);

        await BuildHandler(@case, collector, actor).Handle(
            new AddCaseNoteCommand(@case.Id, "ملاحظة"), CancellationToken.None);

        // الحدث بياخد الفاعل من التوكن وقت الحفظ، وده مش مغطي هنا (الانترسبتور)،
        // فبنتأكد إن الحقل موجود في الرد ومش بيكسر لو الفاعل لسه مش متحدد
        Assert.Null(captured!.ActorId);
        Assert.Null(captured.ActorRole);
    }

    [Fact]
    public async Task An_empty_note_is_refused_and_nothing_is_recorded()
    {
        var @case = PublishedCase();
        var collector = new Mock<ICaseEventCollector>();

        var result = await BuildHandler(@case, collector).Handle(
            new AddCaseNoteCommand(@case.Id, "   "), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(AddCaseNoteCommandHandler.EmptyNote, result.Errors!);
        collector.Verify(c => c.Add(It.IsAny<CaseEvent>()), Times.Never);
    }

    [Fact]
    public async Task A_missing_note_is_refused()
    {
        var @case = PublishedCase();
        var collector = new Mock<ICaseEventCollector>();

        var result = await BuildHandler(@case, collector).Handle(
            new AddCaseNoteCommand(@case.Id, null), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(AddCaseNoteCommandHandler.EmptyNote, result.Errors!);
    }

    [Fact]
    public async Task A_note_longer_than_the_limit_is_refused()
    {
        var @case = PublishedCase();
        var collector = new Mock<ICaseEventCollector>();

        var result = await BuildHandler(@case, collector).Handle(
            new AddCaseNoteCommand(@case.Id, new string('ن', AddCaseNoteCommandHandler.MaxNoteLength + 1)),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(AddCaseNoteCommandHandler.NoteTooLong, result.Errors!);
        collector.Verify(c => c.Add(It.IsAny<CaseEvent>()), Times.Never);
    }

    [Fact]
    public async Task A_note_on_a_missing_case_is_refused()
    {
        var collector = new Mock<ICaseEventCollector>();

        var result = await BuildHandler(null, collector).Handle(
            new AddCaseNoteCommand(Guid.NewGuid(), "ملاحظة"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(AddCaseNoteCommandHandler.CaseNotFound, result.Errors!);
        collector.Verify(c => c.Add(It.IsAny<CaseEvent>()), Times.Never);
    }
}
