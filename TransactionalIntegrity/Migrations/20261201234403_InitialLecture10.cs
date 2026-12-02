using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace TransactionalIntegrity.Migrations
{
    /// <inheritdoc />
    public partial class InitialLecture10 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Wallets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerName = table.Column<string>(type: "text", nullable: false),
                    Balance = table.Column<decimal>(type: "numeric", nullable: false),
                    IsVip = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Wallets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WalletAuditLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WalletId = table.Column<int>(type: "integer", nullable: false),
                    EventDescription = table.Column<string>(type: "text", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WalletAuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WalletAuditLogs_Wallets_WalletId",
                        column: x => x.WalletId,
                        principalTable: "Wallets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "Wallets",
                columns: new[] { "Id", "Balance", "IsVip", "OwnerName" },
                values: new object[,]
                {
                    { 1, 1000m, true, "Alice" },
                    { 2, 500m, false, "Bob" },
                    { 3, 50000m, true, "Charlie_Corp" },
                    { 4, 3200m, false, "Diana_Saver" },
                    { 5, 12500m, false, "Evan_Trader" }
                });

            migrationBuilder.InsertData(
                table: "WalletAuditLogs",
                columns: new[] { "Id", "CreatedAtUtc", "EventDescription", "WalletId" },
                values: new object[,]
                {
                    { 1, new DateTime(2026, 12, 1, 10, 0, 0, 0, DateTimeKind.Utc), "Успешная аутентификация Alice (MFA подтверждён)", 1 },
                    { 2, new DateTime(2026, 12, 1, 10, 5, 0, 0, DateTimeKind.Utc), "Успешная аутентификация Bob", 2 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_WalletAuditLogs_WalletId",
                table: "WalletAuditLogs",
                column: "WalletId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WalletAuditLogs");

            migrationBuilder.DropTable(
                name: "Wallets");
        }
    }
}
