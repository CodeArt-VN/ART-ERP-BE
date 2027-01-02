using CA.Identity.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace CA.Identity.Features.Recovery;

/// <summary>Request to generate recovery codes.</summary>
/// <param name="Count">Number of codes, from 8 to 10.</param>
public sealed record GenerateCodesRequest(int Count = 10);

/// <summary>Generates a new set of single-use recovery codes.</summary>
public static class GenerateCodes
{
    /// <summary>Validates the request. Returns null when valid.</summary>
    /// <param name="request">Request to validate.</param>
    /// <returns>Error message or null.</returns>
    public static string? Validate(GenerateCodesRequest request)
        => request.Count is < 8 or > 10 ? "Count must be between 8 and 10." : null;

    /// <summary>Registers the generate recovery codes endpoint.</summary>
    /// <param name="app">Route builder.</param>
    public static void Map(IEndpointRouteBuilder app)
        => app.MapPost("/api/v1/Identity/Mfa/Recovery/Generate", Handle)
            .RequireAuthorization()
            .WithTags("Recovery")
            .WithSummary("Generate recovery codes")
            .Produces<GenerateCodesResponse>()
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized)
            .Produces<ProblemDetails>(StatusCodes.Status403Forbidden)
            .Produces<ProblemDetails>(StatusCodes.Status409Conflict);

    /// <summary>Replaces the caller's recovery codes and returns the new codes once.</summary>
    /// <param name="request">Generation options.</param>
    /// <param name="auth">Authentication service.</param>
    /// <param name="recovery">Recovery code service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The new recovery codes and replacement tokens.</returns>
    /// <response code="200">Codes generated.</response>
    /// <response code="400">Invalid input.</response>
    /// <response code="401">Unauthorized.</response>
    /// <response code="403">MFA not enrolled or step-up required.</response>
    private static async Task<IResult> Handle(GenerateCodesRequest? request, AuthService auth, RecoveryCodeService recovery, CancellationToken ct)
    {
        request ??= new GenerateCodesRequest();
        if (Validate(request) is { } error) return AuthResults.BadRequest(error);
        if (await auth.CurrentAsync(ct) is not { } current) return AuthResults.Unauthorized();

        var user = current.User;
        if ((await auth.GetActiveFactorsAsync(user.Id, ct)).Count == 0)
        {
            return AuthResults.Error(StatusCodes.Status403Forbidden, "mfa_not_enrolled", "Enroll an MFA method before generating recovery codes.");
        }

        // A fresh multi-factor sign-in may create the first set; replacing codes needs step-up.
        var hasCodes = await recovery.CountAvailableAsync(user.Id, ct) > 0;
        var required = hasCodes ? AuthLevels.StepUp : AuthLevels.MultiFactor;
        if (!auth.Issuer.Satisfies(auth.Http.User, required, auth.StepUpMaxAge)
            || (current.Context.Methods.Contains("device") && current.Context.Acr != AuthLevels.StepUp))
        {
            return AuthResults.StepUpRequired();
        }

        IReadOnlyList<string> codes;
        await using (var tx = await auth.Db.BeginTransactionAsync(ct))
        {
            if (!await auth.LockUserAsync(user, ct)) return AuthResults.Conflict("The account changed. Sign in again.");
            codes = await recovery.ReplaceAsync(user, request.Count, ct);
            await auth.RotateSecurityStampAsync(user, "RecoveryCodesGenerated", ct);
            await auth.AuditAsync(user.Id, "RecoveryCodesGenerated", "Success", ct, factorType: MfaFactorType.RecoveryCode);
            await tx.CommitAsync(ct);
        }

        var tokens = await auth.StartSessionAsync(user, current.Context.Methods, AuthLevels.MultiFactor, ct);
        return AuthResults.Ok(auth.Http, new GenerateCodesResponse(codes, tokens));
    }
}
