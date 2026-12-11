using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Persistence.Configurations;
using Xunit;

namespace Tawasol.Tests.Persistence;

// اختبارات على موديل EF نفسه (من غير داتابيز): بتتأكد إن القيود اللي المفروض
// تنفذ على SQL Server متعرّفة في الموديل فعلاً.
public class ModelConfigurationTests
{
    private static ModelBuilder BuildModel()
    {
        var builder = new ModelBuilder();
        builder.ApplyConfigurationsFromAssembly(typeof(UserConfiguration).Assembly);
        return builder;
    }

    // الفهرس الفريد على رقم الهاتف مش بينفذ في InMemory، فبنختبر تعريفه في الموديل.
    // التنفيذ الفعلي بيحصل على SQL Server وقت الـ migration.
    [Fact]
    public void User_phone_number_has_a_unique_index()
    {
        var builder = BuildModel();

        var userEntity = builder.Model.FindEntityType(typeof(User));
        Assert.NotNull(userEntity);

        var phoneIndex = userEntity!.GetIndexes()
            .SingleOrDefault(index => index.Properties.Count == 1
                                      && index.Properties[0].Name == nameof(User.PhoneNumber));

        Assert.NotNull(phoneIndex);
        Assert.True(phoneIndex!.IsUnique);
    }

    // سجل حركات النقاط لازم يكون مربوط بالمستخدم ومترتب بالتاريخ
    [Fact]
    public void Points_transactions_are_indexed_by_user_and_date()
    {
        var builder = BuildModel();

        var entity = builder.Model.FindEntityType(typeof(PointsTransaction));
        Assert.NotNull(entity);

        var hasUserDateIndex = entity!.GetIndexes().Any(index =>
            index.Properties.Count == 2
            && index.Properties[0].Name == nameof(PointsTransaction.UserId)
            && index.Properties[1].Name == nameof(PointsTransaction.CreatedAt));

        Assert.True(hasUserDateIndex);
    }
}
