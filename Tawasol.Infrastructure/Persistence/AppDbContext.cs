using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Tawasol.Domain.Entities;
using Tawasol.Infrastructure.Identity;

namespace Tawasol.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Case> Cases => Set<Case>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationDeliveryAttempt> NotificationDeliveryAttempts => Set<NotificationDeliveryAttempt>();
    public DbSet<VerificationReport> VerificationReports => Set<VerificationReport>();
    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<DonationQueueEntry> DonationQueueEntries => Set<DonationQueueEntry>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<CaseItem> CaseItems => Set<CaseItem>();
    public DbSet<InKindDonation> InKindDonations => Set<InKindDonation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<CaseEvent> CaseEvents => Set<CaseEvent>();
    public DbSet<PendingFileDeletion> PendingFileDeletions => Set<PendingFileDeletion>();
    public DbSet<PointsTransaction> PointsTransactions => Set<PointsTransaction>();
    public DbSet<TransferMethod> TransferMethods => Set<TransferMethod>();
    public DbSet<TransferMethodChangeLog> TransferMethodChangeLogs => Set<TransferMethodChangeLog>();
    public DbSet<HomeBannerState> HomeBannerStates => Set<HomeBannerState>();
    public DbSet<TestExemption> TestExemptions => Set<TestExemption>();
    public DbSet<AppReleaseManifest> AppReleaseManifests => Set<AppReleaseManifest>();
    public DbSet<AppReleaseManifestChangeLog> AppReleaseManifestChangeLogs => Set<AppReleaseManifestChangeLog>();
    public DbSet<AppClientVersionStat> AppClientVersionStats => Set<AppClientVersionStat>();
    public DbSet<PasswordResetRequest> PasswordResetRequests => Set<PasswordResetRequest>();
    public DbSet<CaseReport> CaseReports => Set<CaseReport>();
    public DbSet<FeedbackMessage> FeedbackMessages => Set<FeedbackMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // 1. تشغيل مابينج الـ Identity الأساسي أولاً (خطوة إجبارية)
        base.OnModelCreating(modelBuilder);

        // ⚡ تعديل السطر ده: نربط الـ Case بـ User وليس ApplicationUser
        modelBuilder.Entity<Case>()
            .HasOne<User>() // 👈 التعديل السحري هنا
            .WithMany()
            .HasForeignKey(c => c.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        // 2. إلزام الـ EF بالأسماء الموحدة (كودك ممتاز ونظيف هنا)
        modelBuilder.Entity<User>(b => b.ToTable("AspNetUsers"));
        modelBuilder.Entity<IdentityRole<Guid>>(b => b.ToTable("AspNetRoles"));
        modelBuilder.Entity<IdentityUserRole<Guid>>(b => b.ToTable("AspNetUserRoles"));
        modelBuilder.Entity<IdentityUserClaim<Guid>>(b => b.ToTable("AspNetUserClaims"));
        modelBuilder.Entity<IdentityUserLogin<Guid>>(b => b.ToTable("AspNetUserLogins"));
        modelBuilder.Entity<IdentityRoleClaim<Guid>>(b => b.ToTable("AspNetRoleClaims"));
        modelBuilder.Entity<IdentityUserToken<Guid>>(b => b.ToTable("AspNetUserTokens"));

        // 3. تطبيق مابينج الجداول الخاصة بالبيزنس
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
