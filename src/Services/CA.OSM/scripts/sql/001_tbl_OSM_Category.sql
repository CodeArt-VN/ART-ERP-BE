-- CA.OSM: tbl_OSM_Category. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_Category', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_Category', N'Importance') IS NULL
    THROW 50000, N'dbo.tbl_OSM_Category exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_Category', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_Category (
        Id              INT IDENTITY(1,1) PRIMARY KEY,
        IDParent        INT NULL,
        Code            NVARCHAR(50)  NOT NULL,
        Name            NVARCHAR(200) NOT NULL,
        Sound           NVARCHAR(100) NULL,
        Importance      TINYINT       NOT NULL DEFAULT 3, -- 1:Low .. 5:Max
        Lights          BIT           NOT NULL DEFAULT 0,
        LightColor      VARCHAR(20)   NULL,
        Vibration       BIT           NOT NULL DEFAULT 1,
        Icon            NVARCHAR(255) NULL,
        Remark          NVARCHAR(500) NULL,
        Sort            INT           NOT NULL DEFAULT 0,
        IsDisabled      BIT           NOT NULL DEFAULT 0,
        IsDeleted       BIT           NOT NULL DEFAULT 0,
        CreatedBy       NVARCHAR(100) NULL,
        CreatedDate     DATETIME2(3)  NOT NULL DEFAULT SYSUTCDATETIME(),
        ModifiedBy      NVARCHAR(100) NULL,
        ModifiedDate    DATETIME2(3)  NULL
    );
    CREATE UNIQUE INDEX UX_OSM_Category_Code ON dbo.tbl_OSM_Category(Code) WHERE IsDeleted = 0;
END;
