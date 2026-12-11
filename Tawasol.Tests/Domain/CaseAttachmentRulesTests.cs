using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// قواعد صور الحالة: الترتيب لازم يشمل كل الصور مرة واحدة، وصورة افتراضية واحدة بس.
public class CaseAttachmentRulesTests
{
    // المرفق بيتولد في الدومين بـ Id فاضي (Guid.Empty) و EF هو اللي بيديه الـ Id
    // وقت الحفظ. الاختبار هنا بيشاور على صور معيّنة بالـ Id، فبنديهم Ids مختلفة
    // بنفس الطريقة اللي الداتابيز بتعملها.
    private static void GiveDistinctIds(Case @case)
    {
        var idSetter = typeof(CaseAttachment)
            .GetProperty(nameof(CaseAttachment.Id))!
            .GetSetMethod(nonPublic: true)!;

        foreach (var attachment in @case.Attachments)
            idSetter.Invoke(attachment, [Guid.NewGuid()]);
    }

    private static Case CaseWithTwoImages(out Guid firstId, out Guid secondId)
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());
        @case.AddAttachment("one.jpg", "/uploads/cases/one.jpg", "image/jpeg");
        @case.AddAttachment("two.jpg", "/uploads/cases/two.jpg", "image/jpeg");

        GiveDistinctIds(@case);

        firstId = @case.Attachments.First().Id;
        secondId = @case.Attachments.Last().Id;

        return @case;
    }

    [Fact]
    public void Reordering_saves_the_new_order()
    {
        var @case = CaseWithTwoImages(out var firstId, out var secondId);

        @case.ReorderAttachments([secondId, firstId]);

        Assert.Equal(0, @case.Attachments.Single(a => a.Id == secondId).SortOrder);
        Assert.Equal(1, @case.Attachments.Single(a => a.Id == firstId).SortOrder);
    }

    [Fact]
    public void Reordering_rejects_a_list_that_skips_an_image()
    {
        var @case = CaseWithTwoImages(out var firstId, out _);

        Assert.Throws<DomainException>(() => @case.ReorderAttachments([firstId]));
    }

    [Fact]
    public void Reordering_rejects_duplicates()
    {
        var @case = CaseWithTwoImages(out var firstId, out _);

        Assert.Throws<DomainException>(() => @case.ReorderAttachments([firstId, firstId]));
    }

    [Fact]
    public void Only_one_image_stays_default()
    {
        var @case = CaseWithTwoImages(out var firstId, out var secondId);

        @case.SetDefaultAttachment(firstId);
        @case.SetDefaultAttachment(secondId);

        var defaultImage = Assert.Single(@case.Attachments, a => a.IsDefault);
        Assert.Equal(secondId, defaultImage.Id);
    }

    [Fact]
    public void A_pdf_cannot_be_the_default_image()
    {
        var @case = CaseWithTwoImages(out _, out _);
        @case.AddAttachment("file.pdf", "/uploads/cases/file.pdf", "application/pdf");
        GiveDistinctIds(@case);

        var pdfId = @case.Attachments.Single(a => a.FileType == "application/pdf").Id;

        Assert.Throws<DomainException>(() => @case.SetDefaultAttachment(pdfId));
    }

    [Fact]
    public void An_empty_attachment_id_never_touches_a_real_image()
    {
        var @case = CaseWithTwoImages(out var firstId, out var secondId);

        // معرّف فاضي مش مرفق: الحذف بيرجع فاضي، والتعيين بيرفض
        Assert.Null(@case.RemoveAttachment(Guid.Empty));
        Assert.Throws<DomainException>(() => @case.SetDefaultAttachment(Guid.Empty));

        Assert.Equal(2, @case.Attachments.Count);
        Assert.DoesNotContain(@case.Attachments, a => a.IsDefault);
        Assert.Equal(firstId, @case.Attachments.First().Id);
        Assert.Equal(secondId, @case.Attachments.Last().Id);
    }

    [Fact]
    public void Reordering_rejects_an_empty_attachment_id()
    {
        var @case = CaseWithTwoImages(out var firstId, out _);

        Assert.Throws<DomainException>(() => @case.ReorderAttachments([firstId, Guid.Empty]));
    }

    [Fact]
    public void Replacing_an_image_with_an_empty_id_is_refused()
    {
        var @case = CaseWithTwoImages(out var firstId, out _);

        var replaced = @case.TryReplaceAttachment(
            Guid.Empty, "blurred.jpg", "/uploads/cases/blurred.jpg", "image/jpeg", out var pathToDelete);

        Assert.False(replaced);
        Assert.Null(pathToDelete);
        Assert.Equal(firstId, @case.Attachments.First().Id);
        Assert.Equal("one.jpg", @case.Attachments.First().FileName);
    }

    [Fact]
    public void The_default_image_falls_back_to_the_first_image()
    {
        var @case = CaseWithTwoImages(out var firstId, out _);

        Assert.Equal(firstId, @case.ResolveDefaultAttachment()!.Id);
    }
}
