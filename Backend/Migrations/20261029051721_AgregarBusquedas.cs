using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SafeBand.api.Migrations
{
    /// <inheritdoc />
    public partial class AgregarBusquedas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Busquedas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AlumnoId = table.Column<int>(type: "int", nullable: false),
                    Origen = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    IniciadaPorId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    Inicio = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Fin = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TerminadaPorId = table.Column<string>(type: "nvarchar(450)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Busquedas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Busquedas_Alumnos_AlumnoId",
                        column: x => x.AlumnoId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Busquedas_AspNetUsers_IniciadaPorId",
                        column: x => x.IniciadaPorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Busquedas_AspNetUsers_TerminadaPorId",
                        column: x => x.TerminadaPorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Busquedas_AlumnoId",
                table: "Busquedas",
                column: "AlumnoId");

            migrationBuilder.CreateIndex(
                name: "IX_Busquedas_Fin_AlumnoId",
                table: "Busquedas",
                columns: new[] { "Fin", "AlumnoId" });

            migrationBuilder.CreateIndex(
                name: "IX_Busquedas_IniciadaPorId",
                table: "Busquedas",
                column: "IniciadaPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Busquedas_TerminadaPorId",
                table: "Busquedas",
                column: "TerminadaPorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Busquedas");
        }
    }
}
