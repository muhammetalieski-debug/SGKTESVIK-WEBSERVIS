using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Doruk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ViziteRaporlari : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "vizite_queries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_by = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    total = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vizite_queries", x => x.id);
                    table.ForeignKey(
                        name: "fk_vizite_queries_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vizite_reports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    medula_report_id = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    report_tracking_no = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    report_seq_no = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    national_id_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    national_id_last_digits = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: true),
                    full_name_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    case_type = table.Column<int>(type: "integer", nullable: true),
                    case_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    report_status = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    clinic_date = table.Column<DateOnly>(type: "date", nullable: true),
                    outpatient_start = table.Column<DateOnly>(type: "date", nullable: true),
                    outpatient_end = table.Column<DateOnly>(type: "date", nullable: true),
                    inpatient_start = table.Column<DateOnly>(type: "date", nullable: true),
                    inpatient_end = table.Column<DateOnly>(type: "date", nullable: true),
                    return_check_date = table.Column<DateOnly>(type: "date", nullable: true),
                    first_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vizite_reports", x => x.id);
                    table.ForeignKey(
                        name: "fk_vizite_reports_workplaces_tenant_id_workplace_id",
                        columns: x => new { x.tenant_id, x.workplace_id },
                        principalTable: "workplaces",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vizite_query_results",
                columns: table => new
                {
                    query_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    done = table.Column<bool>(type: "boolean", nullable: false),
                    result = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    sgk_error_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    report_count = table.Column<int>(type: "integer", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vizite_query_results", x => new { x.query_id, x.workplace_id });
                    table.ForeignKey(
                        name: "fk_vizite_query_results_vizite_sorgulari_query_id",
                        column: x => x.query_id,
                        principalTable: "vizite_queries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_vizite_query_results_workplaces_tenant_id_workplace_id",
                        columns: x => new { x.tenant_id, x.workplace_id },
                        principalTable: "workplaces",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vizite_queries_status",
                table: "vizite_queries",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ix_vizite_queries_tenant_id_created_at",
                table: "vizite_queries",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_vizite_query_results_tenant_id_workplace_id",
                table: "vizite_query_results",
                columns: new[] { "tenant_id", "workplace_id" });

            migrationBuilder.CreateIndex(
                name: "ix_vizite_reports_tenant_id_return_check_date",
                table: "vizite_reports",
                columns: new[] { "tenant_id", "return_check_date" });

            migrationBuilder.CreateIndex(
                name: "ix_vizite_reports_tenant_id_workplace_id_medula_report_id",
                table: "vizite_reports",
                columns: new[] { "tenant_id", "workplace_id", "medula_report_id" },
                unique: true);
            migrationBuilder.Sql(ViziteRlsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ViziteRlsSql.Down);

            migrationBuilder.DropTable(
                name: "vizite_query_results");

            migrationBuilder.DropTable(
                name: "vizite_reports");

            migrationBuilder.DropTable(
                name: "vizite_queries");
        }
    }
}
