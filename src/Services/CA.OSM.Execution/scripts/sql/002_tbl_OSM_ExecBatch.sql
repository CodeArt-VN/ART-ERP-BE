-- CA.OSM.Execution: tbl_OSM_ExecBatch. Idempotent. Multi-tenant with TenantId.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecBatch', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_ExecBatch', N'CampaignId') IS NULL
    THROW 50000, N'dbo.tbl_OSM_ExecBatch exists with a legacy schema. Migrate or rename it before applying CA.OSM.Execution.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecBatch', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_ExecBatch (
        TenantId          VARCHAR(100)    NOT NULL,
        CampaignId        BIGINT          NOT NULL,
        BatchId           BIGINT          NOT NULL,
        ChannelCode       VARCHAR(30)     NOT NULL,
        Epoch             INT             NOT NULL,
        RangeStart        NVARCHAR(128)   NOT NULL,
        RangeEnd          NVARCHAR(128)   NOT NULL,
        Status            VARCHAR(16)     NOT NULL, -- Pending | Claimed | Done | Paused | Cancelled | Failed
        LeaseOwner        VARCHAR(64)     NULL,
        LeaseUntil        DATETIME2(3)    NULL,
        Attempt           INT             NOT NULL DEFAULT 0,
        LastError         NVARCHAR(500)   NULL,
        UpdatedAt         DATETIME2(3)    NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_OSM_ExecBatch PRIMARY KEY (TenantId, CampaignId, BatchId)
    );
    CREATE INDEX IX_OSM_ExecBatch_Claim ON dbo.tbl_OSM_ExecBatch(Status, LeaseUntil, TenantId);
    CREATE INDEX IX_OSM_ExecBatch_Campaign ON dbo.tbl_OSM_ExecBatch(TenantId, CampaignId, Status);
END;
