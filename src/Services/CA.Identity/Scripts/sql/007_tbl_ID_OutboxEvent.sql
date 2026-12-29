-- CA.Identity: tbl_ID_OutboxEvent. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_OutboxEvent', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_OutboxEvent
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_tbl_ID_OutboxEvent PRIMARY KEY,
        TenantId nvarchar(128) NOT NULL,
        EventType nvarchar(200) NOT NULL,
        PayloadJson nvarchar(max) NOT NULL,
        OccurredAt datetime2(3) NOT NULL,
        ProcessedAt datetime2(3) NULL,
        RetryCount int NOT NULL CONSTRAINT DF_tbl_ID_OutboxEvent_RetryCount DEFAULT (0),
        CONSTRAINT CK_tbl_ID_OutboxEvent_PayloadJson CHECK (ISJSON(PayloadJson) = 1)
    );

    CREATE INDEX IX_tbl_ID_OutboxEvent_Pending
        ON dbo.tbl_ID_OutboxEvent (TenantId, ProcessedAt, OccurredAt)
        WHERE ProcessedAt IS NULL;
END;
