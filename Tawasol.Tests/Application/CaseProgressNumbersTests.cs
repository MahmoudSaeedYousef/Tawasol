using AutoMapper;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Mappings;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Application;

// أرقام شريط التقدم بلونين: مطلوب، محجوز بمقبول غير مسلّم، مسلّم،
// متبقي مفتوح — على البند وعلى الحالة، صريحة في العقد.
public class CaseProgressNumbersTests
{
    private static readonly IMapper Mapper =
        new MapperConfiguration(cfg => cfg.AddProfile<CaseMappingProfile>()).CreateMapper();

    [Fact]
    public void Item_and_case_progress_numbers_are_separate_and_consistent()
    {
        var @case = new Case("حالة", "وصف", null, 0m, CaseItemType.PhysicalItem, Guid.NewGuid());
        @case.AddItem("بطاطين", "وصف", CaseItemType.PhysicalItem, 10);
        @case.AddItem("أكل", "وصف", CaseItemType.PhysicalItem, 4);

        var blankets = @case.Items.First();
        blankets.Pledge(7);   // مقبول حاجز 7
        blankets.Fulfill(3);  // اتسلم 3، المحجوز غير المسلّم 4، المفتوح 3

        var dto = Mapper.Map<CaseResponseDto>(@case);
        var item = dto.Items.First();

        Assert.Equal(10, item.TargetAmount);
        Assert.Equal(7, item.PledgedAmount);
        Assert.Equal(4, item.ReservedAmount);
        Assert.Equal(3, item.FulfilledAmount);
        Assert.Equal(3, item.RemainingAmount);
        Assert.Equal(item.TargetAmount,
            item.ReservedAmount + item.FulfilledAmount + item.RemainingAmount);

        Assert.Equal(14, dto.ItemsTargetAmount);
        Assert.Equal(4, dto.ItemsReservedAmount);
        Assert.Equal(3, dto.ItemsFulfilledAmount);
        Assert.Equal(7, dto.ItemsRemainingAmount);
        Assert.Equal(dto.ItemsTargetAmount,
            dto.ItemsReservedAmount + dto.ItemsFulfilledAmount + dto.ItemsRemainingAmount);
    }
}
