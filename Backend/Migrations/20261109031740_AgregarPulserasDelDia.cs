using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SafeBand.api.Migrations
{
    /// <inheritdoc />
    public partial class AgregarPulserasDelDia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AsignadaDesde",
                table: "Pulseras",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DelDia",
                table: "Pulseras",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AsignacionesPulsera",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PulseraId = table.Column<int>(type: "int", nullable: false),
                    AlumnoId = table.Column<int>(type: "int", nullable: false),
                    Inicio = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AsignadaPorId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    Fin = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Motivo = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LiberadaPorId = table.Column<string>(type: "nvarchar(450)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AsignacionesPulsera", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AsignacionesPulsera_Alumnos_AlumnoId",
                        column: x => x.AlumnoId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AsignacionesPulsera_AspNetUsers_AsignadaPorId",
                        column: x => x.AsignadaPorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AsignacionesPulsera_AspNetUsers_LiberadaPorId",
                        column: x => x.LiberadaPorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AsignacionesPulsera_Pulseras_PulseraId",
                        column: x => x.PulseraId,
                        principalTable: "Pulseras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AsignacionesPulsera_AlumnoId",
                table: "AsignacionesPulsera",
                column: "AlumnoId");

            migrationBuilder.CreateIndex(
                name: "IX_AsignacionesPulsera_AsignadaPorId",
                table: "AsignacionesPulsera",
                column: "AsignadaPorId");

            migrationBuilder.CreateIndex(
                name: "IX_AsignacionesPulsera_LiberadaPorId",
                table: "AsignacionesPulsera",
                column: "LiberadaPorId");

            migrationBuilder.CreateIndex(
                name: "IX_AsignacionesPulsera_PulseraId_Fin",
                table: "AsignacionesPulsera",
                columns: new[] { "PulseraId", "Fin" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AsignacionesPulsera");

            migrationBuilder.DropColumn(
                name: "AsignadaDesde",
                table: "Pulseras");

            migrationBuilder.DropColumn(
                name: "DelDia",
                table: "Pulseras");
        }
    }
}
