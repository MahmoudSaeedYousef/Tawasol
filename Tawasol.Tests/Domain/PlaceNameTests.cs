using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Domain;

// مكان الحالة والمستخدم (محافظة/قرية): اختياري، والفاضي بيبقى null
public class PlaceNameTests
{
    [Fact]
    public void Empty_and_whitespace_places_become_null()
    {
        Assert.Null(PlaceName.Normalize(null, "المحافظة"));
        Assert.Null(PlaceName.Normalize(string.Empty, "المحافظة"));
        Assert.Null(PlaceName.Normalize("   ", "المحافظة"));
    }

    [Fact]
    public void Places_are_trimmed()
    {
        Assert.Equal("المنوفية", PlaceName.Normalize("  المنوفية  ", "المحافظة"));
    }

    [Fact]
    public void A_place_longer_than_the_column_is_rejected()
    {
        var tooLong = new string('م', PlaceName.MaxLength + 1);

        Assert.Throws<DomainException>(() => PlaceName.Normalize(tooLong, "القرية"));
    }

    [Fact]
    public void A_case_without_a_place_keeps_working_and_a_case_can_take_one()
    {
        var @case = new Case("حالة", "وصف", null, 100m, CaseItemType.Monetary, Guid.NewGuid());

        // الحالة القديمة: مفيش مكان، وكل حاجة شغالة زي الأول
        Assert.Null(@case.Governorate);
        Assert.Null(@case.Village);

        @case.SetPlace("  المنوفية ", "منوف");

        Assert.Equal("المنوفية", @case.Governorate);
        Assert.Equal("منوف", @case.Village);
    }

    [Fact]
    public void A_user_can_take_a_place_and_sending_nothing_leaves_it_empty()
    {
        var user = new User("محمود", "01000000000");

        Assert.Null(user.Governorate);
        Assert.Null(user.Village);

        user.SetPlace("المنوفية", "منوف");
        Assert.Equal("المنوفية", user.Governorate);
        Assert.Equal("منوف", user.Village);

        // نص فاضي مش بيمسح اللي موجود ولا بيكتب حاجة غلط: بيبقى null
        user.SetPlace("  ", null);
        Assert.Null(user.Governorate);
        Assert.Null(user.Village);
    }
}
