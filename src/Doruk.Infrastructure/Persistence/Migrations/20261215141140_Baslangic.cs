using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Doruk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Baslangic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ad = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tip = table.Column<short>(type: "smallint", nullable: false),
                    aktif = table.Column<bool>(type: "boolean", nullable: false),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenants", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "companies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unvan = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    vergi_no = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_companies", x => x.id);
                    table.UniqueConstraint("ak_companies_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "fk_companies_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workplaces",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sicil_no = table.Column<string>(type: "character varying(26)", maxLength: 26, nullable: false),
                    muhtasar_anahtari = table.Column<string>(type: "character varying(17)", maxLength: 17, nullable: false),
                    unvan = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    alt_isveren_mi = table.Column<bool>(type: "boolean", nullable: false),
                    aktif = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workplaces", x => x.id);
                    table.ForeignKey(
                        name: "fk_workplaces_companies_tenant_id_company_id",
                        columns: x => new { x.tenant_id, x.company_id },
                        principalTable: "companies",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_workplaces_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_companies_tenant_id_vergi_no",
                table: "companies",
                columns: new[] { "tenant_id", "vergi_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_workplaces_tenant_id_company_id",
                table: "workplaces",
                columns: new[] { "tenant_id", "company_id" });

            migrationBuilder.CreateIndex(
                name: "ix_workplaces_tenant_id_muhtasar_anahtari",
                table: "workplaces",
                columns: new[] { "tenant_id", "muhtasar_anahtari" });

            migrationBuilder.CreateIndex(
                name: "ix_workplaces_tenant_id_sicil_no",
                table: "workplaces",
                columns: new[] { "tenant_id", "sicil_no" },
                unique: true);

            // --- Kiracı izolasyonu: uygulama rolü ve satır düzeyi güvenlik (RLS) ---
            migrationBuilder.Sql(RlsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsSql.Down);

            migrationBuilder.DropTable(
                name: "workplaces");

            migrationBuilder.DropTable(
                name: "companies");

            migrationBuilder.DropTable(
                name: "tenants");
        }
    }
}
