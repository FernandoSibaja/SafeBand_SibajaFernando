using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SafeBand.api.Migrations
{
    /// <inheritdoc />
    public partial class AgregarHorarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "Abre",
                table: "DatosEscuela",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "Cierra",
                table: "DatosEscuela",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "Entrada",
                table: "DatosEscuela",
                type: "time",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "Salida",
                table: "DatosEscuela",
                type: "time",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HorariosAlumno",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AlumnoId = table.Column<int>(type: "int", nullable: false),
                    Dia = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Entrada = table.Column<TimeOnly>(type: "time", nullable: true),
                    Salida = table.Column<TimeOnly>(type: "time", nullable: true),
                    CambiadoPorId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    CambiadoEn = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HorariosAlumno", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HorariosAlumno_Alumnos_AlumnoId",
                        column: x => x.AlumnoId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_HorariosAlumno_AspNetUsers_CambiadoPorId",
                        column: x => x.CambiadoPorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_HorariosAlumno_AlumnoId_Dia",
                table: "HorariosAlumno",
                columns: new[] { "AlumnoId", "Dia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HorariosAlumno_CambiadoPorId",
                table: "HorariosAlumno",
                column: "CambiadoPorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HorariosAlumno");

            migrationBuilder.DropColumn(
                name: "Abre",
                table: "DatosEscuela");

            migrationBuilder.DropColumn(
                name: "Cierra",
                table: "DatosEscuela");

            migrationBuilder.DropColumn(
                name: "Entrada",
                table: "DatosEscuela");

            migrationBuilder.DropColumn(
                name: "Salida",
                table: "DatosEscuela");
        }
    }
}
