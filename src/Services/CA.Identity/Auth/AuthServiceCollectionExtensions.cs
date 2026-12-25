namespace CA.Identity.Auth;

public static class AuthServiceCollectionExtensions
{
    public static IServiceCollection AddArtErpAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var policy = configuration.GetSection("PasswordPolicy").Get<PasswordPolicyOptions>() ?? new PasswordPolicyOptions();
        services.AddSingleton(policy);
        services.AddSingleton<PasswordPolicy>();
        services.AddSingleton<IRefreshTokenStore, MemoryRefreshTokenStore>();
        services.AddSingleton<JwtTokenService>();
        services.AddScoped<IUserAccountStore, SqlUserAccountStore>();
        return services;
    }
}
