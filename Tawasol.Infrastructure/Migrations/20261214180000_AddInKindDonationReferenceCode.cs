using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInKindDonationReferenceCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // التعهد العيني بقى له كود مرجعي زي التبرع المالي: المتعهد بيرجع بيه
            // للمنصة يتابع تعهده في «تابع تبرعك». العمود nullable لأن الصفوف
            // القديمة بتاخد كودها في الـbackfill اللي تحت.
            migrationBuilder.AddColumn<string>(
                name: "ReferenceCode",
                table: "InKindDonations",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: true);

            // الصفوف القديمة: كود بنفس أبجدية تبرع الضيف، من غير ما نلمس أي صف
            // عنده كود بالفعل. idempotent: لو مفيش صفوف ناقصة مش بتعمل حاجة.
            migrationBuilder.Sql(@"IF EXISTS (SELECT 1 FROM [InKindDonations] WHERE [ReferenceCode] IS NULL)
BEGIN
    -- الأكواد بتتولد هنا في table variable الأول، عشان نتأكد إنها فريدة
    -- (جوه الدفعة نفسها، ومع أكواد التبرعات المالية) قبل ما نكتب أي صف.
    DECLARE @codes TABLE ([Id] UNIQUEIDENTIFIER NOT NULL PRIMARY KEY, [Code] NVARCHAR(8) NOT NULL);

    INSERT INTO @codes ([Id], [Code])
    SELECT ik.[Id],
            SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), ik.[Id], 1)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), ik.[Id], 2)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), ik.[Id], 3)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), ik.[Id], 4)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), ik.[Id], 5)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), ik.[Id], 6)) % 32, 1)
    FROM [InKindDonations] ik
    WHERE ik.[ReferenceCode] IS NULL;

    -- نفس أبجدية تبرع الضيف (٣٢ حرف، من غير 0/1/O/I) ونفس الطول (٦).
    -- التكرار جوه الدفعة، والتعارض مع كود تبرع مالي موجود، بيتصلحوا في نفس
    -- الحلقة: أي صف مكرر أو متعارض بيتولّد له كود جديد لحد ما يخلصوا.
    WHILE EXISTS (SELECT 1 FROM @codes GROUP BY [Code] HAVING COUNT(*) > 1)
       OR EXISTS (SELECT 1 FROM @codes c INNER JOIN [Donations] d ON d.[ReferenceCode] = c.[Code])
    BEGIN
        UPDATE c
        SET [Code] =
            SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), c.[Id], 1)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), c.[Id], 2)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), c.[Id], 3)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), c.[Id], 4)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), c.[Id], 5)) % 32, 1)
            + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), c.[Id], 6)) % 32, 1)
        FROM @codes c
        WHERE c.[Id] IN (
                SELECT t.[Id] FROM (
                    SELECT [Id], ROW_NUMBER() OVER (PARTITION BY [Code] ORDER BY [Id]) AS rn
                    FROM @codes
                ) t WHERE t.rn > 1)
           OR EXISTS (SELECT 1 FROM [Donations] d WHERE d.[ReferenceCode] = c.[Code]);
    END;

    UPDATE ik
    SET ik.[ReferenceCode] = c.[Code]
    FROM [InKindDonations] ik INNER JOIN @codes c ON c.[Id] = ik.[Id];
END;");

            // الفهرس بعد الـbackfill: لو فيه تكرار، الإنشاء بيفشل بصوت عالي
            // بدل ما يعدّي داتا مكررة على الساحة.
            migrationBuilder.CreateIndex(
                name: "IX_InKindDonations_ReferenceCode",
                table: "InKindDonations",
                column: "ReferenceCode",
                unique: true,
                filter: "[ReferenceCode] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // الرجوع بيمسح الأكواد اللي اتولدت، فمكتوب صريح عشان محدش ينفذه
            // بالغلط على بيانات حيّة.
            migrationBuilder.DropIndex(
                name: "IX_InKindDonations_ReferenceCode",
                table: "InKindDonations");

            migrationBuilder.DropColumn(
                name: "ReferenceCode",
                table: "InKindDonations");
        }
    }
}
