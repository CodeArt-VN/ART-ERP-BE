-- CA.Identity: Contact.IDUser. Links login users to CRM contacts.
-- Idempotent. Run on each tenant business database.
-- Staff identity stays on Contact.IsStaff + Contact.RefId. Does not add StaffID to tbl_ID_User.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

GO

IF OBJECT_ID(N'dbo.tbl_CRM_Contact', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.tbl_CRM_Contact', N'IDUser') IS NULL
BEGIN
    ALTER TABLE dbo.tbl_CRM_Contact ADD IDUser nvarchar(128) NULL;
END;

GO

IF OBJECT_ID(N'dbo.tbl_CRM_Contact', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.tbl_HRM_Staff', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.tbl_CRM_Contact', N'IDUser') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_CRM_Contact
    (
        IDBranch, Code, Name, Email, IsPersonal, IsStaff, IsCustomer, IsVendor, RefId,
        CreatedBy, ModifiedBy, CreatedDate, ModifiedDate, IsDeleted, IsDisabled
    )
    SELECT
        s.IDBranch,
        LEFT(ISNULL(NULLIF(LTRIM(RTRIM(s.Code)), N''), N'STAFF' + CONVERT(nvarchar(20), s.Id)), 256),
        LEFT(ISNULL(NULLIF(LTRIM(RTRIM(s.FullName)), N''), N'Staff ' + CONVERT(nvarchar(20), s.Id)), 512),
        s.Email,
        1,
        1,
        0,
        0,
        s.Id,
        N'migrate',
        N'migrate',
        GETDATE(),
        GETDATE(),
        0,
        0
    FROM dbo.tbl_HRM_Staff s
    WHERE s.IsDeleted = 0
      AND NOT EXISTS (
            SELECT 1
            FROM dbo.tbl_CRM_Contact c
            WHERE c.IsDeleted = 0
              AND c.IsStaff = 1
              AND c.RefId = s.Id
        );
END;

GO

IF OBJECT_ID(N'dbo.tbl_CRM_Contact', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.tbl_ID_User', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.tbl_CRM_Contact', N'IDUser') IS NOT NULL
BEGIN
    UPDATE c
    SET c.IDUser = u.Id,
        c.ModifiedBy = N'migrate',
        c.ModifiedDate = GETDATE()
    FROM dbo.tbl_CRM_Contact c
    INNER JOIN dbo.AspNetUsers a
        ON a.StaffID IS NOT NULL
       AND a.StaffID <> 0
       AND c.IsStaff = 1
       AND c.RefId = a.StaffID
    INNER JOIN dbo.tbl_ID_User u
        ON u.Id = a.Id
       AND u.IsDeleted = 0
    WHERE c.IsDeleted = 0
      AND c.IDUser IS NULL
      AND NOT EXISTS (
            SELECT 1
            FROM dbo.tbl_CRM_Contact x
            WHERE x.IsDeleted = 0
              AND x.IDUser = u.Id
        );

    UPDATE c
    SET c.IDUser = u.Id,
        c.ModifiedBy = N'migrate',
        c.ModifiedDate = GETDATE()
    FROM dbo.tbl_CRM_Contact c
    INNER JOIN dbo.AspNetUsers a
        ON a.IDBusinessPartner IS NOT NULL
       AND a.IDBusinessPartner <> 0
       AND c.Id = a.IDBusinessPartner
    INNER JOIN dbo.tbl_ID_User u
        ON u.Id = a.Id
       AND u.IsDeleted = 0
    WHERE c.IsDeleted = 0
      AND c.IDUser IS NULL
      AND NOT EXISTS (
            SELECT 1
            FROM dbo.tbl_CRM_Contact x
            WHERE x.IsDeleted = 0
              AND x.IDUser = u.Id
        );

    UPDATE c
    SET c.IDUser = u.Id,
        c.ModifiedBy = N'migrate',
        c.ModifiedDate = GETDATE()
    FROM dbo.tbl_CRM_Contact c
    INNER JOIN dbo.AspNetUsers a
        ON a.CustomerId IS NOT NULL
       AND a.CustomerId <> 0
       AND c.Id = a.CustomerId
    INNER JOIN dbo.tbl_ID_User u
        ON u.Id = a.Id
       AND u.IsDeleted = 0
    WHERE c.IsDeleted = 0
      AND c.IDUser IS NULL
      AND NOT EXISTS (
            SELECT 1
            FROM dbo.tbl_CRM_Contact x
            WHERE x.IsDeleted = 0
              AND x.IDUser = u.Id
        );
END;

GO

IF OBJECT_ID(N'dbo.tbl_CRM_Contact', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.tbl_CRM_Contact', N'IDUser') IS NOT NULL
   AND NOT EXISTS (
        SELECT 1
        FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.tbl_CRM_Contact')
          AND name = N'UX_tbl_CRM_Contact_IDUser'
   )
BEGIN
    CREATE UNIQUE INDEX UX_tbl_CRM_Contact_IDUser
        ON dbo.tbl_CRM_Contact (IDUser)
        WHERE IsDeleted = 0 AND IDUser IS NOT NULL;
END;

GO

IF OBJECT_ID(N'dbo.tbl_CRM_Contact', N'U') IS NOT NULL
   AND OBJECT_ID(N'dbo.tbl_ID_User', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.tbl_CRM_Contact', N'IDUser') IS NOT NULL
   AND OBJECT_ID(N'dbo.FK_tbl_CRM_Contact_tbl_ID_User', N'F') IS NULL
BEGIN
    ALTER TABLE dbo.tbl_CRM_Contact
        ADD CONSTRAINT FK_tbl_CRM_Contact_tbl_ID_User
        FOREIGN KEY (IDUser) REFERENCES dbo.tbl_ID_User (Id);
END;
