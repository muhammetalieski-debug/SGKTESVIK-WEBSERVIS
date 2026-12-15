using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Doruk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DenetimVeLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "target_type",
                table: "audit_log",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "target_id",
                table: "audit_log",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "correlation_id",
                table: "audit_log",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ip_address",
                table: "audit_log",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "result",
                table: "audit_log",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Basarili");

            migrationBuilder.AddColumn<long>(
                name: "seq",
                table: "audit_log",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "workplace_id",
                table: "audit_log",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sgk_call_logs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: true),
                    service = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    operation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    http_status = table.Column<int>(type: "integer", nullable: true),
                    sgk_error_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    success = table.Column<bool>(type: "boolean", nullable: false),
                    request_masked = table.Column<string>(type: "character varying(16000)", maxLength: 16000, nullable: true),
                    response_masked = table.Column<string>(type: "character varying(16000)", maxLength: 16000, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sgk_call_logs", x => x.id);
                    table.ForeignKey(
                        name: "fk_sgk_call_logs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Sıra ve özetler mevcut kayıtlar için burada doldurulur; tekil indeks ondan sonra.
            migrationBuilder.Sql(DenetimZinciriSql.Up);

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_tenant_id_seq",
                table: "audit_log",
                columns: new[] { "tenant_id", "seq" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_sgk_call_logs_started_at",
                table: "sgk_call_logs",
                column: "started_at");

            migrationBuilder.CreateIndex(
                name: "ix_sgk_call_logs_tenant_id_started_at",
                table: "sgk_call_logs",
                columns: new[] { "tenant_id", "started_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DenetimZinciriSql.Down);

            migrationBuilder.DropTable(
                name: "sgk_call_logs");

            migrationBuilder.DropIndex(
                name: "ix_audit_log_tenant_id_seq",
                table: "audit_log");

            migrationBuilder.DropColumn(
                name: "correlation_id",
                table: "audit_log");

            migrationBuilder.DropColumn(
                name: "ip_address",
                table: "audit_log");

            migrationBuilder.DropColumn(
                name: "result",
                table: "audit_log");

            migrationBuilder.DropColumn(
                name: "seq",
                table: "audit_log");

            migrationBuilder.DropColumn(
                name: "workplace_id",
                table: "audit_log");

            migrationBuilder.AlterColumn<string>(
                name: "target_type",
                table: "audit_log",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<string>(
                name: "target_id",
                table: "audit_log",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);
        }
    }
}
