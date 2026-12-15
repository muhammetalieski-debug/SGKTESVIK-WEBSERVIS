using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Doruk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ViziteHataKodlari : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ViziteHataKodlariSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ViziteHataKodlariSql.Down);
        }
    }
}
