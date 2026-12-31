-- CA.OSM.Execution: tbl_OSM_ExecCampaign. Idempotent. Multi-tenant with TenantId.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecCampaign', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_ExecCampaign', N'Epoch') IS NULL
    THROW 50000, N'dbo.tbl_OSM_ExecCampaign exists with a legacy schema. Migrate or rename it before applying CA.OSM.Execution.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecCampaign', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_ExecCampaign (
        TenantId          VARCHAR(100)    NOT NULL,
        CampaignId        BIGINT        NOT NULL,
        Epoch             INT           NOT NULL DEFAULT 1,
        DesiredState      VARCHAR(16)   NOT NULL, -- Running | Paused | Stopped
        ActualState       VARCHAR(16)   NOT NULL, -- Queued | Planning | Running | Paused | Stopped | Completed | Failed
        SnapshotJson      NVARCHAR(MAX) NOT NULL, -- TemplateVersion, Payload, Channels, AudienceSpec
        TotalTarget       BIGINT       NOT NULL DEFAULT 0,
        ProcessedCount    BIGINT       NOT NULL DEFAULT 0,
        SentCount         BIGINT       NOT NULL DEFAULT 0,
        FailedCount       BIGINT       NOT NULL DEFAULT 0,
        UpdatedAt         DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
        CompletedAt       DATETIME2(3) NULL,
        CONSTRAINT PK_OSM_ExecCampaign PRIMARY KEY (TenantId, CampaignId),
        CONSTRAINT CK_OSM_ExecCampaign_DesiredState CHECK (DesiredState IN ('Running', 'Paused', 'Stopped', 'Scheduled', 'Draft', 'Queued', 'Planning', 'Running', 'Completed', 'Failed', 'Stopped')),
        CONSTRAINT CK_OSM_ExecCampaign_ActualState CHECK (ActualState IN ('Queued', 'Planning', 'Running', 'Paused', 'Stopped', 'Completed', 'Failed'))
    );
    CREATE INDEX IX_OSM_ExecCampaign_Tenant_State ON dbo.tbl_OSM_ExecCampaign(TenantId, ActualState);
END;
