using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// Fulfilled = مكتملة بوقت اكتمال، و Closed = إقفال يدوي. الفرق ده اتكسر قبل كده
// واتصلح، فالاختبارات دي بتحميه.
public class CaseStatusTests
{
    private static Case NewCase(decimal targetAmount = 100m) =>
        new("حالة اختبار", "وصف", null, targetAmount, CaseItemType.Monetary, Guid.NewGuid());

    // النشر بقى بعد مرحلة البحث بس، فبنعديها قبل النشر
    private static void Publish(Case @case)
    {
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
    }

    [Fact]
    public void Reaching_the_target_amount_sets_fulfilled_at()
    {
        var @case = NewCase();
        Publish(@case);

        @case.AddContribution(100m);

        Assert.Equal(CaseStatus.Fulfilled, @case.Status);
        Assert.NotNull(@case.FulfilledAt);
    }

    [Fact]
    public void Closing_a_case_sets_closed_and_clears_fulfilled_at()
    {
        var @case = NewCase();
        Publish(@case);
        @case.AddContribution(100m);

        @case.CloseCase(Guid.NewGuid());

        Assert.Equal(CaseStatus.Closed, @case.Status);
        Assert.NotNull(@case.ClosedAt);
        Assert.Null(@case.FulfilledAt);
    }

    [Fact]
    public void Closing_a_case_saves_the_completion_note()
    {
        var @case = NewCase();
        Publish(@case);

        @case.CloseCase(Guid.NewGuid(), "  تم التسليم والملف اتقفل  ");

        Assert.Equal("تم التسليم والملف اتقفل", @case.CompletionNote);
    }

    [Fact]
    public void Closing_a_case_rejects_a_completion_note_longer_than_2000_characters()
    {
        var @case = NewCase();
        Publish(@case);

        Assert.Throws<DomainException>(() => @case.CloseCase(Guid.NewGuid(), new string('ن', 2001)));
    }
}
