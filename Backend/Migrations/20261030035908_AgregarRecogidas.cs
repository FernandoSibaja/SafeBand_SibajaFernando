using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SafeBand.api.Migrations
{
    /// <inheritdoc />
    public partial class AgregarRecogidas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PersonasAutorizadas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nombre = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Parentesco = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Telefono = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    TutorId = table.Column<int>(type: "int", nullable: true),
                    PinHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FallosPin = table.Column<int>(type: "int", nullable: false),
                    BloqueadaHasta = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VigenteHasta = table.Column<DateOnly>(type: "date", nullable: true),
                    Activa = table.Column<bool>(type: "bit", nullable: false),
                    FechaAlta = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonasAutorizadas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PersonasAutorizadas_Tutores_TutorId",
                        column: x => x.TutorId,
                        principalTable: "Tutores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AutorizacionesRecogida",
                columns: table => new
                {
                    PersonaId = table.Column<int>(type: "int", nullable: false),
                    AlumnoId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutorizacionesRecogida", x => new { x.PersonaId, x.AlumnoId });
                    table.ForeignKey(
                        name: "FK_AutorizacionesRecogida_Alumnos_AlumnoId",
                        column: x => x.AlumnoId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AutorizacionesRecogida_PersonasAutorizadas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "PersonasAutorizadas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Recogidas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AlumnoId = table.Column<int>(type: "int", nullable: false),
                    PersonaId = table.Column<int>(type: "int", nullable: true),
                    Hora = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Resultado = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RegistradaPorId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recogidas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recogidas_Alumnos_AlumnoId",
                        column: x => x.AlumnoId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Recogidas_AspNetUsers_RegistradaPorId",
                        column: x => x.RegistradaPorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Recogidas_PersonasAutorizadas_PersonaId",
                        column: x => x.PersonaId,
                        principalTable: "PersonasAutorizadas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AutorizacionesRecogida_AlumnoId",
                table: "AutorizacionesRecogida",
                column: "AlumnoId");

            migrationBuilder.CreateIndex(
                name: "IX_PersonasAutorizadas_TutorId",
                table: "PersonasAutorizadas",
                column: "TutorId");

            migrationBuilder.CreateIndex(
                name: "IX_Recogidas_AlumnoId_Hora",
                table: "Recogidas",
                columns: new[] { "AlumnoId", "Hora" });

            migrationBuilder.CreateIndex(
                name: "IX_Recogidas_PersonaId",
                table: "Recogidas",
                column: "PersonaId");

            migrationBuilder.CreateIndex(
                name: "IX_Recogidas_RegistradaPorId",
                table: "Recogidas",
                column: "RegistradaPorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AutorizacionesRecogida");

            migrationBuilder.DropTable(
                name: "Recogidas");

            migrationBuilder.DropTable(
                name: "PersonasAutorizadas");
        }
    }
}
