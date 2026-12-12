using AutoMapper;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Mappings;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Application;

// الموبايل بيعرف إن الحالة اتحفظت مستنية الهوية من علامة isAwaitingIdentity
// في رد الإنشاء ورد التفاصيل، فالخريطة لازم تنقلها بالظبط.
public class CaseAwaitingIdentityMappingTests
{
    private static readonly IMapper Mapper =
        new MapperConfiguration(cfg => cfg.AddProfile<CaseMappingProfile>()).CreateMapper();

    private static Case NewCase()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Fact]
    public void A_held_case_maps_the_flag_to_the_response()
    {
        var @case = NewCase();
        @case.HoldForIdentity();

        var dto = Mapper.Map<CaseResponseDto>(@case);

        Assert.True(dto.IsAwaitingIdentity);
    }

    [Fact]
    public void A_normal_case_maps_the_flag_as_false()
    {
        var dto = Mapper.Map<CaseResponseDto>(NewCase());

        Assert.False(dto.IsAwaitingIdentity);
    }
}
