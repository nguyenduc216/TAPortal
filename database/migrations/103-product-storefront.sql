-- CUSTOMER-PORTAL-FOUNDATION - product storefront (operator 2026-12-05). Change CUSTOMER-PORTAL-FOUNDATION-CHG-20261203T005354Z-CDED0B.
--   dbo.CustomerProducts.ShowInStore   the product is listed on the company's public storefront (/gian-hang/{slug}).
--   dbo.CustomerProducts.PromoPrice    promotional price, same VAT basis as Price; NULL = no promotion.
--   dbo.CustomerProducts.PromoLabel    short promotion text shown on the product ("Giảm 20%", "Mua 2 tặng 1").
--   dbo.CustomerProductImages          extra pictures of a product (the main picture stays on dbo.CustomerProducts).
--   dbo.CustomerStorefronts            one storefront per company: on/off, address slug, texts, colour and banner.
-- Run under AGENTS.md "## AGENT MIGRATION EXECUTION" on WIN-HSHL54Q184K\MSSQLSERVER2014 / TAPortalSys, after 102.
-- Adds columns with defaults and two new tables; no existing row changes. Idempotent.
-- Verify: database/scripts/191-verify-product-storefront.sql. Rollback: database/scripts/192-rollback-product-storefront.sql.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET NOCOUNT ON;
IF DB_NAME() <> N'TAPortalSys'
 THROW 51000, 'Wrong database: expected TAPortalSys; no changes executed', 1;
-- Equivalent required positive guard: DB_NAME() = 'TAPortalSys'. No USE statement.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF OBJECT_ID(N'dbo.CustomerProducts', N'U') IS NULL OR OBJECT_ID(N'dbo.Customers', N'U') IS NULL
 THROW 51001, 'Precondition failed: dbo.CustomerProducts or dbo.Customers missing; no changes executed', 1;

IF COL_LENGTH(N'dbo.CustomerProducts', N'ShowInStore') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD ShowInStore bit NOT NULL CONSTRAINT DF_CustomerProducts_ShowInStore DEFAULT (0);
    PRINT N'dbo.CustomerProducts.ShowInStore added';
END ELSE PRINT N'dbo.CustomerProducts.ShowInStore exists';
IF COL_LENGTH(N'dbo.CustomerProducts', N'PromoPrice') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD PromoPrice decimal(18, 0) NULL;
    PRINT N'dbo.CustomerProducts.PromoPrice added';
END ELSE PRINT N'dbo.CustomerProducts.PromoPrice exists';
IF COL_LENGTH(N'dbo.CustomerProducts', N'PromoLabel') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerProducts ADD PromoLabel nvarchar(100) NULL;
    PRINT N'dbo.CustomerProducts.PromoLabel added';
END ELSE PRINT N'dbo.CustomerProducts.PromoLabel exists';

IF OBJECT_ID(N'dbo.CustomerProductImages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerProductImages (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_CustomerProductImages PRIMARY KEY CONSTRAINT DF_CPI_Id DEFAULT (NEWID()),
        CustomerId uniqueidentifier NOT NULL CONSTRAINT FK_CPI_Customer REFERENCES dbo.Customers(Id),
        ProductId uniqueidentifier NOT NULL CONSTRAINT FK_CPI_Product REFERENCES dbo.CustomerProducts(Id),
        SortOrder int NOT NULL CONSTRAINT DF_CPI_SortOrder DEFAULT (0),
        ImageType varchar(20) NOT NULL,
        Image varbinary(max) NOT NULL,
        CreatedAt datetime2(0) NOT NULL CONSTRAINT DF_CPI_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CreatedBy uniqueidentifier NULL);
    CREATE INDEX IX_CPI_Product ON dbo.CustomerProductImages(CustomerId, ProductId, SortOrder);
    PRINT N'dbo.CustomerProductImages created';
END ELSE PRINT N'dbo.CustomerProductImages exists';

IF OBJECT_ID(N'dbo.CustomerStorefronts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerStorefronts (
        CustomerId uniqueidentifier NOT NULL CONSTRAINT PK_CustomerStorefronts PRIMARY KEY CONSTRAINT FK_CSF_Customer REFERENCES dbo.Customers(Id),
        Slug varchar(60) NOT NULL,
        IsOn bit NOT NULL CONSTRAINT DF_CSF_IsOn DEFAULT (0),
        DisplayName nvarchar(200) NULL,
        Tagline nvarchar(200) NULL,
        Intro nvarchar(2000) NULL,
        Address nvarchar(300) NULL,
        Hotline nvarchar(60) NULL,
        Email nvarchar(100) NULL,
        Website nvarchar(300) NULL,
        Facebook nvarchar(300) NULL,
        AccentColor varchar(7) NOT NULL CONSTRAINT DF_CSF_Accent DEFAULT ('#1d4ed8'),
        BannerType varchar(20) NULL,
        Banner varbinary(max) NULL,
        BannerUpdatedAt datetime2(0) NULL,
        UpdatedAt datetime2(0) NOT NULL CONSTRAINT DF_CSF_UpdatedAt DEFAULT (SYSUTCDATETIME()),
        UpdatedBy uniqueidentifier NULL,
        CONSTRAINT UX_CSF_Slug UNIQUE (Slug));
    PRINT N'dbo.CustomerStorefronts created';
END ELSE PRINT N'dbo.CustomerStorefronts exists';
COMMIT;
PRINT N'103-product-storefront.sql: OK';
