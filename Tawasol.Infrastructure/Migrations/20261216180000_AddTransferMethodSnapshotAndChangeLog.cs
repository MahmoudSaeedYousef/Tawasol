using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tawasol.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferMethodSnapshotAndChangeLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // لقطة قناة الدفع كاملة على التبرع وقت التبرع: الرقم/اليوزرنيم
            // واسم المستلم وكلمة الملاحظة، جنب المعرّف والنوع الموجودين.
            // القناة بقت إجبارية في التبرعات الجديدة، والعمودات nullable
            // عشان التبرعات القديمة اللي اتعملت قبل الإلزام.
            migrationBuilder.AddColumn<string>(
                name: "TransferMethodNumber",
                table: "Donations",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferMethodRecipientName",
                table: "Donations",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferMethodNoteInstruction",
                table: "Donations",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            // تعبئة لقطة التبرعات اللي اختارت قناة قبل كده من بيانات الطريقة
            // الحالية، عشان الحكيم يشوف الرقم والاسم وكلمة الملاحظة عليها كمان
            migrationBuilder.Sql(
                """
                UPDATE d
                SET d.TransferMethodNumber = m.Number,
                    d.TransferMethodRecipientName = m.RecipientName,
                    d.TransferMethodNoteInstruction = m.NoteInstruction
                FROM Donations d
                INNER JOIN TransferMethods m ON m.Id = d.TransferMethodId
                WHERE d.TransferMethodId IS NOT NULL;
                """);

            // سجل تغييرات طرق التحويل: مين غيّر إيه وامتى، قبل وبعد
            migrationBuilder.CreateTable(
                name: "TransferMethodChangeLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TransferMethodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OldKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    OldNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    OldRecipientName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    OldNoteInstruction = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    OldIsEnabled = table.Column<bool>(type: "bit", nullable: true),
                    OldDisplayOrder = table.Column<int>(type: "int", nullable: true),
                    NewKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    NewNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    NewRecipientName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    NewNoteInstruction = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    NewIsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    NewDisplayOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransferMethodChangeLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TransferMethodChangeLogs_TransferMethods_TransferMethodId",
                        column: x => x.TransferMethodId,
                        principalTable: "TransferMethods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TransferMethodChangeLogs_TransferMethodId_ChangedAt",
                table: "TransferMethodChangeLogs",
                columns: new[] { "TransferMethodId", "ChangedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TransferMethodChangeLogs");

            migrationBuilder.DropColumn(
                name: "TransferMethodNumber",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TransferMethodRecipientName",
                table: "Donations");

            migrationBuilder.DropColumn(
                name: "TransferMethodNoteInstruction",
                table: "Donations");
        }
    }
}
