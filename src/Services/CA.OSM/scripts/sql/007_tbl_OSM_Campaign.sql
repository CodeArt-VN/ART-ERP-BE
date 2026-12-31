-- CA.OSM: tbl_OSM_Campaign. Idempotent. Run on each tenant business database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_Campaign', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.tbl_OSM_Campaign', N'Epoch') IS NULL
    THROW 50000, N'dbo.tbl_OSM_Campaign exists with a legacy schema. Migrate or rename it before applying CA.OSM.', 1;

IF OBJECT_ID(N'dbo.tbl_OSM_Campaign', N'U') IS NULL
BEGIN
    -- One header row per send. Id is INT so CA.DtoGen and MapCrud can expose it.
    CREATE TABLE dbo.tbl_OSM_Campaign (
        Id                  INT IDENTITY(1,1) PRIMARY KEY,
        RequestId           UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),
        SourceService       VARCHAR(50)      NOT NULL DEFAULT 'CA.OSM',
        IDBranch            INT              NULL,
        IDCategory          INT              NOT NULL,
        IDTemplate          INT              NULL,
        ChannelsCsv         VARCHAR(100)     NOT NULL,
        AudienceType        TINYINT          NOT NULL, -- 1:DirectUsers, 2:AllActive, 3:Segment
        AudienceJson        NVARCHAR(MAX)    NULL,
        Title               NVARCHAR(300)    NULL,
        SubTitle            NVARCHAR(300)    NULL,
        Body                NVARCHAR(MAX)    NULL,
        DataJson            NVARCHAR(MAX)    NULL,
        Priority            TINYINT          NOT NULL DEFAULT 2,
        ScheduleTime        DATETIME2(3)     NULL,
        Epoch               INT              NOT NULL DEFAULT 1,
        DesiredState        VARCHAR(16)      NOT NULL DEFAULT 'Draft', -- Draft|Scheduled|Running|Paused|Stopped
        ActualState         VARCHAR(16)      NOT NULL DEFAULT 'Draft',
        LastCheckpointSeq   BIGINT           NOT NULL DEFAULT 0,
        TotalTarget         BIGINT           NOT NULL DEFAULT 0,
        SentCount           BIGINT           NOT NULL DEFAULT 0,
        FailedCount         BIGINT           NOT NULL DEFAULT 0,
        CompletedDate       DATETIME2(3)     NULL,
        IsDisabled          BIT              NOT NULL DEFAULT 0,
        IsDeleted           BIT              NOT NULL DEFAULT 0,
        CreatedBy           NVARCHAR(100)    NULL,
        CreatedDate         DATETIME2(3)     NOT NULL DEFAULT SYSUTCDATETIME(),
        ModifiedBy          NVARCHAR(100)    NULL,
        ModifiedDate        DATETIME2(3)     NULL
    );
    CREATE UNIQUE INDEX UX_OSM_Campaign_RequestId ON dbo.tbl_OSM_Campaign(RequestId);
    CREATE INDEX IX_OSM_Campaign_State ON dbo.tbl_OSM_Campaign(DesiredState, ScheduleTime) WHERE IsDeleted = 0;
END;
