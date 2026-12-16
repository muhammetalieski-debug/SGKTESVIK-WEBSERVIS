using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Doruk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TesvikMotoru : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employees",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    national_id_index = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    national_id_enc = table.Column<byte[]>(type: "bytea", nullable: false),
                    national_id_last_digits = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    full_name_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    birth_date = table.Column<DateOnly>(type: "date", nullable: true),
                    gender = table.Column<string>(type: "character(1)", fixedLength: true, maxLength: 1, nullable: true),
                    hire_date = table.Column<DateOnly>(type: "date", nullable: true),
                    termination_date = table.Column<DateOnly>(type: "date", nullable: true),
                    disabled = table.Column<bool>(type: "boolean", nullable: true),
                    unemployed_prior_6_months = table.Column<bool>(type: "boolean", nullable: true),
                    iskur_registered = table.Column<bool>(type: "boolean", nullable: true),
                    vocational_certificate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    social_aid_household = table.Column<bool>(type: "boolean", nullable: true),
                    law_2828_scope = table.Column<bool>(type: "boolean", nullable: true),
                    rnd_personnel = table.Column<bool>(type: "boolean", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employees", x => x.id);
                    table.ForeignKey(
                        name: "fk_employees_workplaces_tenant_id_workplace_id",
                        columns: x => new { x.tenant_id, x.workplace_id },
                        principalTable: "workplaces",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "incentive_analyses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    started_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    workplace_count = table.Column<int>(type: "integer", nullable: false),
                    employee_count = table.Column<int>(type: "integer", nullable: false),
                    incentivized_count = table.Column<int>(type: "integer", nullable: false),
                    eligible_count = table.Column<int>(type: "integer", nullable: false),
                    pending_count = table.Column<int>(type: "integer", nullable: false),
                    current_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    proposed_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    missed_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    pending_potential = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    workplace_support_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    duration_ms = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incentive_analyses", x => x.id);
                    table.ForeignKey(
                        name: "fk_incentive_analyses_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incentive_definitions",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    legal_basis = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    source_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    method = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    applies_from = table.Column<DateOnly>(type: "date", nullable: false),
                    applies_to = table.Column<DateOnly>(type: "date", nullable: true),
                    hire_from = table.Column<DateOnly>(type: "date", nullable: true),
                    hire_to = table.Column<DateOnly>(type: "date", nullable: true),
                    requires_additional_employment = table.Column<bool>(type: "boolean", nullable: false),
                    workplace_level = table.Column<bool>(type: "boolean", nullable: false),
                    verification = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    combinable_with = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incentive_definitions", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "legislation_parameters",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                    value = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    verification = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_legislation_parameters", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "workplace_incentive_profiles",
                columns: table => new
                {
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    manufacturing = table.Column<bool>(type: "boolean", nullable: true),
                    public_sector = table.Column<bool>(type: "boolean", nullable: true),
                    public_procurement = table.Column<bool>(type: "boolean", nullable: true),
                    debt_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    unregistered_finding = table.Column<bool>(type: "boolean", nullable: true),
                    short_term_rate = table.Column<decimal>(type: "numeric(8,6)", precision: 8, scale: 6, nullable: true),
                    first_registration_date = table.Column<DateOnly>(type: "date", nullable: true),
                    collective_agreement = table.Column<bool>(type: "boolean", nullable: true),
                    coal_mining = table.Column<bool>(type: "boolean", nullable: true),
                    hazard_class = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    severe_accident_last_3y = table.Column<bool>(type: "boolean", nullable: true),
                    isg_katip_contract = table.Column<bool>(type: "boolean", nullable: true),
                    ek4_start = table.Column<DateOnly>(type: "date", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workplace_incentive_profiles", x => x.workplace_id);
                    table.ForeignKey(
                        name: "fk_workplace_incentive_profiles_workplaces_tenant_id_workplace",
                        columns: x => new { x.tenant_id, x.workplace_id },
                        principalTable: "workplaces",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<int>(type: "integer", nullable: false),
                    document_type = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    law_code = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    premium_days = table.Column<int>(type: "integer", nullable: false),
                    earnings = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    missing_day_reason = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_records", x => x.id);
                    table.ForeignKey(
                        name: "fk_service_records_personeller_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_service_records_workplaces_tenant_id_workplace_id",
                        columns: x => new { x.tenant_id, x.workplace_id },
                        principalTable: "workplaces",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "incentive_analysis_rows",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    analysis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    premium_days = table.Column<int>(type: "integer", nullable: false),
                    earnings = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    current_law = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    current_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    proposed_law = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    proposed_amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    additional_gain = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    remaining_months = table.Column<int>(type: "integer", nullable: true),
                    options = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incentive_analysis_rows", x => x.id);
                    table.ForeignKey(
                        name: "fk_incentive_analysis_rows_employees_employee_id",
                        column: x => x.employee_id,
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_incentive_analysis_rows_incentive_analyses_analysis_id",
                        column: x => x.analysis_id,
                        principalTable: "incentive_analyses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "incentive_analysis_workplaces",
                columns: table => new
                {
                    analysis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    workplace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_count = table.Column<int>(type: "integer", nullable: false),
                    six_month_average = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    additional_quota = table.Column<int>(type: "integer", nullable: false),
                    current_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    proposed_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    missed_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    support_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    supports = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incentive_analysis_workplaces", x => new { x.analysis_id, x.workplace_id });
                    table.ForeignKey(
                        name: "fk_incentive_analysis_workplaces_incentive_analyses_analysis_id",
                        column: x => x.analysis_id,
                        principalTable: "incentive_analyses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_incentive_analysis_workplaces_workplaces_tenant_id_workplac",
                        columns: x => new { x.tenant_id, x.workplace_id },
                        principalTable: "workplaces",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_employees_tenant_id_workplace_id_national_id_index",
                table: "employees",
                columns: new[] { "tenant_id", "workplace_id", "national_id_index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_incentive_analyses_tenant_id_created_at",
                table: "incentive_analyses",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_incentive_analysis_rows_analysis_id",
                table: "incentive_analysis_rows",
                column: "analysis_id");

            migrationBuilder.CreateIndex(
                name: "ix_incentive_analysis_rows_employee_id",
                table: "incentive_analysis_rows",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_incentive_analysis_rows_tenant_id_analysis_id_workplace_id",
                table: "incentive_analysis_rows",
                columns: new[] { "tenant_id", "analysis_id", "workplace_id" });

            migrationBuilder.CreateIndex(
                name: "ix_incentive_analysis_workplaces_tenant_id_workplace_id",
                table: "incentive_analysis_workplaces",
                columns: new[] { "tenant_id", "workplace_id" });

            migrationBuilder.CreateIndex(
                name: "ix_legislation_parameters_key_valid_from",
                table: "legislation_parameters",
                columns: new[] { "key", "valid_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_records_employee_id",
                table: "service_records",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_records_tenant_id_employee_id_period_document_type_",
                table: "service_records",
                columns: new[] { "tenant_id", "employee_id", "period", "document_type", "law_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_records_tenant_id_workplace_id_period",
                table: "service_records",
                columns: new[] { "tenant_id", "workplace_id", "period" });

            migrationBuilder.CreateIndex(
                name: "ix_workplace_incentive_profiles_tenant_id_workplace_id",
                table: "workplace_incentive_profiles",
                columns: new[] { "tenant_id", "workplace_id" });
            migrationBuilder.Sql(TesvikRlsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(TesvikRlsSql.Down);

            migrationBuilder.DropTable(
                name: "incentive_analysis_rows");

            migrationBuilder.DropTable(
                name: "incentive_analysis_workplaces");

            migrationBuilder.DropTable(
                name: "incentive_definitions");

            migrationBuilder.DropTable(
                name: "legislation_parameters");

            migrationBuilder.DropTable(
                name: "service_records");

            migrationBuilder.DropTable(
                name: "workplace_incentive_profiles");

            migrationBuilder.DropTable(
                name: "incentive_analyses");

            migrationBuilder.DropTable(
                name: "employees");
        }
    }
}
