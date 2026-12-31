-- CA.OSM: tbl_OSM_Subscriber. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_Subscriber', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_Subscriber', N'UserKey') IS NULL
    THROW 50000, N'dbo.tbl_OSM_Subscriber exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_Subscriber', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_Subscriber (
        Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
        UserKey         NVARCHAR(128) NOT NULL, -- User id snapshot from CA.Identity
        Email           NVARCHAR(256) NULL,
        Phone           VARCHAR(32)   NULL,
        PreferredLang   VARCHAR(10)   NOT NULL DEFAULT 'vi',
        IsDisabled      BIT           NOT NULL DEFAULT 0,
        IsDeleted       BIT           NOT NULL DEFAULT 0,
        CreatedDate     DATETIME2(3)  NOT NULL DEFAULT SYSUTCDATETIME(),
        ModifiedDate    DATETIME2(3)  NULL
    );
    CREATE UNIQUE INDEX UX_OSM_Subscriber_UserKey ON dbo.tbl_OSM_Subscriber(UserKey) WHERE IsDeleted = 0;
    CREATE INDEX IX_OSM_Subscriber_Scan
        ON dbo.tbl_OSM_Subscriber(Id) INCLUDE (UserKey, Email, Phone, PreferredLang)
        WHERE IsDisabled = 0 AND IsDeleted = 0;

    IF COL_LENGTH(N'dbo.tbl_OSM_UserSubscription', N'PreferredLang') IS NOT NULL
        EXEC (N'SET IDENTITY_INSERT dbo.tbl_OSM_Subscriber ON;
        INSERT INTO dbo.tbl_OSM_Subscriber (Id, UserKey, Email, Phone, PreferredLang, IsDisabled, IsDeleted, CreatedDate, ModifiedDate)
        SELECT Id, IDUser, Email, Phone, PreferredLang, IsDisabled, IsDeleted, CreatedDate, ModifiedDate FROM dbo.tbl_OSM_UserSubscription;
        SET IDENTITY_INSERT dbo.tbl_OSM_Subscriber OFF;');
END;
