namespace CA.Identity.Infrastructure;

/// <summary>Registers the Identity authentication services.</summary>
public static class AuthServiceCollectionExtensions
{
    /// <summary>Adds password policy, token, and user account services.</summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Configuration holding the <c>PasswordPolicy</c> section.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddArtErpAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var policy = configuration.GetSection("PasswordPolicy").Get<PasswordPolicyOptions>() ?? new PasswordPolicyOptions();
        services.AddSingleton(policy);
        services.AddSingleton<PasswordPolicy>();
        services.AddScoped<IRefreshTokenStore, DbRefreshTokenStore>();
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<IUserAccountStore, SqlUserAccountStore>();
        return services;
    }
}
