using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corefinity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHvacBuilder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BuildPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevitModelId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DrawingName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                    DrawingHash = table.Column<string>(type: "TEXT", fixedLength: true, maxLength: 64, nullable: false),
                    LevelName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    OriginXMm = table.Column<double>(type: "REAL", nullable: false),
                    OriginYMm = table.Column<double>(type: "REAL", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ApprovedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ApprovedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    PackageId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SentAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ResultMessage = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: true),
                    ResultAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuildPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BuildPlans_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BuildPlans_RevitModels_RevitModelId",
                        column: x => x.RevitModelId,
                        principalTable: "RevitModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BuildRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    NormalizedSource = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    FamilyName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    TypeName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    SystemTypeName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    OffsetMm = table.Column<double>(type: "REAL", nullable: false),
                    WidthMm = table.Column<double>(type: "REAL", nullable: true),
                    HeightMm = table.Column<double>(type: "REAL", nullable: true),
                    DiameterMm = table.Column<double>(type: "REAL", nullable: true),
                    TagPrefix = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    UpdatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuildRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BuildRules_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModelCatalogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevitModelId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PackageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CapturedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ReceivedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    Content = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelCatalogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelCatalogs_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelCatalogs_RevitModels_RevitModelId",
                        column: x => x.RevitModelId,
                        principalTable: "RevitModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BuildItems",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "TEXT", nullable: false),
                    BuildPlanId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Tag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    Source = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    FamilyName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    TypeName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    SystemTypeName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    X = table.Column<double>(type: "REAL", nullable: false),
                    Y = table.Column<double>(type: "REAL", nullable: false),
                    X2 = table.Column<double>(type: "REAL", nullable: true),
                    Y2 = table.Column<double>(type: "REAL", nullable: true),
                    OffsetMm = table.Column<double>(type: "REAL", nullable: false),
                    RotationDegrees = table.Column<double>(type: "REAL", nullable: false),
                    WidthMm = table.Column<double>(type: "REAL", nullable: true),
                    HeightMm = table.Column<double>(type: "REAL", nullable: true),
                    DiameterMm = table.Column<double>(type: "REAL", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    ElementUniqueId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Message = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BuildItems", x => new { x.BuildPlanId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_BuildItems_BuildPlans_BuildPlanId",
                        column: x => x.BuildPlanId,
                        principalTable: "BuildPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BuildPlans_ProjectId_PackageId",
                table: "BuildPlans",
                columns: new[] { "ProjectId", "PackageId" });

            migrationBuilder.CreateIndex(
                name: "IX_BuildPlans_RevitModelId",
                table: "BuildPlans",
                column: "RevitModelId");

            migrationBuilder.CreateIndex(
                name: "IX_BuildRules_ProjectId_Kind_NormalizedSource",
                table: "BuildRules",
                columns: new[] { "ProjectId", "Kind", "NormalizedSource" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModelCatalogs_ProjectId_PackageId",
                table: "ModelCatalogs",
                columns: new[] { "ProjectId", "PackageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModelCatalogs_RevitModelId",
                table: "ModelCatalogs",
                column: "RevitModelId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BuildItems");

            migrationBuilder.DropTable(
                name: "BuildRules");

            migrationBuilder.DropTable(
                name: "ModelCatalogs");

            migrationBuilder.DropTable(
                name: "BuildPlans");
        }
    }
}
