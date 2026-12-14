using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Marketplace.Api.Infrastructure.Database.Migrations;

/// <inheritdoc />
public partial class _20261213172928_SavedAds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SavedAds",
            columns: table => new
            {
                UserId = table.Column<string>(type: "text", nullable: false),
                AdId = table.Column<int>(type: "integer", nullable: false),
                SavedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SavedAds", x => new { x.UserId, x.AdId });
                table.ForeignKey(
                    name: "FK_SavedAds_Ads_AdId",
                    column: x => x.AdId,
                    principalTable: "Ads",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_SavedAds_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SavedAds_AdId",
            table: "SavedAds",
            column: "AdId");

        migrationBuilder.CreateIndex(
            name: "IX_SavedAds_UserId_SavedAtUtc",
            table: "SavedAds",
            columns: new[] { "UserId", "SavedAtUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SavedAds");
    }
}
