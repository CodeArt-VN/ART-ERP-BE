-- Copy existing auth.* rows into dbo.tbl_ID_* when the old schema is present.
-- Idempotent. Safe to run after 001-011.

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'auth.Users', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.tbl_ID_User', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_User
    (
        TenantId, Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
        PasswordHash, SecurityStamp, IsActive, IsSuperAdmin, MfaRequired, AccessFailedCount,
        LockoutEndAtUtc, LastLoginAtUtc, CreatedDate, ModifiedDate, IsDeleted, IsDisabled
    )
    SELECT
        u.TenantId, u.Id, u.UserName, u.NormalizedUserName, u.Email,
        CASE WHEN u.Email IS NULL THEN NULL ELSE UPPER(LTRIM(RTRIM(u.Email))) END,
        u.EmailConfirmed, u.PasswordHash, u.SecurityStamp, u.IsActive, u.IsSuperAdmin, u.MfaRequired,
        u.AccessFailedCount, u.LockoutEndAtUtc, u.LastLoginAtUtc,
        ISNULL(u.CreatedAtUtc, SYSUTCDATETIME()), ISNULL(u.UpdatedAtUtc, SYSUTCDATETIME()),
        0, CASE WHEN u.IsActive = 1 THEN 0 ELSE 1 END
    FROM auth.Users u
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.tbl_ID_User t WHERE t.TenantId = u.TenantId AND t.Id = u.Id);
END;

IF OBJECT_ID(N'auth.UserMfaFactors', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.tbl_ID_MfaFactor', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_MfaFactor
    (
        Id, TenantId, UserId, FactorType, Status, DisplayName, SecretCiphertext, KeyVersion,
        TotpAlgorithm, TotpDigits, TotpPeriodSeconds, LastUsedTimeStep,
        CredentialId, CredentialIdHash, PublicKey, CoseAlgorithm, SignCount, RpId, UserHandle, AaGuid, Transports,
        IsBackupEligible, IsBackedUp, PushProvider, PushDeviceId, PushTokenHash, PushDeviceSecretHash, Destination,
        CreatedAtUtc, ConfirmedAtUtc, LastUsedAtUtc, RevokedAtUtc
    )
    SELECT
        f.Id, f.TenantId, f.UserId, f.FactorType, f.Status, f.DisplayName, f.SecretCiphertext, f.KeyVersion,
        f.TotpAlgorithm, f.TotpDigits, f.TotpPeriodSeconds, f.LastUsedTimeStep,
        f.CredentialId, f.CredentialIdHash, f.PublicKey, f.CoseAlgorithm, f.SignCount, f.RpId, f.UserHandle, f.AaGuid, f.Transports,
        f.IsBackupEligible, f.IsBackedUp, f.PushProvider, f.PushDeviceId, f.PushTokenHash, f.PushDeviceSecretHash, f.Destination,
        f.CreatedAtUtc, f.ConfirmedAtUtc, f.LastUsedAtUtc, f.RevokedAtUtc
    FROM auth.UserMfaFactors f
    WHERE NOT EXISTS (SELECT 1 FROM dbo.tbl_ID_MfaFactor t WHERE t.Id = f.Id);
END;

IF OBJECT_ID(N'auth.UserRecoveryCodes', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.tbl_ID_RecoveryCode', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_RecoveryCode
        (Id, TenantId, UserId, BatchId, CodeHash, Salt, CreatedAtUtc, ConsumedAtUtc, ConsumedFromIp, RevokedAtUtc)
    SELECT c.Id, c.TenantId, c.UserId, c.BatchId, c.CodeHash, c.Salt, c.CreatedAtUtc, c.ConsumedAtUtc, c.ConsumedFromIp, c.RevokedAtUtc
    FROM auth.UserRecoveryCodes c
    WHERE NOT EXISTS (SELECT 1 FROM dbo.tbl_ID_RecoveryCode t WHERE t.Id = c.Id);
END;

IF OBJECT_ID(N'auth.TrustedDevices', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.tbl_ID_TrustedDevice', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_TrustedDevice
        (Id, TenantId, UserId, DeviceTokenHash, DeviceName, UserAgent, IpAddress, SecurityStamp, CreatedAtUtc, ExpiresAtUtc, LastUsedAtUtc, RevokedAtUtc)
    SELECT d.Id, d.TenantId, d.UserId, d.DeviceTokenHash, d.DeviceName, d.UserAgent, d.IpAddress, d.SecurityStamp, d.CreatedAtUtc, d.ExpiresAtUtc, d.LastUsedAtUtc, d.RevokedAtUtc
    FROM auth.TrustedDevices d
    WHERE NOT EXISTS (SELECT 1 FROM dbo.tbl_ID_TrustedDevice t WHERE t.Id = d.Id);
END;

IF OBJECT_ID(N'auth.MfaAuditLogs', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.tbl_ID_AuditLog', N'U') IS NOT NULL
BEGIN
    SET IDENTITY_INSERT dbo.tbl_ID_AuditLog ON;
    INSERT INTO dbo.tbl_ID_AuditLog
        (Id, TenantId, UserId, FactorId, FactorType, ChallengeRef, EventType, Outcome, Reason, IpAddress, UserAgent, TraceId, Details, OccurredAtUtc)
    SELECT a.Id, a.TenantId, a.UserId, a.FactorId, a.FactorType, a.ChallengeRef, a.EventType, a.Outcome, a.Reason, a.IpAddress, a.UserAgent, a.TraceId, a.Details, a.OccurredAtUtc
    FROM auth.MfaAuditLogs a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.tbl_ID_AuditLog t WHERE t.Id = a.Id);
    SET IDENTITY_INSERT dbo.tbl_ID_AuditLog OFF;
END;

IF OBJECT_ID(N'auth.RefreshTokens', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.tbl_ID_RefreshToken', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_RefreshToken
        (Id, TenantId, UserId, SessionId, TokenHash, SecurityStamp, Amr, Acr, AuthTimeUtc, CreatedAtUtc, ExpiresAtUtc, ConsumedAtUtc, RevokedAtUtc)
    SELECT r.Id, r.TenantId, r.UserId, r.SessionId, r.TokenHash, r.SecurityStamp, r.Amr, r.Acr, r.AuthTimeUtc, r.CreatedAtUtc, r.ExpiresAtUtc, r.ConsumedAtUtc, r.RevokedAtUtc
    FROM auth.RefreshTokens r
    WHERE NOT EXISTS (SELECT 1 FROM dbo.tbl_ID_RefreshToken t WHERE t.Id = r.Id);
END;

IF OBJECT_ID(N'auth.OutboxMessage', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.tbl_ID_OutboxEvent', N'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.tbl_ID_OutboxEvent (Id, TenantId, EventType, PayloadJson, OccurredAt, ProcessedAt, RetryCount)
    SELECT o.Id, o.TenantId, o.Type, o.Payload, o.OccurredAtUtc, o.ProcessedAtUtc, 0
    FROM auth.OutboxMessage o
    WHERE NOT EXISTS (SELECT 1 FROM dbo.tbl_ID_OutboxEvent t WHERE t.Id = o.Id);
END;
