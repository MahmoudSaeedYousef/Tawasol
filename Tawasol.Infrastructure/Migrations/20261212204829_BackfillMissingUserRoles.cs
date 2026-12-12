using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BackfillMissingUserRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1) الدور الافتراضي لازم يكون موجود قبل ما نوزّعه
            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [Name] = N'GeneralUser')
BEGIN
    INSERT INTO [AspNetRoles] ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
    VALUES (NEWID(), N'GeneralUser', N'GENERALUSER', NEWID());
END;");

            // 2) كل مستخدم مالوش أي دور بياخد GeneralUser.
            // الحسابات دي اتعملت لما الأدوار مكانتش موجودة، فـAddToRoleAsync فشلت
            // في صمت: المستخدم عنده توكن بس مش قادر يرسل حالة.
            migrationBuilder.Sql(@"
INSERT INTO [AspNetUserRoles] ([UserId], [RoleId])
SELECT u.[Id], r.[Id]
FROM [AspNetUsers] u
CROSS JOIN [AspNetRoles] r
WHERE r.[Name] = N'GeneralUser'
  AND NOT EXISTS (SELECT 1 FROM [AspNetUserRoles] ur WHERE ur.[UserId] = u.[Id]);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // مفيش رجوع: مش ممكن نعرف أنهي صفوف إحنا اللي ضفناها،
            // والرجوع معناه نرجّع حسابات من غير دور تاني.
        }
    }
}
