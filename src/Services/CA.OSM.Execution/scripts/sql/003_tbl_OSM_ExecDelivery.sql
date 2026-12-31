-- CA.OSM.Execution: tbl_OSM_ExecDelivery. Idempotent. Multi-tenant with TenantId.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecDelivery', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_ExecDelivery', N'IdempotencyKey') IS NULL
    THROW 50000, N'dbo.tbl_OSM_ExecDelivery exists with a legacy schema. Migrate or rename it before applying CA.OSM.Execution.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecDelivery', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_ExecDelivery (
        TenantId          VARCHAR(100)    NOT NULL,
        CampaignId        BIGINT          NOT NULL,
        BatchId           BIGINT          NOT NULL,
        RecipientKey      NVARCHAR(128)   NOT NULL,
        ChannelCode       VARCHAR(30)     NOT NULL,
        AttemptNo         INT             NOT NULL,
        IdempotencyKey    NVARCHAR(200)   NOT NULL,
        Status            VARCHAR(16)     NOT NULL, -- Queued | Sent | Delivered | Failed | Skipped
        ProviderMsgId     NVARCHAR(128)   NULL,
        ErrorCode         VARCHAR(64)     NULL,
        SentAt            DATETIME2(3)    NULL,
        CreatedAt         DATETIME2(3)    NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_OSM_ExecDelivery PRIMARY KEY (TenantId, IdempotencyKey)
    );
    CREATE INDEX IX_OSM_ExecDelivery_Campaign ON dbo.tbl_OSM_ExecDelivery(TenantId, CampaignId, BatchId, Status);
    CREATE INDEX IX_OSM_ExecDelivery_Recipient ON dbo.tbl_OSM_ExecDelivery(TenantId, RecipientKey, CreatedAt);
END;
