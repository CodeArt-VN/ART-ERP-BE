-- CA.Identity: tbl_ID_RecoveryCode. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_RecoveryCode', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_RecoveryCode
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_tbl_ID_RecoveryCode_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        BatchId uniqueidentifier NOT NULL,
        CodeHash binary(32) NOT NULL,
        Salt binary(16) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_RecoveryCode_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ConsumedAtUtc datetime2(3) NULL,
        ConsumedFromIp nvarchar(64) NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT PK_tbl_ID_RecoveryCode PRIMARY KEY (Id),
        CONSTRAINT FK_tbl_ID_RecoveryCode_User FOREIGN KEY (TenantId, UserId)
            REFERENCES dbo.tbl_ID_User (TenantId, Id)
    );

    CREATE INDEX IX_tbl_ID_RecoveryCode_Available
        ON dbo.tbl_ID_RecoveryCode (TenantId, UserId, BatchId)
        INCLUDE (CodeHash, Salt)
        WHERE ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL;
END;
