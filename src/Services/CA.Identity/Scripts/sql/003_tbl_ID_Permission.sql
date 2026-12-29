-- CA.Identity: tbl_ID_Permission. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_Permission', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_Permission
    (
        Id int IDENTITY(1,1) NOT NULL,
        TenantId nvarchar(128) NOT NULL,
        Code nvarchar(128) NOT NULL,
        Name nvarchar(256) NOT NULL,
        Module nvarchar(64) NOT NULL,
        Description nvarchar(512) NULL,
        CreatedBy nvarchar(256) NULL,
        CreatedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_Permission_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy nvarchar(256) NULL,
        ModifiedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_Permission_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted bit NOT NULL CONSTRAINT DF_tbl_ID_Permission_IsDeleted DEFAULT (0),
        IsDisabled bit NOT NULL CONSTRAINT DF_tbl_ID_Permission_IsDisabled DEFAULT (0),
        CONSTRAINT PK_tbl_ID_Permission PRIMARY KEY (Id)
    );

    CREATE UNIQUE INDEX UX_tbl_ID_Permission_Code
        ON dbo.tbl_ID_Permission (TenantId, Code)
        WHERE IsDeleted = 0;
END;
