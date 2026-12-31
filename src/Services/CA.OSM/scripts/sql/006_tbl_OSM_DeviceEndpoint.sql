-- CA.OSM: tbl_OSM_DeviceEndpoint. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_DeviceEndpoint', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_DeviceEndpoint', N'TokenHash') IS NULL
    THROW 50000, N'dbo.tbl_OSM_DeviceEndpoint exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_DeviceEndpoint', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_DeviceEndpoint (
        Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
        SubscriberId    BIGINT        NOT NULL,
        Platform        VARCHAR(20)   NOT NULL, -- IOS | ANDROID | WEB
        TokenHash       VARBINARY(32) NOT NULL, -- SHA-256 of Token
        Token           NVARCHAR(512) NOT NULL,
        IsActive        BIT           NOT NULL DEFAULT 1,
        LastSeenAt      DATETIME2(3)  NOT NULL DEFAULT SYSUTCDATETIME(),
        RevokedAt       DATETIME2(3)  NULL,
        CONSTRAINT FK_OSM_DeviceEndpoint_Sub FOREIGN KEY (SubscriberId) REFERENCES dbo.tbl_OSM_Subscriber(Id)
    );
    CREATE UNIQUE INDEX UX_OSM_DeviceEndpoint_TokenHash ON dbo.tbl_OSM_DeviceEndpoint(TokenHash);
    CREATE INDEX IX_OSM_DeviceEndpoint_Sub_Active
        ON dbo.tbl_OSM_DeviceEndpoint(SubscriberId, Platform) INCLUDE (Token, TokenHash)
        WHERE IsActive = 1;

    IF COL_LENGTH(N'dbo.tbl_OSM_UserDevice', N'TokenHash') IS NOT NULL
        EXEC (N'INSERT INTO dbo.tbl_OSM_DeviceEndpoint (SubscriberId, Platform, TokenHash, Token, IsActive, LastSeenAt, RevokedAt)
        SELECT IDUserSubscription, Platform, TokenHash, Token, IsActive, LastSeenAt, RevokedAt FROM dbo.tbl_OSM_UserDevice;');
END;
