-- CA.TenantManagement: tenant management schema.
-- Idempotent. Run once on the catalog (connection master) database.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'dbo') EXEC(N'CREATE SCHEMA dbo');

-- ============================================================================
-- Module: module catalog (shared across all tenants)
-- ============================================================================
IF OBJECT_ID(N'dbo.Module', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Module
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        Code NVARCHAR(64) NOT NULL,
        Name NVARCHAR(256) NOT NULL,
        Sort INT NOT NULL CONSTRAINT DF_Module_Sort DEFAULT (0),
        IsCore BIT NOT NULL CONSTRAINT DF_Module_IsCore DEFAULT (0),
        IsActive BIT NOT NULL CONSTRAINT DF_Module_IsActive DEFAULT (1),
        Remark NVARCHAR(512) NULL,

        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_Module_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_Module_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        RowVersion ROWVERSION NOT NULL,

        CONSTRAINT PK_Module PRIMARY KEY (Id),
        CONSTRAINT UQ_Module_Code UNIQUE (Code)
    );
END;

-- ============================================================================
-- SubscriptionPlan: available subscription plans
-- ============================================================================
IF OBJECT_ID(N'dbo.SubscriptionPlan', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SubscriptionPlan
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        Code NVARCHAR(64) NOT NULL,
        Name NVARCHAR(256) NOT NULL,
        BillingCycle TINYINT NOT NULL CONSTRAINT DF_SubscriptionPlan_BillingCycle DEFAULT (1),
        Price DECIMAL(18, 2) NOT NULL CONSTRAINT DF_SubscriptionPlan_Price DEFAULT (0),
        Currency NVARCHAR(8) NOT NULL CONSTRAINT DF_SubscriptionPlan_Currency DEFAULT (N'VND'),
        MaxUsers INT NULL,
        TrialDays TINYINT NOT NULL CONSTRAINT DF_SubscriptionPlan_TrialDays DEFAULT (0),
        IsPublic BIT NOT NULL CONSTRAINT DF_SubscriptionPlan_IsPublic DEFAULT (1),
        IsActive BIT NOT NULL CONSTRAINT DF_SubscriptionPlan_IsActive DEFAULT (1),
        Remark NVARCHAR(512) NULL,

        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_SubscriptionPlan_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_SubscriptionPlan_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        RowVersion ROWVERSION NOT NULL,

        CONSTRAINT PK_SubscriptionPlan PRIMARY KEY (Id),
        CONSTRAINT UQ_SubscriptionPlan_Code UNIQUE (Code)
    );
END;

-- ============================================================================
-- PlanModule: which modules are included in each plan
-- ============================================================================
IF OBJECT_ID(N'dbo.PlanModule', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanModule
    (
        PlanId INT NOT NULL,
        ModuleId INT NOT NULL,

        CONSTRAINT PK_PlanModule PRIMARY KEY (PlanId, ModuleId),
        CONSTRAINT FK_PlanModule_Plan FOREIGN KEY (PlanId) REFERENCES dbo.SubscriptionPlan(Id),
        CONSTRAINT FK_PlanModule_Module FOREIGN KEY (ModuleId) REFERENCES dbo.Module(Id)
    );
END;

-- ============================================================================
-- PlanLimit: usage limits per plan (key-value)
-- ============================================================================
IF OBJECT_ID(N'dbo.PlanLimit', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanLimit
    (
        PlanId INT NOT NULL,
        LimitKey NVARCHAR(128) NOT NULL,
        LimitValue BIGINT NULL,

        CONSTRAINT PK_PlanLimit PRIMARY KEY (PlanId, LimitKey),
        CONSTRAINT FK_PlanLimit_Plan FOREIGN KEY (PlanId) REFERENCES dbo.SubscriptionPlan(Id),
        CONSTRAINT CK_PlanLimit_LimitValue CHECK (LimitValue IS NULL OR LimitValue >= 0)
    );

    CREATE INDEX IX_PlanLimit_Key ON dbo.PlanLimit (PlanId, LimitKey);
END;

-- ============================================================================
-- Tenant: core tenant entity
-- ============================================================================
IF OBJECT_ID(N'dbo.Tenant', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Tenant
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        Code NVARCHAR(64) NOT NULL,
        Name NVARCHAR(256) NOT NULL,
        Subdomain NVARCHAR(128) NULL,
        Status TINYINT NOT NULL CONSTRAINT DF_Tenant_Status DEFAULT (1),
        TimeZone NVARCHAR(128) NOT NULL CONSTRAINT DF_Tenant_TimeZone DEFAULT (N'SE Asia Standard Time'),
        Remark NVARCHAR(512) NULL,

        CreatedBy NVARCHAR(128) NOT NULL,
        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_Tenant_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy NVARCHAR(128) NOT NULL,
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_Tenant_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted BIT NOT NULL CONSTRAINT DF_Tenant_IsDeleted DEFAULT (0),
        RowVersion ROWVERSION NOT NULL,

        CONSTRAINT PK_Tenant PRIMARY KEY (Id),
        CONSTRAINT UQ_Tenant_Code UNIQUE (Code)
    );
END;

-- ============================================================================
-- TenantHost: domain/host assigned to a tenant
-- ============================================================================
IF OBJECT_ID(N'dbo.TenantHost', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantHost
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        TenantId INT NOT NULL,
        HostName NVARCHAR(253) NOT NULL,
        IsPrimary BIT NOT NULL CONSTRAINT DF_TenantHost_IsPrimary DEFAULT (0),

        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantHost_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantHost_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted BIT NOT NULL CONSTRAINT DF_TenantHost_IsDeleted DEFAULT (0),
        RowVersion ROWVERSION NOT NULL,

        CONSTRAINT PK_TenantHost PRIMARY KEY (Id),
        CONSTRAINT FK_TenantHost_Tenant FOREIGN KEY (TenantId) REFERENCES dbo.Tenant(Id),
        CONSTRAINT UQ_TenantHost_Host UNIQUE (HostName)
    );

    CREATE INDEX IX_TenantHost_Tenant ON dbo.TenantHost (TenantId, IsDeleted);
END;

-- ============================================================================
-- TenantHostVerify: domain verification tokens
-- ============================================================================
IF OBJECT_ID(N'dbo.TenantHostVerify', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantHostVerify
    (
        TenantHostId INT NOT NULL CONSTRAINT PK_TenantHostVerify PRIMARY KEY,
        VerifyToken NVARCHAR(64) NOT NULL,
        Status TINYINT NOT NULL CONSTRAINT DF_TenantHostVerify_Status DEFAULT (0),
        VerifiedDate DATETIME2(0) NULL,

        CONSTRAINT FK_TenantHostVerify_Host FOREIGN KEY (TenantHostId) REFERENCES dbo.TenantHost(Id)
    );
END;

-- ============================================================================
-- TenantDatabase: tenant database mapping (catalog-level)
-- ============================================================================
IF OBJECT_ID(N'dbo.TenantDatabase', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantDatabase
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        TenantId INT NOT NULL,
        ServerName NVARCHAR(256) NOT NULL,
        DatabaseName NVARCHAR(128) NOT NULL,
        AuthMode TINYINT NOT NULL CONSTRAINT DF_TenantDatabase_AuthMode DEFAULT (1),
        Status TINYINT NOT NULL CONSTRAINT DF_TenantDatabase_Status DEFAULT (1),

        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantDatabase_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantDatabase_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted BIT NOT NULL CONSTRAINT DF_TenantDatabase_IsDeleted DEFAULT (0),

        CONSTRAINT PK_TenantDatabase PRIMARY KEY (Id),
        CONSTRAINT FK_TenantDatabase_Tenant FOREIGN KEY (TenantId) REFERENCES dbo.Tenant(Id),
        CONSTRAINT UQ_TenantDatabase_Name UNIQUE (TenantId, DatabaseName)
    );

    CREATE INDEX IX_TenantDatabase_Status ON dbo.TenantDatabase (TenantId, Status) WHERE Status = 1;
END;

-- ============================================================================
-- TenantSubscription: active subscriptions per tenant
-- ============================================================================
IF OBJECT_ID(N'dbo.TenantSubscription', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantSubscription
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        TenantId INT NOT NULL,
        PlanId INT NOT NULL,
        Status TINYINT NOT NULL CONSTRAINT DF_TenantSubscription_Status DEFAULT (2),
        SeatCount INT NOT NULL CONSTRAINT DF_TenantSubscription_SeatCount DEFAULT (1),
        StartDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantSubscription_StartDate DEFAULT (SYSUTCDATETIME()),
        EndDate DATETIME2(0) NULL,
        TrialEndDate DATETIME2(0) NULL,
        AutoRenew BIT NOT NULL CONSTRAINT DF_TenantSubscription_AutoRenew DEFAULT (1),

        CreatedBy NVARCHAR(128) NOT NULL,
        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantSubscription_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy NVARCHAR(128) NOT NULL,
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantSubscription_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted BIT NOT NULL CONSTRAINT DF_TenantSubscription_IsDeleted DEFAULT (0),
        RowVersion ROWVERSION NOT NULL,

        CONSTRAINT PK_TenantSubscription PRIMARY KEY (Id),
        CONSTRAINT FK_TenantSubscription_Tenant FOREIGN KEY (TenantId) REFERENCES dbo.Tenant(Id),
        CONSTRAINT FK_TenantSubscription_Plan FOREIGN KEY (PlanId) REFERENCES dbo.SubscriptionPlan(Id),
        CONSTRAINT CK_TenantSubscription_Seats CHECK (SeatCount > 0)
    );

    CREATE INDEX IX_TenantSubscription_Tenant ON dbo.TenantSubscription (TenantId, IsDeleted);
END;

-- ============================================================================
-- TenantModule: module licensing per tenant (merged from code)
-- ============================================================================
IF OBJECT_ID(N'dbo.TenantModule', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantModule
    (
        TenantId INT NOT NULL,
        ModuleId INT NOT NULL,
        Source TINYINT NOT NULL CONSTRAINT DF_TenantModule_Source DEFAULT (2),
        IsEnabled BIT NOT NULL CONSTRAINT DF_TenantModule_IsEnabled DEFAULT (0),

        ExpireDate DATETIME2(0) NULL,
        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantModule_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantModule_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted BIT NOT NULL CONSTRAINT DF_TenantModule_IsDeleted DEFAULT (0),

        CONSTRAINT PK_TenantModule PRIMARY KEY (TenantId, ModuleId),
        CONSTRAINT FK_TenantModule_Tenant FOREIGN KEY (TenantId) REFERENCES dbo.Tenant(Id),
        CONSTRAINT FK_TenantModule_Module FOREIGN KEY (ModuleId) REFERENCES dbo.Module(Id)
    );

    CREATE INDEX IX_TenantModule_Module ON dbo.TenantModule (ModuleId, TenantId);
END;

-- ============================================================================
-- TenantClientKey: API client keys per tenant
-- ============================================================================
IF OBJECT_ID(N'dbo.TenantClientKey', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantClientKey
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        TenantId INT NOT NULL,
        KeyPrefix NVARCHAR(16) NOT NULL,
        KeyHash NVARCHAR(64) NOT NULL,
        Name NVARCHAR(256) NOT NULL CONSTRAINT DF_TenantClientKey_Name DEFAULT (N'Client key'),
        Status TINYINT NOT NULL CONSTRAINT DF_TenantClientKey_Status DEFAULT (1),
        ExpireDate DATETIME2(0) NULL,
        LastUsedDate DATETIME2(0) NULL,

        CreatedBy NVARCHAR(128) NOT NULL,
        CreatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantClientKey_CreatedDate DEFAULT (SYSUTCDATETIME()),
        ModifiedBy NVARCHAR(128) NOT NULL,
        ModifiedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantClientKey_ModifiedDate DEFAULT (SYSUTCDATETIME()),
        IsDeleted BIT NOT NULL CONSTRAINT DF_TenantClientKey_IsDeleted DEFAULT (0),

        CONSTRAINT PK_TenantClientKey PRIMARY KEY (Id),
        CONSTRAINT FK_TenantClientKey_Tenant FOREIGN KEY (TenantId) REFERENCES dbo.Tenant(Id),
        CONSTRAINT UQ_TenantClientKey_Hash UNIQUE (KeyHash)
    );

    CREATE INDEX IX_TenantClientKey_Tenant ON dbo.TenantClientKey (TenantId, IsDeleted);
END;

-- ============================================================================
-- SubscriptionAuditLog: audit trail for subscription changes
-- ============================================================================
IF OBJECT_ID(N'dbo.SubscriptionAuditLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SubscriptionAuditLog
    (
        Id INT IDENTITY(1, 1) NOT NULL,
        TenantId INT NOT NULL,
        SubscriptionId INT NULL,
        Action NVARCHAR(128) NOT NULL,
        OldPlanId INT NULL,
        NewPlanId INT NULL,
        OldSeatCount INT NULL,
        NewSeatCount INT NULL,
        ChangedBy NVARCHAR(128) NOT NULL,
        ChangedAt DATETIME2(0) NOT NULL CONSTRAINT DF_SubscriptionAuditLog_ChangedAt DEFAULT (SYSUTCDATETIME()),
        Remark NVARCHAR(512) NULL,

        CONSTRAINT PK_SubscriptionAuditLog PRIMARY KEY (Id),
        CONSTRAINT FK_SubscriptionAuditLog_Tenant FOREIGN KEY (TenantId) REFERENCES dbo.Tenant(Id)
    );

    CREATE INDEX IX_SubscriptionAuditLog_Tenant ON dbo.SubscriptionAuditLog (TenantId, Id DESC);
END;

-- ============================================================================
-- TenantUsage: usage tracking per tenant (aggregated counters)
-- ============================================================================
IF OBJECT_ID(N'dbo.TenantUsage', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TenantUsage
    (
        TenantId INT NOT NULL CONSTRAINT PK_TenantUsage PRIMARY KEY,
        ActiveUserCount INT NOT NULL CONSTRAINT DF_TenantUsage_ActiveUserCount DEFAULT (0),
        StorageUsedMb BIGINT NOT NULL CONSTRAINT DF_TenantUsage_StorageUsedMb DEFAULT (0),
        UpdatedDate DATETIME2(0) NOT NULL CONSTRAINT DF_TenantUsage_UpdatedDate DEFAULT (SYSUTCDATETIME()),

        CONSTRAINT FK_TenantUsage_Tenant FOREIGN KEY (TenantId) REFERENCES dbo.Tenant(Id),
        CONSTRAINT CK_TenantUsage_Users CHECK (ActiveUserCount >= 0),
        CONSTRAINT CK_TenantUsage_Storage CHECK (StorageUsedMb >= 0)
    );
END;

-- ============================================================================
-- vw_TenantLiveSubscription: view for active subscriptions with plan info
-- ============================================================================
IF OBJECT_ID(N'dbo.vw_TenantLiveSubscription', N'V') IS NULL
BEGIN
    EXEC(N'CREATE VIEW dbo.vw_TenantLiveSubscription AS
SELECT
    s.TenantId,
    s.PlanId,
    s.SeatCount
FROM dbo.TenantSubscription s
WHERE s.IsDeleted = 0 AND s.Status IN (1, 2, 3)
  AND (s.EndDate IS NULL OR s.EndDate >= SYSUTCDATETIME())');
END;

-- ============================================================================
-- Seed: default modules (core ERP modules)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM dbo.Module WHERE Code = N'ERP')
BEGIN
    INSERT INTO dbo.Module (Code, Name, Sort, IsCore) VALUES
    (N'ERP',        N'ERP - Enterprise Resource Planning',       1,  0),
    (N'SALES',      N'Sales & Distribution',                     2,  0),
    (N'PURCHASE',   N'Purchase & Procurement',                   3,  0),
    (N'STOCK',      N'Warehouse & Inventory',                    4,  0),
    (N'ACCOUNTING', N'Accounting & Finance',                     5,  1),
    (N'HRM',        N'Human Resource Management',                6,  0),
    (N'CRM',        N'Customer Relationship Management',         7,  0),
    (N'MRP',        N'Material Requirements Planning',           8,  0),
    (N'PROJECT',    N'Project Management',                       9,  0),
    (N'ASSET',      N'Fixed Asset Management',                  10,  0),
    (N'REPORT',     N'Reports & Analytics',                     11,  0),
    (N'SETTING',    N'Tenant Settings',                         12,  1);
END;

-- ============================================================================
-- Seed: default subscription plans (Free, Basic, Pro, Enterprise)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM dbo.SubscriptionPlan WHERE Code = N'FREE')
BEGIN
    INSERT INTO dbo.SubscriptionPlan (Code, Name, BillingCycle, Price, Currency, MaxUsers, TrialDays, IsPublic, IsActive) VALUES
    (N'FREE',       N'Free',              1, 0,          N'VND', NULL, 30, 1, 1),
    (N'BASIC',      N'Basic',             1, 490000,     N'VND', 10,   14, 1, 1),
    (N'PRO',        N'Professional',      1, 1990000,    N'VND', 50,   14, 1, 1),
    (N'ENTERPRISE', N'Enterprise',        2, 0,          N'VND', NULL, 0,  1, 1);

    -- Free plan modules
    INSERT INTO dbo.PlanModule (PlanId, ModuleId)
    SELECT sp.Id, m.Id FROM dbo.SubscriptionPlan sp CROSS JOIN dbo.Module m WHERE sp.Code = N'FREE' AND m.Code IN (N'SETTING', N'REPORT');

    -- Basic plan modules
    INSERT INTO dbo.PlanModule (PlanId, ModuleId)
    SELECT sp.Id, m.Id FROM dbo.SubscriptionPlan sp CROSS JOIN dbo.Module m WHERE sp.Code = N'BASIC' AND m.Code IN (N'SETTING', N'REPORT', N'ERP', N'ACCOUNTING', N'STOCK');

    -- Pro plan modules
    INSERT INTO dbo.PlanModule (PlanId, ModuleId)
    SELECT sp.Id, m.Id FROM dbo.SubscriptionPlan sp CROSS JOIN dbo.Module m WHERE sp.Code = N'PRO' AND m.Code IN (N'SETTING', N'REPORT', N'ERP', N'ACCOUNTING', N'STOCK', N'SALES', N'PURCHASE', N'HRM');

    -- Enterprise plan modules (all)
    INSERT INTO dbo.PlanModule (PlanId, ModuleId)
    SELECT sp.Id, m.Id FROM dbo.SubscriptionPlan sp CROSS JOIN dbo.Module m WHERE sp.Code = N'ENTERPRISE' AND m.IsActive = 1;

    -- Free plan limits
    INSERT INTO dbo.PlanLimit (PlanId, LimitKey, LimitValue) VALUES
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'FREE'),  N'MaxSeats',       5),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'FREE'),  N'StorageMb',      1024),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'FREE'),  N'ApiCallsPerDay', 1000);

    -- Basic plan limits
    INSERT INTO dbo.PlanLimit (PlanId, LimitKey, LimitValue) VALUES
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'BASIC'),  N'MaxSeats',      10),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'BASIC'),  N'StorageMb',     10240),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'BASIC'),  N'ApiCallsPerDay', 10000);

    -- Pro plan limits
    INSERT INTO dbo.PlanLimit (PlanId, LimitKey, LimitValue) VALUES
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'PRO'),  N'MaxSeats',      50),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'PRO'),  N'StorageMb',     51200),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'PRO'),  N'ApiCallsPerDay', 100000);

    -- Enterprise plan limits (NULL = unlimited)
    INSERT INTO dbo.PlanLimit (PlanId, LimitKey, LimitValue) VALUES
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'ENTERPRISE'),  N'MaxSeats',      NULL),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'ENTERPRISE'),  N'StorageMb',     NULL),
        ((SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'ENTERPRISE'),  N'ApiCallsPerDay', NULL);
END;

-- ============================================================================
-- Seed: default tenants (development)
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM dbo.Tenant WHERE Code = N'ART')
BEGIN
    -- Tenant: ART-ERP (Pro plan, 10 seats)
    DECLARE @artId INT;
    INSERT INTO dbo.Tenant (Code, Name, Subdomain, Status, TimeZone, Remark, CreatedBy, ModifiedBy)
    VALUES (N'ART', N'ART-ERP Demo', N'shopshop', 1, N'SE Asia Standard Time', N'ART-ERP main tenant', N'seed', N'seed');
    SET @artId = SCOPE_IDENTITY();

    -- Subscription: Pro plan
    INSERT INTO dbo.TenantSubscription (TenantId, PlanId, Status, SeatCount, StartDate, AutoRenew, CreatedBy, ModifiedBy)
    VALUES (@artId, (SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'PRO'), 2, 10, SYSUTCDATETIME(), 1, N'seed', N'seed');

    -- Copy Pro modules
    INSERT INTO dbo.TenantModule (TenantId, ModuleId, Source, IsEnabled)
    SELECT @artId, pm.ModuleId, 1, 1 FROM dbo.PlanModule pm WHERE pm.PlanId = (SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'PRO');

    -- Hosts: localhost, shopshop.localhost
    INSERT INTO dbo.TenantHost (TenantId, HostName, IsPrimary) VALUES (@artId, N'localhost', 1);
    INSERT INTO dbo.TenantHost (TenantId, HostName, IsPrimary) VALUES (@artId, N'shopshop.localhost', 0);

    -- Usage
    INSERT INTO dbo.TenantUsage (TenantId, ActiveUserCount, StorageUsedMb) VALUES (@artId, 3, 256);
END;

IF NOT EXISTS (SELECT 1 FROM dbo.Tenant WHERE Code = N'ADOR')
BEGIN
    -- Tenant: Adora (Basic plan, 5 seats)
    DECLARE @adoraId INT;
    INSERT INTO dbo.Tenant (Code, Name, Subdomain, Status, TimeZone, Remark, CreatedBy, ModifiedBy)
    VALUES (N'ADOR', N'Adora Fashion Store', N'adora', 1, N'SE Asia Standard Time', N'Adora fashion e-commerce tenant', N'seed', N'seed');
    SET @adoraId = SCOPE_IDENTITY();

    -- Subscription: Basic plan
    INSERT INTO dbo.TenantSubscription (TenantId, PlanId, Status, SeatCount, StartDate, AutoRenew, CreatedBy, ModifiedBy)
    VALUES (@adoraId, (SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'BASIC'), 2, 5, SYSUTCDATETIME(), 1, N'seed', N'seed');

    -- Copy Basic modules
    INSERT INTO dbo.TenantModule (TenantId, ModuleId, Source, IsEnabled)
    SELECT @adoraId, pm.ModuleId, 1, 1 FROM dbo.PlanModule pm WHERE pm.PlanId = (SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'BASIC');

    -- Hosts: adora.localhost, adora.appcenter.vn
    INSERT INTO dbo.TenantHost (TenantId, HostName, IsPrimary) VALUES (@adoraId, N'adora.localhost', 0);
    INSERT INTO dbo.TenantHost (TenantId, HostName, IsPrimary) VALUES (@adoraId, N'adora.appcenter.vn', 1);

    -- Usage
    INSERT INTO dbo.TenantUsage (TenantId, ActiveUserCount, StorageUsedMb) VALUES (@adoraId, 2, 128);
END;

IF NOT EXISTS (SELECT 1 FROM dbo.Tenant WHERE Code = N'DEMO')
BEGIN
    -- Tenant: Demo (Free plan, 3 seats)
    DECLARE @demoId INT;
    INSERT INTO dbo.Tenant (Code, Name, Subdomain, Status, TimeZone, Remark, CreatedBy, ModifiedBy)
    VALUES (N'DEMO', N'Free Demo Tenant', N'demo', 1, N'SE Asia Standard Time', N'Free tier demo tenant', N'seed', N'seed');
    SET @demoId = SCOPE_IDENTITY();

    -- Subscription: Free plan
    INSERT INTO dbo.TenantSubscription (TenantId, PlanId, Status, SeatCount, StartDate, AutoRenew, CreatedBy, ModifiedBy)
    VALUES (@demoId, (SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'FREE'), 2, 3, SYSUTCDATETIME(), 1, N'seed', N'seed');

    -- Copy Free modules
    INSERT INTO dbo.TenantModule (TenantId, ModuleId, Source, IsEnabled)
    SELECT @demoId, pm.ModuleId, 1, 1 FROM dbo.PlanModule pm WHERE pm.PlanId = (SELECT Id FROM dbo.SubscriptionPlan WHERE Code = N'FREE');

    -- Host: demo.localhost
    INSERT INTO dbo.TenantHost (TenantId, HostName, IsPrimary) VALUES (@demoId, N'demo.localhost', 1);

    -- Usage
    INSERT INTO dbo.TenantUsage (TenantId, ActiveUserCount, StorageUsedMb) VALUES (@demoId, 1, 32);
END;

-- ============================================================================
-- Seed: tenant database mappings
-- ============================================================================
IF NOT EXISTS (SELECT 1 FROM dbo.TenantDatabase WHERE DatabaseName = N'IN-ERP-dev')
BEGIN
    INSERT INTO dbo.TenantDatabase (TenantId, ServerName, DatabaseName, AuthMode, Status)
    SELECT TOP 1 t.Id, N'(local)', N'IN-ERP-dev', 1, 1 FROM dbo.Tenant t WHERE t.Code = N'ART';
END;

IF NOT EXISTS (SELECT 1 FROM dbo.TenantDatabase WHERE DatabaseName = N'ADORA')
BEGIN
    INSERT INTO dbo.TenantDatabase (TenantId, ServerName, DatabaseName, AuthMode, Status)
    SELECT TOP 1 t.Id, N'(local)', N'ADORA', 1, 1 FROM dbo.Tenant t WHERE t.Code = N'ADOR';
END;
