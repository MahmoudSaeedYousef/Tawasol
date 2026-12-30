using System;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Identity;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Tawasol.Infrastructure.Services;

namespace Tawasol.Infrastructure;
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        // services.AddDbContext<AppDbContext>(options =>
        //     options.UseSqlServer(connectionString,
        //         b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            // سجل أحداث الحالة بيتسجل من نفس نقطة الحفظ
            options.AddInterceptors(sp.GetRequiredService<CaseEventInterceptor>());
            // SQL ما يظهرش إلا بطيء أو فاشل، ومن غير قيم باراميترز
            options.AddInterceptors(sp.GetRequiredService<SlowQueryLoggingInterceptor>());

            options.UseSqlServer(connectionString,
                b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));

            // لوج الاستعلامات وقيم الباراميترز: في التطوير بس.
            // في الإنتاج بيسرّب أسماء وأرقام ومبالغ المستخدمين في لوج الحاوية،
            // فالتحقق من البيئة هنا مش رفاهية.
            if (sp.GetRequiredService<IHostEnvironment>().IsDevelopment())
            {
                options.LogTo(Console.WriteLine, Microsoft.Extensions.Logging.LogLevel.Information)
                    .EnableSensitiveDataLogging();
            }
        });
        
        // services.AddDbContext<AppDbContext>(options =>
        //     options.UseNpgsql( 
        //         configuration.GetConnectionString("DefaultConnection"),
        //         b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));
        
        // Use AddIdentity to register all required services, including SignInManager
        services.AddIdentity<User, IdentityRole<Guid>>(options =>
            {
                options.Password.RequireDigit = false;
                // قرار محمود: 6 أرقام/حروف كفاية، من غير اشتراط أرقام أو حروف كبيرة أو رموز.
                options.Password.RequiredLength = 6;

                // قفل الحساب: 5 محاولات خاطئة ثم 15 دقيقة
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.User.RequireUniqueEmail = false;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.AddScoped<ICaseRepository, CaseRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserDeletionRepository, UserDeletionRepository>();
        services.AddScoped<ITransactionRepository, TransactionRepository>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IHomeBannerStateRepository, HomeBannerStateRepository>();
        services.AddScoped<ITestExemptionRepository, TestExemptionRepository>();
        services.AddScoped<ICaseItemRepository, CaseItemRepository>();
        services.AddScoped<IInKindDonationRepository, InKindDonationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        
        services.AddScoped<IFileService, LocalFileService>();
        services.AddScoped<IFileCleanupService, PendingFileCleanupService>();
        services.AddScoped<IFileAccessService, FileAccessService>();
        // نفس نسخة IdentityService بتخدم واجهة الهوية وواجهة إبطال
        // الجلسات، فأي مسار بيبطل جلسات بيستخدم نفس الخدمة والقواعد.
        services.AddScoped<IdentityService>();
        services.AddScoped<IIdentityService>(sp => sp.GetRequiredService<IdentityService>());
        services.AddScoped<ISessionRevocationService>(sp => sp.GetRequiredService<IdentityService>());
        services.AddScoped<IRefreshTokenMaintenanceService, RefreshTokenMaintenanceService>();
        services.AddScoped<IAccountDeletionService, AccountDeletionService>();
        services.AddScoped<IFcmService, FcmService>();
        services.AddScoped<ICaseUpdateService, CaseUpdateService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IDonationRepository, DonationRepository>();
        services.AddScoped<IDonationQueueRepository, DonationQueueRepository>();
        services.AddScoped<ICaseEventRepository, CaseEventRepository>();
        services.AddScoped<IPendingFileDeletionRepository, PendingFileDeletionRepository>();
        services.AddScoped<IPointsTransactionRepository, PointsTransactionRepository>();

        // طرق التحويل اللي بتظهر في «كيف يعمل واصل»: بتتعدّل من لوحة الإدارة
        services.AddScoped<ITransferMethodRepository, TransferMethodRepository>();

        // بيان إصدار التطبيق وسجل تدقيقه وعدّ نسخ العملاء المجهول
        services.AddScoped<IAppReleaseRepository, AppReleaseRepository>();

        // مكان واحد لإضافة النقاط وتسجيل حركتها
        services.AddScoped<IPointsService, PointsService>();

        // سجل أحداث الحالة: الفاعل من التوكن، والتجميع في نطاق الطلب
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<ICaseEventCollector, CaseEventCollector>();
        services.AddScoped<CaseEventInterceptor>();
        services.AddSingleton<SlowQueryLoggingInterceptor>();

        // بوابة حدود المحاولات: نسخة ذاكرة واحدة من مفتاح القواعد
        // المؤقت واستثناءات التجربة، بتقراها حدود المعدل في كل طلب
        services.AddSingleton<IRateLimitGate, RateLimitGate>();

        // قراءة سجل الأخطاء (جدول Serilog) لشاشة السجل في التطبيق
        services.AddScoped<IErrorLogQueryService, ErrorLogQueryService>();

        // إدارة المستخدمين من لوحة الحكيم
        services.AddScoped<IUserAdminService, UserAdminService>();

        // موافقة الحكيم على التسجيل واسترداد كلمة السر
        services.AddScoped<IRegistrationApprovalService, RegistrationApprovalService>();
        services.AddScoped<IPasswordResetRequestRepository, PasswordResetRequestRepository>();

        // بلاغات «بلّغ عن حالة» (للحكيم بس، من غير إشعارات)
        services.AddScoped<ICaseReportRepository, CaseReportRepository>();

        // رسائل «شكوى أو اقتراح»: استقبال عام وقائمة للحكيم بس
        services.AddScoped<IFeedbackMessageRepository, FeedbackMessageRepository>();

        services.AddSignalR();

        return services;
    }
}
