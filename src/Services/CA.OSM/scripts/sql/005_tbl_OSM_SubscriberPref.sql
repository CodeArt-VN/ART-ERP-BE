-- CA.OSM: tbl_OSM_SubscriberPref. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_SubscriberPref', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_SubscriberPref', N'SubscriberId') IS NULL
    THROW 50000, N'dbo.tbl_OSM_SubscriberPref exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_SubscriberPref', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_SubscriberPref (
        Id              BIGINT IDENTITY(1,1) PRIMARY KEY,
        SubscriberId    BIGINT      NOT NULL,
        IDCategory      INT         NOT NULL,
        ChannelCode     VARCHAR(30) NOT NULL,
        IsEnabled       BIT         NOT NULL DEFAULT 1,
        ModifiedDate    DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_OSM_SubscriberPref_Sub FOREIGN KEY (SubscriberId) REFERENCES dbo.tbl_OSM_Subscriber(Id),
        CONSTRAINT FK_OSM_SubscriberPref_Cat FOREIGN KEY (IDCategory) REFERENCES dbo.tbl_OSM_Category(Id)
    );
    CREATE UNIQUE INDEX UX_OSM_SubscriberPref_Unique ON dbo.tbl_OSM_SubscriberPref(SubscriberId, IDCategory, ChannelCode);

    IF COL_LENGTH(N'dbo.tbl_OSM_UserSubscriptionDetail', N'IDUserSubscription') IS NOT NULL
        EXEC (N'INSERT INTO dbo.tbl_OSM_SubscriberPref (SubscriberId, IDCategory, ChannelCode, IsEnabled, ModifiedDate)
        SELECT IDUserSubscription, IDCategory, ChannelCode, IsEnabled, ModifiedDate FROM dbo.tbl_OSM_UserSubscriptionDetail;');
END;
