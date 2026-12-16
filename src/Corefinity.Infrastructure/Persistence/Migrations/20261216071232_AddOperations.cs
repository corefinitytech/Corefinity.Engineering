using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corefinity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExecutionRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevitModelId = table.Column<Guid>(type: "TEXT", nullable: false),
                    OperationPackageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ResultPackageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Outcome = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Message = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: false),
                    HostVersion = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ContentHash = table.Column<string>(type: "TEXT", fixedLength: true, maxLength: 64, nullable: false),
                    ObservedNumberOfSaves = table.Column<int>(type: "INTEGER", nullable: true),
                    ExecutedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ReceivedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ReceivedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecutionRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExecutionRecords_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExecutionRecords_RevitModels_RevitModelId",
                        column: x => x.RevitModelId,
                        principalTable: "RevitModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModelOperations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RevitModelId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlannedFromSnapshotId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ModelReferenceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EngineeringEntityId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EntityTag = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ElementUniqueId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ElementId = table.Column<long>(type: "INTEGER", nullable: false),
                    ElementMark = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    AttributeKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ParameterName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    ExpectedPreviousValue = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    NewValue = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    BasisInterpretationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SupportingSources = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    Fingerprint = table.Column<string>(type: "TEXT", fixedLength: true, maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ValidatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ApprovedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ApprovedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ApprovedFingerprint = table.Column<string>(type: "TEXT", fixedLength: true, maxLength: 64, nullable: true),
                    ReviewComment = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    RejectedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    RejectedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    PackageId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SentAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ObservedBefore = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    ObservedAfter = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    ReconciledAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    CompletedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    Message = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelOperations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelOperations_EngineeringEntities_EngineeringEntityId",
                        column: x => x.EngineeringEntityId,
                        principalTable: "EngineeringEntities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelOperations_Interpretations_BasisInterpretationId",
                        column: x => x.BasisInterpretationId,
                        principalTable: "Interpretations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelOperations_ModelReferences_ModelReferenceId",
                        column: x => x.ModelReferenceId,
                        principalTable: "ModelReferences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelOperations_ModelSnapshots_PlannedFromSnapshotId",
                        column: x => x.PlannedFromSnapshotId,
                        principalTable: "ModelSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelOperations_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ModelOperations_RevitModels_RevitModelId",
                        column: x => x.RevitModelId,
                        principalTable: "RevitModels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ParameterMappings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<Guid>(type: "TEXT", nullable: false),
                    AttributeKey = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ParameterName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParameterMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParameterMappings_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExecutionItems",
                columns: table => new
                {
                    OperationId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ExecutionRecordId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Result = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    ValueBefore = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    ValueAfter = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Message = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecutionItems", x => new { x.ExecutionRecordId, x.OperationId });
                    table.ForeignKey(
                        name: "FK_ExecutionItems_ExecutionRecords_ExecutionRecordId",
                        column: x => x.ExecutionRecordId,
                        principalTable: "ExecutionRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ExecutionItems_ModelOperations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "ModelOperations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionItems_OperationId",
                table: "ExecutionItems",
                column: "OperationId");

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionRecords_ProjectId_ResultPackageId",
                table: "ExecutionRecords",
                columns: new[] { "ProjectId", "ResultPackageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExecutionRecords_RevitModelId",
                table: "ExecutionRecords",
                column: "RevitModelId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelOperations_BasisInterpretationId",
                table: "ModelOperations",
                column: "BasisInterpretationId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelOperations_EngineeringEntityId",
                table: "ModelOperations",
                column: "EngineeringEntityId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelOperations_ModelReferenceId",
                table: "ModelOperations",
                column: "ModelReferenceId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelOperations_PlannedFromSnapshotId",
                table: "ModelOperations",
                column: "PlannedFromSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelOperations_ProjectId_PackageId",
                table: "ModelOperations",
                columns: new[] { "ProjectId", "PackageId" });

            migrationBuilder.CreateIndex(
                name: "IX_ModelOperations_ProjectId_Status",
                table: "ModelOperations",
                columns: new[] { "ProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ModelOperations_RevitModelId",
                table: "ModelOperations",
                column: "RevitModelId");

            migrationBuilder.CreateIndex(
                name: "IX_ParameterMappings_ProjectId_AttributeKey",
                table: "ParameterMappings",
                columns: new[] { "ProjectId", "AttributeKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExecutionItems");

            migrationBuilder.DropTable(
                name: "ParameterMappings");

            migrationBuilder.DropTable(
                name: "ExecutionRecords");

            migrationBuilder.DropTable(
                name: "ModelOperations");
        }
    }
}
