using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SubscriptionBilling.Migrations;

/// <inheritdoc />
public partial class _20261228173340_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Subscriptions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Customer = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                AmountMinor = table.Column<long>(type: "bigint", nullable: false),
                Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                CardToken = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                Period = table.Column<int>(type: "int", nullable: false),
                Attempt = table.Column<int>(type: "int", nullable: false),
                NextAttemptOn = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Subscriptions", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Charges",
            columns: table => new
            {
                SubscriptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Period = table.Column<int>(type: "int", nullable: false),
                Attempt = table.Column<int>(type: "int", nullable: false),
                PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Result = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Charges", x => new { x.SubscriptionId, x.Period, x.Attempt });
                table.ForeignKey(
                    name: "FK_Charges_Subscriptions_SubscriptionId",
                    column: x => x.SubscriptionId,
                    principalTable: "Subscriptions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Subscriptions_Status_NextAttemptOn",
            table: "Subscriptions",
            columns: new[] { "Status", "NextAttemptOn" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Charges");

        migrationBuilder.DropTable(
            name: "Subscriptions");
    }
}
