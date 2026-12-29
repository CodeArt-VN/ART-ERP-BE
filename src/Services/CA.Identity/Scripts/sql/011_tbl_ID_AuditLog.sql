-- CA.Identity: tbl_ID_AuditLog. Idempotent. Run on each tenant business database.
-- No foreign key: audit rows must survive removal of the user or factor.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_AuditLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_AuditLog
    (
        Id bigint IDENTITY(1,1) NOT NULL,
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NULL,
        FactorId uniqueidentifier NULL,
        FactorType varchar(16) NULL,
        ChallengeRef nvarchar(64) NULL,
        EventType varchar(64) NOT NULL,
        Outcome varchar(16) NOT NULL,
        Reason nvarchar(256) NULL,
        IpAddress nvarchar(64) NULL,
        UserAgent nvarchar(512) NULL,
        TraceId varchar(64) NULL,
        Details nvarchar(max) NULL,
        OccurredAtUtc datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_AuditLog_OccurredAtUtc DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_tbl_ID_AuditLog PRIMARY KEY (Id),
        CONSTRAINT CK_tbl_ID_AuditLog_Outcome CHECK (Outcome IN ('Success', 'Failure', 'Info')),
        CONSTRAINT CK_tbl_ID_AuditLog_Details CHECK (Details IS NULL OR ISJSON(Details) = 1)
    );

    CREATE INDEX IX_tbl_ID_AuditLog_User
        ON dbo.tbl_ID_AuditLog (TenantId, UserId, OccurredAtUtc DESC);

    CREATE INDEX IX_tbl_ID_AuditLog_Event
        ON dbo.tbl_ID_AuditLog (TenantId, EventType, OccurredAtUtc DESC);
END;
