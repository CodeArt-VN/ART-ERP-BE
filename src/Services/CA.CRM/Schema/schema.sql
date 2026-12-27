IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'crm') EXEC(N'CREATE SCHEMA crm');

IF OBJECT_ID(N'crm.Lead', N'U') IS NULL
BEGIN
    CREATE TABLE crm.Lead
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Name nvarchar(256) NOT NULL,
        Status nvarchar(32) NOT NULL CONSTRAINT DF_crm_Lead_Status DEFAULT (N'Open'),
        Amount decimal(18,2) NOT NULL CONSTRAINT DF_crm_Lead_Amount DEFAULT (0),
        PartnerId int NULL,
        CreatedBy nvarchar(128) NOT NULL,
        CreatedDate datetime2 NOT NULL,
        ModifiedBy nvarchar(128) NOT NULL,
        ModifiedDate datetime2 NOT NULL
    );
END;

IF OBJECT_ID(N'crm.Contact', N'U') IS NULL
BEGIN
    CREATE TABLE crm.Contact
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Name nvarchar(256) NOT NULL,
        Email nvarchar(256) NULL,
        Phone nvarchar(64) NULL,
        PartnerId int NULL,
        CreatedBy nvarchar(128) NOT NULL,
        CreatedDate datetime2 NOT NULL,
        ModifiedBy nvarchar(128) NOT NULL,
        ModifiedDate datetime2 NOT NULL
    );
END;

IF OBJECT_ID(N'crm.OutboxMessage', N'U') IS NULL
BEGIN
    CREATE TABLE crm.OutboxMessage
    (
        Id uniqueidentifier NOT NULL PRIMARY KEY,
        Type nvarchar(200) NOT NULL,
        Payload nvarchar(max) NOT NULL,
        OccurredAtUtc datetime2 NOT NULL,
        ProcessedAtUtc datetime2 NULL
    );
END;
