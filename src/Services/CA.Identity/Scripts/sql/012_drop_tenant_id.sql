-- CA.Identity: drop the legacy TenantId column from existing dbo.tbl_ID_* tables.
-- Idempotent. Run on each tenant business database after 001-011 and before 013.
-- Stops when a table holds rows of more than one tenant.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;

IF EXISTS (
    SELECT 1
    FROM sys.columns c
    INNER JOIN sys.tables t ON t.object_id = c.object_id
    WHERE t.schema_id = SCHEMA_ID(N'dbo') AND t.name LIKE N'tbl[_]ID[_]%' AND c.name = N'TenantId')
BEGIN
    DECLARE @sql nvarchar(max) = N'';
    SELECT @sql += N'IF (SELECT COUNT(DISTINCT TenantId) FROM dbo.' + QUOTENAME(t.name) + N') > 1 '
        + N'THROW 50001, N''' + t.name + N' holds rows of more than one tenant.'', 1;' + NCHAR(10)
    FROM sys.columns c
    INNER JOIN sys.tables t ON t.object_id = c.object_id
    WHERE t.schema_id = SCHEMA_ID(N'dbo') AND t.name LIKE N'tbl[_]ID[_]%' AND c.name = N'TenantId';
    EXEC sys.sp_executesql @sql;

    BEGIN TRANSACTION;

    ALTER TABLE dbo.tbl_ID_RefreshToken DROP CONSTRAINT IF EXISTS FK_tbl_ID_RefreshToken_User;
    ALTER TABLE dbo.tbl_ID_MfaFactor DROP CONSTRAINT IF EXISTS FK_tbl_ID_MfaFactor_User;
    ALTER TABLE dbo.tbl_ID_RecoveryCode DROP CONSTRAINT IF EXISTS FK_tbl_ID_RecoveryCode_User;
    ALTER TABLE dbo.tbl_ID_TrustedDevice DROP CONSTRAINT IF EXISTS FK_tbl_ID_TrustedDevice_User;

    IF COL_LENGTH(N'dbo.tbl_ID_User', N'TenantId') IS NOT NULL
    BEGIN
        ALTER TABLE dbo.tbl_ID_User DROP CONSTRAINT PK_tbl_ID_User;
        DROP INDEX IF EXISTS UX_tbl_ID_User_NormalizedUserName ON dbo.tbl_ID_User;
        DROP INDEX IF EXISTS UX_tbl_ID_User_NormalizedEmail ON dbo.tbl_ID_User;
        ALTER TABLE dbo.tbl_ID_User DROP COLUMN TenantId;

        ALTER TABLE dbo.tbl_ID_User ADD CONSTRAINT PK_tbl_ID_User PRIMARY KEY (Id);
        CREATE UNIQUE INDEX UX_tbl_ID_User_NormalizedUserName
            ON dbo.tbl_ID_User (NormalizedUserName)
            WHERE IsDeleted = 0;
        CREATE UNIQUE INDEX UX_tbl_ID_User_NormalizedEmail
            ON dbo.tbl_ID_User (NormalizedEmail)
            WHERE IsDeleted = 0 AND NormalizedEmail IS NOT NULL;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_Role', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS UX_tbl_ID_Role_Code ON dbo.tbl_ID_Role;
        ALTER TABLE dbo.tbl_ID_Role DROP COLUMN TenantId;

        CREATE UNIQUE INDEX UX_tbl_ID_Role_Code
            ON dbo.tbl_ID_Role (Code)
            WHERE IsDeleted = 0;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_Permission', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS UX_tbl_ID_Permission_Code ON dbo.tbl_ID_Permission;
        ALTER TABLE dbo.tbl_ID_Permission DROP COLUMN TenantId;

        CREATE UNIQUE INDEX UX_tbl_ID_Permission_Code
            ON dbo.tbl_ID_Permission (Code)
            WHERE IsDeleted = 0;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_UserRole', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS UX_tbl_ID_UserRole ON dbo.tbl_ID_UserRole;
        ALTER TABLE dbo.tbl_ID_UserRole DROP COLUMN TenantId;

        CREATE UNIQUE INDEX UX_tbl_ID_UserRole
            ON dbo.tbl_ID_UserRole (UserId, RoleId)
            WHERE IsDeleted = 0;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_RolePermission', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS UX_tbl_ID_RolePermission ON dbo.tbl_ID_RolePermission;
        ALTER TABLE dbo.tbl_ID_RolePermission DROP COLUMN TenantId;

        CREATE UNIQUE INDEX UX_tbl_ID_RolePermission
            ON dbo.tbl_ID_RolePermission (RoleId, PermissionId)
            WHERE IsDeleted = 0;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_RefreshToken', N'TenantId') IS NOT NULL
    BEGIN
        ALTER TABLE dbo.tbl_ID_RefreshToken DROP CONSTRAINT UQ_tbl_ID_RefreshToken_TokenHash;
        DROP INDEX IF EXISTS IX_tbl_ID_RefreshToken_Session ON dbo.tbl_ID_RefreshToken;
        DROP INDEX IF EXISTS IX_tbl_ID_RefreshToken_User ON dbo.tbl_ID_RefreshToken;
        ALTER TABLE dbo.tbl_ID_RefreshToken DROP COLUMN TenantId;

        ALTER TABLE dbo.tbl_ID_RefreshToken ADD CONSTRAINT UQ_tbl_ID_RefreshToken_TokenHash UNIQUE (TokenHash);
        CREATE INDEX IX_tbl_ID_RefreshToken_Session
            ON dbo.tbl_ID_RefreshToken (SessionId)
            INCLUDE (UserId, ExpiresAtUtc, ConsumedAtUtc, RevokedAtUtc);
        CREATE INDEX IX_tbl_ID_RefreshToken_User
            ON dbo.tbl_ID_RefreshToken (UserId, RevokedAtUtc);
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_OutboxEvent', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS IX_tbl_ID_OutboxEvent_Pending ON dbo.tbl_ID_OutboxEvent;
        ALTER TABLE dbo.tbl_ID_OutboxEvent DROP COLUMN TenantId;

        CREATE INDEX IX_tbl_ID_OutboxEvent_Pending
            ON dbo.tbl_ID_OutboxEvent (ProcessedAt, OccurredAt)
            WHERE ProcessedAt IS NULL;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_MfaFactor', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS IX_tbl_ID_MfaFactor_User ON dbo.tbl_ID_MfaFactor;
        DROP INDEX IF EXISTS UX_tbl_ID_MfaFactor_Credential ON dbo.tbl_ID_MfaFactor;
        DROP INDEX IF EXISTS UX_tbl_ID_MfaFactor_ActiveTotp ON dbo.tbl_ID_MfaFactor;
        DROP INDEX IF EXISTS UX_tbl_ID_MfaFactor_PushDevice ON dbo.tbl_ID_MfaFactor;
        DROP INDEX IF EXISTS UX_tbl_ID_MfaFactor_ActiveOtp ON dbo.tbl_ID_MfaFactor;
        DROP INDEX IF EXISTS IX_tbl_ID_MfaFactor_KeyVersion ON dbo.tbl_ID_MfaFactor;
        ALTER TABLE dbo.tbl_ID_MfaFactor DROP COLUMN TenantId;

        CREATE INDEX IX_tbl_ID_MfaFactor_User
            ON dbo.tbl_ID_MfaFactor (UserId, Status, FactorType);
        CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_Credential
            ON dbo.tbl_ID_MfaFactor (CredentialIdHash)
            WHERE CredentialIdHash IS NOT NULL AND Status <> 'Revoked';
        CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_ActiveTotp
            ON dbo.tbl_ID_MfaFactor (UserId)
            WHERE FactorType = 'Totp' AND Status = 'Active';
        CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_PushDevice
            ON dbo.tbl_ID_MfaFactor (UserId, PushProvider, PushDeviceId)
            WHERE FactorType = 'Push' AND Status <> 'Revoked';
        CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_ActiveOtp
            ON dbo.tbl_ID_MfaFactor (UserId, FactorType)
            WHERE FactorType = 'EmailOtp' AND Status = 'Active';
        CREATE INDEX IX_tbl_ID_MfaFactor_KeyVersion
            ON dbo.tbl_ID_MfaFactor (KeyVersion)
            WHERE KeyVersion IS NOT NULL;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_RecoveryCode', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS IX_tbl_ID_RecoveryCode_Available ON dbo.tbl_ID_RecoveryCode;
        ALTER TABLE dbo.tbl_ID_RecoveryCode DROP COLUMN TenantId;

        CREATE INDEX IX_tbl_ID_RecoveryCode_Available
            ON dbo.tbl_ID_RecoveryCode (UserId, BatchId)
            INCLUDE (CodeHash, Salt)
            WHERE ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_TrustedDevice', N'TenantId') IS NOT NULL
    BEGIN
        ALTER TABLE dbo.tbl_ID_TrustedDevice DROP CONSTRAINT UQ_tbl_ID_TrustedDevice_DeviceTokenHash;
        DROP INDEX IF EXISTS IX_tbl_ID_TrustedDevice_User ON dbo.tbl_ID_TrustedDevice;
        ALTER TABLE dbo.tbl_ID_TrustedDevice DROP COLUMN TenantId;

        ALTER TABLE dbo.tbl_ID_TrustedDevice ADD CONSTRAINT UQ_tbl_ID_TrustedDevice_DeviceTokenHash UNIQUE (DeviceTokenHash);
        CREATE INDEX IX_tbl_ID_TrustedDevice_User
            ON dbo.tbl_ID_TrustedDevice (UserId, ExpiresAtUtc)
            WHERE RevokedAtUtc IS NULL;
    END;

    IF COL_LENGTH(N'dbo.tbl_ID_AuditLog', N'TenantId') IS NOT NULL
    BEGIN
        DROP INDEX IF EXISTS IX_tbl_ID_AuditLog_User ON dbo.tbl_ID_AuditLog;
        DROP INDEX IF EXISTS IX_tbl_ID_AuditLog_Event ON dbo.tbl_ID_AuditLog;
        ALTER TABLE dbo.tbl_ID_AuditLog DROP COLUMN TenantId;

        CREATE INDEX IX_tbl_ID_AuditLog_User
            ON dbo.tbl_ID_AuditLog (UserId, OccurredAtUtc DESC);
        CREATE INDEX IX_tbl_ID_AuditLog_Event
            ON dbo.tbl_ID_AuditLog (EventType, OccurredAtUtc DESC);
    END;

    ALTER TABLE dbo.tbl_ID_RefreshToken ADD CONSTRAINT FK_tbl_ID_RefreshToken_User FOREIGN KEY (UserId) REFERENCES dbo.tbl_ID_User (Id);
    ALTER TABLE dbo.tbl_ID_MfaFactor ADD CONSTRAINT FK_tbl_ID_MfaFactor_User FOREIGN KEY (UserId) REFERENCES dbo.tbl_ID_User (Id);
    ALTER TABLE dbo.tbl_ID_RecoveryCode ADD CONSTRAINT FK_tbl_ID_RecoveryCode_User FOREIGN KEY (UserId) REFERENCES dbo.tbl_ID_User (Id);
    ALTER TABLE dbo.tbl_ID_TrustedDevice ADD CONSTRAINT FK_tbl_ID_TrustedDevice_User FOREIGN KEY (UserId) REFERENCES dbo.tbl_ID_User (Id);

    COMMIT TRANSACTION;
END;
