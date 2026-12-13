using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// Fulfilled = مكتملة بوقت اكتمال. الإقفال اليدوي (Closed) اتشال من النظام،
// فمفيش حالة تانية غيرها معناها «خلصت».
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
}
