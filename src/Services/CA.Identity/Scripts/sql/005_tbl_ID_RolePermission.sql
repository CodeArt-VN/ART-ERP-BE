-- CA.Identity: tbl_ID_RolePermission. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_RolePermission', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_RolePermission
    (
        Id int IDENTITY(1,1) NOT NULL,
        TenantId nvarchar(128) NOT NULL,
        RoleId int NOT NULL,
        PermissionId int NOT NULL,
        CreatedBy nvarchar(256) NULL,
        CreatedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy nvarchar(256) NULL,
        ModifiedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted bit NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_IsDeleted DEFAULT (0),
        IsDisabled bit NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_IsDisabled DEFAULT (0),
        CONSTRAINT PK_tbl_ID_RolePermission PRIMARY KEY (Id)
    );

    CREATE UNIQUE INDEX UX_tbl_ID_RolePermission
        ON dbo.tbl_ID_RolePermission (TenantId, RoleId, PermissionId)
        WHERE IsDeleted = 0;
END;
