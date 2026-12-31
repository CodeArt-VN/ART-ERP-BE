-- CA.OSM: tbl_OSM_Template. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_Template', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_Template', N'ChannelCode') IS NULL
    THROW 50000, N'dbo.tbl_OSM_Template exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_Template', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_Template (
        Id              INT IDENTITY(1,1) PRIMARY KEY,
        IDBranch        INT           NULL,
        IDCategory      INT           NOT NULL,
        ChannelCode     VARCHAR(30)   NOT NULL,
        Code            VARCHAR(100)  NOT NULL,
        Name            NVARCHAR(200) NOT NULL,
        Lang            VARCHAR(10)   NOT NULL DEFAULT 'vi',
        Subject         NVARCHAR(300) NULL,
        Body            NVARCHAR(MAX) NOT NULL,
        Remark          NVARCHAR(500) NULL,
        Sort            INT           NOT NULL DEFAULT 0,
        IsDisabled      BIT           NOT NULL DEFAULT 0,
        IsDeleted       BIT           NOT NULL DEFAULT 0,
        CreatedBy       NVARCHAR(100) NULL,
        CreatedDate     DATETIME2(3)  NOT NULL DEFAULT SYSUTCDATETIME(),
        ModifiedBy      NVARCHAR(100) NULL,
        ModifiedDate    DATETIME2(3)  NULL,
        CONSTRAINT FK_OSM_Template_Category FOREIGN KEY (IDCategory) REFERENCES dbo.tbl_OSM_Category(Id)
    );
    CREATE UNIQUE INDEX UX_OSM_Template_Code_Channel_Lang
        ON dbo.tbl_OSM_Template(Code, ChannelCode, Lang) WHERE IsDeleted = 0;
END;
