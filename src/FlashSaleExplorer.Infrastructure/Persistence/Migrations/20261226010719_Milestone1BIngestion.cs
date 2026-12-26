using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FlashSaleExplorer.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Milestone1BIngestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExtractionResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IngestionRecordId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ClassificationCategory = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    RetailerRawText = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    MatchedRetailerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Title = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: true),
                    SourceLanguage = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    StartDateTimeUtc = table.Column<string>(type: "TEXT", nullable: true),
                    EndDateTimeUtc = table.Column<string>(type: "TEXT", nullable: true),
                    TimeZone = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    DiscountDescription = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Currency = table.Column<string>(type: "TEXT", maxLength: 3, nullable: true),
                    Category = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    SaleChannel = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    GeographicScopeJson = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: false),
                    SourceUrl = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    Confidence = table.Column<double>(type: "REAL", nullable: false),
                    EvidenceJson = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    ExtractedFieldsJson = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    ValidationWarningsJson = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    DuplicateMatchesJson = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    ReviewStatus = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    FlashSaleId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<string>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExtractionResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExtractionResults_FlashSales_FlashSaleId",
                        column: x => x.FlashSaleId,
                        principalTable: "FlashSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExtractionResults_IngestionRecords_IngestionRecordId",
                        column: x => x.IngestionRecordId,
                        principalTable: "IngestionRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProcessingJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IngestionRecordId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    StartedAtUtc = table.Column<string>(type: "TEXT", nullable: false),
                    CompletedAtUtc = table.Column<string>(type: "TEXT", nullable: true),
                    ErrorSummary = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    CorrelationId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessingJobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProcessingJobs_IngestionRecords_IngestionRecordId",
                        column: x => x.IngestionRecordId,
                        principalTable: "IngestionRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExtractionResults_ClassificationCategory",
                table: "ExtractionResults",
                column: "ClassificationCategory");

            migrationBuilder.CreateIndex(
                name: "IX_ExtractionResults_FlashSaleId",
                table: "ExtractionResults",
                column: "FlashSaleId");

            migrationBuilder.CreateIndex(
                name: "IX_ExtractionResults_IngestionRecordId",
                table: "ExtractionResults",
                column: "IngestionRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_ExtractionResults_ReviewStatus",
                table: "ExtractionResults",
                column: "ReviewStatus");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessingJobs_IngestionRecordId",
                table: "ProcessingJobs",
                column: "IngestionRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessingJobs_Status",
                table: "ProcessingJobs",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExtractionResults");

            migrationBuilder.DropTable(
                name: "ProcessingJobs");
        }
    }
}
