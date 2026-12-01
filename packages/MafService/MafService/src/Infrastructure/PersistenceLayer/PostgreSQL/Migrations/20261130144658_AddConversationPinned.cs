using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL.Migrations
{
    /// <inheritdoc />
    public partial class AddConversationPinned : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPinned",
                table: "Conversations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_Pinned_UpdatedAt",
                table: "Conversations",
                columns: new[] { "IsPinned", "UpdatedAt" },
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Conversations_Pinned_UpdatedAt",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "IsPinned",
                table: "Conversations");
        }
    }
}
