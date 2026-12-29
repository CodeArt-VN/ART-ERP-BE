-- CA.Identity: tbl_ID_MfaFactor. Idempotent. Run on each tenant business database.
-- SecretCiphertext holds the envelope-encrypted TOTP secret or push device token.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.tbl_ID_MfaFactor', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.tbl_ID_MfaFactor
    (
        Id uniqueidentifier NOT NULL CONSTRAINT DF_tbl_ID_MfaFactor_Id DEFAULT (NEWSEQUENTIALID()),
        TenantId nvarchar(128) NOT NULL,
        UserId nvarchar(128) NOT NULL,
        FactorType varchar(16) NOT NULL,
        Status varchar(16) NOT NULL CONSTRAINT DF_tbl_ID_MfaFactor_Status DEFAULT ('Pending'),
        DisplayName nvarchar(128) NULL,
        SecretCiphertext varbinary(max) NULL,
        KeyVersion int NULL,
        TotpAlgorithm varchar(8) NULL,
        TotpDigits tinyint NULL,
        TotpPeriodSeconds smallint NULL,
        LastUsedTimeStep bigint NULL,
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
        PushProvider varchar(8) NULL,
        PushDeviceId nvarchar(128) NULL,
        PushTokenHash binary(32) NULL,
        PushDeviceSecretHash binary(32) NULL,
        Destination nvarchar(256) NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_tbl_ID_MfaFactor_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
        ConfirmedAtUtc datetime2(3) NULL,
        LastUsedAtUtc datetime2(3) NULL,
        RevokedAtUtc datetime2(3) NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT PK_tbl_ID_MfaFactor PRIMARY KEY (Id),
        CONSTRAINT FK_tbl_ID_MfaFactor_User FOREIGN KEY (TenantId, UserId)
            REFERENCES dbo.tbl_ID_User (TenantId, Id),
        CONSTRAINT CK_tbl_ID_MfaFactor_FactorType CHECK
            (FactorType IN ('WebAuthn', 'Totp', 'Push', 'EmailOtp')),
        CONSTRAINT CK_tbl_ID_MfaFactor_Status CHECK
            (Status IN ('Pending', 'Active', 'Revoked')),
        CONSTRAINT CK_tbl_ID_MfaFactor_Envelope CHECK
            ((SecretCiphertext IS NULL AND KeyVersion IS NULL)
             OR (SecretCiphertext IS NOT NULL AND KeyVersion IS NOT NULL AND KeyVersion > 0)),
        CONSTRAINT CK_tbl_ID_MfaFactor_Totp CHECK
            (FactorType <> 'Totp'
             OR (SecretCiphertext IS NOT NULL
                 AND TotpAlgorithm IS NOT NULL AND TotpAlgorithm IN ('SHA1', 'SHA256', 'SHA512')
                 AND TotpDigits IS NOT NULL AND TotpDigits BETWEEN 6 AND 8
                 AND TotpPeriodSeconds IS NOT NULL AND TotpPeriodSeconds > 0)),
        CONSTRAINT CK_tbl_ID_MfaFactor_WebAuthn CHECK
            (FactorType <> 'WebAuthn'
             OR (CredentialId IS NOT NULL
                 AND CredentialIdHash IS NOT NULL
                 AND PublicKey IS NOT NULL
                 AND CoseAlgorithm IS NOT NULL
                 AND SignCount IS NOT NULL AND SignCount BETWEEN 0 AND 4294967295
                 AND RpId IS NOT NULL)),
        CONSTRAINT CK_tbl_ID_MfaFactor_Push CHECK
            (FactorType <> 'Push'
             OR (PushProvider IS NOT NULL AND PushProvider IN ('APNs', 'FCM')
                 AND PushDeviceId IS NOT NULL
                 AND PushTokenHash IS NOT NULL
                 AND PushDeviceSecretHash IS NOT NULL
                 AND SecretCiphertext IS NOT NULL)),
        CONSTRAINT CK_tbl_ID_MfaFactor_Otp CHECK
            (FactorType <> 'EmailOtp' OR Destination IS NOT NULL)
    );

    CREATE INDEX IX_tbl_ID_MfaFactor_User
        ON dbo.tbl_ID_MfaFactor (TenantId, UserId, Status, FactorType);

    CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_Credential
        ON dbo.tbl_ID_MfaFactor (TenantId, CredentialIdHash)
        WHERE CredentialIdHash IS NOT NULL AND Status <> 'Revoked';

    CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_ActiveTotp
        ON dbo.tbl_ID_MfaFactor (TenantId, UserId)
        WHERE FactorType = 'Totp' AND Status = 'Active';

    CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_PushDevice
        ON dbo.tbl_ID_MfaFactor (TenantId, UserId, PushProvider, PushDeviceId)
        WHERE FactorType = 'Push' AND Status <> 'Revoked';

    CREATE UNIQUE INDEX UX_tbl_ID_MfaFactor_ActiveOtp
        ON dbo.tbl_ID_MfaFactor (TenantId, UserId, FactorType)
        WHERE FactorType = 'EmailOtp' AND Status = 'Active';

    CREATE INDEX IX_tbl_ID_MfaFactor_KeyVersion
        ON dbo.tbl_ID_MfaFactor (TenantId, KeyVersion)
        WHERE KeyVersion IS NOT NULL;
END;
