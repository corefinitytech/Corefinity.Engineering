using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corefinity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConflicts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Conflicts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EntityTag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    NormalizedTag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    AttributeKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    DetectedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    Resolution = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    ConfirmedInterpretationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ResolvedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ResolvedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    Note = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    NoteBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    NoteAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Conflicts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Conflicts_Interpretations_ConfirmedInterpretationId",
                        column: x => x.ConfirmedInterpretationId,
                        principalTable: "Interpretations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Conflicts_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConflictInterpretations",
                columns: table => new
                {
                    InterpretationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ConflictId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConflictInterpretations", x => new { x.ConflictId, x.InterpretationId });
                    table.ForeignKey(
                        name: "FK_ConflictInterpretations_Conflicts_ConflictId",
                        column: x => x.ConflictId,
                        principalTable: "Conflicts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ConflictInterpretations_Interpretations_InterpretationId",
                        column: x => x.InterpretationId,
                        principalTable: "Interpretations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConflictInterpretations_InterpretationId",
                table: "ConflictInterpretations",
                column: "InterpretationId");

            migrationBuilder.CreateIndex(
                name: "IX_Conflicts_ConfirmedInterpretationId",
                table: "Conflicts",
                column: "ConfirmedInterpretationId");

            migrationBuilder.CreateIndex(
                name: "IX_Conflicts_ProjectId_NormalizedTag_AttributeKey",
                table: "Conflicts",
                columns: new[] { "ProjectId", "NormalizedTag", "AttributeKey" },
                unique: true,
                filter: "\"Status\" = 'Open'");

            migrationBuilder.CreateIndex(
                name: "IX_Conflicts_ProjectId_Status",
                table: "Conflicts",
                columns: new[] { "ProjectId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConflictInterpretations");

            migrationBuilder.DropTable(
                name: "Conflicts");
        }
    }
}
