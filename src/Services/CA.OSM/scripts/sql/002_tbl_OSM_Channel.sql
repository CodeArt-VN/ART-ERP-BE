-- CA.OSM: tbl_OSM_Channel. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_Channel', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_Channel', N'RateLimitPerSec') IS NULL
    THROW 50000, N'dbo.tbl_OSM_Channel exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_Channel', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_Channel (
        Id              INT IDENTITY(1,1) PRIMARY KEY,
        Code            VARCHAR(30)   NOT NULL, -- INAPP | PUSH | EMAIL | SMS | WEBHOOK
        Name            NVARCHAR(100) NOT NULL,
        MaxConcurrency  INT           NOT NULL DEFAULT 10,
        RateLimitPerSec INT           NOT NULL DEFAULT 100,
        Remark          NVARCHAR(500) NULL,
        Sort            INT           NOT NULL DEFAULT 0,
        IsDisabled      BIT           NOT NULL DEFAULT 0,
        IsDeleted       BIT           NOT NULL DEFAULT 0,
        CreatedBy       NVARCHAR(100) NULL,
        CreatedDate     DATETIME2(3)  NOT NULL DEFAULT SYSUTCDATETIME(),
        ModifiedBy      NVARCHAR(100) NULL,
        ModifiedDate    DATETIME2(3)  NULL
    );
    CREATE UNIQUE INDEX UX_OSM_Channel_Code ON dbo.tbl_OSM_Channel(Code) WHERE IsDeleted = 0;
END;

INSERT INTO dbo.tbl_OSM_Channel (Code, Name, MaxConcurrency, RateLimitPerSec, Sort, CreatedBy)
SELECT v.Code, v.Name, v.MaxConcurrency, v.RateLimitPerSec, v.Sort, N'system'
FROM (VALUES
    ('INAPP', N'In-App', 4, 100000, 1),
    ('PUSH', N'Push', 10, 500, 2),
    ('EMAIL', N'Email', 5, 50, 3),
    ('SMS', N'SMS', 5, 20, 4),
    ('WEBHOOK', N'Webhook', 5, 50, 5)
) AS v(Code, Name, MaxConcurrency, RateLimitPerSec, Sort)
WHERE NOT EXISTS (SELECT 1 FROM dbo.tbl_OSM_Channel c WHERE c.Code = v.Code AND c.IsDeleted = 0);
