-- CA.OSM.Execution: tbl_OSM_ExecCheckpoint. Idempotent. Multi-tenant with TenantId.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecCheckpoint', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_ExecCheckpoint', N'Seq') IS NULL
    THROW 50000, N'dbo.tbl_OSM_ExecCheckpoint exists with a legacy schema. Migrate or rename it before applying CA.OSM.Execution.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecCheckpoint', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_ExecCheckpoint (
        TenantId          VARCHAR(100)    NOT NULL,
        CampaignId        BIGINT          NOT NULL,
        Epoch             INT             NOT NULL,
        Seq               BIGINT          NOT NULL,
        DeltaProcessed    BIGINT          NOT NULL,
        DeltaSent         BIGINT          NOT NULL,
        DeltaFailed       BIGINT          NOT NULL,
        ReportedAt        DATETIME2(3)    NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_OSM_ExecCheckpoint PRIMARY KEY (TenantId, CampaignId, Seq)
    );
    CREATE INDEX IX_OSM_ExecCheckpoint_Campaign ON dbo.tbl_OSM_ExecCheckpoint(TenantId, CampaignId, ReportedAt);
END;
