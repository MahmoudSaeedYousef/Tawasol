using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Infrastructure.Persistence;

public static class IdentityDataSeeder
{
    // الأدوار بيانات مرجعية مش schema: بتتأكد في كل بيئة عند بدء التطبيق،
    // مش بس لما الميجريشن بتشتغل تلقائي. من غيرها أي تسجيل بيقع من غير دور.
    public static async Task EnsureRolesAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        foreach (var role in Enum.GetNames<UserRole>())
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
        }
    }

    public static async Task SeedDataAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        // استخدام IdentityRole<Guid> لأن الـ User شغال بـ Guid
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("IdentityDataSeeder");

        // 1. الأدوار: نفس الفحص اللي بيتنفذ في كل بيئة عند بدء التطبيق
        await EnsureRolesAsync(serviceProvider);

        // 2. Seed Wallets: خزنة لكل فئة، والفحص يمنع التكرار عند إعادة التشغيل
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var category in Enum.GetValues<WalletCategory>())
        {
            if (!await dbContext.Wallets.AnyAsync(w => w.Category == category))
            {
                dbContext.Wallets.Add(new Wallet(category));
            }
        }
        await dbContext.SaveChangesAsync();

        // 3. Seed Admin (Hakim)
        // رقم الحكيم من الإعدادات، وكلمة السر لا تُكتب في الكود: تُقرأ من Seed:HakimPassword
        // (متغير بيئة أو User Secrets). إن غابت، لا نُنشئ الحكيم ونطبع تحذيراً واضحاً.
        var adminPhone = configuration["Seed:HakimPhone"] ?? "000000";
        var adminPassword = configuration["Seed:HakimPassword"];

        if (string.IsNullOrWhiteSpace(adminPassword))
        {
            logger.LogWarning("لم يُنشأ حساب الحكيم: عيّن Seed:HakimPassword (متغير بيئة أو User Secrets) ثم أعد تشغيل الخادم.");
            return;
        }

        var adminUser = await userManager.FindByNameAsync(adminPhone);

        if (adminUser == null)
        {
            // بناء الحكيم من الـ Constructor النظيف، ثم رفع نقاطه عبر ميثود النطاق
            var newAdmin = new User("System Admin", adminPhone);
            newAdmin.AddPoints(1000);
            newAdmin.PhoneNumberConfirmed = true;

            var result = await userManager.CreateAsync(newAdmin, adminPassword);

            if (result.Succeeded)
            {
                // ربط الحكيم بالـ Role بتاعه رسمياً
                await userManager.AddToRoleAsync(newAdmin, nameof(UserRole.Hakim));
            }
            else
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                throw new Exception($"Failed to seed Admin User: {errors}");
            }
        }
    }
}
