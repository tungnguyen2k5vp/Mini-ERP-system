using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReadOnlyAssistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "assistant");

            migrationBuilder.CreateTable(
                name: "Conversations",
                schema: "assistant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mode = table.Column<string>(type: "varchar(12)", unicode: false, maxLength: 12, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Conversations", x => x.Id);
                    table.CheckConstraint("CK_AssistantConversations_Mode", "[Mode] IN ('knowledge','business','inventory')");
                    table.ForeignKey(
                        name: "FK_Conversations_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Turns",
                schema: "assistant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Question = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DeadlineUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AttemptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    Outcome = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    RequiredGrantsJson = table.Column<string>(type: "nvarchar(1600)", maxLength: 1600, nullable: false),
                    EvidenceJson = table.Column<string>(type: "nvarchar(max)", maxLength: 24576, nullable: true),
                    Answer = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: true),
                    CitationIdsJson = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ReservedCostUsd = table.Column<decimal>(type: "decimal(24,8)", precision: 24, scale: 8, nullable: false),
                    ActualCostUsd = table.Column<decimal>(type: "decimal(24,8)", precision: 24, scale: 8, nullable: true),
                    BudgetAnomaly = table.Column<bool>(type: "bit", nullable: false),
                    Vote = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Turns", x => x.Id);
                    table.CheckConstraint("CK_AssistantTurns_Cost", "[ReservedCostUsd]>=0 AND ([ActualCostUsd] IS NULL OR [ActualCostUsd]>=0)");
                    table.CheckConstraint("CK_AssistantTurns_Status", "[Status] BETWEEN 1 AND 6 AND (([Status] IN (1,2) AND [CompletedAtUtc] IS NULL) OR ([Status] IN (3,4,5,6) AND [CompletedAtUtc] IS NOT NULL)) AND ([Status]<>2 OR [AttemptedAtUtc] IS NOT NULL)");
                    table.CheckConstraint("CK_AssistantTurns_Vote", "[Vote] IS NULL OR ([Status]=3 AND [Vote] IN (-1,1))");
                    table.ForeignKey(
                        name: "FK_Turns_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalSchema: "assistant",
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_OwnerId_CreatedAtUtc_Id",
                schema: "assistant",
                table: "Conversations",
                columns: new[] { "OwnerId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Turns_AttemptedAtUtc",
                schema: "assistant",
                table: "Turns",
                column: "AttemptedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Turns_ConversationId_CreatedAtUtc_Id",
                schema: "assistant",
                table: "Turns",
                columns: new[] { "ConversationId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Turns_ConversationId_RequestId",
                schema: "assistant",
                table: "Turns",
                columns: new[] { "ConversationId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Turns_ConversationId_Status_DeadlineUtc",
                schema: "assistant",
                table: "Turns",
                columns: new[] { "ConversationId", "Status", "DeadlineUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM assistant.Conversations) OR EXISTS (SELECT 1 FROM assistant.Turns)
                    THROW 51000, 'Assistant history and usage reservations must be preserved; restore a reviewed backup instead of downgrading.', 1;
                """);
            migrationBuilder.DropTable(
                name: "Turns",
                schema: "assistant");

            migrationBuilder.DropTable(
                name: "Conversations",
                schema: "assistant");
        }
    }
}
