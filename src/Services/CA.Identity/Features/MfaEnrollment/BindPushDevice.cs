using System.Security.Cryptography;
using System.Text;
using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.MfaEnrollment;

/// <summary>Request to bind a push device.</summary>
/// <param name="Provider">APNs or FCM.</param>
/// <param name="DeviceId">Stable identifier of the device.</param>
/// <param name="DeviceToken">Provider push token.</param>
/// <param name="DisplayName">Optional name of the device.</param>
/// <param name="EnrollmentToken">Pre-auth token when login requires enrollment.</param>
public sealed record BindPushDeviceRequest(string Provider, string DeviceId, string DeviceToken, string? DisplayName = null, string? EnrollmentToken = null)
{
    /// <summary>Describes the request without revealing secrets.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"BindPushDeviceRequest {{ Provider = {Provider} }}";
}

/// <summary>Binds an APNs or FCM device for push MFA.</summary>
public static class BindPushDevice
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(BindPushDeviceRequest request)
    {
        if (!TryParseProvider(request.Provider, out var provider)) return "Provider must be APNs or FCM.";
        if (string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Trim().Length > 128) return "DeviceId is required and must be at most 128 characters.";
        if (string.IsNullOrWhiteSpace(request.DeviceToken) || request.DeviceToken.Length > 4096) return "DeviceToken is invalid.";
        if (provider == PushProvider.APNs && (request.DeviceToken.Length > 200 || !request.DeviceToken.All(char.IsAsciiHexDigit))) return "APNs DeviceToken must be hexadecimal.";
        if (request.DisplayName is { Length: > 128 }) return "DisplayName max length is 128.";
        if (request.EnrollmentToken is { Length: > 128 }) return "EnrollmentToken is invalid.";
        return null;
    }

    /// <summary>Registers the bind push device endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Enrollment/Push", Handle)
            .AllowAnonymous()
            .WithTags("MfaEnrollment")
            .WithSummary("Bind a push MFA device")
            .Produces<PushEnrollmentCompleteResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict)
            .Produces<ProblemDetails>(StatusCodes.Status503ServiceUnavailable);

    /// <summary>Stores the encrypted push token and returns the device secret used to answer challenges.</summary>
    /// <param name="request">Device data.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="mfa">MFA challenge service.</param>
    /// <param name="crypto">Envelope encryption.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The bound device, its secret, and replacement tokens.</returns>
    /// <response code="200">Device bound.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">Step-up or re-authentication required.</response>
    /// <response code="503">Push provider not configured.</response>
    private static async Task<IResult> Handle(BindPushDeviceRequest request, AuthService auth, MfaChallengeService mfa, EnvelopeCrypto crypto, CancellationToken ct)
    {
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);
        TryParseProvider(request.Provider, out var provider);

        var (caller, denied) = await auth.ResolveEnrollmentCallerAsync(request.EnrollmentToken, ct);
        if (caller is null) return denied!;
        if (!mfa.IsPushAvailable(provider)) return AuthResults.Unavailable($"{provider} push is not configured.");

        var user = caller.User;
        var deviceId = request.DeviceId.Trim();
        var displayName = request.DisplayName?.Trim();
        var factorId = Guid.NewGuid();
        var raw = Encoding.UTF8.GetBytes(request.DeviceToken);
        EncryptedSecret encrypted;
        try
        {
            encrypted = crypto.Encrypt(raw, EnvelopeCrypto.Binding(auth.TenantId, user.Id, factorId, nameof(MfaFactorType.Push)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }

        var deviceSecret = AuthService.NewToken();
        await using (var tx = await auth.Db.BeginTransactionAsync(ct))
        {
            if (!await auth.LockUserAsync(user, ct)) return AuthResults.Conflict("The account changed. Sign in again.");
            await auth.Db.ExecuteAsync(
                """
                UPDATE dbo.tbl_ID_MfaFactor SET Status = 'Revoked', RevokedAtUtc = SYSUTCDATETIME()
                WHERE UserId = @UserId AND FactorType = 'Push' AND Status <> 'Revoked'
                  AND PushProvider = @Provider AND PushDeviceId = @DeviceId
                """,
                new { UserId = user.Id, Provider = provider.ToString(), DeviceId = deviceId }, ct);

            var count = await auth.Db.ExecuteScalarAsync<int>(
                "SELECT COUNT(1) FROM dbo.tbl_ID_MfaFactor WHERE UserId = @UserId AND FactorType = 'Push' AND Status = 'Active'",
                new { UserId = user.Id }, ct);
            if (count >= 5) return AuthResults.Conflict("The maximum number of push devices has been reached.");

            await auth.Db.ExecuteAsync(
                """
                INSERT INTO dbo.tbl_ID_MfaFactor
                    (Id, UserId, FactorType, Status, DisplayName, SecretCiphertext, KeyVersion,
                     PushProvider, PushDeviceId, PushTokenHash, PushDeviceSecretHash, ConfirmedAtUtc)
                VALUES
                    (@Id, @UserId, 'Push', 'Active', @DisplayName, @Ciphertext, @KeyVersion,
                     @Provider, @DeviceId, @TokenHash, @SecretHash, SYSUTCDATETIME())
                """,
                new
                {
                    Id = factorId,
                    UserId = user.Id,
                    DisplayName = displayName,
                    encrypted.Ciphertext,
                    encrypted.KeyVersion,
                    Provider = provider.ToString(),
                    DeviceId = deviceId,
                    TokenHash = AuthService.HashToken(request.DeviceToken),
                    SecretHash = AuthService.HashToken(deviceSecret)
                }, ct);
            await auth.RecordEnrollmentAsync(user, factorId, MfaFactorType.Push, ct);
            await tx.CommitAsync(ct);
        }

        return await auth.CompleteEnrollmentAsync(caller, MfaFactorType.Push,
            new PushEnrolledFactor(factorId, nameof(MfaFactorType.Push), displayName, provider.ToString(), deviceId, deviceSecret), ct);
    }

    private static bool TryParseProvider(string? value, out PushProvider provider)
    {
        provider = value?.Trim().ToUpperInvariant() switch
        {
            "APNS" => PushProvider.APNs,
            "FCM" => PushProvider.FCM,
            _ => (PushProvider)(-1)
        };
        return Enum.IsDefined(provider);
    }
}
