using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuickBite.Identity.Migrations
{
    /// <inheritdoc />
    public partial class AddUserWalletAndLedgerTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppUserWallets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreditBalance = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    PointBalance = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    FreezeReason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    FrozenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FrozenByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExtraProperties = table.Column<string>(type: "text", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppUserWallets", x => x.Id);
                    table.CheckConstraint("CK_AppUserWallets_Balances_NonNegative", "\"CreditBalance\" >= 0 AND \"PointBalance\" >= 0");
                    table.ForeignKey(
                        name: "FK_AppUserWallets_AbpUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AbpUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AppWalletTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WalletId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CorrelationBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntrySequence = table.Column<short>(type: "smallint", nullable: false),
                    AssetType = table.Column<short>(type: "smallint", nullable: false),
                    TransactionType = table.Column<short>(type: "smallint", nullable: false),
                    Direction = table.Column<short>(type: "smallint", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    BalanceBefore = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    RefundedAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    OriginalTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceSpendAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    ConversionRateSnapshot = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ActorScopeKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ClientId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReferenceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReferenceId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppWalletTransactions", x => x.Id);
                    table.CheckConstraint("CK_AppWalletTransactions_Amount_Positive", "\"Amount\" > 0");
                    table.CheckConstraint("CK_AppWalletTransactions_BalanceEquation", "(\"Direction\" = 1 AND \"BalanceAfter\" = \"BalanceBefore\" + \"Amount\") OR (\"Direction\" = 2 AND \"BalanceAfter\" = \"BalanceBefore\" - \"Amount\")");
                    table.CheckConstraint("CK_AppWalletTransactions_PointWholeNumber", "\"AssetType\" <> 2 OR ROUND(\"Amount\", 0) = \"Amount\"");
                    table.CheckConstraint("CK_AppWalletTransactions_RefundedAmount_Bounds", "\"RefundedAmount\" >= 0 AND \"RefundedAmount\" <= \"Amount\"");
                    table.CheckConstraint("CK_AppWalletTransactions_RefundLink", "\"TransactionType\" <> 3 OR \"OriginalTransactionId\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_AppWalletTransactions_AppUserWallets_WalletId",
                        column: x => x.WalletId,
                        principalTable: "AppUserWallets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppWalletTransactions_AppWalletTransactions_OriginalTransac~",
                        column: x => x.OriginalTransactionId,
                        principalTable: "AppWalletTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_AppUserWallets_UserId",
                table: "AppUserWallets",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppWalletTransactions_OriginalTxId",
                table: "AppWalletTransactions",
                column: "OriginalTransactionId",
                filter: "\"OriginalTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AppWalletTransactions_Reference",
                table: "AppWalletTransactions",
                columns: new[] { "ReferenceType", "ReferenceId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppWalletTransactions_UserId_CreationTime",
                table: "AppWalletTransactions",
                columns: new[] { "UserId", "CreationTime" });

            migrationBuilder.CreateIndex(
                name: "IX_AppWalletTransactions_WalletId",
                table: "AppWalletTransactions",
                column: "WalletId");

            migrationBuilder.CreateIndex(
                name: "UX_AppWalletTransactions_Idempotency",
                table: "AppWalletTransactions",
                columns: new[] { "ActorScopeKey", "IdempotencyKey", "EntrySequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppWalletTransactions");

            migrationBuilder.DropTable(
                name: "AppUserWallets");
        }
    }
}
