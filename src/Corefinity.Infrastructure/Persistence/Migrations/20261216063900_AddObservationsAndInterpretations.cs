using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corefinity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddObservationsAndInterpretations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SourceReferences_DocumentRevisionId",
                table: "SourceReferences");

            migrationBuilder.AddColumn<string>(
                name: "LocationKey",
                table: "SourceReferences",
                type: "TEXT",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            // Backfill keys for references extracted before this migration (same rules as the domain's KeyFor methods),
            // so the unique (revision, key) index below can be created. SQLite only, like this migration set (D-019).
            migrationBuilder.Sql(
                """
                UPDATE "SourceReferences" SET "LocationKey" = CASE "Kind"
                    WHEN 'document-paragraph' THEN 'P' || "ParagraphNumber"
                    WHEN 'document-table-cell' THEN 'T' || "TableNumber" || '.R' || "RowNumber" || 'C' || "ColumnNumber"
                    ELSE COALESCE("Worksheet" || '!', '') ||
                        CASE
                            WHEN "ColumnNumber" <= 26 THEN char(64 + "ColumnNumber")
                            WHEN "ColumnNumber" <= 702 THEN char(64 + ("ColumnNumber" - 1) / 26) || char(65 + ("ColumnNumber" - 1) % 26)
                            ELSE char(64 + (("ColumnNumber" - 1) / 26 - 1) / 26) || char(65 + (("ColumnNumber" - 1) / 26 - 1) % 26) || char(65 + ("ColumnNumber" - 1) % 26)
                        END || "RowNumber"
                END;
                """);

            migrationBuilder.CreateTable(
                name: "ContractImports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ContractType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SchemaVersion = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    PackageId = table.Column<Guid>(type: "TEXT", nullable: true),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ImportedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ImportedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    ProducerKind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    ProducerName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ItemCount = table.Column<int>(type: "INTEGER", nullable: false),
                    Message = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractImports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractImports_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Interpretations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EntityTag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    NormalizedTag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    AttributeKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ValueKind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    TextValue = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    NumberValue = table.Column<decimal>(type: "TEXT", precision: 28, scale: 10, nullable: true),
                    BooleanValue = table.Column<bool>(type: "INTEGER", nullable: true),
                    Unit = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    ProducerKind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    ReviewedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ReviewedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ReviewComment = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Interpretations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Interpretations_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Observations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ContractImportId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EntityTag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    NormalizedTag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    EntityCategory = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    EntityTypeName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    AttributeKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ValueKind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    TextValue = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    NumberValue = table.Column<decimal>(type: "TEXT", precision: 28, scale: 10, nullable: true),
                    BooleanValue = table.Column<bool>(type: "INTEGER", nullable: true),
                    Unit = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    Confidence = table.Column<decimal>(type: "TEXT", precision: 5, scale: 4, nullable: true),
                    Note = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    ObservedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Observations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Observations_ContractImports_ContractImportId",
                        column: x => x.ContractImportId,
                        principalTable: "ContractImports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Observations_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InterpretationObservations",
                columns: table => new
                {
                    ObservationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    InterpretationId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterpretationObservations", x => new { x.InterpretationId, x.ObservationId });
                    table.ForeignKey(
                        name: "FK_InterpretationObservations_Interpretations_InterpretationId",
                        column: x => x.InterpretationId,
                        principalTable: "Interpretations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InterpretationObservations_Observations_ObservationId",
                        column: x => x.ObservationId,
                        principalTable: "Observations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ObservationSources",
                columns: table => new
                {
                    SourceReferenceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ObservationId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ObservationSources", x => new { x.ObservationId, x.SourceReferenceId });
                    table.ForeignKey(
                        name: "FK_ObservationSources_Observations_ObservationId",
                        column: x => x.ObservationId,
                        principalTable: "Observations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ObservationSources_SourceReferences_SourceReferenceId",
                        column: x => x.SourceReferenceId,
                        principalTable: "SourceReferences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SourceReferences_DocumentRevisionId_LocationKey",
                table: "SourceReferences",
                columns: new[] { "DocumentRevisionId", "LocationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractImports_ProjectId_ImportedAtUtc",
                table: "ContractImports",
                columns: new[] { "ProjectId", "ImportedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractImports_ProjectId_PackageId",
                table: "ContractImports",
                columns: new[] { "ProjectId", "PackageId" },
                unique: true,
                filter: "\"Status\" = 'Accepted'");

            migrationBuilder.CreateIndex(
                name: "IX_InterpretationObservations_ObservationId",
                table: "InterpretationObservations",
                column: "ObservationId");

            migrationBuilder.CreateIndex(
                name: "IX_Interpretations_ProjectId_NormalizedTag_AttributeKey",
                table: "Interpretations",
                columns: new[] { "ProjectId", "NormalizedTag", "AttributeKey" });

            migrationBuilder.CreateIndex(
                name: "IX_Observations_ContractImportId",
                table: "Observations",
                column: "ContractImportId");

            migrationBuilder.CreateIndex(
                name: "IX_Observations_ProjectId_NormalizedTag_AttributeKey",
                table: "Observations",
                columns: new[] { "ProjectId", "NormalizedTag", "AttributeKey" });

            migrationBuilder.CreateIndex(
                name: "IX_ObservationSources_SourceReferenceId",
                table: "ObservationSources",
                column: "SourceReferenceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InterpretationObservations");

            migrationBuilder.DropTable(
                name: "ObservationSources");

            migrationBuilder.DropTable(
                name: "Interpretations");

            migrationBuilder.DropTable(
                name: "Observations");

            migrationBuilder.DropTable(
                name: "ContractImports");

            migrationBuilder.DropIndex(
                name: "IX_SourceReferences_DocumentRevisionId_LocationKey",
                table: "SourceReferences");

            migrationBuilder.DropColumn(
                name: "LocationKey",
                table: "SourceReferences");

            migrationBuilder.CreateIndex(
                name: "IX_SourceReferences_DocumentRevisionId",
                table: "SourceReferences",
                column: "DocumentRevisionId");
        }
    }
}
