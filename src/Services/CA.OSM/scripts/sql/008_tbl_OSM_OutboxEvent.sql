-- CA.OSM: tbl_OSM_OutboxEvent. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_OutboxEvent', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_OutboxEvent', N'EventId') IS NULL
    THROW 50000, N'dbo.tbl_OSM_OutboxEvent exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_OutboxEvent', N'U') IS NULL
BEGIN
    -- Written in the same transaction as the campaign change and consumed by CA.OSM.Execution.
    CREATE TABLE dbo.tbl_OSM_OutboxEvent (
        Id                  BIGINT IDENTITY(1,1) PRIMARY KEY,
        EventId             UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
        EventType           VARCHAR(64)      NOT NULL, -- DispatchCampaign | CampaignControl | UserSync
        CampaignId          INT              NULL,
        Epoch               INT              NULL,
        PayloadJson         NVARCHAR(MAX)    NOT NULL,
        Status              TINYINT          NOT NULL DEFAULT 0, -- 0:Pending, 1:Sent, 2:Failed
        RetryCount          TINYINT          NOT NULL DEFAULT 0,
        LastError           NVARCHAR(500)    NULL,
        CreatedDate         DATETIME2(3)     NOT NULL DEFAULT SYSUTCDATETIME(),
        ProcessedDate       DATETIME2(3)     NULL
    );
    CREATE UNIQUE INDEX UX_OSM_Outbox_EventId ON dbo.tbl_OSM_OutboxEvent(EventId);
    CREATE INDEX IX_OSM_Outbox_Pending ON dbo.tbl_OSM_OutboxEvent(Status, Id) WHERE Status = 0;
END;
