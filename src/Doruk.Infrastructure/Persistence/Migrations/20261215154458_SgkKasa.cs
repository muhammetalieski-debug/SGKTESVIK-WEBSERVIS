using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Doruk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SgkKasa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_log",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    target_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    target_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    details = table.Column<string>(type: "jsonb", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "data_keys",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    vault_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wrapped_key = table.Column<byte[]>(type: "bytea", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_data_keys", x => x.id);
                    table.ForeignKey(
                        name: "fk_data_keys_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workplace_sgk_credentials",
                columns: table => new
                {
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    username_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    username_last_digits = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: true),
                    extra_user_code_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    system_password_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    workplace_password_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    vizite_password_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_test_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_test_result = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workplace_sgk_credentials", x => x.workplace_id);
                    table.ForeignKey(
                        name: "fk_workplace_sgk_credentials_workplaces_tenant_id_workplace_id",
                        columns: x => new { x.tenant_id, x.workplace_id },
                        principalTable: "workplaces",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_tenant_id_occurred_at",
                table: "audit_log",
                columns: new[] { "tenant_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_data_keys_tenant_id_version",
                table: "data_keys",
                columns: new[] { "tenant_id", "version" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_workplace_sgk_credentials_tenant_id_workplace_id",
                table: "workplace_sgk_credentials",
                columns: new[] { "tenant_id", "workplace_id" },
                unique: true);

            migrationBuilder.Sql(KasaRlsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(KasaRlsSql.Down);

            migrationBuilder.DropTable(
                name: "audit_log");

            migrationBuilder.DropTable(
                name: "data_keys");

            migrationBuilder.DropTable(
                name: "workplace_sgk_credentials");
        }
    }
}
