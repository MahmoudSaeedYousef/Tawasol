using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BackfillDonationReferenceCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // كل تبرع بقى له كود مرجعي، والمتبرع بيرجع بيه للمنصة يتابع تبرعه.
            // الصفوف القديمة (تبرعات مسجلة اتعملت قبل الميزة) الكود بتاعها null،
            // والمigration دي بتولّد لها كود بنفس أبجدية تبرع الضيف.
            // idempotent: لو مفيش صفوف ناقصة مش بتعمل حاجة.
            migrationBuilder.Sql(@"IF EXISTS (SELECT 1 FROM [Donations] WHERE [ReferenceCode] IS NULL)
BEGIN
    -- الأكواد بتتولد هنا في table variable الأول، عشان نتأكد إنها فريدة
    -- (جوه الدفعة نفسها، ومع أكواد تبرعات الضيف القديمة) قبل ما نكتب أي صف.
    DECLARE @codes TABLE ([Id] UNIQUEIDENTIFIER NOT NULL PRIMARY KEY, [Code] VARCHAR(8) NOT NULL);

    INSERT INTO @codes ([Id], [Code])
    SELECT d.[Id],
SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), d.[Id], 1)) % 32, 1)
        + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), d.[Id], 2)) % 32, 1)
        + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), d.[Id], 3)) % 32, 1)
        + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), d.[Id], 4)) % 32, 1)
        + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), d.[Id], 5)) % 32, 1)
        + SUBSTRING('23456789ABCDEFGHJKLMNPQRSTUVWXYZ', 1 + ABS(CHECKSUM(NEWID(), d.[Id], 6)) % 32, 1)
    FROM [Donations] d
    WHERE d.[ReferenceCode] IS NULL;

    -- تكرار جوه الدفعة نفسها: نعيد توليد المكرر بس
    WHILE EXISTS (SELECT 1 FROM @codes GROUP BY [Code] HAVING COUNT(*) > 1)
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
            ) t WHERE t.rn > 1);
    END;

    -- تعارض مع كود موجود بالفعل (تبرعات الضيف): نعيد توليد المتعارض
    WHILE EXISTS (SELECT 1 FROM @codes c INNER JOIN [Donations] d ON d.[ReferenceCode] = c.[Code])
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
        WHERE EXISTS (SELECT 1 FROM [Donations] d WHERE d.[ReferenceCode] = c.[Code]);
    END;

    UPDATE d
    SET d.[ReferenceCode] = c.[Code]
    FROM [Donations] d INNER JOIN @codes c ON c.[Id] = d.[Id];
END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // مفيش رجوع: مش ممكن نعرف أنهي صفوف إحنا اللي كتبنا لها كود،
            // ومسحها كان هيسيب تبرعات من غير كود تاني.
        }
    }
}
