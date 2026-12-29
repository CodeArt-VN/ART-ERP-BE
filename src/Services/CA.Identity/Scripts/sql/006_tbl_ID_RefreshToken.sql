-- CA.Identity: tbl_ID_RefreshToken. Idempotent. Run on each tenant business database.
-- Rotating refresh tokens. Rows of one SessionId form a single sign-in session.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_RefreshToken', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_RefreshToken
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_tbl_ID_RefreshToken_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        SessionId nvarchar(64) NOT NULL,
        TokenHash binary(32) NOT NULL,
        JwtId nvarchar(64) NULL,
        SecurityStamp nvarchar(64) NOT NULL,
        Amr nvarchar(256) NOT NULL,
        Acr nvarchar(64) NOT NULL,
        AuthTimeUtc datetime2(3) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_RefreshToken_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ExpiresAtUtc datetime2(3) NOT NULL,
        ConsumedAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        ReplacedByTokenId uniqueidentifier NULL,
        DeviceInfo nvarchar(512) NULL,
        IpAddress nvarchar(64) NULL,
        CONSTRAINT PK_tbl_ID_RefreshToken PRIMARY KEY (Id),
        CONSTRAINT FK_tbl_ID_RefreshToken_User FOREIGN KEY (TenantId, UserId)
            REFERENCES dbo.tbl_ID_User (TenantId, Id),
        CONSTRAINT UQ_tbl_ID_RefreshToken_TokenHash UNIQUE (TenantId, TokenHash)
    );

    CREATE INDEX IX_tbl_ID_RefreshToken_Session
        ON dbo.tbl_ID_RefreshToken (TenantId, SessionId)
        INCLUDE (UserId, ExpiresAtUtc, ConsumedAtUtc, RevokedAtUtc);

    CREATE INDEX IX_tbl_ID_RefreshToken_User
        ON dbo.tbl_ID_RefreshToken (TenantId, UserId, RevokedAtUtc);
END;
