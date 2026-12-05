using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ObeAunQa.Modules.Accreditation.infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KnowledgeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "knowledge_jobs",
                schema: "accreditation",
                columns: table => new
                {
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    pipeline_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    warning = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    lease = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    force_ocr = table.Column<bool>(type: "boolean", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    chunk_count = table.Column<int>(type: "integer", nullable: false),
                    dimensions = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("knowledge_jobs_pkey", x => x.document_id);
                    table.CheckConstraint("knowledge_jobs_counts_ck", "chunk_count >= 0 AND dimensions >= 0 AND attempts >= 0");
                    table.CheckConstraint("knowledge_jobs_kind_ck", "source_kind IN ('document', 'evidence', 'sar')");
                    table.CheckConstraint("knowledge_jobs_status_ck", "status IN ('uploaded', 'queued', 'processing', 'ready', 'failed', 'disabled')");
                    table.ForeignKey(
                        name: "knowledge_jobs_document_id_fkey",
                        column: x => x.document_id,
                        principalSchema: "accreditation",
                        principalTable: "source_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_chunks",
                schema: "accreditation",
                columns: table => new
                {
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(2400)", maxLength: 2400, nullable: false),
                    locator = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    start_offset = table.Column<int>(type: "integer", nullable: false),
                    embedding = table.Column<float[]>(type: "real[]", nullable: false),
                    section = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    requirement_codes = table.Column<string[]>(type: "text[]", nullable: false),
                    school_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("knowledge_chunks_pkey", x => new { x.document_id, x.ordinal });
                    table.CheckConstraint("knowledge_chunks_ordinal_ck", "ordinal > 0 AND start_offset >= 0");
                    table.ForeignKey(
                        name: "knowledge_chunks_document_id_fkey",
                        column: x => x.document_id,
                        principalSchema: "accreditation",
                        principalTable: "knowledge_jobs",
                        principalColumn: "document_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_chunks_school_id",
                schema: "accreditation",
                table: "knowledge_chunks",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "knowledge_chunks_locator_ix",
                schema: "accreditation",
                table: "knowledge_chunks",
                columns: new[] { "document_id", "locator" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_jobs_school_id",
                schema: "accreditation",
                table: "knowledge_jobs",
                column: "school_id");

            migrationBuilder.CreateIndex(
                name: "knowledge_jobs_queue_ix",
                schema: "accreditation",
                table: "knowledge_jobs",
                columns: new[] { "status", "updated_at" });

            // Ingestion moves from SV5 to SV4 (docs/meeting-notes/2026-11-28-contract-knowledge-base-sv4-sv5.md): what the SV5
            // pipeline already indexed is copied, so nothing is embedded twice. A SAR is re-queued instead, to be chunked by its
            // confirmed sections. On a fresh database the SV5 tables do not exist yet (accreditation migrates first): no copy.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('knowledge.ingestion_jobs') IS NULL OR to_regclass('knowledge.chunks') IS NULL THEN
                        RETURN;
                    END IF;
                    INSERT INTO accreditation.knowledge_jobs (document_id, source_kind, status, model, pipeline_version, error, warning,
                        force_ocr, attempts, chunk_count, dimensions, updated_at, school_id)
                    SELECT j."DocumentId",
                        CASE WHEN EXISTS (SELECT 1 FROM accreditation.evidences e WHERE e.document_id = j."DocumentId" AND e.kind = 'document') THEN 'evidence'
                             WHEN EXISTS (SELECT 1 FROM accreditation.sar_documents s WHERE s.document_id = j."DocumentId") THEN 'sar'
                             ELSE 'document' END,
                        CASE WHEN j."Status" = 'processing' THEN 'queued' ELSE j."Status" END,
                        j."Model", j."PipelineVersion", j."Error", j."Warning", j."ForceOcr", 0, j."ChunkCount", j."Dimensions", j."UpdatedAt", d.school_id
                    FROM knowledge.ingestion_jobs j
                    JOIN accreditation.source_documents d ON d."Id" = j."DocumentId"
                    ON CONFLICT (document_id) DO NOTHING;
                    UPDATE accreditation.knowledge_jobs SET status = 'queued', chunk_count = 0, attempts = 0
                    WHERE source_kind = 'sar' AND status <> 'disabled';
                    INSERT INTO accreditation.knowledge_chunks (document_id, ordinal, text, locator, start_offset, embedding, section, requirement_codes, school_id)
                    SELECT c."DocumentId", c."Ordinal", c."Text", c."Locator", c."StartOffset", c."Embedding", NULL, '{}', k.school_id
                    FROM knowledge.chunks c
                    JOIN accreditation.knowledge_jobs k ON k.document_id = c."DocumentId" AND k.source_kind <> 'sar'
                    ON CONFLICT (document_id, ordinal) DO NOTHING;
                END $$;
                """);

            // What existed before ingestion moved to SV4 is queued once, as if it had just been uploaded or cut: active evidence
            // documents (not photos) and the newest cut SAR of each round. The worker waits for an embedding key if there is none.
            migrationBuilder.Sql("""
                INSERT INTO accreditation.knowledge_jobs (document_id, source_kind, status, force_ocr, attempts, chunk_count, dimensions, updated_at, school_id)
                SELECT DISTINCT e.document_id, 'evidence', 'queued', false, 0, 0, 0, now(), d.school_id
                FROM accreditation.evidences e
                JOIN accreditation.source_documents d ON d."Id" = e.document_id
                WHERE e.kind = 'document' AND e.status = 'active' AND d."DisabledAt" IS NULL AND d."ContentType" NOT LIKE 'image/%'
                ON CONFLICT (document_id) DO NOTHING;
                INSERT INTO accreditation.knowledge_jobs (document_id, source_kind, status, force_ocr, attempts, chunk_count, dimensions, updated_at, school_id)
                SELECT latest.document_id, 'sar', 'queued', false, 0, 0, 0, now(), latest.school_id
                FROM (SELECT DISTINCT ON (s.accreditation_id) s.document_id, d.school_id
                      FROM accreditation.sar_documents s
                      JOIN accreditation.source_documents d ON d."Id" = s.document_id
                      WHERE s.status IN ('sectioned', 'extracting') AND d."DisabledAt" IS NULL
                      ORDER BY s.accreditation_id, s.created_at DESC, s.id DESC) latest
                ON CONFLICT (document_id) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "knowledge_chunks",
                schema: "accreditation");

            migrationBuilder.DropTable(
                name: "knowledge_jobs",
                schema: "accreditation");
        }
    }
}
