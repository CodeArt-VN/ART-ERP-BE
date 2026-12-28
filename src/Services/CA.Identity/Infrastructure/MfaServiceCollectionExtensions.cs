namespace CA.Identity.Infrastructure;

/// <summary>Registers the MFA infrastructure.</summary>
public static class MfaServiceCollectionExtensions
{
    /// <summary>Name of the HTTP client used for OTP and push delivery.</summary>
    public const string HttpClientName = "mfa-delivery";

    /// <summary>Name of the authorization policy that requires a fresh step-up.</summary>
    public const string StepUpPolicy = "StepUp";

    /// <summary>Adds MFA services and the delivery providers that are configured.</summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddMfa(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IMfaChallengeStore>(sp => new MemoryMfaChallengeStore(sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<EnvelopeCrypto>();
        services.AddSingleton(sp => new JwtTokenIssuer(configuration, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<WebAuthnHelper>();
        services.AddSingleton<OtpService>();

        services.AddHttpClient(HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            // APNs URLs contain the device token.
            .RemoveAllLoggers();

        if (!string.IsNullOrWhiteSpace(configuration["Mfa:Otp:Smtp:Host"]))
        {
            services.AddSingleton<IOtpSender, SmtpOtpSender>();
        }
        else if (!string.IsNullOrWhiteSpace(configuration["Mfa:Otp:Webhook:Url"]))
        {
            services.AddSingleton<IOtpSender, WebhookOtpSender>();
        }

        if (!string.IsNullOrWhiteSpace(configuration["Mfa:Push:Apns:KeyId"]))
        {
            services.AddSingleton<IPushSender, ApnsPushSender>();
        }

        if (!string.IsNullOrWhiteSpace(configuration["Mfa:Push:Fcm:ProjectId"]))
        {
            services.AddSingleton<IPushSender, FcmPushSender>();
        }

        services.AddScoped<AuthService>();
        services.AddScoped<RecoveryCodeService>();
        services.AddScoped<MfaChallengeService>();
        return services;
    }
}
