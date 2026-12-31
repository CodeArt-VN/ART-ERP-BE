-- CA.OSM.Execution: tbl_OSM_ExecInbox. Idempotent. Multi-tenant with TenantId.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecInbox', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_ExecInbox', N'MessageType') IS NULL
    THROW 50000, N'dbo.tbl_OSM_ExecInbox exists with a legacy schema. Migrate or rename it before applying CA.OSM.Execution.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_ExecInbox', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_ExecInbox (
        TenantId          VARCHAR(100)    NOT NULL,
        MessageId         UNIQUEIDENTIFIER NOT NULL,
        MessageType       VARCHAR(32)     NOT NULL, -- Dispatch | Control | UserSync
        ReceivedAt        DATETIME2(3)    NOT NULL DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_OSM_ExecInbox PRIMARY KEY (TenantId, MessageId)
    );
    CREATE INDEX IX_OSM_ExecInbox_Received ON dbo.tbl_OSM_ExecInbox(TenantId, MessageType, ReceivedAt);
END;
