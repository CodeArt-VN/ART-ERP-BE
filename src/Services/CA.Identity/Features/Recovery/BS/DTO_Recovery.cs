using CA.Identity.Infrastructure;

namespace CA.Identity.Features.Recovery;

/// <summary>Newly generated recovery codes and replacement tokens. Codes are returned once.</summary>
/// <param name="Codes">Plain recovery codes.</param>
/// <param name="Tokens">Replacement session tokens.</param>
public sealed record GenerateCodesResponse(IReadOnlyList<string> Codes, TokenResponse Tokens);
