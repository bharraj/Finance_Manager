using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Finance.Web.Migrations
{
    /// <inheritdoc />
    public partial class SharedHouseholdLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    HomeId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AuthorId = table.Column<string>(type: "TEXT", nullable: false),
                    RecordedBy = table.Column<string>(type: "TEXT", nullable: false),
                    SubmissionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RecordedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Cents = table.Column<long>(type: "INTEGER", nullable: false),
                    Category = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ledger", x => x.Id);
                    table.CheckConstraint("CK_Ledger_Amount", "Cents BETWEEN 0 AND 99999999 AND (Kind = 'Budget' OR Cents > 0)");
                    table.CheckConstraint("CK_Ledger_Kind", "(Kind = 'Contribution' AND Category IS NULL) OR (Kind IN ('Expense', 'Budget') AND Category IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Ledger_AspNetUsers_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ledger_Homes_HomeId",
                        column: x => x.HomeId,
                        principalTable: "Homes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ledger_AuthorId",
                table: "Ledger",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_Ledger_HomeId_AuthorId_SubmissionId",
                table: "Ledger",
                columns: new[] { "HomeId", "AuthorId", "SubmissionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ledger_HomeId_Date",
                table: "Ledger",
                columns: new[] { "HomeId", "Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ledger");
        }
    }
}
