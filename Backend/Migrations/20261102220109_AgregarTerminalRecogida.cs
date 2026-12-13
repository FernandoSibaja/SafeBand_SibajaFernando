using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SafeBand.api.Migrations
{
    /// <inheritdoc />
    public partial class AgregarTerminalRecogida : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "RegistradaPorId",
                table: "Recogidas",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AddColumn<string>(
                name: "Terminal",
                table: "Recogidas",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UidNfc",
                table: "PersonasAutorizadas",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PersonasAutorizadas_UidNfc",
                table: "PersonasAutorizadas",
                column: "UidNfc",
                unique: true,
                filter: "[UidNfc] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PersonasAutorizadas_UidNfc",
                table: "PersonasAutorizadas");

            migrationBuilder.DropColumn(
                name: "Terminal",
                table: "Recogidas");

            migrationBuilder.DropColumn(
                name: "UidNfc",
                table: "PersonasAutorizadas");

            migrationBuilder.AlterColumn<string>(
                name: "RegistradaPorId",
                table: "Recogidas",
                type: "nvarchar(450)",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);
        }
    }
}
