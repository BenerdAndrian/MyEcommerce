using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Attributes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    DataType = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attributes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BankTransferNotifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Provider = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ProviderTransactionId = table.Column<long>(type: "bigint", nullable: false),
                    Gateway = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AccountNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    SubAccount = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    TransferType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Content = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ReferenceCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TransactionDate = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    MatchedOrderId = table.Column<int>(type: "int", nullable: true),
                    RawJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankTransferNotifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Brands",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BrandName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LogoUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    WebsiteUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Brands", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BusinessSettingChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OldValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NewValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessSettingChanges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BusinessSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Campaigns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Title = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SummaryContent = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Campaigns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ChatSchedules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    UtcOffsetMinutes = table.Column<int>(type: "int", nullable: false),
                    OpenMinute = table.Column<int>(type: "int", nullable: false),
                    CloseMinute = table.Column<int>(type: "int", nullable: false),
                    DaysMask = table.Column<int>(type: "int", nullable: false),
                    AutoReply = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatSchedules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CheckoutShippingData",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShippingMethod = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ShippingCarrier = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DeliveryDays = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CheckoutShippingData", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CodRefusalResets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ByUserId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodRefusalResets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CodRefusals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RecordedByUserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodRefusals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Countries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CountryName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CountryCode = table.Column<string>(type: "nvarchar(2)", maxLength: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Countries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DomainEventOutbox",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DomainEventOutbox", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ExchangeRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FromCurrency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    ToCurrency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    EffectiveAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeRates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FailedDeliveryActions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    ShipmentId = table.Column<int>(type: "int", nullable: true),
                    Action = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Detail = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FailedDeliveryActions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ImageDeletionJobs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PublicId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RetryCount = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    NextRetryAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImageDeletionJobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InvoiceIssuerProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StoreId = table.Column<int>(type: "int", nullable: true),
                    SellerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SellerTaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    SellerAddress = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ProviderCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    TemplateCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Series = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Timing = table.Column<int>(type: "int", nullable: false),
                    EntityType = table.Column<int>(type: "int", nullable: false),
                    SellsDirectlyToConsumers = table.Column<bool>(type: "bit", nullable: false),
                    AnnualRevenueAtLeastOneBillion = table.Column<bool>(type: "bit", nullable: false),
                    TaxMethod = table.Column<int>(type: "int", nullable: false),
                    RegimeConfirmedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RegimeConfirmedByUserId = table.Column<int>(type: "int", nullable: true),
                    RegimeRuleVersion = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true),
                    RevenueAlertYear = table.Column<int>(type: "int", nullable: true),
                    RevenueAlertLevel = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceIssuerProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LowStockAlertLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    ItemCount = table.Column<int>(type: "int", nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LowStockAlertLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ModifierGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MinSelect = table.Column<int>(type: "int", nullable: false),
                    MaxSelect = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModifierGroups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NotificationTitle = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    NotificationType = table.Column<int>(type: "int", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Data = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DedupKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OptionTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptionTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ParcelSystemConfigs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MaxParcelWeight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MaxParcelLength = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MaxParcelWidth = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MaxParcelHeight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    MaxParcelDimensionSum = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParcelSystemConfigs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Partners",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PartnerType = table.Column<int>(type: "int", nullable: false),
                    TaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ContactName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    PaymentTermsDays = table.Column<int>(type: "int", nullable: true),
                    BankAccount = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Partners", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PaymentManualResolutions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    AfterSaleId = table.Column<int>(type: "int", nullable: true),
                    Outcome = table.Column<int>(type: "int", nullable: false),
                    TransactionId = table.Column<int>(type: "int", nullable: true),
                    ProviderTransactionNo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StatusBefore = table.Column<int>(type: "int", nullable: false),
                    StatusAfter = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentManualResolutions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PaymentMethods",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PaymentCode = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PaymentMethodType = table.Column<int>(type: "int", nullable: false),
                    isActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentMethods", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PhoneOtps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Purpose = table.Column<int>(type: "int", nullable: false),
                    CodeHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Salt = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    ConsumedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    InvalidatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: true),
                    ProviderMessageId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhoneOtps", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Promotions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PromotionName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UsageLimit = table.Column<int>(type: "int", nullable: true),
                    UsedCount = table.Column<int>(type: "int", nullable: false),
                    Reserve = table.Column<int>(type: "int", nullable: false),
                    RuleLogicalOperator = table.Column<int>(type: "int", nullable: true),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    IsStackable = table.Column<bool>(type: "bit", nullable: false),
                    Channels = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsUserAppliedPromotion = table.Column<bool>(type: "bit", nullable: false),
                    IsUnlimitedValidationTime = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Promotions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Ranks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RankName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RequiredPoints = table.Column<int>(type: "int", nullable: false),
                    ExpirationDays = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ranks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReasonTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Purpose = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReasonTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReportTargets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TargetName = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportTargets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoleName = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShipmentProviders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShipmentProviderCode = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ShipmentProviderName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipmentProviders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShippingMethods",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ShipmentMethodType = table.Column<int>(type: "int", nullable: false),
                    MaxDeliveryDates = table.Column<int>(type: "int", nullable: true),
                    MaxDistance = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingMethods", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShippingSystemConfigs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OversizedMaxWeight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OversizedMaxLength = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OversizedMaxWidth = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OversizedMaxHeight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OversizedMaxDimensionSum = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingSystemConfigs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tags",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TagCode = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tags", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TaxCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    NotSubjectToVat = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CampaignImages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CampaignId = table.Column<int>(type: "int", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublicId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignImages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampaignImages_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Campaigns",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Provinces",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CountryId = table.Column<int>(type: "int", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Provinces", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Provinces_Countries_CountryId",
                        column: x => x.CountryId,
                        principalTable: "Countries",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "InvoiceIssuerDocuments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProfileId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    StoragePublicId = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    StorageResourceType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StorageDeliveryType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UploadedByUserId = table.Column<int>(type: "int", nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RemovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RemovedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceIssuerDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvoiceIssuerDocuments_InvoiceIssuerProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "InvoiceIssuerProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InvoiceIssuerProfileRevisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProfileId = table.Column<int>(type: "int", nullable: false),
                    ProposedJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Problems = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ProposedByUserId = table.Column<int>(type: "int", nullable: false),
                    ProposedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedByUserId = table.Column<int>(type: "int", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceIssuerProfileRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvoiceIssuerProfileRevisions_InvoiceIssuerProfiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "InvoiceIssuerProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModifierOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ModifierGroupId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModifierOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModifierOptions_ModifierGroups_ModifierGroupId",
                        column: x => x.ModifierGroupId,
                        principalTable: "ModifierGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OptionTemplateValues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OptionTemplateId = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptionTemplateValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OptionTemplateValues_OptionTemplates_OptionTemplateId",
                        column: x => x.OptionTemplateId,
                        principalTable: "OptionTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CampaignPromotions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CampaignId = table.Column<int>(type: "int", nullable: false),
                    PromotionId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampaignPromotions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampaignPromotions_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Campaigns",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CampaignPromotions_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PromotionCoupons",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    UsageLimit = table.Column<int>(type: "int", nullable: true),
                    UsedCount = table.Column<int>(type: "int", nullable: false),
                    ReservedCount = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionCoupons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionCoupons_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PromotionRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    PromotionRuleType = table.Column<int>(type: "int", nullable: false),
                    PromotionOperator = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionRules_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PromotionVouchers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    VoucherName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    VoucherCode = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ValidTimeDays = table.Column<TimeSpan>(type: "time", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    UsedCount = table.Column<int>(type: "int", nullable: false),
                    ReserveQuantity = table.Column<int>(type: "int", nullable: false),
                    UsageLimit = table.Column<int>(type: "int", nullable: false),
                    IsClaimable = table.Column<bool>(type: "bit", nullable: false),
                    ClaimLimit = table.Column<int>(type: "int", nullable: false),
                    ClaimedCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionVouchers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionVouchers_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ReportReasonTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReportTargetId = table.Column<int>(type: "int", nullable: false),
                    ReportTitle = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportReasonTemplates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReportReasonTemplates_ReportTargets_ReportTargetId",
                        column: x => x.ReportTargetId,
                        principalTable: "ReportTargets",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "User",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    PhoneVerifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FullName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    HashedPassword = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AvatarUrl = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AvatarPublicId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    RoleID = table.Column<int>(type: "int", nullable: false),
                    SecurityStamp = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    EmailConfirmedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PendingEmail = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    LockedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LockReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LockedByUserId = table.Column<int>(type: "int", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletionRequestedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletionScheduledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DeletionBlockedNotifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletionReminderSentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_User", x => x.Id);
                    table.ForeignKey(
                        name: "FK_User_Roles_RoleID",
                        column: x => x.RoleID,
                        principalTable: "Roles",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Category",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TaxCategoryId = table.Column<int>(type: "int", nullable: true),
                    CategoryName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CategoryDescription = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Category", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Category_TaxCategories_TaxCategoryId",
                        column: x => x.TaxCategoryId,
                        principalTable: "TaxCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Wards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProvinceId = table.Column<int>(type: "int", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Wards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Wards_Provinces_ProvinceId",
                        column: x => x.ProvinceId,
                        principalTable: "Provinces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TargetType = table.Column<int>(type: "int", nullable: false),
                    TargetId = table.Column<int>(type: "int", nullable: false),
                    ReportStatus = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolvedByUserId = table.Column<int>(type: "int", nullable: true),
                    ResolutionNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ReportReasonTemplateId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Reports_ReportReasonTemplates_ReportReasonTemplateId",
                        column: x => x.ReportReasonTemplateId,
                        principalTable: "ReportReasonTemplates",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Cart",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cart", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Cart_User_UserID",
                        column: x => x.UserID,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ChatConversations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerUserId = table.Column<int>(type: "int", nullable: true),
                    StoreId = table.Column<int>(type: "int", nullable: true),
                    AssignedUserId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastMessageAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FirstReplyAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastAutoReplyAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BlockedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BlockReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatConversations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChatConversations_User_AssignedUserId",
                        column: x => x.AssignedUserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChatConversations_User_CustomerUserId",
                        column: x => x.CustomerUserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChatGrants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    RoleName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    StoreId = table.Column<int>(type: "int", nullable: true),
                    QueueKey = table.Column<int>(type: "int", nullable: false),
                    GrantedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatGrants", x => x.Id);
                    table.CheckConstraint("CK_ChatGrants_Queue", "[QueueKey] = COALESCE([StoreId], 0)");
                    table.CheckConstraint("CK_ChatGrants_Subject", "([UserId] IS NULL AND [RoleName] IS NOT NULL) OR ([UserId] IS NOT NULL AND [RoleName] IS NULL)");
                    table.ForeignKey(
                        name: "FK_ChatGrants_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChatRateCounters",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    WindowAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Count = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatRateCounters", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_ChatRateCounters_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerInvoiceProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    BuyerType = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerInvoiceProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerInvoiceProfiles_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LowStockAlertPreferences",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Enabled = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LowStockAlertPreferences", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_LowStockAlertPreferences_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LoyaltyAccounts_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Order",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserID = table.Column<int>(type: "int", nullable: true),
                    OrderFulfillmentStatus = table.Column<int>(type: "int", nullable: false),
                    PaymentStatus = table.Column<int>(type: "int", nullable: false),
                    SalesChannel = table.Column<int>(type: "int", nullable: false),
                    StoreId = table.Column<int>(type: "int", nullable: true),
                    FulfilmentMethod = table.Column<int>(type: "int", nullable: false),
                    PickupStoreId = table.Column<int>(type: "int", nullable: true),
                    AssistedByStoreId = table.Column<int>(type: "int", nullable: true),
                    AssistedByUserId = table.Column<int>(type: "int", nullable: true),
                    OrderReturnStatus = table.Column<int>(type: "int", nullable: false),
                    SubTotal = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ShippingFee = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ShippingInsuranceSelected = table.Column<bool>(type: "bit", nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    LoyaltyPointsUsed = table.Column<int>(type: "int", nullable: false),
                    LoyaltyPointValue = table.Column<int>(type: "int", nullable: false),
                    LoyaltyDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    AddOnAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ServiceChargePercent = table.Column<int>(type: "int", nullable: false),
                    ServiceChargeAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    HolidaySurchargePercent = table.Column<int>(type: "int", nullable: false),
                    HolidaySurchargeAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CodFeeAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CodFeeFixedAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CodFeePerMille = table.Column<int>(type: "int", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PromotionEvaluationJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ReceiverName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReceiverPhone = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ShippingAddress = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ShippingMethodId = table.Column<int>(type: "int", nullable: false),
                    UserAddressLatitude = table.Column<double>(type: "float", nullable: true),
                    UserAddressLongitude = table.Column<double>(type: "float", nullable: true),
                    ShippingCountryId = table.Column<int>(type: "int", nullable: false),
                    ShippingStateProvince = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ShippingCity = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ShippingPostalCode = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ShippingProvinceName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ShippingWardName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ShippingAddressDetail = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CustomerNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PaymentExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CustomerReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Order", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Order_User_UserID",
                        column: x => x.UserID,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RefreshTokens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    FamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SecurityStamp = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AbsoluteExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReplacedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefreshTokens_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserAddress",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    ReceiverName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ReceiverPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CountryId = table.Column<int>(type: "int", nullable: false),
                    StateProvince = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ProvinceName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    WardName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ProvinceId = table.Column<int>(type: "int", nullable: true),
                    WardId = table.Column<int>(type: "int", nullable: true),
                    AddressDetail = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: true),
                    Longitude = table.Column<double>(type: "float", nullable: true),
                    GeocodedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GeocodingProvider = table.Column<int>(type: "int", nullable: true),
                    GeocodingConfidence = table.Column<int>(type: "int", nullable: true),
                    GeocodingAccuracy = table.Column<int>(type: "int", nullable: true),
                    GeocodingSource = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAddress", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserAddress_Countries_CountryId",
                        column: x => x.CountryId,
                        principalTable: "Countries",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserAddress_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserNotifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    NotificationId = table.Column<int>(type: "int", nullable: false),
                    IsRead = table.Column<bool>(type: "bit", nullable: false),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserNotifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserNotifications_Notifications_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "Notifications",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserNotifications_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserRanks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    RankId = table.Column<int>(type: "int", nullable: false),
                    CurrentPoints = table.Column<int>(type: "int", nullable: false),
                    RecentUpRankAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RecentDownRankAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ValidUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiryReminderSentAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRanks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserRanks_Ranks_RankId",
                        column: x => x.RankId,
                        principalTable: "Ranks",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserRanks_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserRoles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    RoleId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRoles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserRoles_Roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserRoles_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserTokens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Purpose = table.Column<int>(type: "int", nullable: false),
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UsedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserTokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserTokens_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserVouchers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionVoucherId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    IssuedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ValidationTimeDays = table.Column<TimeSpan>(type: "time", nullable: true),
                    UsedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsUsed = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserVouchers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserVouchers_PromotionVouchers_PromotionVoucherId",
                        column: x => x.PromotionVoucherId,
                        principalTable: "PromotionVouchers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserVouchers_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CategoryAttributes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CategoryId = table.Column<int>(type: "int", nullable: false),
                    AttributeId = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoryAttributes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CategoryAttributes_Attributes_AttributeId",
                        column: x => x.AttributeId,
                        principalTable: "Attributes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CategoryAttributes_Category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CategoryOptionTemplates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CategoryId = table.Column<int>(type: "int", nullable: false),
                    OptionTemplateId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CategoryOptionTemplates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CategoryOptionTemplates_Category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CategoryOptionTemplates_OptionTemplates_OptionTemplateId",
                        column: x => x.OptionTemplateId,
                        principalTable: "OptionTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Product",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CategoryID = table.Column<int>(type: "int", nullable: false),
                    TaxCategoryId = table.Column<int>(type: "int", nullable: true),
                    BrandId = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    ProductType = table.Column<int>(type: "int", nullable: false),
                    StockTracking = table.Column<int>(type: "int", nullable: false),
                    ChangeOfMindReturnable = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Product", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Product_Brands_BrandId",
                        column: x => x.BrandId,
                        principalTable: "Brands",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Product_Category_CategoryID",
                        column: x => x.CategoryID,
                        principalTable: "Category",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Product_TaxCategories_TaxCategoryId",
                        column: x => x.TaxCategoryId,
                        principalTable: "TaxCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Warehouse",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    AddressDetail = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContactPhone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    StateProvince = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PostalCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ProvinceId = table.Column<int>(type: "int", nullable: true),
                    WardId = table.Column<int>(type: "int", nullable: true),
                    CountryId = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    AcceptsOnlineOrders = table.Column<bool>(type: "bit", nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: true),
                    Longitude = table.Column<double>(type: "float", nullable: true),
                    GeocodedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    GeocodingProvider = table.Column<int>(type: "int", nullable: true),
                    GeocodingConfidence = table.Column<int>(type: "int", nullable: true),
                    GeocodingAccuracy = table.Column<int>(type: "int", nullable: true),
                    GeocodingSource = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Warehouse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Warehouse_Countries_CountryId",
                        column: x => x.CountryId,
                        principalTable: "Countries",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Warehouse_Provinces_ProvinceId",
                        column: x => x.ProvinceId,
                        principalTable: "Provinces",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Warehouse_Wards_WardId",
                        column: x => x.WardId,
                        principalTable: "Wards",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    ReportId = table.Column<int>(type: "int", nullable: false),
                    ReportReasonTemplateId = table.Column<int>(type: "int", nullable: true),
                    Data = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserReports_ReportReasonTemplates_ReportReasonTemplateId",
                        column: x => x.ReportReasonTemplateId,
                        principalTable: "ReportReasonTemplates",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserReports_Reports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "Reports",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserReports_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ChatMessages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConversationId = table.Column<int>(type: "int", nullable: false),
                    SenderUserId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    ClientKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ContextKind = table.Column<int>(type: "int", nullable: true),
                    ContextId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpectedReplyAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReplyToMessageId = table.Column<int>(type: "int", nullable: true),
                    ErasedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsHidden = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChatMessages_ChatConversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "ChatConversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChatMessages_User_SenderUserId",
                        column: x => x.SenderUserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChatParticipants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConversationId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    LastReadMessageId = table.Column<int>(type: "int", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatParticipants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChatParticipants_ChatConversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "ChatConversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ChatParticipants_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChatResolutions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConversationId = table.Column<int>(type: "int", nullable: false),
                    StoreId = table.Column<int>(type: "int", nullable: true),
                    StaffUserId = table.Column<int>(type: "int", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FirstResponseSeconds = table.Column<int>(type: "int", nullable: true),
                    ResolutionSeconds = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatResolutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChatResolutions_ChatConversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "ChatConversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CancellationRequest",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CancellationRequestState = table.Column<int>(type: "int", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RejectReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RejectedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CancellationRequest", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CancellationRequest_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CancellationRequest_User_UserID",
                        column: x => x.UserID,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EstimatedShipments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    ShippingMethodId = table.Column<int>(type: "int", nullable: false),
                    ShipmentProviderId = table.Column<int>(type: "int", nullable: false),
                    ShippingFee = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DeliveryDays = table.Column<int>(type: "int", nullable: true),
                    DeliveryDateGuaranteed = table.Column<bool>(type: "bit", nullable: true),
                    DeliveryDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EstimatedShipments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EstimatedShipments_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EstimatedShipments_ShipmentProviders_ShipmentProviderId",
                        column: x => x.ShipmentProviderId,
                        principalTable: "ShipmentProviders",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EstimatedShipments_ShippingMethods_ShippingMethodId",
                        column: x => x.ShippingMethodId,
                        principalTable: "ShippingMethods",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LoyaltyPointEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: true),
                    PaymentRefundId = table.Column<int>(type: "int", nullable: true),
                    Points = table.Column<int>(type: "int", nullable: false),
                    BasisAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MoneyPerPoint = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CountsForRank = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    SpendableRemaining = table.Column<int>(type: "int", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: true),
                    ExpiryReminderSentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SourceKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyPointEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LoyaltyPointEntries_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyPointEntries_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderAuditEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    Field = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Before = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    After = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ActorUserId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderAuditEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderAuditEntries_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderInvoiceInfos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    BuyerType = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderInvoiceInfos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderInvoiceInfos_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OrderPromotions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    PromotionNameSnapshot = table.Column<int>(type: "int", nullable: false),
                    PromotionVoucherId = table.Column<int>(type: "int", nullable: true),
                    PromotionVoucherName = table.Column<int>(type: "int", nullable: true),
                    PromotionCouponId = table.Column<int>(type: "int", nullable: true),
                    PromotionCouponName = table.Column<int>(type: "int", nullable: true),
                    AppliedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderPromotions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderPromotions_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderPromotions_PromotionCoupons_PromotionCouponId",
                        column: x => x.PromotionCouponId,
                        principalTable: "PromotionCoupons",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderPromotions_PromotionVouchers_PromotionVoucherId",
                        column: x => x.PromotionVoucherId,
                        principalTable: "PromotionVouchers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderPromotions_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SalesInvoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ProviderCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    InvoiceNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Series = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LookupCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IssuedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SoldAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AmountBeforeTax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    VatRatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    IssuerProfileId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    RegimeRuleVersion = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    BuyerType = table.Column<int>(type: "int", nullable: false),
                    BuyerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BuyerEmail = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    BuyerAddress = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BuyerTaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LinesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReviewRequiredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AdjustmentRequiredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CancelledByUserId = table.Column<int>(type: "int", nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SalesInvoices_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromotionUsageReservations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    PromotionVoucherId = table.Column<int>(type: "int", nullable: true),
                    UserVoucherId = table.Column<int>(type: "int", nullable: true),
                    PromotionCouponId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionUsageReservations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionUsageReservations_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionUsageReservations_PromotionCoupons_PromotionCouponId",
                        column: x => x.PromotionCouponId,
                        principalTable: "PromotionCoupons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionUsageReservations_PromotionVouchers_PromotionVoucherId",
                        column: x => x.PromotionVoucherId,
                        principalTable: "PromotionVouchers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionUsageReservations_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionUsageReservations_UserVouchers_UserVoucherId",
                        column: x => x.UserVoucherId,
                        principalTable: "UserVouchers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Comment",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    LikeCount = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsShopComment = table.Column<bool>(type: "bit", nullable: false),
                    ParentCommentId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Comment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Comment_Comment_ParentCommentId",
                        column: x => x.ParentCommentId,
                        principalTable: "Comment",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Comment_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Comment_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductModifierGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    ModifierGroupId = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductModifierGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductModifierGroups_ModifierGroups_ModifierGroupId",
                        column: x => x.ModifierGroupId,
                        principalTable: "ModifierGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductModifierGroups_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductOptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductID = table.Column<int>(type: "int", nullable: false),
                    OptionName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    OptionTemplateId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductOptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductOptions_OptionTemplates_OptionTemplateId",
                        column: x => x.OptionTemplateId,
                        principalTable: "OptionTemplates",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProductOptions_Product_ProductID",
                        column: x => x.ProductID,
                        principalTable: "Product",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductSpecifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    AttributeId = table.Column<int>(type: "int", nullable: false),
                    ValueString = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ValueDecimal = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    ValueBool = table.Column<bool>(type: "bit", nullable: true),
                    ValueInt = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductSpecifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductSpecifications_Attributes_AttributeId",
                        column: x => x.AttributeId,
                        principalTable: "Attributes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductSpecifications_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductTags",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    TagId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductTags", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductTags_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProductTags_Tags_TagId",
                        column: x => x.TagId,
                        principalTable: "Tags",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductVariants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductID = table.Column<int>(type: "int", nullable: false),
                    SKU = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Barcode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SoldQuantity = table.Column<int>(type: "int", nullable: false),
                    IsRequiredSeparateParcel = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductVariants_Product_ProductID",
                        column: x => x.ProductID,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Rating",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    ProductID = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rating", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Rating_Product_ProductID",
                        column: x => x.ProductID,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Rating_User_UserID",
                        column: x => x.UserID,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StockLotProducts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    TracksExpiry = table.Column<bool>(type: "bit", nullable: false),
                    ShelfLifeMinutes = table.Column<int>(type: "int", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockLotProducts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockLotProducts_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StocktakeShiftProducts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StocktakeShiftProducts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StocktakeShiftProducts_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserFavoriteProduct",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserID = table.Column<int>(type: "int", nullable: false),
                    ProductID = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserFavoriteProduct", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserFavoriteProduct_Product_ProductID",
                        column: x => x.ProductID,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserFavoriteProduct_User_UserID",
                        column: x => x.UserID,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "UserRatings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    RatingLevel = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRatings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserRatings_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_UserRatings_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "WishLists",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WishLists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WishLists_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WishLists_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AfterSales",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    AfterSaleType = table.Column<int>(type: "int", nullable: false),
                    ReturnReason = table.Column<int>(type: "int", nullable: true),
                    ExchangeReason = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    InspectedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    InspectionStatus = table.Column<int>(type: "int", nullable: false),
                    InspectionReason = table.Column<int>(type: "int", nullable: false),
                    InspectionNote = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AfterSaleRequestStatus = table.Column<int>(type: "int", nullable: false),
                    OptedWarehouseId = table.Column<int>(type: "int", nullable: true),
                    IsPriceGapProcessed = table.Column<bool>(type: "bit", nullable: false),
                    ReturnShipmentRate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RequestDeadlineSnapshot = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnHandoverDaysSnapshot = table.Column<int>(type: "int", nullable: true),
                    ReturnHandoverDeadline = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnHandedOverAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HandoverOverdueAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolutionNote = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ReturnReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnReceivedByUserId = table.Column<int>(type: "int", nullable: true),
                    RestockedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PriceGapAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    PriceGapProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SendBackShippingAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnMethod = table.Column<int>(type: "int", nullable: false),
                    ReturnStoreId = table.Column<int>(type: "int", nullable: true),
                    CustomerPaysReturnShipping = table.Column<bool>(type: "bit", nullable: false),
                    ReturnShippingQuote = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ReturnShippingDifferenceAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    CustomerPaysReplacementShipping = table.Column<bool>(type: "bit", nullable: false),
                    ExchangeChargeAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    ShippingQuoteIsFinal = table.Column<bool>(type: "bit", nullable: false),
                    ReplacementShippingAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    SelfShipCarrier = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SelfShipTrackingCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ReplacementPickupStoreId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSales", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSales_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AfterSales_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AfterSales_Warehouse_OptedWarehouseId",
                        column: x => x.OptedWarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderWarehouse",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    TotalQuantity = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CheckoutShippingCost = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ActualShippingCost = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ShipmentCount = table.Column<int>(type: "int", nullable: false),
                    ParcelCount = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderWarehouse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderWarehouse_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderWarehouse_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    PartnerId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    ReplenishmentRequestId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    IssuedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpectedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    PaymentTerms = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SubTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OtherCosts = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GrandTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CloseReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClosedByUserId = table.Column<int>(type: "int", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseOrders_Partners_PartnerId",
                        column: x => x.PartnerId,
                        principalTable: "Partners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrders_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "QuickPurchases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    Place = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReviewThreshold = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReviewedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuickPurchases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QuickPurchases_User_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QuickPurchases_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReplenishmentRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedByUserId = table.Column<int>(type: "int", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReplenishmentRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReplenishmentRequests_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Stocktakes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ShiftId = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmittedByUserId = table.Column<int>(type: "int", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VarianceValue = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    ApprovalThreshold = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    RequiresAdmin = table.Column<bool>(type: "bit", nullable: false),
                    ReviewedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LossValue = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    GainValue = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stocktakes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Stocktakes_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockTransfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FromWarehouseId = table.Column<int>(type: "int", nullable: false),
                    ToWarehouseId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReplenishmentRequestId = table.Column<int>(type: "int", nullable: true),
                    RequestedByUserId = table.Column<int>(type: "int", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApprovedByUserId = table.Column<int>(type: "int", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ShippedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ShippingNote = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ShippingMode = table.Column<int>(type: "int", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CloseReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Warehouse_FromWarehouseId",
                        column: x => x.FromWarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Warehouse_ToWarehouseId",
                        column: x => x.ToWarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockWriteOffs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TotalCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockWriteOffs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockWriteOffs_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockWriteOffs_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserWarehouses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserWarehouses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserWarehouses_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserWarehouses_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WarehouseShippingMethods",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    ShippingMethodId = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WarehouseShippingMethods", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WarehouseShippingMethods_ShippingMethods_ShippingMethodId",
                        column: x => x.ShippingMethodId,
                        principalTable: "ShippingMethods",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WarehouseShippingMethods_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "WarehouseShippingProviders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    ShipmentProviderId = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    ExternalShopId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WarehouseShippingProviders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WarehouseShippingProviders_ShipmentProviders_ShipmentProviderId",
                        column: x => x.ShipmentProviderId,
                        principalTable: "ShipmentProviders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WarehouseShippingProviders_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ChatAttachments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MessageId = table.Column<int>(type: "int", nullable: true),
                    PublicId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ResourceType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    DeliveryType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    DeletePending = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NextDeleteAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeleteAttempts = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatAttachments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChatAttachments_ChatMessages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "ChatMessages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EstimateParcels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    EstimatedShipmentId = table.Column<int>(type: "int", nullable: false),
                    EstimateStatus = table.Column<int>(type: "int", nullable: false),
                    ParcelWidth = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ParcelLength = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ParcelWeight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ParcelHeight = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Classification = table.Column<int>(type: "int", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EstimateParcels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EstimateParcels_EstimatedShipments_EstimatedShipmentId",
                        column: x => x.EstimatedShipmentId,
                        principalTable: "EstimatedShipments",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EstimateParcels_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EstimateParcels_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SalesInvoiceAdjustments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SalesInvoiceId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    RefundId = table.Column<int>(type: "int", nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AmountBeforeTax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LinesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ProviderCode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    InvoiceNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Series = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LookupCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IssuedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ManualRequiredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastRemindedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReminderCount = table.Column<int>(type: "int", nullable: false),
                    ManualResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ManualResolvedByUserId = table.Column<int>(type: "int", nullable: true),
                    ManualNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BuyerType = table.Column<int>(type: "int", nullable: false),
                    BuyerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BuyerTaxCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    BuyerAddress = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    BuyerEmail = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalesInvoiceAdjustments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SalesInvoiceAdjustments_SalesInvoices_SalesInvoiceId",
                        column: x => x.SalesInvoiceId,
                        principalTable: "SalesInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PromotionUsageEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionUsageReservationId = table.Column<int>(type: "int", nullable: false),
                    FromStatus = table.Column<int>(type: "int", nullable: true),
                    ToStatus = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionUsageEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionUsageEvents_PromotionUsageReservations_PromotionUsageReservationId",
                        column: x => x.PromotionUsageReservationId,
                        principalTable: "PromotionUsageReservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CommentImages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CommentId = table.Column<int>(type: "int", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublicId = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommentImages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommentImages_Comment_CommentId",
                        column: x => x.CommentId,
                        principalTable: "Comment",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CommentLikes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CommentId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommentLikes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommentLikes_Comment_CommentId",
                        column: x => x.CommentId,
                        principalTable: "Comment",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CommentLikes_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OptionVariants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductOptionID = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    OptionTemplateValueId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptionVariants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OptionVariants_OptionTemplateValues_OptionTemplateValueId",
                        column: x => x.OptionTemplateValueId,
                        principalTable: "OptionTemplateValues",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OptionVariants_ProductOptions_ProductOptionID",
                        column: x => x.ProductOptionID,
                        principalTable: "ProductOptions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CartItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CartID = table.Column<int>(type: "int", nullable: false),
                    ProductVariantID = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    ModifierKey = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CartItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CartItem_Cart_CartID",
                        column: x => x.CartID,
                        principalTable: "Cart",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CartItem_ProductVariants_ProductVariantID",
                        column: x => x.ProductVariantID,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ModifierOptionIngredients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ModifierOptionId = table.Column<int>(type: "int", nullable: false),
                    IngredientVariantId = table.Column<int>(type: "int", nullable: false),
                    QuantityDelta = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModifierOptionIngredients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModifierOptionIngredients_ModifierOptions_ModifierOptionId",
                        column: x => x.ModifierOptionId,
                        principalTable: "ModifierOptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ModifierOptionIngredients_ProductVariants_IngredientVariantId",
                        column: x => x.IngredientVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderID = table.Column<int>(type: "int", nullable: false),
                    ProductVariantID = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ProductDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OrderProductDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    LoyaltyDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ShippingFeeAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ServiceChargeAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    HolidaySurchargeAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CodFeeAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ShippingDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    OrderShippingDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    IsGift = table.Column<bool>(type: "bit", nullable: false),
                    GiftPromotionId = table.Column<int>(type: "int", nullable: true),
                    IsAddOnMaterial = table.Column<bool>(type: "bit", nullable: false),
                    AddOnParentOrderItemId = table.Column<int>(type: "int", nullable: true),
                    ReceiptStatus = table.Column<int>(type: "int", nullable: false),
                    DeliveredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AfterSalesDeadline = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReceiptConfirmedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReturnedQuantity = table.Column<int>(type: "int", nullable: false),
                    CancelledQuantity = table.Column<int>(type: "int", nullable: false),
                    ProductNameSnapshot = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SkuSnapshot = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    OptionsSnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CustomerNote = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    StockTracking = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderItem_OrderItem_AddOnParentOrderItemId",
                        column: x => x.AddOnParentOrderItemId,
                        principalTable: "OrderItem",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderItem_Order_OrderID",
                        column: x => x.OrderID,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderItem_ProductVariants_ProductVariantID",
                        column: x => x.ProductVariantID,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderItem_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PackagingSpecs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    ProductVariantId = table.Column<int>(type: "int", nullable: true),
                    Weight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Width = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Length = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Height = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    PublicId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PackagingSpecs", x => x.Id);
                    table.CheckConstraint("CK_PackagingSpec_ProductOrVariant", "(ProductId IS NOT NULL AND ProductVariantId IS NULL)\r\nOR\r\n(ProductId IS NULL AND ProductVariantId IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PackagingSpecs_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PackagingSpecs_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductAddOns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    CategoryId = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    InputType = table.Column<int>(type: "int", nullable: false),
                    MaxTextLength = table.Column<int>(type: "int", nullable: true),
                    PricingBasis = table.Column<int>(type: "int", nullable: false),
                    IsRefundable = table.Column<bool>(type: "bit", nullable: false),
                    IsPersonalised = table.Column<bool>(type: "bit", nullable: false),
                    MaterialVariantId = table.Column<int>(type: "int", nullable: true),
                    MaterialQuantity = table.Column<int>(type: "int", nullable: false),
                    PackagingEffect = table.Column<int>(type: "int", nullable: false),
                    PackagingWeight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PackagingLength = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PackagingWidth = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PackagingHeight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MaxUnitsPerParcel = table.Column<int>(type: "int", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductAddOns", x => x.Id);
                    table.CheckConstraint("CK_ProductAddOns_Scope", "([ProductId] IS NOT NULL AND [CategoryId] IS NULL) OR ([ProductId] IS NULL AND [CategoryId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ProductAddOns_Category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductAddOns_ProductVariants_MaterialVariantId",
                        column: x => x.MaterialVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductAddOns_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductImage",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductID = table.Column<int>(type: "int", nullable: false),
                    ProductVariantID = table.Column<int>(type: "int", nullable: true),
                    ImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    PublicId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsPrimary = table.Column<bool>(type: "bit", nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductImage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductImage_ProductVariants_ProductVariantID",
                        column: x => x.ProductVariantID,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductImage_Product_ProductID",
                        column: x => x.ProductID,
                        principalTable: "Product",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductionRecipes",
                columns: table => new
                {
                    OutputVariantId = table.Column<int>(type: "int", nullable: false),
                    BatchYield = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionRecipes", x => x.OutputVariantId);
                    table.ForeignKey(
                        name: "FK_ProductionRecipes_ProductVariants_OutputVariantId",
                        column: x => x.OutputVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductVariantBarcodes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Source = table.Column<int>(type: "int", nullable: false),
                    PartnerId = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariantBarcodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductVariantBarcodes_Partners_PartnerId",
                        column: x => x.PartnerId,
                        principalTable: "Partners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductVariantBarcodes_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductVariantSpecifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    AttributeId = table.Column<int>(type: "int", nullable: false),
                    ValueString = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ValueDecimal = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    ValueBool = table.Column<bool>(type: "bit", nullable: true),
                    ValueInt = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariantSpecifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductVariantSpecifications_Attributes_AttributeId",
                        column: x => x.AttributeId,
                        principalTable: "Attributes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductVariantSpecifications_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PromotionRewards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    PromotionRewardTypes = table.Column<int>(type: "int", nullable: false),
                    RewardApplicationScope = table.Column<int>(type: "int", nullable: true),
                    Value = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    MaxDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    ProductVariantId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: true),
                    GiftMode = table.Column<int>(type: "int", nullable: false),
                    GiftRepeatPerMultiple = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionRewards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionRewards_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionRewards_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PromotionRewards_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PromotionTargets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionId = table.Column<int>(type: "int", nullable: false),
                    TargetType = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    ProductVariantId = table.Column<int>(type: "int", nullable: true),
                    CategoryId = table.Column<int>(type: "int", nullable: true),
                    TagId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionTargets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionTargets_Category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Category",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PromotionTargets_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PromotionTargets_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PromotionTargets_Promotions_PromotionId",
                        column: x => x.PromotionId,
                        principalTable: "Promotions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PromotionTargets_Tags_TagId",
                        column: x => x.TagId,
                        principalTable: "Tags",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PurchaseUnits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Factor = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseUnits_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Stock",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductVariantID = table.Column<int>(type: "int", nullable: false),
                    WarehouseID = table.Column<int>(type: "int", nullable: false),
                    OnHand = table.Column<int>(type: "int", nullable: false),
                    ReservedQuantity = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Stock_ProductVariants_ProductVariantID",
                        column: x => x.ProductVariantID,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Stock_Warehouse_WarehouseID",
                        column: x => x.WarehouseID,
                        principalTable: "Warehouse",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StockConversions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    FromVariantId = table.Column<int>(type: "int", nullable: false),
                    ToVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    SourceUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    ExtraUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockConversions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockConversions_ProductVariants_FromVariantId",
                        column: x => x.FromVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockConversions_ProductVariants_ToVariantId",
                        column: x => x.ToVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockConversions_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockLots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Remaining = table.Column<int>(type: "int", nullable: false),
                    SourceType = table.Column<int>(type: "int", nullable: true),
                    SourceLotId = table.Column<int>(type: "int", nullable: true),
                    ExpiryAlertedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiredAlertedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OriginalExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiryChangedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiryChangedByUserId = table.Column<int>(type: "int", nullable: true),
                    ExpiryChangeReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockLots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockLots_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockLots_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockProductions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    OutputVariantId = table.Column<int>(type: "int", nullable: false),
                    Batches = table.Column<int>(type: "int", nullable: false),
                    PlannedYield = table.Column<int>(type: "int", nullable: false),
                    RecipeVersion = table.Column<int>(type: "int", nullable: false),
                    ActualYield = table.Column<int>(type: "int", nullable: false),
                    InputCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReversedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReversedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReverseReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockProductions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockProductions_ProductVariants_OutputVariantId",
                        column: x => x.OutputVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockProductions_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockReorderPoints",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: true),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    ProductVariantId = table.Column<int>(type: "int", nullable: true),
                    MinQuantity = table.Column<int>(type: "int", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockReorderPoints", x => x.Id);
                    table.CheckConstraint("CK_StockReorderPoints_Target", "([ProductId] IS NULL AND [ProductVariantId] IS NOT NULL) OR ([ProductId] IS NOT NULL AND [ProductVariantId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_StockReorderPoints_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockReorderPoints_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockReorderPoints_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VariantCosts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    AverageCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VariantCosts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VariantCosts_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AfterSaleDeliveryAddressSnapshots",
                columns: table => new
                {
                    AfterSaleId = table.Column<int>(type: "int", nullable: false),
                    LogisticAddressType = table.Column<int>(type: "int", nullable: false),
                    ReceiverName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PhoneNumber = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CountryName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StateProvince = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    City = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PostalCode = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ProvinceName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    WardName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AddressDetail = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: true),
                    Longitude = table.Column<double>(type: "float", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSaleDeliveryAddressSnapshots", x => x.AfterSaleId);
                    table.ForeignKey(
                        name: "FK_AfterSaleDeliveryAddressSnapshots_AfterSales_AfterSaleId",
                        column: x => x.AfterSaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AfterSaleImages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ResourceType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    DeliveryType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    AfterSaleId = table.Column<int>(type: "int", nullable: false),
                    ImageUrl = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublicId = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSaleImages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSaleImages_AfterSales_AfterSaleId",
                        column: x => x.AfterSaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AfterSalePickupAddressSnapshots",
                columns: table => new
                {
                    AfterSaleId = table.Column<int>(type: "int", nullable: false),
                    LogisticAddressType = table.Column<int>(type: "int", nullable: false),
                    ReceiverName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PhoneNumber = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CountryName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StateProvince = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    City = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PostalCode = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ProvinceName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    WardName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AddressDetail = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: true),
                    Longitude = table.Column<double>(type: "float", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSalePickupAddressSnapshots", x => x.AfterSaleId);
                    table.ForeignKey(
                        name: "FK_AfterSalePickupAddressSnapshots_AfterSales_AfterSaleId",
                        column: x => x.AfterSaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AfterSalesExchangeItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AfterSalesId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPriceSnapshot = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSalesExchangeItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSalesExchangeItem_AfterSales_AfterSalesId",
                        column: x => x.AfterSalesId,
                        principalTable: "AfterSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AfterSalesExchangeItem_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AfterSaleShippingVariances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AfterSaleId = table.Column<int>(type: "int", nullable: false),
                    ShipmentId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    ChargedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ActualAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Variance = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    ByUserId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSaleShippingVariances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSaleShippingVariances_AfterSales_AfterSaleId",
                        column: x => x.AfterSaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AfterSalesItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AfterSalesId = table.Column<int>(type: "int", nullable: false),
                    OrderItemId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    ReturnQuantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSalesItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSalesItem_AfterSales_AfterSalesId",
                        column: x => x.AfterSalesId,
                        principalTable: "AfterSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AfterSalesItem_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Payments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentMethodId = table.Column<int>(type: "int", nullable: false),
                    ProviderTransactionId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PaymentStatus = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    AfterSaleId = table.Column<int>(type: "int", nullable: true),
                    Purpose = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    PaidAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReconcileAttempts = table.Column<int>(type: "int", nullable: false),
                    NextReconcileAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastReconcileResult = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReconcileReviewRequiredAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Payments_AfterSales_AfterSaleId",
                        column: x => x.AfterSaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Payments_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Payments_PaymentMethods_PaymentMethodId",
                        column: x => x.PaymentMethodId,
                        principalTable: "PaymentMethods",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderWarehouseShipments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderWarehouseId = table.Column<int>(type: "int", nullable: false),
                    ShipmentNumber = table.Column<int>(type: "int", nullable: false),
                    ShippingType = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CheckoutShippingCost = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CheckoutShippingRate = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CheckoutOriginalShippingRate = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CheckoutOriginalShippingCurrency = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CheckoutExchangeRate = table.Column<decimal>(type: "decimal(28,10)", precision: 28, scale: 10, nullable: true),
                    CheckoutExchangeRateSource = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CheckoutExchangeRateEffectiveAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CheckoutExchangeRateId = table.Column<int>(type: "int", nullable: true),
                    CheckoutShippingMethod = table.Column<int>(type: "int", nullable: true),
                    CheckoutShippingMethodName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CheckoutCarrier = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CheckoutService = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CheckoutDeliveryDays = table.Column<int>(type: "int", nullable: true),
                    CheckoutShippingCurrency = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CheckoutDeliveryDateGuaranteed = table.Column<bool>(type: "bit", nullable: true),
                    SelectedShippingMethod = table.Column<int>(type: "int", nullable: true),
                    SelectedCarrier = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ActualShippingRate = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    ActualShippingCurrency = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ActualDeliveryDays = table.Column<int>(type: "int", nullable: true),
                    ActualDeliveryDateGuaranteed = table.Column<bool>(type: "bit", nullable: true),
                    RateSelectedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FulfillmentShippingMethodName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LabelPurchaseStatus = table.Column<int>(type: "int", nullable: false),
                    ShippingProviderCode = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AftersaleId = table.Column<int>(type: "int", nullable: true),
                    AfterSalePurpose = table.Column<int>(type: "int", nullable: true),
                    ShipmentPackingStatus = table.Column<int>(type: "int", nullable: false),
                    Carrier = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Service = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TrackingCode = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LabelUrl = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LabelPurchasedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PickupDelayAlertedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailedDeliveryRemindedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsManuallyAdjusted = table.Column<bool>(type: "bit", nullable: false),
                    SourceEstimateShipmentId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderWarehouseShipments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderWarehouseShipments_AfterSales_AftersaleId",
                        column: x => x.AftersaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderWarehouseShipments_EstimatedShipments_SourceEstimateShipmentId",
                        column: x => x.SourceEstimateShipmentId,
                        principalTable: "EstimatedShipments",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderWarehouseShipments_OrderWarehouse_OrderWarehouseId",
                        column: x => x.OrderWarehouseId,
                        principalTable: "OrderWarehouse",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GoodsReceipts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    DeliveryNoteNo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ReceivedByUserId = table.Column<int>(type: "int", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoodsReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GoodsReceipts_PurchaseOrders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PartnerPayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Method = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VoidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VoidedByUserId = table.Column<int>(type: "int", nullable: true),
                    VoidReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartnerPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PartnerPayments_PurchaseOrders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseDocuments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PartnerId = table.Column<int>(type: "int", nullable: false),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Series = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    IssuedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    AmountBeforeTax = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    TaxAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    StoragePublicId = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    StorageResourceType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StorageDeliveryType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    UploadedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VoidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VoidedByUserId = table.Column<int>(type: "int", nullable: true),
                    VoidReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FileDeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FileDeletedByUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseDocuments_Partners_PartnerId",
                        column: x => x.PartnerId,
                        principalTable: "Partners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseDocuments_PurchaseOrders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrderDispatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: false),
                    To = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    PurchaseOrderVersion = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    SentByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrderDispatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderDispatches_PurchaseOrders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrderLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PurchaseOrderId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    SupplierSku = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    OrderedQty = table.Column<int>(type: "int", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxRate = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    LineTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ReceivedQty = table.Column<int>(type: "int", nullable: false),
                    RejectedQty = table.Column<int>(type: "int", nullable: false),
                    PurchaseUnitId = table.Column<int>(type: "int", nullable: true),
                    PurchaseUnitName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PurchaseUnitFactor = table.Column<int>(type: "int", nullable: true),
                    PurchaseQty = table.Column<int>(type: "int", nullable: true),
                    PurchaseUnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrderLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderLines_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderLines_PurchaseOrders_PurchaseOrderId",
                        column: x => x.PurchaseOrderId,
                        principalTable: "PurchaseOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "QuickPurchaseLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    QuickPurchaseId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    PurchaseUnitId = table.Column<int>(type: "int", nullable: true),
                    PurchaseUnitName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PurchaseUnitFactor = table.Column<int>(type: "int", nullable: true),
                    PurchaseQty = table.Column<int>(type: "int", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuickPurchaseLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QuickPurchaseLines_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QuickPurchaseLines_QuickPurchases_QuickPurchaseId",
                        column: x => x.QuickPurchaseId,
                        principalTable: "QuickPurchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "QuickPurchasePayments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    QuickPurchaseId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ShiftId = table.Column<int>(type: "int", nullable: true),
                    CashMovementId = table.Column<int>(type: "int", nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AdvancerUserId = table.Column<int>(type: "int", nullable: true),
                    AdvancerName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuickPurchasePayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QuickPurchasePayments_QuickPurchases_QuickPurchaseId",
                        column: x => x.QuickPurchaseId,
                        principalTable: "QuickPurchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReplenishmentRequestLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReplenishmentRequestId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReplenishmentRequestLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReplenishmentRequestLines_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReplenishmentRequestLines_ReplenishmentRequests_ReplenishmentRequestId",
                        column: x => x.ReplenishmentRequestId,
                        principalTable: "ReplenishmentRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StocktakeLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StocktakeId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    CountedQuantity = table.Column<int>(type: "int", nullable: true),
                    BookQuantity = table.Column<int>(type: "int", nullable: true),
                    CountedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CountedByUserId = table.Column<int>(type: "int", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    PostedDelta = table.Column<int>(type: "int", nullable: true),
                    SupersededByStocktakeId = table.Column<int>(type: "int", nullable: true),
                    IsOpen = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StocktakeLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StocktakeLines_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StocktakeLines_Stocktakes_StocktakeId",
                        column: x => x.StocktakeId,
                        principalTable: "Stocktakes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StockTransferEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockTransferId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransferEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockTransferEvents_StockTransfers_StockTransferId",
                        column: x => x.StockTransferId,
                        principalTable: "StockTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StockTransferLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockTransferId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    ShippedQuantity = table.Column<int>(type: "int", nullable: false),
                    ReceivedQuantity = table.Column<int>(type: "int", nullable: false),
                    LostQuantity = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransferLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockTransferLines_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransferLines_StockTransfers_StockTransferId",
                        column: x => x.StockTransferId,
                        principalTable: "StockTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StockTransferShipments",
                columns: table => new
                {
                    StockTransferId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Attempt = table.Column<long>(type: "bigint", nullable: false),
                    ProviderCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Carrier = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Service = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RateId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Rate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    QuoteJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    QuotedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClaimedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PurchasedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VoidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PickedUpAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransferShipments", x => x.StockTransferId);
                    table.ForeignKey(
                        name: "FK_StockTransferShipments_StockTransfers_StockTransferId",
                        column: x => x.StockTransferId,
                        principalTable: "StockTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StockWriteOffLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockWriteOffId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockWriteOffLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockWriteOffLines_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockWriteOffLines_StockWriteOffs_StockWriteOffId",
                        column: x => x.StockWriteOffId,
                        principalTable: "StockWriteOffs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EstimateParcelItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    EstimateParcelId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EstimateParcelItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EstimateParcelItems_EstimateParcels_EstimateParcelId",
                        column: x => x.EstimateParcelId,
                        principalTable: "EstimateParcels",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EstimateParcelItems_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EstimateParcelItems_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductVariantValues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductVariantID = table.Column<int>(type: "int", nullable: false),
                    OptionValueID = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariantValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductVariantValues_OptionVariants_OptionValueID",
                        column: x => x.OptionValueID,
                        principalTable: "OptionVariants",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProductVariantValues_ProductVariants_ProductVariantID",
                        column: x => x.ProductVariantID,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CartItemModifiers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CartItemId = table.Column<int>(type: "int", nullable: false),
                    ModifierOptionId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CartItemModifiers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CartItemModifiers_CartItem_CartItemId",
                        column: x => x.CartItemId,
                        principalTable: "CartItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CartItemModifiers_ModifierOptions_ModifierOptionId",
                        column: x => x.ModifierOptionId,
                        principalTable: "ModifierOptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderItemAddOns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderItemId = table.Column<int>(type: "int", nullable: false),
                    AddOnId = table.Column<int>(type: "int", nullable: false),
                    ChoiceId = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ChoiceLabel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Text = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ChargeQuantity = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LoyaltyDiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsRefundable = table.Column<bool>(type: "bit", nullable: false),
                    IsPersonalised = table.Column<bool>(type: "bit", nullable: false),
                    MaterialVariantId = table.Column<int>(type: "int", nullable: true),
                    MaterialQuantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderItemAddOns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderItemAddOns_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OrderItemIngredients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderItemId = table.Column<int>(type: "int", nullable: false),
                    IngredientVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderItemIngredients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderItemIngredients_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItem",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderItemIngredients_ProductVariants_IngredientVariantId",
                        column: x => x.IngredientVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderItemModifiers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderItemId = table.Column<int>(type: "int", nullable: false),
                    ModifierOptionId = table.Column<int>(type: "int", nullable: false),
                    GroupName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OptionName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderItemModifiers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderItemModifiers_ModifierOptions_ModifierOptionId",
                        column: x => x.ModifierOptionId,
                        principalTable: "ModifierOptions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderItemModifiers_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItem",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderWarehouseItem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderWarehouseId = table.Column<int>(type: "int", nullable: false),
                    OrderItemId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    CheckoutShippingDataId = table.Column<int>(type: "int", nullable: false),
                    CheckoutShippingRatePerUnit = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CheckoutShippingFee = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CheckoutShippingDiscount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    CheckoutShippingType = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    ParentOrderWarehouseItemId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderWarehouseItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderWarehouseItem_CheckoutShippingData_CheckoutShippingDataId",
                        column: x => x.CheckoutShippingDataId,
                        principalTable: "CheckoutShippingData",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderWarehouseItem_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItem",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderWarehouseItem_OrderWarehouseItem_ParentOrderWarehouseItemId",
                        column: x => x.ParentOrderWarehouseItemId,
                        principalTable: "OrderWarehouseItem",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderWarehouseItem_OrderWarehouse_OrderWarehouseId",
                        column: x => x.OrderWarehouseId,
                        principalTable: "OrderWarehouse",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PromotionUsageReservationItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PromotionUsageReservationId = table.Column<int>(type: "int", nullable: false),
                    OrderItemId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromotionUsageReservationItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PromotionUsageReservationItems_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PromotionUsageReservationItems_PromotionUsageReservations_PromotionUsageReservationId",
                        column: x => x.PromotionUsageReservationId,
                        principalTable: "PromotionUsageReservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AddOnPackagingOverrides",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AddOnId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    ProductVariantId = table.Column<int>(type: "int", nullable: true),
                    Weight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Length = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Width = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Height = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AddOnPackagingOverrides", x => x.Id);
                    table.CheckConstraint("CK_AddOnPackagingOverrides_Owner", "([ProductId] IS NOT NULL AND [ProductVariantId] IS NULL) OR ([ProductId] IS NULL AND [ProductVariantId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_AddOnPackagingOverrides_ProductAddOns_AddOnId",
                        column: x => x.AddOnId,
                        principalTable: "ProductAddOns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AddOnPackagingOverrides_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AddOnPackagingOverrides_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductAddOnChoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AddOnId = table.Column<int>(type: "int", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductAddOnChoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductAddOnChoices_ProductAddOns_AddOnId",
                        column: x => x.AddOnId,
                        principalTable: "ProductAddOns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductAddOnExclusions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    AddOnId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductAddOnExclusions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductAddOnExclusions_ProductAddOns_AddOnId",
                        column: x => x.AddOnId,
                        principalTable: "ProductAddOns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductAddOnExclusions_Product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProductionRecipeLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OutputVariantId = table.Column<int>(type: "int", nullable: false),
                    InputVariantId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionRecipeLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductionRecipeLines_ProductVariants_InputVariantId",
                        column: x => x.InputVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionRecipeLines_ProductionRecipes_OutputVariantId",
                        column: x => x.OutputVariantId,
                        principalTable: "ProductionRecipes",
                        principalColumn: "OutputVariantId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OrderPromotionRewards",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderPromotionId = table.Column<int>(type: "int", nullable: false),
                    PromotionRewardId = table.Column<int>(type: "int", nullable: false),
                    DiscountValue = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: true),
                    ProductName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ProductSKU = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderPromotionRewards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderPromotionRewards_OrderPromotions_OrderPromotionId",
                        column: x => x.OrderPromotionId,
                        principalTable: "OrderPromotions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderPromotionRewards_PromotionRewards_PromotionRewardId",
                        column: x => x.PromotionRewardId,
                        principalTable: "PromotionRewards",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "InventoryTransaction",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockID = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    QuantityType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    OrderID = table.Column<int>(type: "int", nullable: true),
                    SourceType = table.Column<int>(type: "int", nullable: false),
                    GoodsReceiptLineId = table.Column<int>(type: "int", nullable: true),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    StockTransferId = table.Column<int>(type: "int", nullable: true),
                    StockConversionId = table.Column<int>(type: "int", nullable: true),
                    StockWriteOffId = table.Column<int>(type: "int", nullable: true),
                    QuickPurchaseLineId = table.Column<int>(type: "int", nullable: true),
                    StockProductionId = table.Column<int>(type: "int", nullable: true),
                    StocktakeId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryTransaction", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryTransaction_Stock_StockID",
                        column: x => x.StockID,
                        principalTable: "Stock",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StockLotExpiryChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockLotId = table.Column<int>(type: "int", nullable: false),
                    PreviousExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedByUserId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockLotExpiryChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockLotExpiryChanges_StockLots_StockLotId",
                        column: x => x.StockLotId,
                        principalTable: "StockLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockProductionLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockProductionId = table.Column<int>(type: "int", nullable: false),
                    InputVariantId = table.Column<int>(type: "int", nullable: false),
                    PlannedQuantity = table.Column<int>(type: "int", nullable: false),
                    ActualQuantity = table.Column<int>(type: "int", nullable: false),
                    UnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockProductionLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockProductionLines_ProductVariants_InputVariantId",
                        column: x => x.InputVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockProductionLines_StockProductions_StockProductionId",
                        column: x => x.StockProductionId,
                        principalTable: "StockProductions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AfterSaleExchangeAddOns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExchangeItemId = table.Column<int>(type: "int", nullable: false),
                    AddOnId = table.Column<int>(type: "int", nullable: false),
                    ChoiceId = table.Column<int>(type: "int", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ChoiceLabel = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Text = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ChargeQuantity = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsRefundable = table.Column<bool>(type: "bit", nullable: false),
                    IsPersonalised = table.Column<bool>(type: "bit", nullable: false),
                    PackagingEffect = table.Column<int>(type: "int", nullable: false),
                    MaterialVariantId = table.Column<int>(type: "int", nullable: true),
                    MaterialQuantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSaleExchangeAddOns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSaleExchangeAddOns_AfterSalesExchangeItem_ExchangeItemId",
                        column: x => x.ExchangeItemId,
                        principalTable: "AfterSalesExchangeItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AfterSaleChargeLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AfterSaleId = table.Column<int>(type: "int", nullable: false),
                    PaymentId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: true),
                    ShipmentId = table.Column<int>(type: "int", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    QuotedServiceKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    QuotedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSaleChargeLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSaleChargeLines_AfterSales_AfterSaleId",
                        column: x => x.AfterSaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AfterSaleChargeLines_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentId = table.Column<int>(type: "int", nullable: false),
                    PaymentStatus = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ProviderTransactionId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentTransactions_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OrderWarehouseShipmentProviders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderWarehouseShipmentId = table.Column<int>(type: "int", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ExternalOrderId = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderWarehouseShipmentProviders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderWarehouseShipmentProviders_OrderWarehouseShipments_OrderWarehouseShipmentId",
                        column: x => x.OrderWarehouseShipmentId,
                        principalTable: "OrderWarehouseShipments",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Parcels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderWarehouseShipmentId = table.Column<int>(type: "int", nullable: false),
                    ParcelEstimationStatus = table.Column<int>(type: "int", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ParcelWidth = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ParcelLength = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ParcelWeight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ParcelHeight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsOverSized = table.Column<bool>(type: "bit", nullable: false),
                    IsManuallyAdjusted = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CodAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CodCollectedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CodTransferredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CodTransferredAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    CodReviewReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CodNextCheckAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CodConfirmedByUserId = table.Column<int>(type: "int", nullable: true),
                    CodConfirmNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Parcels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Parcels_OrderWarehouseShipments_OrderWarehouseShipmentId",
                        column: x => x.OrderWarehouseShipmentId,
                        principalTable: "OrderWarehouseShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ShipmentTrackingEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderWarehouseShipmentId = table.Column<int>(type: "int", nullable: false),
                    status = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    OccuredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TrackingCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipmentTrackingEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShipmentTrackingEvents_OrderWarehouseShipments_OrderWarehouseShipmentId",
                        column: x => x.OrderWarehouseShipmentId,
                        principalTable: "OrderWarehouseShipments",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GoodsReceiptLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GoodsReceiptId = table.Column<int>(type: "int", nullable: false),
                    PurchaseOrderLineId = table.Column<int>(type: "int", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeliveredQty = table.Column<int>(type: "int", nullable: false),
                    AcceptedQty = table.Column<int>(type: "int", nullable: false),
                    RejectedQty = table.Column<int>(type: "int", nullable: false),
                    RejectReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ExcessQty = table.Column<int>(type: "int", nullable: false),
                    ExcessStatus = table.Column<int>(type: "int", nullable: false),
                    ExcessDecidedByUserId = table.Column<int>(type: "int", nullable: true),
                    ExcessDecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExcessDecisionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoodsReceiptLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GoodsReceiptLines_GoodsReceipts_GoodsReceiptId",
                        column: x => x.GoodsReceiptId,
                        principalTable: "GoodsReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GoodsReceiptLines_PurchaseOrderLines_PurchaseOrderLineId",
                        column: x => x.PurchaseOrderLineId,
                        principalTable: "PurchaseOrderLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExpenseAdvances",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    QuickPurchaseId = table.Column<int>(type: "int", nullable: false),
                    QuickPurchasePaymentId = table.Column<int>(type: "int", nullable: false),
                    AdvancerUserId = table.Column<int>(type: "int", nullable: true),
                    AdvancerName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ReimbursedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CapitalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastRemindedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseAdvances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExpenseAdvances_QuickPurchasePayments_QuickPurchasePaymentId",
                        column: x => x.QuickPurchasePaymentId,
                        principalTable: "QuickPurchasePayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseAdvances_QuickPurchases_QuickPurchaseId",
                        column: x => x.QuickPurchaseId,
                        principalTable: "QuickPurchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseAdvances_User_AdvancerUserId",
                        column: x => x.AdvancerUserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseAdvances_Warehouse_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StocktakeLotCounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StocktakeLineId = table.Column<int>(type: "int", nullable: false),
                    StockLotId = table.Column<int>(type: "int", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CountedQuantity = table.Column<int>(type: "int", nullable: false),
                    BookQuantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StocktakeLotCounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StocktakeLotCounts_StocktakeLines_StocktakeLineId",
                        column: x => x.StocktakeLineId,
                        principalTable: "StocktakeLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StockTransferParcels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockTransferId = table.Column<int>(type: "int", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Length = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Width = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Height = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DeclaredValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ItemsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ExternalShipmentId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ExternalRateId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    TrackingCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TrackingUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LabelUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    StatusAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransferParcels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockTransferParcels_StockTransferShipments_StockTransferId",
                        column: x => x.StockTransferId,
                        principalTable: "StockTransferShipments",
                        principalColumn: "StockTransferId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CartItemAddOns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CartItemId = table.Column<int>(type: "int", nullable: false),
                    AddOnId = table.Column<int>(type: "int", nullable: false),
                    ChoiceId = table.Column<int>(type: "int", nullable: true),
                    Text = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CartItemAddOns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CartItemAddOns_CartItem_CartItemId",
                        column: x => x.CartItemId,
                        principalTable: "CartItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CartItemAddOns_ProductAddOnChoices_ChoiceId",
                        column: x => x.ChoiceId,
                        principalTable: "ProductAddOnChoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CartItemAddOns_ProductAddOns_AddOnId",
                        column: x => x.AddOnId,
                        principalTable: "ProductAddOns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockLotMovements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StockLotId = table.Column<int>(type: "int", nullable: false),
                    InventoryTransactionId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockLotMovements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockLotMovements_InventoryTransaction_InventoryTransactionId",
                        column: x => x.InventoryTransactionId,
                        principalTable: "InventoryTransaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockLotMovements_StockLots_StockLotId",
                        column: x => x.StockLotId,
                        principalTable: "StockLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PaymentRefunds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    PaymentTransactionId = table.Column<int>(type: "int", nullable: true),
                    AfterSaleId = table.Column<int>(type: "int", nullable: true),
                    OrderItemId = table.Column<int>(type: "int", nullable: true),
                    OrderItemAddOnId = table.Column<int>(type: "int", nullable: true),
                    RefundedQuantity = table.Column<int>(type: "int", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ProductAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ShippingAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OtherAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Reason = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ProviderReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedByUserId = table.Column<int>(type: "int", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ProviderAcceptedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailureReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedByUserId = table.Column<int>(type: "int", nullable: true),
                    ProviderCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    ProviderRequestId = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    SourceTransactionId = table.Column<int>(type: "int", nullable: true),
                    ProviderCheckAttempts = table.Column<int>(type: "int", nullable: false),
                    NextProviderCheckAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastProviderResult = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReviewRequiredAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RecipientBankName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RecipientAccountNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    RecipientAccountName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PayoutBlockedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PayoutBlockedReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentRefunds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_AfterSales_AfterSaleId",
                        column: x => x.AfterSaleId,
                        principalTable: "AfterSales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_OrderItem_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItem",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_Order_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Order",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_PaymentTransactions_PaymentTransactionId",
                        column: x => x.PaymentTransactionId,
                        principalTable: "PaymentTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_PaymentTransactions_SourceTransactionId",
                        column: x => x.SourceTransactionId,
                        principalTable: "PaymentTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrderWarehouseShipmentParcelProviders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderWarehouseShipmentProviderId = table.Column<int>(type: "int", nullable: false),
                    OrderWarehouseShipmentParcelId = table.Column<int>(type: "int", nullable: false),
                    ExternalShipmentId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ExternalRateId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ActualRate = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Carrier = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Service = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TrackingNumber = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TrackingUrl = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LabelUrl = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderWarehouseShipmentParcelProviders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderWarehouseShipmentParcelProviders_OrderWarehouseShipmentProviders_OrderWarehouseShipmentProviderId",
                        column: x => x.OrderWarehouseShipmentProviderId,
                        principalTable: "OrderWarehouseShipmentProviders",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OrderWarehouseShipmentParcelProviders_Parcels_OrderWarehouseShipmentParcelId",
                        column: x => x.OrderWarehouseShipmentParcelId,
                        principalTable: "Parcels",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ParcelItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderItemId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<int>(type: "int", nullable: false),
                    OrderWarehouseItemId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    ScannedQuantity = table.Column<int>(type: "int", nullable: false),
                    ParcelId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParcelItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParcelItems_OrderWarehouseItem_OrderWarehouseItemId",
                        column: x => x.OrderWarehouseItemId,
                        principalTable: "OrderWarehouseItem",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ParcelItems_Parcels_ParcelId",
                        column: x => x.ParcelId,
                        principalTable: "Parcels",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ParcelItems_ProductVariants_ProductVariantId",
                        column: x => x.ProductVariantId,
                        principalTable: "ProductVariants",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ExpenseAdvanceEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExpenseAdvanceId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Method = table.Column<int>(type: "int", nullable: true),
                    ShiftId = table.Column<int>(type: "int", nullable: true),
                    CashMovementId = table.Column<int>(type: "int", nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReversesEntryId = table.Column<int>(type: "int", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseAdvanceEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExpenseAdvanceEntries_ExpenseAdvances_ExpenseAdvanceId",
                        column: x => x.ExpenseAdvanceId,
                        principalTable: "ExpenseAdvances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseAdvanceEntries_User_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentRefundEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentRefundId = table.Column<int>(type: "int", nullable: false),
                    FromStatus = table.Column<int>(type: "int", nullable: true),
                    ToStatus = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    ProviderReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentRefundEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentRefundEvents_PaymentRefunds_PaymentRefundId",
                        column: x => x.PaymentRefundId,
                        principalTable: "PaymentRefunds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "Category",
                columns: new[] { "Id", "CategoryDescription", "CategoryName", "CreatedAt", "TaxCategoryId", "UpdatedAt" },
                values: new object[,]
                {
                    { 1, "Điện thoại và smartphone", "Điện thoại", new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null },
                    { 2, "Laptop và máy tính xách tay", "Laptop", new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null },
                    { 3, "Tai nghe có dây và không dây", "Tai nghe", new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null }
                });

            migrationBuilder.InsertData(
                table: "Countries",
                columns: new[] { "Id", "CountryCode", "CountryName" },
                values: new object[,]
                {
                    { 1, "AW", "Aruba" },
                    { 2, "AF", "Afghanistan" },
                    { 3, "AO", "Angola" },
                    { 4, "AI", "Anguilla" },
                    { 5, "AX", "Åland Islands" },
                    { 6, "AL", "Albania" },
                    { 7, "AD", "Andorra" },
                    { 8, "AE", "United Arab Emirates" },
                    { 9, "AR", "Argentina" },
                    { 10, "AM", "Armenia" },
                    { 11, "AS", "American Samoa" },
                    { 12, "AQ", "Antarctica" },
                    { 13, "TF", "French Southern and Antarctic Lands" },
                    { 14, "AG", "Antigua and Barbuda" },
                    { 15, "AU", "Australia" },
                    { 16, "AT", "Austria" },
                    { 17, "AZ", "Azerbaijan" },
                    { 18, "BI", "Burundi" },
                    { 19, "BE", "Belgium" },
                    { 20, "BJ", "Benin" },
                    { 21, "BF", "Burkina Faso" },
                    { 22, "BD", "Bangladesh" },
                    { 23, "BG", "Bulgaria" },
                    { 24, "BH", "Bahrain" },
                    { 25, "BS", "Bahamas" },
                    { 26, "BA", "Bosnia and Herzegovina" },
                    { 27, "BL", "Saint Barthélemy" },
                    { 28, "SH", "Saint Helena, Ascension and Tristan da Cunha" },
                    { 29, "BY", "Belarus" },
                    { 30, "BZ", "Belize" },
                    { 31, "BM", "Bermuda" },
                    { 32, "BO", "Bolivia" },
                    { 33, "BQ", "Caribbean Netherlands" },
                    { 34, "BR", "Brazil" },
                    { 35, "BB", "Barbados" },
                    { 36, "BN", "Brunei" },
                    { 37, "BT", "Bhutan" },
                    { 38, "BV", "Bouvet Island" },
                    { 39, "BW", "Botswana" },
                    { 40, "CF", "Central African Republic" },
                    { 41, "CA", "Canada" },
                    { 42, "CC", "Cocos (Keeling) Islands" },
                    { 43, "CH", "Switzerland" },
                    { 44, "CL", "Chile" },
                    { 45, "CN", "China" },
                    { 46, "CI", "Ivory Coast" },
                    { 47, "CM", "Cameroon" },
                    { 48, "CD", "DR Congo" },
                    { 49, "CG", "Congo" },
                    { 50, "CK", "Cook Islands" },
                    { 51, "CO", "Colombia" },
                    { 52, "KM", "Comoros" },
                    { 53, "CV", "Cape Verde" },
                    { 54, "CR", "Costa Rica" },
                    { 55, "CU", "Cuba" },
                    { 56, "CW", "Curaçao" },
                    { 57, "CX", "Christmas Island" },
                    { 58, "KY", "Cayman Islands" },
                    { 59, "CY", "Cyprus" },
                    { 60, "CZ", "Czechia" },
                    { 61, "DE", "Germany" },
                    { 62, "DJ", "Djibouti" },
                    { 63, "DM", "Dominica" },
                    { 64, "DK", "Denmark" },
                    { 65, "DO", "Dominican Republic" },
                    { 66, "DZ", "Algeria" },
                    { 67, "EC", "Ecuador" },
                    { 68, "EG", "Egypt" },
                    { 69, "ER", "Eritrea" },
                    { 70, "EH", "Western Sahara" },
                    { 71, "ES", "Spain" },
                    { 72, "EE", "Estonia" },
                    { 73, "ET", "Ethiopia" },
                    { 74, "FI", "Finland" },
                    { 75, "FJ", "Fiji" },
                    { 76, "FK", "Falkland Islands" },
                    { 77, "FR", "France" },
                    { 78, "FO", "Faroe Islands" },
                    { 79, "FM", "Micronesia" },
                    { 80, "GA", "Gabon" },
                    { 81, "GB", "United Kingdom" },
                    { 82, "GE", "Georgia" },
                    { 83, "GG", "Guernsey" },
                    { 84, "GH", "Ghana" },
                    { 85, "GI", "Gibraltar" },
                    { 86, "GN", "Guinea" },
                    { 87, "GP", "Guadeloupe" },
                    { 88, "GM", "Gambia" },
                    { 89, "GW", "Guinea-Bissau" },
                    { 90, "GQ", "Equatorial Guinea" },
                    { 91, "GR", "Greece" },
                    { 92, "GD", "Grenada" },
                    { 93, "GL", "Greenland" },
                    { 94, "GT", "Guatemala" },
                    { 95, "GF", "French Guiana" },
                    { 96, "GU", "Guam" },
                    { 97, "GY", "Guyana" },
                    { 98, "HK", "Hong Kong" },
                    { 99, "HM", "Heard Island and McDonald Islands" },
                    { 100, "HN", "Honduras" },
                    { 101, "HR", "Croatia" },
                    { 102, "HT", "Haiti" },
                    { 103, "HU", "Hungary" },
                    { 104, "ID", "Indonesia" },
                    { 105, "IM", "Isle of Man" },
                    { 106, "IN", "India" },
                    { 107, "IO", "British Indian Ocean Territory" },
                    { 108, "IE", "Ireland" },
                    { 109, "IR", "Iran" },
                    { 110, "IQ", "Iraq" },
                    { 111, "IS", "Iceland" },
                    { 112, "IL", "Israel" },
                    { 113, "IT", "Italy" },
                    { 114, "JM", "Jamaica" },
                    { 115, "JE", "Jersey" },
                    { 116, "JO", "Jordan" },
                    { 117, "JP", "Japan" },
                    { 118, "KZ", "Kazakhstan" },
                    { 119, "KE", "Kenya" },
                    { 120, "KG", "Kyrgyzstan" },
                    { 121, "KH", "Cambodia" },
                    { 122, "KI", "Kiribati" },
                    { 123, "KN", "Saint Kitts and Nevis" },
                    { 124, "KR", "South Korea" },
                    { 125, "XK", "Kosovo" },
                    { 126, "KW", "Kuwait" },
                    { 127, "LA", "Laos" },
                    { 128, "LB", "Lebanon" },
                    { 129, "LR", "Liberia" },
                    { 130, "LY", "Libya" },
                    { 131, "LC", "Saint Lucia" },
                    { 132, "LI", "Liechtenstein" },
                    { 133, "LK", "Sri Lanka" },
                    { 134, "LS", "Lesotho" },
                    { 135, "LT", "Lithuania" },
                    { 136, "LU", "Luxembourg" },
                    { 137, "LV", "Latvia" },
                    { 138, "MO", "Macau" },
                    { 139, "MF", "Saint Martin" },
                    { 140, "MA", "Morocco" },
                    { 141, "MC", "Monaco" },
                    { 142, "MD", "Moldova" },
                    { 143, "MG", "Madagascar" },
                    { 144, "MV", "Maldives" },
                    { 145, "MX", "Mexico" },
                    { 146, "MH", "Marshall Islands" },
                    { 147, "MK", "North Macedonia" },
                    { 148, "ML", "Mali" },
                    { 149, "MT", "Malta" },
                    { 150, "MM", "Myanmar" },
                    { 151, "ME", "Montenegro" },
                    { 152, "MN", "Mongolia" },
                    { 153, "MP", "Northern Mariana Islands" },
                    { 154, "MZ", "Mozambique" },
                    { 155, "MR", "Mauritania" },
                    { 156, "MS", "Montserrat" },
                    { 157, "MQ", "Martinique" },
                    { 158, "MU", "Mauritius" },
                    { 159, "MW", "Malawi" },
                    { 160, "MY", "Malaysia" },
                    { 161, "YT", "Mayotte" },
                    { 162, "NA", "Namibia" },
                    { 163, "NC", "New Caledonia" },
                    { 164, "NE", "Niger" },
                    { 165, "NF", "Norfolk Island" },
                    { 166, "NG", "Nigeria" },
                    { 167, "NI", "Nicaragua" },
                    { 168, "NU", "Niue" },
                    { 169, "NL", "Netherlands" },
                    { 170, "NO", "Norway" },
                    { 171, "NP", "Nepal" },
                    { 172, "NR", "Nauru" },
                    { 173, "NZ", "New Zealand" },
                    { 174, "OM", "Oman" },
                    { 175, "PK", "Pakistan" },
                    { 176, "PA", "Panama" },
                    { 177, "PN", "Pitcairn Islands" },
                    { 178, "PE", "Peru" },
                    { 179, "PH", "Philippines" },
                    { 180, "PW", "Palau" },
                    { 181, "PG", "Papua New Guinea" },
                    { 182, "PL", "Poland" },
                    { 183, "PR", "Puerto Rico" },
                    { 184, "KP", "North Korea" },
                    { 185, "PT", "Portugal" },
                    { 186, "PY", "Paraguay" },
                    { 187, "PS", "Palestine" },
                    { 188, "PF", "French Polynesia" },
                    { 189, "QA", "Qatar" },
                    { 190, "RE", "Réunion" },
                    { 191, "RO", "Romania" },
                    { 192, "RU", "Russia" },
                    { 193, "RW", "Rwanda" },
                    { 194, "SA", "Saudi Arabia" },
                    { 195, "SD", "Sudan" },
                    { 196, "SN", "Senegal" },
                    { 197, "SG", "Singapore" },
                    { 198, "GS", "South Georgia" },
                    { 199, "SJ", "Svalbard and Jan Mayen" },
                    { 200, "SB", "Solomon Islands" },
                    { 201, "SL", "Sierra Leone" },
                    { 202, "SV", "El Salvador" },
                    { 203, "SM", "San Marino" },
                    { 204, "SO", "Somalia" },
                    { 205, "PM", "Saint Pierre and Miquelon" },
                    { 206, "RS", "Serbia" },
                    { 207, "SS", "South Sudan" },
                    { 208, "ST", "São Tomé and Príncipe" },
                    { 209, "SR", "Suriname" },
                    { 210, "SK", "Slovakia" },
                    { 211, "SI", "Slovenia" },
                    { 212, "SE", "Sweden" },
                    { 213, "SZ", "Eswatini" },
                    { 214, "SX", "Sint Maarten" },
                    { 215, "SC", "Seychelles" },
                    { 216, "SY", "Syria" },
                    { 217, "TC", "Turks and Caicos Islands" },
                    { 218, "TD", "Chad" },
                    { 219, "TG", "Togo" },
                    { 220, "TH", "Thailand" },
                    { 221, "TJ", "Tajikistan" },
                    { 222, "TK", "Tokelau" },
                    { 223, "TM", "Turkmenistan" },
                    { 224, "TL", "Timor-Leste" },
                    { 225, "TO", "Tonga" },
                    { 226, "TT", "Trinidad and Tobago" },
                    { 227, "TN", "Tunisia" },
                    { 228, "TR", "Türkiye" },
                    { 229, "TV", "Tuvalu" },
                    { 230, "TW", "Taiwan" },
                    { 231, "TZ", "Tanzania" },
                    { 232, "UG", "Uganda" },
                    { 233, "UA", "Ukraine" },
                    { 234, "UM", "United States Minor Outlying Islands" },
                    { 235, "UY", "Uruguay" },
                    { 236, "US", "United States" },
                    { 237, "UZ", "Uzbekistan" },
                    { 238, "VA", "Vatican City" },
                    { 239, "VC", "Saint Vincent and the Grenadines" },
                    { 240, "VE", "Venezuela" },
                    { 241, "VG", "British Virgin Islands" },
                    { 242, "VI", "United States Virgin Islands" },
                    { 243, "VN", "Vietnam" },
                    { 244, "VU", "Vanuatu" },
                    { 245, "WF", "Wallis and Futuna" },
                    { 246, "WS", "Samoa" },
                    { 247, "YE", "Yemen" },
                    { 248, "ZA", "South Africa" },
                    { 249, "ZM", "Zambia" },
                    { 250, "ZW", "Zimbabwe" }
                });

            migrationBuilder.InsertData(
                table: "PaymentMethods",
                columns: new[] { "Id", "PaymentCode", "PaymentMethodType", "PaymentName", "isActive" },
                values: new object[,]
                {
                    { 1, "COD", 1, "Thanh toán khi nhận hàng (COD)", true },
                    { 2, "VNPAY", 2, "VNPay", true },
                    { 3, "MOMO", 2, "MoMo", false },
                    { 4, "CASH", 4, "Tiền mặt tại quầy", true },
                    { 5, "BANK_TRANSFER", 3, "Chuyển khoản tại quầy", true },
                    { 6, "EXCHANGE_CREDIT", 5, "Bù trừ hàng đổi tại quầy", true },
                    { 7, "PAY_AT_STORE", 6, "Trả tiền khi nhận tại cửa hàng", true },
                    { 8, "RESERVATION_DEPOSIT", 7, "Trừ cọc đặt bàn", true }
                });

            migrationBuilder.InsertData(
                table: "ReportTargets",
                columns: new[] { "Id", "TargetName" },
                values: new object[,]
                {
                    { 1, "Bình luận" },
                    { 2, "Sản phẩm" },
                    { 3, "Tin nhắn hỗ trợ" }
                });

            migrationBuilder.InsertData(
                table: "Roles",
                columns: new[] { "Id", "RoleName" },
                values: new object[,]
                {
                    { 1, "Admin" },
                    { 3, "Customer" },
                    { 4, "Warehouse" },
                    { 5, "Cashier" },
                    { 6, "StoreManager" },
                    { 7, "Accountant" },
                    { 8, "Kitchen" },
                    { 9, "Waiter" }
                });

            migrationBuilder.InsertData(
                table: "ShipmentProviders",
                columns: new[] { "Id", "IsActive", "ShipmentProviderCode", "ShipmentProviderName" },
                values: new object[,]
                {
                    { 1, true, "GHN", "Giao Hàng Nhanh" },
                    { 2, false, "GHTK", "Giao Hàng Tiết Kiệm" },
                    { 3, true, "EasyPost", "EasyPost (quốc tế)" },
                    { 4, false, "Lalamove", "Lalamove (giao nhanh nội thành)" }
                });

            migrationBuilder.InsertData(
                table: "ShippingMethods",
                columns: new[] { "Id", "Description", "IsActive", "IsDefault", "MaxDeliveryDates", "MaxDistance", "Name", "ShipmentMethodType" },
                values: new object[,]
                {
                    { 1, "Giao hàng tiết kiệm", true, true, 5, null, "Tiết kiệm", 0 },
                    { 2, "Giao hàng nhanh", true, false, 2, null, "Giao nhanh", 2 },
                    { 3, "Giao hỏa tốc trong ngày", true, false, 1, 20, "Hỏa tốc", 1 },
                    { 4, "Khách đến cửa hàng nhận hàng", true, false, 0, null, "Nhận tại cửa hàng", 5 }
                });

            migrationBuilder.InsertData(
                table: "Product",
                columns: new[] { "Id", "BrandId", "CategoryID", "ChangeOfMindReturnable", "Description", "IsActive", "ProductName", "ProductType", "StockTracking", "TaxCategoryId" },
                values: new object[,]
                {
                    { 1, null, 1, true, "Apple iPhone 15", true, "iPhone 15", 0, 0, null },
                    { 2, null, 1, true, "Samsung Galaxy S24", true, "Samsung Galaxy S24", 0, 0, null },
                    { 3, null, 2, true, "Apple MacBook Air M3", true, "MacBook Air M3", 0, 0, null }
                });

            migrationBuilder.InsertData(
                table: "User",
                columns: new[] { "Id", "AvatarPublicId", "AvatarUrl", "CreatedAt", "DeletedAt", "DeletionBlockedNotifiedAt", "DeletionReason", "DeletionReminderSentAt", "DeletionRequestedAt", "DeletionScheduledAt", "Email", "EmailConfirmedAt", "FullName", "HashedPassword", "LockReason", "LockedAt", "LockedByUserId", "PendingEmail", "PhoneNumber", "PhoneVerifiedAt", "RoleID", "SecurityStamp", "UpdatedAt", "UserName" },
                values: new object[,]
                {
                    { 1, null, null, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, null, null, null, null, "admin@gmail.com", null, null, "!", null, null, null, null, null, null, 1, null, null, "admin" },
                    { 2, null, null, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, null, null, null, null, "customer02@gmail.com", null, null, "!", null, null, null, null, null, null, 3, null, null, "customer02" },
                    { 3, null, null, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), null, null, null, null, null, null, "minh@gmail.com", null, null, "!", null, null, null, null, null, null, 3, null, null, "minh" }
                });

            migrationBuilder.InsertData(
                table: "Warehouse",
                columns: new[] { "Id", "AcceptsOnlineOrders", "AddressDetail", "City", "ContactPhone", "CountryId", "GeocodedAt", "GeocodingAccuracy", "GeocodingConfidence", "GeocodingProvider", "GeocodingSource", "IsActive", "Latitude", "Longitude", "PostalCode", "ProvinceId", "StateProvince", "WardId", "WarehouseName" },
                values: new object[,]
                {
                    { 1, true, "Quận 7, TP. Hồ Chí Minh", null, null, 243, null, null, null, null, null, true, null, null, null, null, null, null, "Kho Hồ Chí Minh" },
                    { 2, true, "Cầu Giấy, Hà Nội", null, null, 243, null, null, null, null, null, true, null, null, null, null, null, null, "Kho Hà Nội" }
                });

            migrationBuilder.InsertData(
                table: "Cart",
                columns: new[] { "Id", "CreatedAt", "UpdatedAt", "UserID" },
                values: new object[] { 1, new DateTime(2026, 8, 15, 10, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2026, 8, 18, 9, 0, 0, 0, DateTimeKind.Unspecified), 3 });

            migrationBuilder.InsertData(
                table: "Order",
                columns: new[] { "Id", "AddOnAmount", "AssistedByStoreId", "AssistedByUserId", "CodFeeAmount", "CodFeeFixedAmount", "CodFeePerMille", "CompletedAt", "CreatedAt", "Currency", "CustomerNote", "CustomerReceivedAt", "DeliveredAt", "DiscountAmount", "FulfilmentMethod", "HolidaySurchargeAmount", "HolidaySurchargePercent", "LoyaltyDiscountAmount", "LoyaltyPointValue", "LoyaltyPointsUsed", "OrderFulfillmentStatus", "OrderReturnStatus", "PaymentExpiresAt", "PaymentStatus", "PickupStoreId", "PromotionEvaluationJson", "ReceiverName", "ReceiverPhone", "SalesChannel", "ServiceChargeAmount", "ServiceChargePercent", "ShippingAddress", "ShippingAddressDetail", "ShippingCity", "ShippingCountryId", "ShippingFee", "ShippingInsuranceSelected", "ShippingMethodId", "ShippingPostalCode", "ShippingProvinceName", "ShippingStateProvince", "ShippingWardName", "StoreId", "SubTotal", "TotalAmount", "UpdatedAt", "UserAddressLatitude", "UserAddressLongitude", "UserID" },
                values: new object[,]
                {
                    { 1, 0m, null, null, 0m, 0m, 0, null, new DateTime(2026, 8, 18, 9, 0, 0, 0, DateTimeKind.Unspecified), "VND", null, null, null, 0m, 0, 0m, 0, 0m, 0, 0, 0, 0, null, 0, null, null, "Nguyễn Minh", "0900000001", 0, 0m, 0, "123 Nguyễn Hữu Thọ, Quận 7, TP. Hồ Chí Minh", "123 Nguyễn Hữu Thọ, Quận 7", "Ho Chi Minh City", 243, 30000m, false, 1, "700000", "Hồ Chí Minh", "Ho Chi Minh", null, null, 18990000m, 19020000m, new DateTime(2026, 8, 18, 9, 0, 0, 0, DateTimeKind.Unspecified), null, null, 3 },
                    { 2, 0m, null, null, 0m, 0m, 0, null, new DateTime(2026, 8, 17, 14, 0, 0, 0, DateTimeKind.Unspecified), "VND", null, null, null, 500000m, 0, 0m, 0, 0m, 0, 0, 1, 0, null, 1, null, null, "Nguyễn Minh", "0900000001", 0, 0m, 0, "123 Nguyễn Hữu Thọ, Quận 7, TP. Hồ Chí Minh", "123 Nguyễn Hữu Thọ, Quận 7", "Ho Chi Minh City", 243, 30000m, false, 1, "700000", "Hồ Chí Minh", "Ho Chi Minh", null, null, 17990000m, 17520000m, new DateTime(2026, 8, 17, 14, 30, 0, 0, DateTimeKind.Unspecified), null, null, 3 }
                });

            migrationBuilder.InsertData(
                table: "ProductOptions",
                columns: new[] { "Id", "OptionName", "OptionTemplateId", "ProductID", "SortOrder" },
                values: new object[,]
                {
                    { 1, "Màu sắc", null, 1, 0 },
                    { 2, "Dung lượng", null, 1, 0 },
                    { 3, "Màu sắc", null, 2, 0 },
                    { 4, "Dung lượng", null, 2, 0 },
                    { 5, "RAM", null, 3, 0 },
                    { 6, "Dung lượng", null, 3, 0 }
                });

            migrationBuilder.InsertData(
                table: "ProductVariants",
                columns: new[] { "Id", "Barcode", "IsActive", "IsRequiredSeparateParcel", "Price", "ProductID", "SKU", "SoldQuantity" },
                values: new object[,]
                {
                    { 1, null, true, false, 18990000m, 1, "IP15-BLK-128", 15 },
                    { 2, null, true, false, 20990000m, 1, "IP15-BLU-256", 8 },
                    { 3, null, true, false, 17990000m, 2, "S24-BLK-128", 12 },
                    { 4, null, true, false, 19490000m, 2, "S24-PUR-256", 5 },
                    { 5, null, true, false, 25990000m, 3, "MBA-M3-8-256", 4 }
                });

            migrationBuilder.InsertData(
                table: "UserAddress",
                columns: new[] { "Id", "AddressDetail", "City", "CountryId", "GeocodedAt", "GeocodingAccuracy", "GeocodingConfidence", "GeocodingProvider", "GeocodingSource", "IsDefault", "Latitude", "Longitude", "PostalCode", "ProvinceId", "ProvinceName", "ReceiverName", "ReceiverPhone", "StateProvince", "UserId", "WardId", "WardName" },
                values: new object[,]
                {
                    { 1, "123 Nguyễn Hữu Thọ, Quận 7", "Ho Chi Minh City", 243, null, null, null, null, null, true, null, null, "700000", null, "Hồ Chí Minh", "Nguyễn Minh", "0900000001", "Ho Chi Minh", 3, null, "" },
                    { 2, "25 Cầu Giấy, Hà Nội", "Ha Noi", 243, null, null, null, null, null, false, null, null, "100000", null, "Hà Nội", "Nguyễn Minh", "0900000001", "Ha Noi", 3, null, "" }
                });

            migrationBuilder.InsertData(
                table: "CartItem",
                columns: new[] { "Id", "CartID", "ModifierKey", "ProductVariantID", "Quantity" },
                values: new object[,]
                {
                    { 1, 1, "", 1, 2 },
                    { 2, 1, "", 5, 1 }
                });

            migrationBuilder.InsertData(
                table: "OptionVariants",
                columns: new[] { "Id", "OptionTemplateValueId", "ProductOptionID", "SortOrder", "Value" },
                values: new object[,]
                {
                    { 1, null, 1, 0, "Đen" },
                    { 2, null, 1, 0, "Xanh" },
                    { 3, null, 2, 0, "128GB" },
                    { 4, null, 2, 0, "256GB" },
                    { 5, null, 3, 0, "Đen" },
                    { 6, null, 3, 0, "Tím" },
                    { 7, null, 4, 0, "128GB" },
                    { 8, null, 4, 0, "256GB" },
                    { 9, null, 5, 0, "8GB" },
                    { 10, null, 5, 0, "16GB" },
                    { 11, null, 6, 0, "256GB" },
                    { 12, null, 6, 0, "512GB" }
                });

            migrationBuilder.InsertData(
                table: "OrderItem",
                columns: new[] { "Id", "AddOnParentOrderItemId", "AfterSalesDeadline", "CancelledQuantity", "CodFeeAmount", "CustomerNote", "DeliveredAt", "GiftPromotionId", "HolidaySurchargeAmount", "IsAddOnMaterial", "IsGift", "LoyaltyDiscountAmount", "OptionsSnapshotJson", "OrderID", "OrderProductDiscountAmount", "OrderShippingDiscountAmount", "ProductDiscountAmount", "ProductNameSnapshot", "ProductVariantID", "Quantity", "ReceiptConfirmedAt", "ReceiptStatus", "ReturnedQuantity", "ServiceChargeAmount", "ShippingDiscountAmount", "ShippingFeeAmount", "SkuSnapshot", "StockTracking", "UnitPrice", "WarehouseId" },
                values: new object[,]
                {
                    { 1, null, null, 0, 0m, null, null, null, 0m, false, false, 0m, null, 1, 0m, 0m, 0m, null, 1, 1, null, 0, 0, 0m, 0m, 0m, null, 0, 18990000m, 1 },
                    { 2, null, null, 0, 0m, null, null, null, 0m, false, false, 0m, null, 2, 0m, 0m, 0m, null, 3, 1, null, 0, 0, 0m, 0m, 0m, null, 0, 17990000m, 2 }
                });

            migrationBuilder.InsertData(
                table: "Payments",
                columns: new[] { "Id", "AfterSaleId", "Amount", "CreatedAt", "LastReconcileResult", "NextReconcileAt", "OrderId", "PaidAt", "PaymentMethodId", "PaymentStatus", "ProviderTransactionId", "Purpose", "ReconcileAttempts", "ReconcileReviewRequiredAt" },
                values: new object[,]
                {
                    { 1, null, 19020000m, new DateTime(2026, 8, 18, 9, 0, 0, 0, DateTimeKind.Unspecified), null, null, 1, null, 1, 0, null, 0, 0, null },
                    { 2, null, 17520000m, new DateTime(2026, 8, 17, 14, 0, 0, 0, DateTimeKind.Unspecified), null, null, 2, new DateTime(2026, 8, 17, 14, 10, 0, 0, DateTimeKind.Unspecified), 2, 1, "VNPAY-SEED-0001", 0, 0, null }
                });

            migrationBuilder.InsertData(
                table: "ProductImage",
                columns: new[] { "Id", "DisplayOrder", "ImageUrl", "IsPrimary", "ProductID", "ProductVariantID", "PublicId" },
                values: new object[,]
                {
                    { 1, 1, "https://placehold.co/600x600?text=iPhone+15", true, 1, 1, "seed/iphone15" },
                    { 2, 1, "https://placehold.co/600x600?text=Galaxy+S24", true, 2, 3, "seed/galaxy-s24" },
                    { 3, 1, "https://placehold.co/600x600?text=MacBook+Air+M3", true, 3, 5, "seed/macbook-air-m3" }
                });

            migrationBuilder.InsertData(
                table: "Stock",
                columns: new[] { "Id", "CreatedAt", "OnHand", "ProductVariantID", "ReservedQuantity", "UpdatedAt", "WarehouseID" },
                values: new object[,]
                {
                    { 1, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), 50, 1, 5, null, 1 },
                    { 2, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), 30, 2, 2, null, 1 },
                    { 3, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), 25, 3, 3, null, 2 },
                    { 4, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), 15, 4, 1, null, 2 },
                    { 5, new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), 10, 5, 0, null, 1 }
                });

            migrationBuilder.InsertData(
                table: "ProductVariantValues",
                columns: new[] { "Id", "OptionValueID", "ProductVariantID" },
                values: new object[,]
                {
                    { 1, 1, 1 },
                    { 2, 3, 1 },
                    { 3, 2, 2 },
                    { 4, 4, 2 },
                    { 5, 5, 3 },
                    { 6, 7, 3 },
                    { 7, 6, 4 },
                    { 8, 8, 4 },
                    { 9, 9, 5 },
                    { 10, 11, 5 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AddOnPackagingOverrides_AddOnId_ProductId",
                table: "AddOnPackagingOverrides",
                columns: new[] { "AddOnId", "ProductId" },
                unique: true,
                filter: "[ProductId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AddOnPackagingOverrides_AddOnId_ProductVariantId",
                table: "AddOnPackagingOverrides",
                columns: new[] { "AddOnId", "ProductVariantId" },
                unique: true,
                filter: "[ProductVariantId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AddOnPackagingOverrides_ProductId",
                table: "AddOnPackagingOverrides",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_AddOnPackagingOverrides_ProductVariantId",
                table: "AddOnPackagingOverrides",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleChargeLines_AfterSaleId",
                table: "AfterSaleChargeLines",
                column: "AfterSaleId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleChargeLines_IdempotencyKey",
                table: "AfterSaleChargeLines",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleChargeLines_PaymentId",
                table: "AfterSaleChargeLines",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleExchangeAddOns_AddOnId",
                table: "AfterSaleExchangeAddOns",
                column: "AddOnId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleExchangeAddOns_ExchangeItemId",
                table: "AfterSaleExchangeAddOns",
                column: "ExchangeItemId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleImages_AfterSaleId",
                table: "AfterSaleImages",
                column: "AfterSaleId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSales_OptedWarehouseId",
                table: "AfterSales",
                column: "OptedWarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSales_OrderId",
                table: "AfterSales",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSales_UserId",
                table: "AfterSales",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesExchangeItem_AfterSalesId",
                table: "AfterSalesExchangeItem",
                column: "AfterSalesId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesExchangeItem_ProductVariantId",
                table: "AfterSalesExchangeItem",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleShippingVariances_AfterSaleId_Kind",
                table: "AfterSaleShippingVariances",
                columns: new[] { "AfterSaleId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleShippingVariances_CreatedAt",
                table: "AfterSaleShippingVariances",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSaleShippingVariances_IdempotencyKey",
                table: "AfterSaleShippingVariances",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesItem_AfterSalesId",
                table: "AfterSalesItem",
                column: "AfterSalesId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesItem_ProductVariantId",
                table: "AfterSalesItem",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_Attributes_Name",
                table: "Attributes",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransferNotifications_Provider_ProviderTransactionId",
                table: "BankTransferNotifications",
                columns: new[] { "Provider", "ProviderTransactionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankTransferNotifications_Status_Code",
                table: "BankTransferNotifications",
                columns: new[] { "Status", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_Brands_BrandName",
                table: "Brands",
                column: "BrandName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BusinessSettingChanges_Key_ChangedAt",
                table: "BusinessSettingChanges",
                columns: new[] { "Key", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_BusinessSettings_Key",
                table: "BusinessSettings",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampaignImages_CampaignId",
                table: "CampaignImages",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignPromotions_CampaignId",
                table: "CampaignPromotions",
                column: "CampaignId");

            migrationBuilder.CreateIndex(
                name: "IX_CampaignPromotions_PromotionId",
                table: "CampaignPromotions",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_CancellationRequest_OrderId",
                table: "CancellationRequest",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_CancellationRequest_UserID",
                table: "CancellationRequest",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_Cart_UserID",
                table: "Cart",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_CartItem_CartID",
                table: "CartItem",
                column: "CartID");

            migrationBuilder.CreateIndex(
                name: "IX_CartItem_ProductVariantID",
                table: "CartItem",
                column: "ProductVariantID");

            migrationBuilder.CreateIndex(
                name: "IX_CartItemAddOns_AddOnId",
                table: "CartItemAddOns",
                column: "AddOnId");

            migrationBuilder.CreateIndex(
                name: "IX_CartItemAddOns_CartItemId_AddOnId",
                table: "CartItemAddOns",
                columns: new[] { "CartItemId", "AddOnId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CartItemAddOns_ChoiceId",
                table: "CartItemAddOns",
                column: "ChoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_CartItemModifiers_CartItemId_ModifierOptionId",
                table: "CartItemModifiers",
                columns: new[] { "CartItemId", "ModifierOptionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CartItemModifiers_ModifierOptionId",
                table: "CartItemModifiers",
                column: "ModifierOptionId");

            migrationBuilder.CreateIndex(
                name: "IX_Category_TaxCategoryId",
                table: "Category",
                column: "TaxCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_CategoryAttributes_AttributeId",
                table: "CategoryAttributes",
                column: "AttributeId");

            migrationBuilder.CreateIndex(
                name: "IX_CategoryAttributes_CategoryId_AttributeId",
                table: "CategoryAttributes",
                columns: new[] { "CategoryId", "AttributeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CategoryOptionTemplates_CategoryId_OptionTemplateId",
                table: "CategoryOptionTemplates",
                columns: new[] { "CategoryId", "OptionTemplateId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CategoryOptionTemplates_OptionTemplateId",
                table: "CategoryOptionTemplates",
                column: "OptionTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatAttachments_DeletePending_NextDeleteAt",
                table: "ChatAttachments",
                columns: new[] { "DeletePending", "NextDeleteAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ChatAttachments_MessageId",
                table: "ChatAttachments",
                column: "MessageId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_AssignedUserId",
                table: "ChatConversations",
                column: "AssignedUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_CustomerUserId",
                table: "ChatConversations",
                column: "CustomerUserId",
                unique: true,
                filter: "[CustomerUserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChatConversations_StoreId_Status_LastMessageAt",
                table: "ChatConversations",
                columns: new[] { "StoreId", "Status", "LastMessageAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ChatGrants_RoleName_QueueKey",
                table: "ChatGrants",
                columns: new[] { "RoleName", "QueueKey" },
                unique: true,
                filter: "[RoleName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChatGrants_UserId_QueueKey",
                table: "ChatGrants",
                columns: new[] { "UserId", "QueueKey" },
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_ConversationId_ClientKey",
                table: "ChatMessages",
                columns: new[] { "ConversationId", "ClientKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_ConversationId_Id",
                table: "ChatMessages",
                columns: new[] { "ConversationId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_CreatedAt",
                table: "ChatMessages",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_ReplyToMessageId",
                table: "ChatMessages",
                column: "ReplyToMessageId",
                unique: true,
                filter: "[ReplyToMessageId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_SenderUserId",
                table: "ChatMessages",
                column: "SenderUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatParticipants_ConversationId_UserId",
                table: "ChatParticipants",
                columns: new[] { "ConversationId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChatParticipants_UserId",
                table: "ChatParticipants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ChatResolutions_ClosedAt_StaffUserId",
                table: "ChatResolutions",
                columns: new[] { "ClosedAt", "StaffUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_ChatResolutions_ConversationId",
                table: "ChatResolutions",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_CodRefusalResets_UserId_At",
                table: "CodRefusalResets",
                columns: new[] { "UserId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_CodRefusals_OrderId",
                table: "CodRefusals",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CodRefusals_UserId_RecordedAt",
                table: "CodRefusals",
                columns: new[] { "UserId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Comment_ParentCommentId",
                table: "Comment",
                column: "ParentCommentId");

            migrationBuilder.CreateIndex(
                name: "IX_Comment_ProductId_ParentCommentId",
                table: "Comment",
                columns: new[] { "ProductId", "ParentCommentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Comment_UserId",
                table: "Comment",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_CommentImages_CommentId",
                table: "CommentImages",
                column: "CommentId");

            migrationBuilder.CreateIndex(
                name: "IX_CommentLikes_CommentId_UserId",
                table: "CommentLikes",
                columns: new[] { "CommentId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommentLikes_UserId",
                table: "CommentLikes",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Countries_CountryCode",
                table: "Countries",
                column: "CountryCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerInvoiceProfiles_UserId",
                table: "CustomerInvoiceProfiles",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DomainEventOutbox_EventId",
                table: "DomainEventOutbox",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DomainEventOutbox_Status_NextAttemptAt",
                table: "DomainEventOutbox",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_EstimatedShipments_OrderId",
                table: "EstimatedShipments",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimatedShipments_ShipmentProviderId",
                table: "EstimatedShipments",
                column: "ShipmentProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimatedShipments_ShippingMethodId",
                table: "EstimatedShipments",
                column: "ShippingMethodId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimateParcelItems_EstimateParcelId",
                table: "EstimateParcelItems",
                column: "EstimateParcelId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimateParcelItems_ProductId",
                table: "EstimateParcelItems",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimateParcelItems_ProductVariantId",
                table: "EstimateParcelItems",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimateParcels_EstimatedShipmentId",
                table: "EstimateParcels",
                column: "EstimatedShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimateParcels_OrderId",
                table: "EstimateParcels",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_EstimateParcels_WarehouseId",
                table: "EstimateParcels",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_FromCurrency_ToCurrency_EffectiveAt",
                table: "ExchangeRates",
                columns: new[] { "FromCurrency", "ToCurrency", "EffectiveAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvanceEntries_CashMovementId",
                table: "ExpenseAdvanceEntries",
                column: "CashMovementId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvanceEntries_CreatedByUserId",
                table: "ExpenseAdvanceEntries",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvanceEntries_ExpenseAdvanceId_IdempotencyKey",
                table: "ExpenseAdvanceEntries",
                columns: new[] { "ExpenseAdvanceId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvanceEntries_ReversesEntryId",
                table: "ExpenseAdvanceEntries",
                column: "ReversesEntryId",
                unique: true,
                filter: "[ReversesEntryId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvances_AdvancerUserId",
                table: "ExpenseAdvances",
                column: "AdvancerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvances_QuickPurchaseId",
                table: "ExpenseAdvances",
                column: "QuickPurchaseId");

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvances_QuickPurchasePaymentId",
                table: "ExpenseAdvances",
                column: "QuickPurchasePaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvances_Status_CreatedAt",
                table: "ExpenseAdvances",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseAdvances_WarehouseId",
                table: "ExpenseAdvances",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_FailedDeliveryActions_OrderId",
                table: "FailedDeliveryActions",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_FailedDeliveryActions_OrderId_Resolved",
                table: "FailedDeliveryActions",
                columns: new[] { "OrderId", "Action" },
                unique: true,
                filter: "[Action] = 3");

            migrationBuilder.CreateIndex(
                name: "IX_FailedDeliveryActions_ShipmentId_Action",
                table: "FailedDeliveryActions",
                columns: new[] { "ShipmentId", "Action" },
                unique: true,
                filter: "[Action] = 2");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptLines_ExcessStatus",
                table: "GoodsReceiptLines",
                column: "ExcessStatus");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptLines_GoodsReceiptId",
                table: "GoodsReceiptLines",
                column: "GoodsReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptLines_PurchaseOrderLineId",
                table: "GoodsReceiptLines",
                column: "PurchaseOrderLineId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_PurchaseOrderId_IdempotencyKey",
                table: "GoodsReceipts",
                columns: new[] { "PurchaseOrderId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_PurchaseOrderId_Number",
                table: "GoodsReceipts",
                columns: new[] { "PurchaseOrderId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryTransaction_OrderID",
                table: "InventoryTransaction",
                column: "OrderID");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryTransaction_StockID",
                table: "InventoryTransaction",
                column: "StockID");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryTransaction_Type_CreatedAt",
                table: "InventoryTransaction",
                columns: new[] { "Type", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceIssuerDocuments_ProfileId_Kind",
                table: "InvoiceIssuerDocuments",
                columns: new[] { "ProfileId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceIssuerProfileRevisions_ProfileId_Status",
                table: "InvoiceIssuerProfileRevisions",
                columns: new[] { "ProfileId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceIssuerProfiles_Default",
                table: "InvoiceIssuerProfiles",
                column: "StoreId",
                unique: true,
                filter: "[StoreId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceIssuerProfiles_StoreId",
                table: "InvoiceIssuerProfiles",
                column: "StoreId",
                unique: true,
                filter: "[StoreId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LowStockAlertLogs_WarehouseId_Day",
                table: "LowStockAlertLogs",
                columns: new[] { "WarehouseId", "Day" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyAccounts_UserId",
                table: "LoyaltyAccounts",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointEntries_OrderId_Kind",
                table: "LoyaltyPointEntries",
                columns: new[] { "OrderId", "Kind" },
                unique: true,
                filter: "[PaymentRefundId] IS NULL AND [OrderId] IS NOT NULL AND [SourceKey] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointEntries_PaymentRefundId",
                table: "LoyaltyPointEntries",
                column: "PaymentRefundId",
                unique: true,
                filter: "[PaymentRefundId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointEntries_SourceKey",
                table: "LoyaltyPointEntries",
                column: "SourceKey",
                unique: true,
                filter: "[SourceKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyPointEntries_UserId_OccurredAt",
                table: "LoyaltyPointEntries",
                columns: new[] { "UserId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ModifierGroups_Name",
                table: "ModifierGroups",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModifierOptionIngredients_IngredientVariantId",
                table: "ModifierOptionIngredients",
                column: "IngredientVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_ModifierOptionIngredients_ModifierOptionId_IngredientVariantId",
                table: "ModifierOptionIngredients",
                columns: new[] { "ModifierOptionId", "IngredientVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModifierOptions_ModifierGroupId_Name",
                table: "ModifierOptions",
                columns: new[] { "ModifierGroupId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_DedupKey",
                table: "Notifications",
                column: "DedupKey",
                unique: true,
                filter: "[DedupKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OptionTemplates_Name",
                table: "OptionTemplates",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OptionTemplateValues_OptionTemplateId_Value",
                table: "OptionTemplateValues",
                columns: new[] { "OptionTemplateId", "Value" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OptionVariants_OptionTemplateValueId",
                table: "OptionVariants",
                column: "OptionTemplateValueId");

            migrationBuilder.CreateIndex(
                name: "IX_OptionVariants_ProductOptionID",
                table: "OptionVariants",
                column: "ProductOptionID");

            migrationBuilder.CreateIndex(
                name: "IX_Order_UserID",
                table: "Order",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_OrderAuditEntries_ActorUserId_CreatedAt",
                table: "OrderAuditEntries",
                columns: new[] { "ActorUserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderAuditEntries_OrderId_Id",
                table: "OrderAuditEntries",
                columns: new[] { "OrderId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoiceInfos_OrderId",
                table: "OrderInvoiceInfos",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_AddOnParentOrderItemId",
                table: "OrderItem",
                column: "AddOnParentOrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_OrderID",
                table: "OrderItem",
                column: "OrderID");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_ProductVariantID",
                table: "OrderItem",
                column: "ProductVariantID");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItem_WarehouseId",
                table: "OrderItem",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItemAddOns_AddOnId",
                table: "OrderItemAddOns",
                column: "AddOnId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItemAddOns_OrderItemId",
                table: "OrderItemAddOns",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItemIngredients_IngredientVariantId",
                table: "OrderItemIngredients",
                column: "IngredientVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItemIngredients_OrderItemId_IngredientVariantId",
                table: "OrderItemIngredients",
                columns: new[] { "OrderItemId", "IngredientVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderItemModifiers_ModifierOptionId",
                table: "OrderItemModifiers",
                column: "ModifierOptionId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItemModifiers_OrderItemId_ModifierOptionId",
                table: "OrderItemModifiers",
                columns: new[] { "OrderItemId", "ModifierOptionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderPromotionRewards_OrderPromotionId",
                table: "OrderPromotionRewards",
                column: "OrderPromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPromotionRewards_PromotionRewardId",
                table: "OrderPromotionRewards",
                column: "PromotionRewardId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPromotions_OrderId",
                table: "OrderPromotions",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPromotions_PromotionCouponId",
                table: "OrderPromotions",
                column: "PromotionCouponId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPromotions_PromotionId",
                table: "OrderPromotions",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderPromotions_PromotionVoucherId",
                table: "OrderPromotions",
                column: "PromotionVoucherId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouse_OrderId",
                table: "OrderWarehouse",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouse_WarehouseId",
                table: "OrderWarehouse",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseItem_CheckoutShippingDataId",
                table: "OrderWarehouseItem",
                column: "CheckoutShippingDataId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseItem_OrderItemId",
                table: "OrderWarehouseItem",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseItem_OrderWarehouseId",
                table: "OrderWarehouseItem",
                column: "OrderWarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseItem_ParentOrderWarehouseItemId",
                table: "OrderWarehouseItem",
                column: "ParentOrderWarehouseItemId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseShipmentParcelProviders_OrderWarehouseShipmentParcelId",
                table: "OrderWarehouseShipmentParcelProviders",
                column: "OrderWarehouseShipmentParcelId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseShipmentParcelProviders_OrderWarehouseShipmentProviderId",
                table: "OrderWarehouseShipmentParcelProviders",
                column: "OrderWarehouseShipmentProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseShipmentProviders_OrderWarehouseShipmentId",
                table: "OrderWarehouseShipmentProviders",
                column: "OrderWarehouseShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseShipments_AftersaleId_AfterSalePurpose_OrderWarehouseId",
                table: "OrderWarehouseShipments",
                columns: new[] { "AftersaleId", "AfterSalePurpose", "OrderWarehouseId" },
                unique: true,
                filter: "[AftersaleId] IS NOT NULL AND [AfterSalePurpose] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseShipments_OrderWarehouseId",
                table: "OrderWarehouseShipments",
                column: "OrderWarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderWarehouseShipments_SourceEstimateShipmentId",
                table: "OrderWarehouseShipments",
                column: "SourceEstimateShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_PackagingSpecs_ProductId_Quantity",
                table: "PackagingSpecs",
                columns: new[] { "ProductId", "Quantity" },
                unique: true,
                filter: "[ProductId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PackagingSpecs_ProductVariantId_Quantity",
                table: "PackagingSpecs",
                columns: new[] { "ProductVariantId", "Quantity" },
                unique: true,
                filter: "[ProductVariantId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ParcelItems_OrderWarehouseItemId",
                table: "ParcelItems",
                column: "OrderWarehouseItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ParcelItems_ParcelId",
                table: "ParcelItems",
                column: "ParcelId");

            migrationBuilder.CreateIndex(
                name: "IX_ParcelItems_ProductVariantId",
                table: "ParcelItems",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_Parcels_OrderWarehouseShipmentId",
                table: "Parcels",
                column: "OrderWarehouseShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_PartnerPayments_PurchaseOrderId_PaidAt",
                table: "PartnerPayments",
                columns: new[] { "PurchaseOrderId", "PaidAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Partners_Code",
                table: "Partners",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentManualResolutions_PaymentId",
                table: "PaymentManualResolutions",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefundEvents_IdempotencyKey",
                table: "PaymentRefundEvents",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefundEvents_PaymentRefundId_RecordedAt",
                table: "PaymentRefundEvents",
                columns: new[] { "PaymentRefundId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_AfterSaleId",
                table: "PaymentRefunds",
                column: "AfterSaleId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_IdempotencyKey",
                table: "PaymentRefunds",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_OrderId",
                table: "PaymentRefunds",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_OrderItemId",
                table: "PaymentRefunds",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_PaymentId",
                table: "PaymentRefunds",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_PaymentTransactionId",
                table: "PaymentRefunds",
                column: "PaymentTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_ProviderRequestId",
                table: "PaymentRefunds",
                column: "ProviderRequestId",
                unique: true,
                filter: "[ProviderRequestId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_SourceTransactionId",
                table: "PaymentRefunds",
                column: "SourceTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_Status_CreatedAt",
                table: "PaymentRefunds",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_Status_NextProviderCheckAt",
                table: "PaymentRefunds",
                columns: new[] { "Status", "NextProviderCheckAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_AfterSaleId_Purpose",
                table: "Payments",
                columns: new[] { "AfterSaleId", "Purpose" },
                unique: true,
                filter: "[AfterSaleId] IS NOT NULL AND [Purpose] <> 4");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_OrderId",
                table: "Payments",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_PaymentMethodId",
                table: "Payments",
                column: "PaymentMethodId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_PaymentId",
                table: "PaymentTransactions",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_PhoneOtps_Phone_Purpose_CreatedAt",
                table: "PhoneOtps",
                columns: new[] { "Phone", "Purpose", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PhoneOtps_RequestedByUserId_CreatedAt",
                table: "PhoneOtps",
                columns: new[] { "RequestedByUserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Product_BrandId",
                table: "Product",
                column: "BrandId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_CategoryID",
                table: "Product",
                column: "CategoryID");

            migrationBuilder.CreateIndex(
                name: "IX_Product_TaxCategoryId",
                table: "Product",
                column: "TaxCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductAddOnChoices_AddOnId",
                table: "ProductAddOnChoices",
                column: "AddOnId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductAddOnExclusions_AddOnId",
                table: "ProductAddOnExclusions",
                column: "AddOnId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductAddOnExclusions_ProductId_AddOnId",
                table: "ProductAddOnExclusions",
                columns: new[] { "ProductId", "AddOnId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductAddOns_CategoryId_SortOrder",
                table: "ProductAddOns",
                columns: new[] { "CategoryId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductAddOns_MaterialVariantId",
                table: "ProductAddOns",
                column: "MaterialVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductAddOns_ProductId_SortOrder",
                table: "ProductAddOns",
                columns: new[] { "ProductId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductImage_ProductID",
                table: "ProductImage",
                column: "ProductID");

            migrationBuilder.CreateIndex(
                name: "IX_ProductImage_ProductVariantID",
                table: "ProductImage",
                column: "ProductVariantID");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionRecipeLines_InputVariantId",
                table: "ProductionRecipeLines",
                column: "InputVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionRecipeLines_OutputVariantId_InputVariantId",
                table: "ProductionRecipeLines",
                columns: new[] { "OutputVariantId", "InputVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductModifierGroups_ModifierGroupId",
                table: "ProductModifierGroups",
                column: "ModifierGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductModifierGroups_ProductId_ModifierGroupId",
                table: "ProductModifierGroups",
                columns: new[] { "ProductId", "ModifierGroupId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductOptions_OptionTemplateId",
                table: "ProductOptions",
                column: "OptionTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductOptions_ProductID",
                table: "ProductOptions",
                column: "ProductID");

            migrationBuilder.CreateIndex(
                name: "IX_ProductSpecifications_AttributeId",
                table: "ProductSpecifications",
                column: "AttributeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductSpecifications_ProductId_AttributeId",
                table: "ProductSpecifications",
                columns: new[] { "ProductId", "AttributeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductTags_ProductId",
                table: "ProductTags",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductTags_TagId",
                table: "ProductTags",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantBarcodes_Code",
                table: "ProductVariantBarcodes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantBarcodes_PartnerId",
                table: "ProductVariantBarcodes",
                column: "PartnerId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantBarcodes_ProductVariantId",
                table: "ProductVariantBarcodes",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariants_Barcode",
                table: "ProductVariants",
                column: "Barcode",
                unique: true,
                filter: "[Barcode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariants_ProductID",
                table: "ProductVariants",
                column: "ProductID");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariants_SKU",
                table: "ProductVariants",
                column: "SKU",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantSpecifications_AttributeId",
                table: "ProductVariantSpecifications",
                column: "AttributeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantSpecifications_ProductVariantId_AttributeId",
                table: "ProductVariantSpecifications",
                columns: new[] { "ProductVariantId", "AttributeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantValues_OptionValueID",
                table: "ProductVariantValues",
                column: "OptionValueID");

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantValues_ProductVariantID",
                table: "ProductVariantValues",
                column: "ProductVariantID");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionCoupons_Code",
                table: "PromotionCoupons",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PromotionCoupons_PromotionId",
                table: "PromotionCoupons",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionRewards_ProductId",
                table: "PromotionRewards",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionRewards_ProductVariantId",
                table: "PromotionRewards",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionRewards_PromotionId",
                table: "PromotionRewards",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionRules_PromotionId",
                table: "PromotionRules",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionTargets_CategoryId",
                table: "PromotionTargets",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionTargets_ProductId",
                table: "PromotionTargets",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionTargets_ProductVariantId",
                table: "PromotionTargets",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionTargets_PromotionId",
                table: "PromotionTargets",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionTargets_TagId",
                table: "PromotionTargets",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageEvents_PromotionUsageReservationId",
                table: "PromotionUsageEvents",
                column: "PromotionUsageReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservationItems_OrderItemId",
                table: "PromotionUsageReservationItems",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservationItems_PromotionUsageReservationId_OrderItemId",
                table: "PromotionUsageReservationItems",
                columns: new[] { "PromotionUsageReservationId", "OrderItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservations_OrderId_PromotionId",
                table: "PromotionUsageReservations",
                columns: new[] { "OrderId", "PromotionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservations_PromotionCouponId",
                table: "PromotionUsageReservations",
                column: "PromotionCouponId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservations_PromotionId",
                table: "PromotionUsageReservations",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservations_PromotionVoucherId",
                table: "PromotionUsageReservations",
                column: "PromotionVoucherId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservations_Status",
                table: "PromotionUsageReservations",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionUsageReservations_UserVoucherId",
                table: "PromotionUsageReservations",
                column: "UserVoucherId");

            migrationBuilder.CreateIndex(
                name: "IX_PromotionVouchers_PromotionId",
                table: "PromotionVouchers",
                column: "PromotionId");

            migrationBuilder.CreateIndex(
                name: "IX_Provinces_CountryId",
                table: "Provinces",
                column: "CountryId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseDocuments_PartnerId_Kind_Series_Number",
                table: "PurchaseDocuments",
                columns: new[] { "PartnerId", "Kind", "Series", "Number" },
                unique: true,
                filter: "[Number] IS NOT NULL AND [VoidedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseDocuments_PurchaseOrderId",
                table: "PurchaseDocuments",
                column: "PurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderDispatches_PurchaseOrderId_CreatedAt",
                table: "PurchaseOrderDispatches",
                columns: new[] { "PurchaseOrderId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderDispatches_PurchaseOrderId_IdempotencyKey",
                table: "PurchaseOrderDispatches",
                columns: new[] { "PurchaseOrderId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderLines_ProductVariantId",
                table: "PurchaseOrderLines",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderLines_PurchaseOrderId",
                table: "PurchaseOrderLines",
                column: "PurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_Code",
                table: "PurchaseOrders",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_PartnerId",
                table: "PurchaseOrders",
                column: "PartnerId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_WarehouseId_Status",
                table: "PurchaseOrders",
                columns: new[] { "WarehouseId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseUnits_ProductVariantId_Name",
                table: "PurchaseUnits",
                columns: new[] { "ProductVariantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchaseLines_ProductVariantId",
                table: "QuickPurchaseLines",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchaseLines_QuickPurchaseId_ProductVariantId",
                table: "QuickPurchaseLines",
                columns: new[] { "QuickPurchaseId", "ProductVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchasePayments_CashMovementId",
                table: "QuickPurchasePayments",
                column: "CashMovementId");

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchasePayments_QuickPurchaseId",
                table: "QuickPurchasePayments",
                column: "QuickPurchaseId");

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchases_CreatedByUserId",
                table: "QuickPurchases",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchases_Status_CreatedAt",
                table: "QuickPurchases",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchases_WarehouseId_CreatedAt",
                table: "QuickPurchases",
                columns: new[] { "WarehouseId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QuickPurchases_WarehouseId_IdempotencyKey",
                table: "QuickPurchases",
                columns: new[] { "WarehouseId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rating_ProductID",
                table: "Rating",
                column: "ProductID");

            migrationBuilder.CreateIndex(
                name: "IX_Rating_UserID",
                table: "Rating",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_ReasonTemplates_Purpose_IsActive_SortOrder",
                table: "ReasonTemplates",
                columns: new[] { "Purpose", "IsActive", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ReasonTemplates_Purpose_Title",
                table: "ReasonTemplates",
                columns: new[] { "Purpose", "Title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_FamilyId",
                table: "RefreshTokens",
                column: "FamilyId");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_TokenHash",
                table: "RefreshTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_UserId_ExpiresAt",
                table: "RefreshTokens",
                columns: new[] { "UserId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReplenishmentRequestLines_ProductVariantId",
                table: "ReplenishmentRequestLines",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_ReplenishmentRequestLines_ReplenishmentRequestId_ProductVariantId",
                table: "ReplenishmentRequestLines",
                columns: new[] { "ReplenishmentRequestId", "ProductVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReplenishmentRequests_Status_WarehouseId",
                table: "ReplenishmentRequests",
                columns: new[] { "Status", "WarehouseId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReplenishmentRequests_WarehouseId",
                table: "ReplenishmentRequests",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_ReportReasonTemplates_ReportTargetId_IsActive_SortOrder",
                table: "ReportReasonTemplates",
                columns: new[] { "ReportTargetId", "IsActive", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_Reports_ReportReasonTemplateId",
                table: "Reports",
                column: "ReportReasonTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_Reports_TargetType_TargetId_ReportStatus",
                table: "Reports",
                columns: new[] { "TargetType", "TargetId", "ReportStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoiceAdjustments_Reference",
                table: "SalesInvoiceAdjustments",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoiceAdjustments_SalesInvoiceId_RefundId",
                table: "SalesInvoiceAdjustments",
                columns: new[] { "SalesInvoiceId", "RefundId" },
                unique: true,
                filter: "[RefundId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoiceAdjustments_Status_NextAttemptAt",
                table: "SalesInvoiceAdjustments",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoices_OrderId",
                table: "SalesInvoices",
                column: "OrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoices_Reference",
                table: "SalesInvoices",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SalesInvoices_Status_NextAttemptAt",
                table: "SalesInvoices",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentProviders_ShipmentProviderCode",
                table: "ShipmentProviders",
                column: "ShipmentProviderCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentTrackingEvents_OrderWarehouseShipmentId",
                table: "ShipmentTrackingEvents",
                column: "OrderWarehouseShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Stock_ProductVariantID_WarehouseID",
                table: "Stock",
                columns: new[] { "ProductVariantID", "WarehouseID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stock_WarehouseID",
                table: "Stock",
                column: "WarehouseID");

            migrationBuilder.CreateIndex(
                name: "IX_StockConversions_FromVariantId",
                table: "StockConversions",
                column: "FromVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StockConversions_ToVariantId",
                table: "StockConversions",
                column: "ToVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StockConversions_WarehouseId_CreatedAt",
                table: "StockConversions",
                columns: new[] { "WarehouseId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StockLotExpiryChanges_StockLotId_Id",
                table: "StockLotExpiryChanges",
                columns: new[] { "StockLotId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_StockLotMovements_InventoryTransactionId",
                table: "StockLotMovements",
                column: "InventoryTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_StockLotMovements_StockLotId",
                table: "StockLotMovements",
                column: "StockLotId");

            migrationBuilder.CreateIndex(
                name: "IX_StockLotProducts_ProductId",
                table: "StockLotProducts",
                column: "ProductId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockLots_ProductVariantId",
                table: "StockLots",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StockLots_Remaining_ExpiresAt",
                table: "StockLots",
                columns: new[] { "Remaining", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StockLots_SourceLotId",
                table: "StockLots",
                column: "SourceLotId");

            migrationBuilder.CreateIndex(
                name: "IX_StockLots_WarehouseId_ProductVariantId_Remaining_ExpiresAt",
                table: "StockLots",
                columns: new[] { "WarehouseId", "ProductVariantId", "Remaining", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StockProductionLines_InputVariantId",
                table: "StockProductionLines",
                column: "InputVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StockProductionLines_StockProductionId_InputVariantId",
                table: "StockProductionLines",
                columns: new[] { "StockProductionId", "InputVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockProductions_OutputVariantId",
                table: "StockProductions",
                column: "OutputVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StockProductions_WarehouseId_CreatedAt",
                table: "StockProductions",
                columns: new[] { "WarehouseId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StockProductions_WarehouseId_IdempotencyKey",
                table: "StockProductions",
                columns: new[] { "WarehouseId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockReorderPoints_Product_AllWarehouses",
                table: "StockReorderPoints",
                column: "ProductId",
                unique: true,
                filter: "[ProductId] IS NOT NULL AND [WarehouseId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StockReorderPoints_Variant_AllWarehouses",
                table: "StockReorderPoints",
                column: "ProductVariantId",
                unique: true,
                filter: "[ProductVariantId] IS NOT NULL AND [WarehouseId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StockReorderPoints_WarehouseId_ProductId",
                table: "StockReorderPoints",
                columns: new[] { "WarehouseId", "ProductId" },
                unique: true,
                filter: "[ProductId] IS NOT NULL AND [WarehouseId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StockReorderPoints_WarehouseId_ProductVariantId",
                table: "StockReorderPoints",
                columns: new[] { "WarehouseId", "ProductVariantId" },
                unique: true,
                filter: "[ProductVariantId] IS NOT NULL AND [WarehouseId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StocktakeLines_ProductVariantId",
                table: "StocktakeLines",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StocktakeLines_StocktakeId_ProductVariantId",
                table: "StocktakeLines",
                columns: new[] { "StocktakeId", "ProductVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StocktakeLines_WarehouseId_ProductVariantId",
                table: "StocktakeLines",
                columns: new[] { "WarehouseId", "ProductVariantId" },
                unique: true,
                filter: "[IsOpen] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_StocktakeLotCounts_StocktakeLineId",
                table: "StocktakeLotCounts",
                column: "StocktakeLineId");

            migrationBuilder.CreateIndex(
                name: "IX_Stocktakes_ShiftId",
                table: "Stocktakes",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_Stocktakes_WarehouseId_IdempotencyKey",
                table: "Stocktakes",
                columns: new[] { "WarehouseId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stocktakes_WarehouseId_Status_Id",
                table: "Stocktakes",
                columns: new[] { "WarehouseId", "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_StocktakeShiftProducts_ProductId",
                table: "StocktakeShiftProducts",
                column: "ProductId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferEvents_StockTransferId",
                table: "StockTransferEvents",
                column: "StockTransferId");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferLines_ProductVariantId",
                table: "StockTransferLines",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferLines_StockTransferId_ProductVariantId",
                table: "StockTransferLines",
                columns: new[] { "StockTransferId", "ProductVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferParcels_StockTransferId",
                table: "StockTransferParcels",
                column: "StockTransferId");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferParcels_TrackingCode",
                table: "StockTransferParcels",
                column: "TrackingCode");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_FromWarehouseId",
                table: "StockTransfers",
                column: "FromWarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_ReplenishmentRequestId",
                table: "StockTransfers",
                column: "ReplenishmentRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_Status_FromWarehouseId",
                table: "StockTransfers",
                columns: new[] { "Status", "FromWarehouseId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_Status_ToWarehouseId",
                table: "StockTransfers",
                columns: new[] { "Status", "ToWarehouseId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_ToWarehouseId",
                table: "StockTransfers",
                column: "ToWarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_StockWriteOffLines_ProductVariantId",
                table: "StockWriteOffLines",
                column: "ProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_StockWriteOffLines_StockWriteOffId_ProductVariantId",
                table: "StockWriteOffLines",
                columns: new[] { "StockWriteOffId", "ProductVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockWriteOffs_OrderId",
                table: "StockWriteOffs",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_StockWriteOffs_WarehouseId_CreatedAt",
                table: "StockWriteOffs",
                columns: new[] { "WarehouseId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StockWriteOffs_WarehouseId_IdempotencyKey",
                table: "StockWriteOffs",
                columns: new[] { "WarehouseId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TaxCategories_Code",
                table: "TaxCategories",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_User_DeletionScheduledAt",
                table: "User",
                column: "DeletionScheduledAt",
                filter: "[DeletionScheduledAt] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_User_Email",
                table: "User",
                column: "Email",
                unique: true,
                filter: "[Email] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_User_PhoneNumber",
                table: "User",
                column: "PhoneNumber",
                unique: true,
                filter: "[PhoneNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_User_RoleID",
                table: "User",
                column: "RoleID");

            migrationBuilder.CreateIndex(
                name: "IX_User_UserName",
                table: "User",
                column: "UserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserAddress_CountryId",
                table: "UserAddress",
                column: "CountryId");

            migrationBuilder.CreateIndex(
                name: "IX_UserAddress_UserId",
                table: "UserAddress",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserFavoriteProduct_ProductID",
                table: "UserFavoriteProduct",
                column: "ProductID");

            migrationBuilder.CreateIndex(
                name: "IX_UserFavoriteProduct_UserID",
                table: "UserFavoriteProduct",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_UserNotifications_NotificationId",
                table: "UserNotifications",
                column: "NotificationId");

            migrationBuilder.CreateIndex(
                name: "IX_UserNotifications_UserId",
                table: "UserNotifications",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRanks_RankId",
                table: "UserRanks",
                column: "RankId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRanks_UserId_Current",
                table: "UserRanks",
                column: "UserId",
                unique: true,
                filter: "[ExpiredAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserRanks_UserId_ExpiredAt",
                table: "UserRanks",
                columns: new[] { "UserId", "ExpiredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_UserRatings_ProductId",
                table: "UserRatings",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRatings_UserId",
                table: "UserRatings",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserReports_ReportId_UserId",
                table: "UserReports",
                columns: new[] { "ReportId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserReports_ReportReasonTemplateId",
                table: "UserReports",
                column: "ReportReasonTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_UserReports_UserId",
                table: "UserReports",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_RoleId",
                table: "UserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_UserRoles_UserId_RoleId",
                table: "UserRoles",
                columns: new[] { "UserId", "RoleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserTokens_TokenHash",
                table: "UserTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserTokens_UserId_Purpose",
                table: "UserTokens",
                columns: new[] { "UserId", "Purpose" });

            migrationBuilder.CreateIndex(
                name: "IX_UserVouchers_PromotionVoucherId_UserId",
                table: "UserVouchers",
                columns: new[] { "PromotionVoucherId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserVouchers_UserId",
                table: "UserVouchers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserWarehouses_UserId_WarehouseId",
                table: "UserWarehouses",
                columns: new[] { "UserId", "WarehouseId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserWarehouses_WarehouseId",
                table: "UserWarehouses",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_VariantCosts_ProductVariantId",
                table: "VariantCosts",
                column: "ProductVariantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Wards_ProvinceId",
                table: "Wards",
                column: "ProvinceId");

            migrationBuilder.CreateIndex(
                name: "IX_Warehouse_CountryId",
                table: "Warehouse",
                column: "CountryId");

            migrationBuilder.CreateIndex(
                name: "IX_Warehouse_ProvinceId",
                table: "Warehouse",
                column: "ProvinceId");

            migrationBuilder.CreateIndex(
                name: "IX_Warehouse_WardId",
                table: "Warehouse",
                column: "WardId");

            migrationBuilder.CreateIndex(
                name: "IX_WarehouseShippingMethods_ShippingMethodId",
                table: "WarehouseShippingMethods",
                column: "ShippingMethodId");

            migrationBuilder.CreateIndex(
                name: "IX_WarehouseShippingMethods_WarehouseId_ShippingMethodId",
                table: "WarehouseShippingMethods",
                columns: new[] { "WarehouseId", "ShippingMethodId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WarehouseShippingProviders_ShipmentProviderId",
                table: "WarehouseShippingProviders",
                column: "ShipmentProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_WarehouseShippingProviders_WarehouseId_ShipmentProviderId",
                table: "WarehouseShippingProviders",
                columns: new[] { "WarehouseId", "ShipmentProviderId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WishLists_ProductId",
                table: "WishLists",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_WishLists_UserId",
                table: "WishLists",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AddOnPackagingOverrides");

            migrationBuilder.DropTable(
                name: "AfterSaleChargeLines");

            migrationBuilder.DropTable(
                name: "AfterSaleDeliveryAddressSnapshots");

            migrationBuilder.DropTable(
                name: "AfterSaleExchangeAddOns");

            migrationBuilder.DropTable(
                name: "AfterSaleImages");

            migrationBuilder.DropTable(
                name: "AfterSalePickupAddressSnapshots");

            migrationBuilder.DropTable(
                name: "AfterSaleShippingVariances");

            migrationBuilder.DropTable(
                name: "AfterSalesItem");

            migrationBuilder.DropTable(
                name: "BankTransferNotifications");

            migrationBuilder.DropTable(
                name: "BusinessSettingChanges");

            migrationBuilder.DropTable(
                name: "BusinessSettings");

            migrationBuilder.DropTable(
                name: "CampaignImages");

            migrationBuilder.DropTable(
                name: "CampaignPromotions");

            migrationBuilder.DropTable(
                name: "CancellationRequest");

            migrationBuilder.DropTable(
                name: "CartItemAddOns");

            migrationBuilder.DropTable(
                name: "CartItemModifiers");

            migrationBuilder.DropTable(
                name: "CategoryAttributes");

            migrationBuilder.DropTable(
                name: "CategoryOptionTemplates");

            migrationBuilder.DropTable(
                name: "ChatAttachments");

            migrationBuilder.DropTable(
                name: "ChatGrants");

            migrationBuilder.DropTable(
                name: "ChatParticipants");

            migrationBuilder.DropTable(
                name: "ChatRateCounters");

            migrationBuilder.DropTable(
                name: "ChatResolutions");

            migrationBuilder.DropTable(
                name: "ChatSchedules");

            migrationBuilder.DropTable(
                name: "CodRefusalResets");

            migrationBuilder.DropTable(
                name: "CodRefusals");

            migrationBuilder.DropTable(
                name: "CommentImages");

            migrationBuilder.DropTable(
                name: "CommentLikes");

            migrationBuilder.DropTable(
                name: "CustomerInvoiceProfiles");

            migrationBuilder.DropTable(
                name: "DomainEventOutbox");

            migrationBuilder.DropTable(
                name: "EstimateParcelItems");

            migrationBuilder.DropTable(
                name: "ExchangeRates");

            migrationBuilder.DropTable(
                name: "ExpenseAdvanceEntries");

            migrationBuilder.DropTable(
                name: "FailedDeliveryActions");

            migrationBuilder.DropTable(
                name: "GoodsReceiptLines");

            migrationBuilder.DropTable(
                name: "ImageDeletionJobs");

            migrationBuilder.DropTable(
                name: "InvoiceIssuerDocuments");

            migrationBuilder.DropTable(
                name: "InvoiceIssuerProfileRevisions");

            migrationBuilder.DropTable(
                name: "LowStockAlertLogs");

            migrationBuilder.DropTable(
                name: "LowStockAlertPreferences");

            migrationBuilder.DropTable(
                name: "LoyaltyAccounts");

            migrationBuilder.DropTable(
                name: "LoyaltyPointEntries");

            migrationBuilder.DropTable(
                name: "ModifierOptionIngredients");

            migrationBuilder.DropTable(
                name: "OrderAuditEntries");

            migrationBuilder.DropTable(
                name: "OrderInvoiceInfos");

            migrationBuilder.DropTable(
                name: "OrderItemAddOns");

            migrationBuilder.DropTable(
                name: "OrderItemIngredients");

            migrationBuilder.DropTable(
                name: "OrderItemModifiers");

            migrationBuilder.DropTable(
                name: "OrderPromotionRewards");

            migrationBuilder.DropTable(
                name: "OrderWarehouseShipmentParcelProviders");

            migrationBuilder.DropTable(
                name: "PackagingSpecs");

            migrationBuilder.DropTable(
                name: "ParcelItems");

            migrationBuilder.DropTable(
                name: "ParcelSystemConfigs");

            migrationBuilder.DropTable(
                name: "PartnerPayments");

            migrationBuilder.DropTable(
                name: "PaymentManualResolutions");

            migrationBuilder.DropTable(
                name: "PaymentRefundEvents");

            migrationBuilder.DropTable(
                name: "PhoneOtps");

            migrationBuilder.DropTable(
                name: "ProductAddOnExclusions");

            migrationBuilder.DropTable(
                name: "ProductImage");

            migrationBuilder.DropTable(
                name: "ProductionRecipeLines");

            migrationBuilder.DropTable(
                name: "ProductModifierGroups");

            migrationBuilder.DropTable(
                name: "ProductSpecifications");

            migrationBuilder.DropTable(
                name: "ProductTags");

            migrationBuilder.DropTable(
                name: "ProductVariantBarcodes");

            migrationBuilder.DropTable(
                name: "ProductVariantSpecifications");

            migrationBuilder.DropTable(
                name: "ProductVariantValues");

            migrationBuilder.DropTable(
                name: "PromotionRules");

            migrationBuilder.DropTable(
                name: "PromotionTargets");

            migrationBuilder.DropTable(
                name: "PromotionUsageEvents");

            migrationBuilder.DropTable(
                name: "PromotionUsageReservationItems");

            migrationBuilder.DropTable(
                name: "PurchaseDocuments");

            migrationBuilder.DropTable(
                name: "PurchaseOrderDispatches");

            migrationBuilder.DropTable(
                name: "PurchaseUnits");

            migrationBuilder.DropTable(
                name: "QuickPurchaseLines");

            migrationBuilder.DropTable(
                name: "Rating");

            migrationBuilder.DropTable(
                name: "ReasonTemplates");

            migrationBuilder.DropTable(
                name: "RefreshTokens");

            migrationBuilder.DropTable(
                name: "ReplenishmentRequestLines");

            migrationBuilder.DropTable(
                name: "SalesInvoiceAdjustments");

            migrationBuilder.DropTable(
                name: "ShipmentTrackingEvents");

            migrationBuilder.DropTable(
                name: "ShippingSystemConfigs");

            migrationBuilder.DropTable(
                name: "StockConversions");

            migrationBuilder.DropTable(
                name: "StockLotExpiryChanges");

            migrationBuilder.DropTable(
                name: "StockLotMovements");

            migrationBuilder.DropTable(
                name: "StockLotProducts");

            migrationBuilder.DropTable(
                name: "StockProductionLines");

            migrationBuilder.DropTable(
                name: "StockReorderPoints");

            migrationBuilder.DropTable(
                name: "StocktakeLotCounts");

            migrationBuilder.DropTable(
                name: "StocktakeShiftProducts");

            migrationBuilder.DropTable(
                name: "StockTransferEvents");

            migrationBuilder.DropTable(
                name: "StockTransferLines");

            migrationBuilder.DropTable(
                name: "StockTransferParcels");

            migrationBuilder.DropTable(
                name: "StockWriteOffLines");

            migrationBuilder.DropTable(
                name: "UserAddress");

            migrationBuilder.DropTable(
                name: "UserFavoriteProduct");

            migrationBuilder.DropTable(
                name: "UserNotifications");

            migrationBuilder.DropTable(
                name: "UserRanks");

            migrationBuilder.DropTable(
                name: "UserRatings");

            migrationBuilder.DropTable(
                name: "UserReports");

            migrationBuilder.DropTable(
                name: "UserRoles");

            migrationBuilder.DropTable(
                name: "UserTokens");

            migrationBuilder.DropTable(
                name: "UserWarehouses");

            migrationBuilder.DropTable(
                name: "VariantCosts");

            migrationBuilder.DropTable(
                name: "WarehouseShippingMethods");

            migrationBuilder.DropTable(
                name: "WarehouseShippingProviders");

            migrationBuilder.DropTable(
                name: "WishLists");

            migrationBuilder.DropTable(
                name: "AfterSalesExchangeItem");

            migrationBuilder.DropTable(
                name: "Campaigns");

            migrationBuilder.DropTable(
                name: "ProductAddOnChoices");

            migrationBuilder.DropTable(
                name: "CartItem");

            migrationBuilder.DropTable(
                name: "ChatMessages");

            migrationBuilder.DropTable(
                name: "Comment");

            migrationBuilder.DropTable(
                name: "EstimateParcels");

            migrationBuilder.DropTable(
                name: "ExpenseAdvances");

            migrationBuilder.DropTable(
                name: "GoodsReceipts");

            migrationBuilder.DropTable(
                name: "PurchaseOrderLines");

            migrationBuilder.DropTable(
                name: "InvoiceIssuerProfiles");

            migrationBuilder.DropTable(
                name: "ModifierOptions");

            migrationBuilder.DropTable(
                name: "OrderPromotions");

            migrationBuilder.DropTable(
                name: "PromotionRewards");

            migrationBuilder.DropTable(
                name: "OrderWarehouseShipmentProviders");

            migrationBuilder.DropTable(
                name: "OrderWarehouseItem");

            migrationBuilder.DropTable(
                name: "Parcels");

            migrationBuilder.DropTable(
                name: "PaymentRefunds");

            migrationBuilder.DropTable(
                name: "ProductionRecipes");

            migrationBuilder.DropTable(
                name: "Attributes");

            migrationBuilder.DropTable(
                name: "OptionVariants");

            migrationBuilder.DropTable(
                name: "Tags");

            migrationBuilder.DropTable(
                name: "PromotionUsageReservations");

            migrationBuilder.DropTable(
                name: "ReplenishmentRequests");

            migrationBuilder.DropTable(
                name: "SalesInvoices");

            migrationBuilder.DropTable(
                name: "InventoryTransaction");

            migrationBuilder.DropTable(
                name: "StockLots");

            migrationBuilder.DropTable(
                name: "StockProductions");

            migrationBuilder.DropTable(
                name: "StocktakeLines");

            migrationBuilder.DropTable(
                name: "StockTransferShipments");

            migrationBuilder.DropTable(
                name: "StockWriteOffs");

            migrationBuilder.DropTable(
                name: "Notifications");

            migrationBuilder.DropTable(
                name: "Ranks");

            migrationBuilder.DropTable(
                name: "Reports");

            migrationBuilder.DropTable(
                name: "ProductAddOns");

            migrationBuilder.DropTable(
                name: "Cart");

            migrationBuilder.DropTable(
                name: "ChatConversations");

            migrationBuilder.DropTable(
                name: "QuickPurchasePayments");

            migrationBuilder.DropTable(
                name: "PurchaseOrders");

            migrationBuilder.DropTable(
                name: "ModifierGroups");

            migrationBuilder.DropTable(
                name: "CheckoutShippingData");

            migrationBuilder.DropTable(
                name: "OrderWarehouseShipments");

            migrationBuilder.DropTable(
                name: "OrderItem");

            migrationBuilder.DropTable(
                name: "PaymentTransactions");

            migrationBuilder.DropTable(
                name: "OptionTemplateValues");

            migrationBuilder.DropTable(
                name: "ProductOptions");

            migrationBuilder.DropTable(
                name: "PromotionCoupons");

            migrationBuilder.DropTable(
                name: "UserVouchers");

            migrationBuilder.DropTable(
                name: "Stock");

            migrationBuilder.DropTable(
                name: "Stocktakes");

            migrationBuilder.DropTable(
                name: "StockTransfers");

            migrationBuilder.DropTable(
                name: "ReportReasonTemplates");

            migrationBuilder.DropTable(
                name: "QuickPurchases");

            migrationBuilder.DropTable(
                name: "Partners");

            migrationBuilder.DropTable(
                name: "EstimatedShipments");

            migrationBuilder.DropTable(
                name: "OrderWarehouse");

            migrationBuilder.DropTable(
                name: "Payments");

            migrationBuilder.DropTable(
                name: "OptionTemplates");

            migrationBuilder.DropTable(
                name: "PromotionVouchers");

            migrationBuilder.DropTable(
                name: "ProductVariants");

            migrationBuilder.DropTable(
                name: "ReportTargets");

            migrationBuilder.DropTable(
                name: "ShipmentProviders");

            migrationBuilder.DropTable(
                name: "ShippingMethods");

            migrationBuilder.DropTable(
                name: "AfterSales");

            migrationBuilder.DropTable(
                name: "PaymentMethods");

            migrationBuilder.DropTable(
                name: "Promotions");

            migrationBuilder.DropTable(
                name: "Product");

            migrationBuilder.DropTable(
                name: "Order");

            migrationBuilder.DropTable(
                name: "Warehouse");

            migrationBuilder.DropTable(
                name: "Brands");

            migrationBuilder.DropTable(
                name: "Category");

            migrationBuilder.DropTable(
                name: "User");

            migrationBuilder.DropTable(
                name: "Wards");

            migrationBuilder.DropTable(
                name: "TaxCategories");

            migrationBuilder.DropTable(
                name: "Roles");

            migrationBuilder.DropTable(
                name: "Provinces");

            migrationBuilder.DropTable(
                name: "Countries");
        }
    }
}
