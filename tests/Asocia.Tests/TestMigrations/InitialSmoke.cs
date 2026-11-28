using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Asocia.Tests.TestMigrations;

// Migracion de prueba escrita a mano para el contexto de prueba.
// El atributo [DbContext] es obligatorio: sin el, EF no la descubre.
[DbContext(typeof(TestDbContext))]
[Migration("20260101000000_InitialSmoke")]
public sealed class InitialSmoke : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SmokeItems",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_SmokeItems", x => x.Id));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "SmokeItems");
    }
}
