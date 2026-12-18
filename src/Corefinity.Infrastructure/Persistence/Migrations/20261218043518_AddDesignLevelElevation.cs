using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Corefinity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDesignLevelElevation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "LevelElevationMm",
                table: "BuildPlans",
                type: "REAL",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LevelElevationMm",
                table: "BuildPlans");
        }
    }
}
