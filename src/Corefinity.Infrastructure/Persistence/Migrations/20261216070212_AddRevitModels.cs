using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corefinity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRevitModels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RevitModels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DocumentCreationGuid = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                    PathName = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    IsWorkshared = table.Column<bool>(type: "INTEGER", nullable: false),
                    RegisteredAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    LatestSnapshotId = table.Column<Guid>(type: "TEXT", nullable: true),
                    LatestSnapshotAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    LatestVersionGuid = table.Column<Guid>(type: "TEXT", nullable: true),
                    LatestNumberOfSaves = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RevitModels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RevitModels_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModelSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevitModelId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PackageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", fixedLength: true, maxLength: 64, nullable: false),
                    CapturedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ImportedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ImportedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    HostVersion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ModelTitle = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                    ModelPathName = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    IsWorkshared = table.Column<bool>(type: "INTEGER", nullable: false),
                    VersionGuid = table.Column<Guid>(type: "TEXT", nullable: true),
                    NumberOfSaves = table.Column<int>(type: "INTEGER", nullable: true),
                    Categories = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    ElementCount = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelSnapshots_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelSnapshots_RevitModels_RevitModelId",
                        column: x => x.RevitModelId,
                        principalTable: "RevitModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModelReferences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EngineeringEntityId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevitModelId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ElementUniqueId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ElementId = table.Column<long>(type: "INTEGER", nullable: false),
                    MatchMethod = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    LinkedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    LinkedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    LastCheckedSnapshotId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LastCheckedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UnlinkedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    UnlinkedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelReferences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelReferences_EngineeringEntities_EngineeringEntityId",
                        column: x => x.EngineeringEntityId,
                        principalTable: "EngineeringEntities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelReferences_ModelSnapshots_LastCheckedSnapshotId",
                        column: x => x.LastCheckedSnapshotId,
                        principalTable: "ModelSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelReferences_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelReferences_RevitModels_RevitModelId",
                        column: x => x.RevitModelId,
                        principalTable: "RevitModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SnapshotElements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ModelSnapshotId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UniqueId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ElementId = table.Column<long>(type: "INTEGER", nullable: false),
                    Category = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    FamilyName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    TypeName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    Mark = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    NormalizedMark = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SnapshotElements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SnapshotElements_ModelSnapshots_ModelSnapshotId",
                        column: x => x.ModelSnapshotId,
                        principalTable: "ModelSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SnapshotParameters",
                columns: table => new
                {
                    Name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    SnapshotElementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Storage = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Value = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    IsReadOnly = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsShared = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsBuiltIn = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsAmbiguous = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SnapshotParameters", x => new { x.SnapshotElementId, x.Name });
                    table.ForeignKey(
                        name: "FK_SnapshotParameters_SnapshotElements_SnapshotElementId",
                        column: x => x.SnapshotElementId,
                        principalTable: "SnapshotElements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ModelReferences_EngineeringEntityId",
                table: "ModelReferences",
                column: "EngineeringEntityId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelReferences_LastCheckedSnapshotId",
                table: "ModelReferences",
                column: "LastCheckedSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelReferences_ProjectId",
                table: "ModelReferences",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelReferences_RevitModelId_ElementUniqueId",
                table: "ModelReferences",
                columns: new[] { "RevitModelId", "ElementUniqueId" },
                unique: true,
                filter: "\"Status\" <> 'Unlinked'");

            migrationBuilder.CreateIndex(
                name: "IX_ModelReferences_RevitModelId_EngineeringEntityId",
                table: "ModelReferences",
                columns: new[] { "RevitModelId", "EngineeringEntityId" },
                unique: true,
                filter: "\"Status\" <> 'Unlinked'");

            migrationBuilder.CreateIndex(
                name: "IX_ModelSnapshots_ProjectId_PackageId",
                table: "ModelSnapshots",
                columns: new[] { "ProjectId", "PackageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModelSnapshots_RevitModelId",
                table: "ModelSnapshots",
                column: "RevitModelId");

            migrationBuilder.CreateIndex(
                name: "IX_RevitModels_ProjectId_DocumentCreationGuid",
                table: "RevitModels",
                columns: new[] { "ProjectId", "DocumentCreationGuid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SnapshotElements_ModelSnapshotId_UniqueId",
                table: "SnapshotElements",
                columns: new[] { "ModelSnapshotId", "UniqueId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ModelReferences");

            migrationBuilder.DropTable(
                name: "SnapshotParameters");

            migrationBuilder.DropTable(
                name: "SnapshotElements");

            migrationBuilder.DropTable(
                name: "ModelSnapshots");

            migrationBuilder.DropTable(
                name: "RevitModels");
        }
    }
}
