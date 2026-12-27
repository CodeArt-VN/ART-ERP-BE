IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'pm') EXEC(N'CREATE SCHEMA pm');

IF OBJECT_ID(N'pm.Project', N'U') IS NULL
BEGIN
    CREATE TABLE pm.Project
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Code nvarchar(64) NOT NULL,
        Name nvarchar(256) NOT NULL,
        PartnerId int NULL,
        PartnerName nvarchar(256) NULL,
        CreatedBy nvarchar(128) NOT NULL,
        CreatedDate datetime2 NOT NULL,
        ModifiedBy nvarchar(128) NOT NULL,
        ModifiedDate datetime2 NOT NULL,
        CONSTRAINT UQ_pm_Project_Code UNIQUE (Code)
    );
END;

IF OBJECT_ID(N'pm.Timesheet', N'U') IS NULL
BEGIN
    CREATE TABLE pm.Timesheet
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProjectId int NOT NULL,
        TaskId int NULL,
        StaffId int NOT NULL,
        WorkDate date NOT NULL,
        Hours decimal(9,2) NOT NULL,
        Remark nvarchar(512) NULL,
        CreatedBy nvarchar(128) NOT NULL,
        CreatedDate datetime2 NOT NULL,
        ModifiedBy nvarchar(128) NOT NULL,
        ModifiedDate datetime2 NOT NULL
    );
    CREATE INDEX IX_pm_Timesheet_ProjectId ON pm.Timesheet (ProjectId, WorkDate);
END;
