-- CA.OSM: tbl_OSM_InAppInbox. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_InAppInbox', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_InAppInbox', N'UserKey') IS NULL
    THROW 50000, N'dbo.tbl_OSM_InAppInbox exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_InAppInbox', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_InAppInbox (
        Id                  BIGINT IDENTITY(1,1) PRIMARY KEY,
        UserKey             NVARCHAR(128)    NOT NULL,
        CampaignId          INT              NOT NULL,
        Title               NVARCHAR(300)    NOT NULL,
        Body                NVARCHAR(500)    NULL,
        ClickAction         NVARCHAR(300)    NULL,
        IsRead              BIT              NOT NULL DEFAULT 0,
        ReadAt              DATETIME2(3)     NULL,
        CreatedDate         DATETIME2(3)     NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_OSM_InAppInbox_User ON dbo.tbl_OSM_InAppInbox(UserKey, IsRead, CreatedDate DESC);
    CREATE INDEX IX_OSM_InAppInbox_User_Keyset ON dbo.tbl_OSM_InAppInbox(UserKey, Id DESC);
    CREATE UNIQUE INDEX UX_OSM_InAppInbox_Campaign_User ON dbo.tbl_OSM_InAppInbox(CampaignId, UserKey);
END;
