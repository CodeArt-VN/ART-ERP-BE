IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'md') EXEC(N'CREATE SCHEMA md');

IF OBJECT_ID(N'md.Item', N'U') IS NULL
BEGIN
    CREATE TABLE md.Item
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Code nvarchar(64) NOT NULL,
        Name nvarchar(256) NOT NULL,
        Uom nvarchar(32) NULL,
        IsActive bit NOT NULL CONSTRAINT DF_md_Item_IsActive DEFAULT (1),
        CreatedBy nvarchar(128) NOT NULL,
        CreatedDate datetime2 NOT NULL,
        ModifiedBy nvarchar(128) NOT NULL,
        ModifiedDate datetime2 NOT NULL,
        CONSTRAINT UQ_md_Item_Code UNIQUE (Code)
    );
END;

IF OBJECT_ID(N'md.BusinessPartner', N'U') IS NULL
BEGIN
    CREATE TABLE md.BusinessPartner
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Code nvarchar(64) NOT NULL,
        Name nvarchar(256) NOT NULL,
        IsCustomer bit NOT NULL,
        IsVendor bit NOT NULL,
        IsCarrier bit NOT NULL,
        CreatedBy nvarchar(128) NOT NULL,
        CreatedDate datetime2 NOT NULL,
        ModifiedBy nvarchar(128) NOT NULL,
        ModifiedDate datetime2 NOT NULL,
        CONSTRAINT UQ_md_BusinessPartner_Code UNIQUE (Code)
    );
END;

IF OBJECT_ID(N'md.OutboxMessage', N'U') IS NULL
BEGIN
    CREATE TABLE md.OutboxMessage
    (
        Id uniqueidentifier NOT NULL PRIMARY KEY,
        Type nvarchar(200) NOT NULL,
        Payload nvarchar(max) NOT NULL,
        OccurredAtUtc datetime2 NOT NULL,
        ProcessedAtUtc datetime2 NULL
    );
END;
