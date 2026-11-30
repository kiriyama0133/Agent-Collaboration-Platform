using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MafService.Infrastructure.PersistenceLayer.PostgreSQL.Migrations
{
    /// <inheritdoc />
    public partial class AddConversationItemTokenUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CachedInputTokens",
                table: "ConversationItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InputTokens",
                table: "ConversationItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OutputTokens",
                table: "ConversationItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReasoningTokens",
                table: "ConversationItems",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CachedInputTokens",
                table: "ConversationItems");

            migrationBuilder.DropColumn(
                name: "InputTokens",
                table: "ConversationItems");

            migrationBuilder.DropColumn(
                name: "OutputTokens",
                table: "ConversationItems");

            migrationBuilder.DropColumn(
                name: "ReasoningTokens",
                table: "ConversationItems");
        }
    }
}
