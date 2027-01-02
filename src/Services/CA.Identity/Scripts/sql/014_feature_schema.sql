-- CA.Identity: Feature schema. Copies SYS catalogs, drops sys.form permission tables.
-- Idempotent. Run on each tenant business database. Does not drop tbl_SYS_*.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

GO

IF OBJECT_ID(N'dbo.tbl_ID_Feature', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_Feature
    (
        IDFormGroup int NULL,
        IDParent int NULL,
        Id int IDENTITY(1,1) NOT NULL,
        Code nvarchar(256) NULL,
        Name nvarchar(512) NULL,
        Remark nvarchar(max) NULL,
        APIs nvarchar(max) NULL,
        Sort int NULL,
        IsDisabled bit NOT NULL CONSTRAINT DF_tbl_ID_Feature_IsDisabled DEFAULT (0),
        IsDeleted bit NOT NULL CONSTRAINT DF_tbl_ID_Feature_IsDeleted DEFAULT (0),
        CreatedBy nvarchar(256) NOT NULL CONSTRAINT DF_tbl_ID_Feature_CreatedBy DEFAULT (N'system'),
        ModifiedBy nvarchar(256) NOT NULL CONSTRAINT DF_tbl_ID_Feature_ModifiedBy DEFAULT (N'system'),
        CreatedDate datetime NOT NULL CONSTRAINT DF_tbl_ID_Feature_CreatedDate DEFAULT (GETDATE()),
        ModifiedDate datetime NOT NULL CONSTRAINT DF_tbl_ID_Feature_ModifiedDate DEFAULT (GETDATE()),
        Type int NOT NULL CONSTRAINT DF_tbl_ID_Feature_Type DEFAULT (0),
        Icon nvarchar(50) NULL,
        BadgeColor nvarchar(50) NULL,
        CONSTRAINT PK_tbl_ID_Feature PRIMARY KEY (Id)
    );
END;

IF OBJECT_ID(N'dbo.tbl_ID_APICollection', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_APICollection
    (
        Id int IDENTITY(1,1) NOT NULL,
        Code nvarchar(256) NOT NULL,
        Name nvarchar(512) NULL,
        Remark nvarchar(max) NULL,
        CreatedBy nvarchar(256) NULL,
        CreatedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_APICollection_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy nvarchar(256) NULL,
        ModifiedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_APICollection_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted bit NOT NULL CONSTRAINT DF_tbl_ID_APICollection_IsDeleted DEFAULT (0),
        IsDisabled bit NOT NULL CONSTRAINT DF_tbl_ID_APICollection_IsDisabled DEFAULT (0),
        CONSTRAINT PK_tbl_ID_APICollection PRIMARY KEY (Id)
    );

    CREATE UNIQUE INDEX UX_tbl_ID_APICollection_Code
        ON dbo.tbl_ID_APICollection (Code)
        WHERE IsDeleted = 0;
END;

IF OBJECT_ID(N'dbo.tbl_ID_FeatureAPI', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_FeatureAPI
    (
        Id int IDENTITY(1,1) NOT NULL,
        IDFeature int NOT NULL,
        IDAPICollection int NOT NULL,
        CreatedBy nvarchar(256) NULL,
        CreatedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_FeatureAPI_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy nvarchar(256) NULL,
        ModifiedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_FeatureAPI_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted bit NOT NULL CONSTRAINT DF_tbl_ID_FeatureAPI_IsDeleted DEFAULT (0),
        IsDisabled bit NOT NULL CONSTRAINT DF_tbl_ID_FeatureAPI_IsDisabled DEFAULT (0),
        CONSTRAINT PK_tbl_ID_FeatureAPI PRIMARY KEY (Id)
    );

    CREATE UNIQUE INDEX UX_tbl_ID_FeatureAPI
        ON dbo.tbl_ID_FeatureAPI (IDFeature, IDAPICollection)
        WHERE IsDeleted = 0;
END;

IF NOT EXISTS (SELECT 1 FROM dbo.tbl_ID_Feature)
BEGIN
    SET IDENTITY_INSERT dbo.tbl_ID_Feature ON;
    INSERT INTO dbo.tbl_ID_Feature
    (
        IDFormGroup, IDParent, Id, Code, Name, Remark, APIs, Sort,
        IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate,
        Type, Icon, BadgeColor
    )
    SELECT
        IDFormGroup, IDParent, Id, Code, Name, Remark, APIs, Sort,
        IsDisabled, IsDeleted, CreatedBy, ModifiedBy, CreatedDate, ModifiedDate,
        Type, Icon, BadgeColor
    FROM dbo.tbl_SYS_Form;
    SET IDENTITY_INSERT dbo.tbl_ID_Feature OFF;
END;

IF OBJECT_ID(N'dbo.tbl_SYS_APIController', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_APICollection (Code, Name, Remark, CreatedBy, ModifiedBy)
    SELECT c.Code, c.Name, c.Remark, N'migrate', N'migrate'
    FROM dbo.tbl_SYS_APIController c
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.tbl_ID_APICollection x WHERE x.Code = c.Code AND x.IsDeleted = 0
    );
END;

IF OBJECT_ID(N'tempdb..#FormApi') IS NOT NULL DROP TABLE #FormApi;

;WITH tokens AS
(
    SELECT
        f.Id AS IDFeature,
        LTRIM(RTRIM(s.value)) AS Token
    FROM dbo.tbl_SYS_Form f
    CROSS APPLY STRING_SPLIT(REPLACE(REPLACE(ISNULL(f.APIs, N''), CHAR(13), N';'), CHAR(10), N';'), N';') s
    WHERE f.IsDeleted = 0
      AND LTRIM(RTRIM(s.value)) <> N''
      AND CHARINDEX(N'|', LTRIM(RTRIM(s.value))) > 1
)
SELECT DISTINCT
    IDFeature,
    UPPER(LEFT(Token, CHARINDEX(N'|', Token) - 1))
        + N'|'
        + LTRIM(RTRIM(SUBSTRING(Token, CHARINDEX(N'|', Token) + 1, 4000))) AS Code
INTO #FormApi
FROM tokens
WHERE CHARINDEX(N'|', Token) > 1;

INSERT INTO dbo.tbl_ID_APICollection (Code, Name, Remark, CreatedBy, ModifiedBy)
SELECT DISTINCT n.Code, n.Code, N'Parsed from tbl_SYS_Form.APIs', N'migrate', N'migrate'
FROM #FormApi n
WHERE n.Code <> N'|'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.tbl_ID_APICollection x WHERE x.Code = n.Code AND x.IsDeleted = 0
  );

IF OBJECT_ID(N'dbo.tbl_SYS_FormController', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.tbl_SYS_APIController', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_FeatureAPI (IDFeature, IDAPICollection, CreatedBy, ModifiedBy)
    SELECT fc.IDForm, api.Id, N'migrate', N'migrate'
    FROM dbo.tbl_SYS_FormController fc
    INNER JOIN dbo.tbl_SYS_APIController src ON src.Id = fc.IDController
    INNER JOIN dbo.tbl_ID_APICollection api ON api.Code = src.Code AND api.IsDeleted = 0
    WHERE NOT EXISTS (
        SELECT 1
        FROM dbo.tbl_ID_FeatureAPI x
        WHERE x.IDFeature = fc.IDForm AND x.IDAPICollection = api.Id AND x.IsDeleted = 0
    );
END;

INSERT INTO dbo.tbl_ID_FeatureAPI (IDFeature, IDAPICollection, CreatedBy, ModifiedBy)
SELECT DISTINCT n.IDFeature, api.Id, N'migrate', N'migrate'
FROM #FormApi n
INNER JOIN dbo.tbl_ID_APICollection api ON api.Code = n.Code AND api.IsDeleted = 0
WHERE NOT EXISTS (
    SELECT 1
    FROM dbo.tbl_ID_FeatureAPI x
    WHERE x.IDFeature = n.IDFeature AND x.IDAPICollection = api.Id AND x.IsDeleted = 0
);

DROP TABLE #FormApi;

IF OBJECT_ID(N'dbo.tbl_SYS_AccountGroup', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_Role (Code, Name, Description, IsSystem, CreatedBy, ModifiedBy)
    SELECT
        LEFT(ISNULL(NULLIF(LTRIM(RTRIM(g.Code)), N''), N'GROUP' + CONVERT(nvarchar(20), g.Id)), 64),
        LEFT(ISNULL(NULLIF(LTRIM(RTRIM(g.Name)), N''), N'Group ' + CONVERT(nvarchar(20), g.Id)), 256),
        g.Remark,
        0,
        N'migrate',
        N'migrate'
    FROM dbo.tbl_SYS_AccountGroup g
    WHERE g.IsDeleted = 0
      AND NOT EXISTS (
          SELECT 1
          FROM dbo.tbl_ID_Role r
          WHERE r.IsDeleted = 0
            AND r.Code = LEFT(ISNULL(NULLIF(LTRIM(RTRIM(g.Code)), N''), N'GROUP' + CONVERT(nvarchar(20), g.Id)), 64)
      );
END;

IF OBJECT_ID(N'dbo.tbl_SYS_UserInGroup', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_UserRole (UserId, RoleId, CreatedBy, ModifiedBy)
    SELECT u.Id, r.Id, N'migrate', N'migrate'
    FROM dbo.tbl_SYS_UserInGroup ug
    INNER JOIN dbo.tbl_SYS_AccountGroup g ON g.Id = ug.IDAccountGroup AND g.IsDeleted = 0
    INNER JOIN dbo.tbl_ID_User u ON u.Id = ug.IDUser AND u.IsDeleted = 0
    INNER JOIN dbo.tbl_ID_Role r
        ON r.IsDeleted = 0
       AND r.Code = LEFT(ISNULL(NULLIF(LTRIM(RTRIM(g.Code)), N''), N'GROUP' + CONVERT(nvarchar(20), g.Id)), 64)
    WHERE ug.IsDeleted = 0
      AND NOT EXISTS (
          SELECT 1
          FROM dbo.tbl_ID_UserRole x
          WHERE x.UserId = u.Id AND x.RoleId = r.Id AND x.IsDeleted = 0
      );
END;

GO

IF OBJECT_ID(N'dbo.tbl_ID_RolePermission', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.tbl_ID_RolePermission', N'PermissionId') IS NOT NULL
BEGIN
    DROP TABLE dbo.tbl_ID_RolePermission;
END;

IF OBJECT_ID(N'dbo.tbl_ID_Permission', N'U') IS NOT NULL
BEGIN
    DROP TABLE dbo.tbl_ID_Permission;
END;

GO

IF OBJECT_ID(N'dbo.tbl_ID_RolePermission', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_RolePermission
    (
        Id int IDENTITY(1,1) NOT NULL,
        IDRole int NULL,
        IDJobTitle int NULL,
        IDUser nvarchar(128) NULL,
        IDFeature int NOT NULL,
        Visible bit NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_Visible DEFAULT (1),
        Scope nvarchar(16) NULL,
        DataBranches nvarchar(512) NULL,
        CreatedBy nvarchar(256) NULL,
        CreatedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy nvarchar(256) NULL,
        ModifiedDate datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted bit NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_IsDeleted DEFAULT (0),
        IsDisabled bit NOT NULL CONSTRAINT DF_tbl_ID_RolePermission_IsDisabled DEFAULT (0),
        CONSTRAINT PK_tbl_ID_RolePermission PRIMARY KEY (Id),
        CONSTRAINT CK_tbl_ID_RolePermission_Subject CHECK (
            (CASE WHEN IDRole IS NOT NULL THEN 1 ELSE 0 END)
          + (CASE WHEN IDJobTitle IS NOT NULL THEN 1 ELSE 0 END)
          + (CASE WHEN IDUser IS NOT NULL THEN 1 ELSE 0 END) = 1
        ),
        CONSTRAINT CK_tbl_ID_RolePermission_Scope CHECK (
            Scope IS NULL OR Scope IN (N'Own', N'Team', N'Branch')
        ),
        CONSTRAINT FK_tbl_ID_RolePermission_Role FOREIGN KEY (IDRole) REFERENCES dbo.tbl_ID_Role (Id),
        CONSTRAINT FK_tbl_ID_RolePermission_JobTitle FOREIGN KEY (IDJobTitle) REFERENCES dbo.tbl_BRA_Branch (Id),
        CONSTRAINT FK_tbl_ID_RolePermission_User FOREIGN KEY (IDUser) REFERENCES dbo.tbl_ID_User (Id),
        CONSTRAINT FK_tbl_ID_RolePermission_Feature FOREIGN KEY (IDFeature) REFERENCES dbo.tbl_ID_Feature (Id)
    );

    CREATE UNIQUE INDEX UX_tbl_ID_RolePermission_Role
        ON dbo.tbl_ID_RolePermission (IDRole, IDFeature)
        WHERE IsDeleted = 0 AND IDRole IS NOT NULL;

    CREATE UNIQUE INDEX UX_tbl_ID_RolePermission_JobTitle
        ON dbo.tbl_ID_RolePermission (IDJobTitle, IDFeature)
        WHERE IsDeleted = 0 AND IDJobTitle IS NOT NULL;

    CREATE UNIQUE INDEX UX_tbl_ID_RolePermission_User
        ON dbo.tbl_ID_RolePermission (IDUser, IDFeature)
        WHERE IsDeleted = 0 AND IDUser IS NOT NULL;
END;

GO


IF OBJECT_ID(N'dbo.tbl_SYS_PermissionList', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.tbl_ID_RolePermission', N'IDRole') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_RolePermission
    (
        IDRole, IDJobTitle, IDUser, IDFeature, Visible, Scope, DataBranches, CreatedBy, ModifiedBy
    )
    SELECT
        r.Id,
        CASE WHEN p.IDAccountGroup IS NULL AND p.IDUser IS NULL THEN p.IDBranch ELSE NULL END,
        p.IDUser,
        p.IDForm,
        p.Visible,
        NULL,
        NULL,
        N'migrate',
        N'migrate'
    FROM dbo.tbl_SYS_PermissionList p
    LEFT JOIN dbo.tbl_SYS_AccountGroup g ON g.Id = p.IDAccountGroup
    LEFT JOIN dbo.tbl_ID_Role r
        ON r.IsDeleted = 0
       AND g.Id IS NOT NULL
       AND r.Code = LEFT(ISNULL(NULLIF(LTRIM(RTRIM(g.Code)), N''), N'GROUP' + CONVERT(nvarchar(20), g.Id)), 64)
    WHERE p.IsDeleted = 0
      AND EXISTS (SELECT 1 FROM dbo.tbl_ID_Feature f WHERE f.Id = p.IDForm)
      AND (
            (p.IDAccountGroup IS NOT NULL AND r.Id IS NOT NULL)
         OR (p.IDAccountGroup IS NULL AND p.IDUser IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.tbl_ID_User u WHERE u.Id = p.IDUser))
         OR (p.IDAccountGroup IS NULL AND p.IDUser IS NULL AND p.IDBranch IS NOT NULL)
      );
END;
