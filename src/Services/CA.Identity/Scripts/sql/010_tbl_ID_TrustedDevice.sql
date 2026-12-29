-- CA.Identity: tbl_ID_TrustedDevice. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_TrustedDevice', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_TrustedDevice
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_tbl_ID_TrustedDevice_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        DeviceTokenHash binary(32) NOT NULL,
        DeviceName nvarchar(128) NULL,
        UserAgent nvarchar(512) NULL,
        IpAddress nvarchar(64) NULL,
        SecurityStamp nvarchar(64) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_TrustedDevice_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ExpiresAtUtc datetime2(3) NOT NULL,
        LastUsedAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT PK_tbl_ID_TrustedDevice PRIMARY KEY (Id),
        CONSTRAINT FK_tbl_ID_TrustedDevice_User FOREIGN KEY (TenantId, UserId)
            REFERENCES dbo.tbl_ID_User (TenantId, Id),
        CONSTRAINT UQ_tbl_ID_TrustedDevice_DeviceTokenHash UNIQUE (TenantId, DeviceTokenHash),
        CONSTRAINT CK_tbl_ID_TrustedDevice_Expiry CHECK (ExpiresAtUtc > CreatedAtUtc)
    );

    CREATE INDEX IX_tbl_ID_TrustedDevice_User
        ON dbo.tbl_ID_TrustedDevice (TenantId, UserId, ExpiresAtUtc)
        WHERE RevokedAtUtc IS NULL;
END;
