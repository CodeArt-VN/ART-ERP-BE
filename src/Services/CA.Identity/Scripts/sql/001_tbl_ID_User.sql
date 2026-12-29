-- CA.Identity: tbl_ID_User. Idempotent. Run on each tenant business database.
-- Id stays nvarchar(128) so it can carry an existing AspNetUsers identifier.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_User', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_User
    (
        TenantId nvarchar(128) NOT NULL,
        Id nvarchar(128) NOT NULL,
        UserName nvarchar(256) NOT NULL,
        NormalizedUserName nvarchar(256) NOT NULL,
        Email nvarchar(256) NULL,
        NormalizedEmail nvarchar(256) NULL,
        EmailConfirmed bit NOT NULL CONSTRAINT DF_tbl_ID_User_EmailConfirmed DEFAULT (0),
        PhoneNumber nvarchar(32) NULL,
        FullName nvarchar(256) NULL,
        PasswordHash nvarchar(512) NULL,
        SecurityStamp nvarchar(64) NOT NULL CONSTRAINT DF_tbl_ID_User_SecurityStamp DEFAULT (CONVERT(nvarchar(64), NEWID())),
        MustChangePassword bit NOT NULL CONSTRAINT DF_tbl_ID_User_MustChangePassword DEFAULT (0),
        IsActive bit NOT NULL CONSTRAINT DF_tbl_ID_User_IsActive DEFAULT (1),
        IsSuperAdmin bit NOT NULL CONSTRAINT DF_tbl_ID_User_IsSuperAdmin DEFAULT (0),
        MfaRequired bit NOT NULL CONSTRAINT DF_tbl_ID_User_MfaRequired DEFAULT (0),
        AccessFailedCount int NOT NULL CONSTRAINT DF_tbl_ID_User_AccessFailedCount DEFAULT (0),
        LockoutEndAtUtc datetime2(3) NULL,
        LastLoginAtUtc datetime2(3) NULL,
        CreatedBy nvarchar(256) NULL,
        CreatedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_User_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy nvarchar(256) NULL,
        ModifiedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_User_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted bit NOT NULL CONSTRAINT DF_tbl_ID_User_IsDeleted DEFAULT (0),
        IsDisabled bit NOT NULL CONSTRAINT DF_tbl_ID_User_IsDisabled DEFAULT (0),
        RowVersion rowversion NOT NULL,
        CONSTRAINT PK_tbl_ID_User PRIMARY KEY (TenantId, Id),
        CONSTRAINT CK_tbl_ID_User_AccessFailedCount CHECK (AccessFailedCount >= 0)
    );

    CREATE UNIQUE INDEX UX_tbl_ID_User_NormalizedUserName
        ON dbo.tbl_ID_User (TenantId, NormalizedUserName)
        WHERE IsDeleted = 0;

    CREATE UNIQUE INDEX UX_tbl_ID_User_NormalizedEmail
        ON dbo.tbl_ID_User (TenantId, NormalizedEmail)
        WHERE IsDeleted = 0 AND NormalizedEmail IS NOT NULL;
END;
