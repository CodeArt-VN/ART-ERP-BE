-- CA.Identity: authentication and multi-factor authentication schema.
-- Idempotent. Run once per tenant database. All timestamps are UTC.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'auth') EXEC(N'CREATE SCHEMA auth');

-- Users -----------------------------------------------------------------------
-- Id is nvarchar(128) so it can carry the identifier of an existing dbo.AspNetUsers row.
IF OBJECT_ID(N'auth.Users', N'U') IS NULL
BEGIN
    CREATE TABLE auth.Users
    (
        TenantId nvarchar(128) NOT NULL,
        Id nvarchar(128) NOT NULL,
        UserName nvarchar(256) NOT NULL,
        NormalizedUserName nvarchar(256) NOT NULL,
        Email nvarchar(256) NULL,
        EmailConfirmed bit NOT NULL CONSTRAINT DF_auth_Users_EmailConfirmed DEFAULT (0),
        PasswordHash nvarchar(512) NULL,
        SecurityStamp nvarchar(64) NOT NULL CONSTRAINT DF_auth_Users_SecurityStamp DEFAULT (CONVERT(nvarchar(64), NEWID())),
        IsActive bit NOT NULL CONSTRAINT DF_auth_Users_IsActive DEFAULT (1),
        IsSuperAdmin bit NOT NULL CONSTRAINT DF_auth_Users_IsSuperAdmin DEFAULT (0),
        MfaRequired bit NOT NULL CONSTRAINT DF_auth_Users_MfaRequired DEFAULT (0),
        AccessFailedCount int NOT NULL CONSTRAINT DF_auth_Users_AccessFailedCount DEFAULT (0),
        LockoutEndAtUtc datetime2(3) NULL,
        LastLoginAtUtc datetime2(3) NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_auth_Users_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        UpdatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_auth_Users_UpdatedAtUtc DEFAULT (SYSUTCDATETIME()),
        RowVersion rowversion NOT NULL,
        CONSTRAINT PK_auth_Users PRIMARY KEY (TenantId, Id),
        CONSTRAINT UQ_auth_Users_NormalizedUserName UNIQUE (TenantId, NormalizedUserName),
        CONSTRAINT CK_auth_Users_AccessFailedCount CHECK (AccessFailedCount >= 0)
    );
END;

-- UserMfaFactors --------------------------------------------------------------
-- SecretCiphertext holds the envelope-encrypted TOTP secret or push device token.
IF OBJECT_ID(N'auth.UserMfaFactors', N'U') IS NULL
BEGIN
    CREATE TABLE auth.UserMfaFactors
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_auth_UserMfaFactors_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        FactorType varchar(16) NOT NULL,
        Status varchar(16) NOT NULL CONSTRAINT DF_auth_UserMfaFactors_Status DEFAULT ('Pending'),
        DisplayName nvarchar(128) NULL,

        -- Envelope-encrypted secret (TOTP seed or push token).
        SecretCiphertext varbinary(max) NULL,
        KeyVersion int NULL,

        -- TOTP
        TotpAlgorithm varchar(8) NULL,
        TotpDigits tinyint NULL,
        TotpPeriodSeconds smallint NULL,
        LastUsedTimeStep bigint NULL,

        -- WebAuthn / passkey
        CredentialId varbinary(1023) NULL,
        CredentialIdHash binary(32) NULL,
        PublicKey varbinary(max) NULL,
        CoseAlgorithm int NULL,
        SignCount bigint NULL,
        RpId nvarchar(253) NULL,
        UserHandle varbinary(64) NULL,
        AaGuid uniqueidentifier NULL,
        Transports nvarchar(128) NULL,
        IsBackupEligible bit NULL,
        IsBackedUp bit NULL,

        -- Push MFA
        PushProvider varchar(8) NULL,
        PushDeviceId nvarchar(128) NULL,
        PushTokenHash binary(32) NULL,
        PushDeviceSecretHash binary(32) NULL,

        -- Email OTP
        Destination nvarchar(256) NULL,

        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_auth_UserMfaFactors_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ConfirmedAtUtc datetime2(3) NULL,
        LastUsedAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        RowVersion rowversion NOT NULL,

        CONSTRAINT PK_auth_UserMfaFactors PRIMARY KEY (Id),
        CONSTRAINT FK_auth_UserMfaFactors_Users FOREIGN KEY (TenantId, UserId)
            REFERENCES auth.Users (TenantId, Id),
        CONSTRAINT CK_auth_UserMfaFactors_FactorType CHECK
            (FactorType IN ('WebAuthn', 'Totp', 'Push', 'EmailOtp')),
        CONSTRAINT CK_auth_UserMfaFactors_Status CHECK
            (Status IN ('Pending', 'Active', 'Revoked')),
        CONSTRAINT CK_auth_UserMfaFactors_Envelope CHECK
            ((SecretCiphertext IS NULL AND KeyVersion IS NULL)
             OR (SecretCiphertext IS NOT NULL AND KeyVersion IS NOT NULL AND KeyVersion > 0)),
        CONSTRAINT CK_auth_UserMfaFactors_Totp CHECK
            (FactorType <> 'Totp'
             OR (SecretCiphertext IS NOT NULL
                 AND TotpAlgorithm IS NOT NULL AND TotpAlgorithm IN ('SHA1', 'SHA256', 'SHA512')
                 AND TotpDigits IS NOT NULL AND TotpDigits BETWEEN 6 AND 8
                 AND TotpPeriodSeconds IS NOT NULL AND TotpPeriodSeconds > 0)),
        CONSTRAINT CK_auth_UserMfaFactors_WebAuthn CHECK
            (FactorType <> 'WebAuthn'
             OR (CredentialId IS NOT NULL
                 AND CredentialIdHash IS NOT NULL
                 AND PublicKey IS NOT NULL
                 AND CoseAlgorithm IS NOT NULL
                 AND SignCount IS NOT NULL AND SignCount BETWEEN 0 AND 4294967295
                 AND RpId IS NOT NULL)),
        CONSTRAINT CK_auth_UserMfaFactors_Push CHECK
            (FactorType <> 'Push'
             OR (PushProvider IS NOT NULL AND PushProvider IN ('APNs', 'FCM')
                 AND PushDeviceId IS NOT NULL
                 AND PushTokenHash IS NOT NULL
                 AND PushDeviceSecretHash IS NOT NULL
                 AND SecretCiphertext IS NOT NULL)),
        CONSTRAINT CK_auth_UserMfaFactors_Otp CHECK
            (FactorType <> 'EmailOtp' OR Destination IS NOT NULL)
    );

    CREATE INDEX IX_auth_UserMfaFactors_User
        ON auth.UserMfaFactors (TenantId, UserId, Status, FactorType);

    CREATE UNIQUE INDEX UX_auth_UserMfaFactors_Credential
        ON auth.UserMfaFactors (TenantId, CredentialIdHash)
        WHERE CredentialIdHash IS NOT NULL AND Status <> 'Revoked';

    CREATE UNIQUE INDEX UX_auth_UserMfaFactors_ActiveTotp
        ON auth.UserMfaFactors (TenantId, UserId)
        WHERE FactorType = 'Totp' AND Status = 'Active';

    CREATE UNIQUE INDEX UX_auth_UserMfaFactors_PushDevice
        ON auth.UserMfaFactors (TenantId, UserId, PushProvider, PushDeviceId)
        WHERE FactorType = 'Push' AND Status <> 'Revoked';

    CREATE UNIQUE INDEX UX_auth_UserMfaFactors_ActiveOtp
        ON auth.UserMfaFactors (TenantId, UserId, FactorType)
        WHERE FactorType = 'EmailOtp' AND Status = 'Active';

    CREATE INDEX IX_auth_UserMfaFactors_KeyVersion
        ON auth.UserMfaFactors (TenantId, KeyVersion)
        WHERE KeyVersion IS NOT NULL;
END;

-- UserRecoveryCodes -----------------------------------------------------------
IF OBJECT_ID(N'auth.UserRecoveryCodes', N'U') IS NULL
BEGIN
    CREATE TABLE auth.UserRecoveryCodes
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_auth_UserRecoveryCodes_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        BatchId uniqueidentifier NOT NULL,
        CodeHash binary(32) NOT NULL,
        Salt binary(16) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_auth_UserRecoveryCodes_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ConsumedAtUtc datetime2(3) NULL,
        ConsumedFromIp nvarchar(64) NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT PK_auth_UserRecoveryCodes PRIMARY KEY (Id),
        CONSTRAINT FK_auth_UserRecoveryCodes_Users FOREIGN KEY (TenantId, UserId)
            REFERENCES auth.Users (TenantId, Id)
    );

    CREATE INDEX IX_auth_UserRecoveryCodes_Available
        ON auth.UserRecoveryCodes (TenantId, UserId, BatchId)
        INCLUDE (CodeHash, Salt)
        WHERE ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL;
END;

-- TrustedDevices --------------------------------------------------------------
IF OBJECT_ID(N'auth.TrustedDevices', N'U') IS NULL
BEGIN
    CREATE TABLE auth.TrustedDevices
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_auth_TrustedDevices_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        DeviceTokenHash binary(32) NOT NULL,
        DeviceName nvarchar(128) NULL,
        UserAgent nvarchar(512) NULL,
        IpAddress nvarchar(64) NULL,
        SecurityStamp nvarchar(64) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_auth_TrustedDevices_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ExpiresAtUtc datetime2(3) NOT NULL,
        LastUsedAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT PK_auth_TrustedDevices PRIMARY KEY (Id),
        CONSTRAINT FK_auth_TrustedDevices_Users FOREIGN KEY (TenantId, UserId)
            REFERENCES auth.Users (TenantId, Id),
        CONSTRAINT UQ_auth_TrustedDevices_DeviceTokenHash UNIQUE (TenantId, DeviceTokenHash),
        CONSTRAINT CK_auth_TrustedDevices_Expiry CHECK (ExpiresAtUtc > CreatedAtUtc)
    );

    CREATE INDEX IX_auth_TrustedDevices_User
        ON auth.TrustedDevices (TenantId, UserId, ExpiresAtUtc)
        WHERE RevokedAtUtc IS NULL;
END;

-- MfaAuditLogs ----------------------------------------------------------------
-- No foreign key: audit rows must survive removal of the user or factor.
-- Details must never contain secrets, OTPs, or tokens.
IF OBJECT_ID(N'auth.MfaAuditLogs', N'U') IS NULL
BEGIN
    CREATE TABLE auth.MfaAuditLogs
    (
        Id bigint IDENTITY(1,1) NOT NULL,
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NULL,
        FactorId uniqueidentifier NULL,
        FactorType varchar(16) NULL,
        ChallengeRef nvarchar(64) NULL,
        EventType varchar(64) NOT NULL,
        Outcome varchar(16) NOT NULL,
        Reason nvarchar(256) NULL,
        IpAddress nvarchar(64) NULL,
        UserAgent nvarchar(512) NULL,
        TraceId varchar(64) NULL,
        Details nvarchar(max) NULL,
        OccurredAtUtc datetime2(3) NOT NULL CONSTRAINT DF_auth_MfaAuditLogs_OccurredAtUtc DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_auth_MfaAuditLogs PRIMARY KEY (Id),
        CONSTRAINT CK_auth_MfaAuditLogs_Outcome CHECK (Outcome IN ('Success', 'Failure', 'Info')),
        CONSTRAINT CK_auth_MfaAuditLogs_Details CHECK (Details IS NULL OR ISJSON(Details) = 1)
    );

    CREATE INDEX IX_auth_MfaAuditLogs_User
        ON auth.MfaAuditLogs (TenantId, UserId, OccurredAtUtc DESC);

    CREATE INDEX IX_auth_MfaAuditLogs_Event
        ON auth.MfaAuditLogs (TenantId, EventType, OccurredAtUtc DESC);
END;

-- RefreshTokens ---------------------------------------------------------------
-- Rotating refresh tokens. Rows of one SessionId form a single sign-in session.
IF OBJECT_ID(N'auth.RefreshTokens', N'U') IS NULL
BEGIN
    CREATE TABLE auth.RefreshTokens
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_auth_RefreshTokens_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        SessionId nvarchar(64) NOT NULL,
        TokenHash binary(32) NOT NULL,
        SecurityStamp nvarchar(64) NOT NULL,
        Amr nvarchar(256) NOT NULL,
        Acr nvarchar(64) NOT NULL,
        AuthTimeUtc datetime2(3) NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_auth_RefreshTokens_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ExpiresAtUtc datetime2(3) NOT NULL,
        ConsumedAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        CONSTRAINT PK_auth_RefreshTokens PRIMARY KEY (Id),
        CONSTRAINT FK_auth_RefreshTokens_Users FOREIGN KEY (TenantId, UserId)
            REFERENCES auth.Users (TenantId, Id),
        CONSTRAINT UQ_auth_RefreshTokens_TokenHash UNIQUE (TenantId, TokenHash)
    );

    CREATE INDEX IX_auth_RefreshTokens_Session
        ON auth.RefreshTokens (TenantId, SessionId)
        INCLUDE (UserId, ExpiresAtUtc, ConsumedAtUtc, RevokedAtUtc);

    CREATE INDEX IX_auth_RefreshTokens_User
        ON auth.RefreshTokens (TenantId, UserId)
        WHERE RevokedAtUtc IS NULL;
END;

-- OutboxMessage ---------------------------------------------------------------
-- Holds MfaEnrolled and SecurityStampChanged events written in the same transaction.
IF OBJECT_ID(N'auth.OutboxMessage', N'U') IS NULL
BEGIN
    CREATE TABLE auth.OutboxMessage
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_auth_OutboxMessage PRIMARY KEY,
        TenantId nvarchar(128) NOT NULL,
        Type nvarchar(200) NOT NULL,
        Payload nvarchar(max) NOT NULL,
        OccurredAtUtc datetime2(3) NOT NULL,
        ProcessedAtUtc datetime2(3) NULL
    );

    CREATE INDEX IX_auth_OutboxMessage_Pending
        ON auth.OutboxMessage (TenantId, OccurredAtUtc)
        WHERE ProcessedAtUtc IS NULL;
END;
