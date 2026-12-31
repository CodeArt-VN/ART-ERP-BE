-- CA.OSM.Execution: tbl_OSM_RateLimitCounter. Idempotent. Multi-tenant with TenantId.
-- Fallback counter when Redis is not configured.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_OSM_RateLimitCounter', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_OSM_RateLimitCounter (
        TenantId          VARCHAR(100)    NOT NULL,
        ChannelCode       VARCHAR(30)     NOT NULL,
        Provider          VARCHAR(50)     NOT NULL,
        WindowStart       DATETIME2(3)    NOT NULL,
        CallCount         INT             NOT NULL DEFAULT 0,
        CONSTRAINT PK_OSM_RateLimitCounter PRIMARY KEY (TenantId, ChannelCode, Provider, WindowStart)
    );
    CREATE INDEX IX_OSM_RateLimit_TenantChannel ON dbo.tbl_OSM_RateLimitCounter(TenantId, ChannelCode);
    CREATE INDEX IX_OSM_RateLimit_Window ON dbo.tbl_OSM_RateLimitCounter(WindowStart);
END;
