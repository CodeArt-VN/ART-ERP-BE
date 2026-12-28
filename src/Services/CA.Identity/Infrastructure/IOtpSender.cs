using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Security.Cryptography;

namespace CA.Identity.Infrastructure;

/// <summary>Delivery channel for a one-time code.</summary>
public enum OtpChannel
{
    /// <summary>Email.</summary>
    Email
}

/// <summary>One-time code to deliver.</summary>
/// <param name="TenantId">Tenant of the recipient.</param>
/// <param name="UserId">Recipient user.</param>
/// <param name="Channel">Delivery channel.</param>
/// <param name="Destination">Email address.</param>
/// <param name="Code">Plain code. Never log or persist it.</param>
/// <param name="ExpiresAt">Expiry time of the code.</param>
/// <param name="ChallengeRef">Non-secret reference of the challenge.</param>
public sealed record OtpMessage(
    string TenantId,
    string UserId,
    OtpChannel Channel,
    string Destination,
    string Code,
    DateTimeOffset ExpiresAt,
    string ChallengeRef)
{
    /// <summary>Describes the message without revealing the code or destination.</summary>
    /// <returns>A log-safe description.</returns>
    public override string ToString() => $"OtpMessage {{ Channel = {Channel}, ChallengeRef = {ChallengeRef} }}";
}

/// <summary>Delivers one-time codes over one channel.</summary>
public interface IOtpSender
{
    /// <summary>Channel served by this sender.</summary>
    OtpChannel Channel { get; }

    /// <summary>Delivers a one-time code.</summary>
    /// <param name="message">Message to deliver.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <returns>A task that completes when the provider accepted the message.</returns>
    Task SendAsync(OtpMessage message, CancellationToken cancellationToken = default);
}

/// <summary>Delivers email one-time codes through SMTP configured in <c>Mfa:Otp:Smtp</c>.</summary>
public sealed class SmtpOtpSender : IOtpSender
{
    private readonly string _host;
    private readonly int _port;
    private readonly bool _enableSsl;
    private readonly string _from;
    private readonly string? _userName;
    private readonly string? _password;

    /// <summary>Creates the SMTP sender.</summary>
    /// <param name="configuration">Configuration holding <c>Mfa:Otp:Smtp</c>.</param>
    public SmtpOtpSender(IConfiguration configuration)
    {
        var section = configuration.GetSection("Mfa:Otp:Smtp");
        _host = section["Host"] ?? throw new InvalidOperationException("Mfa:Otp:Smtp:Host is not configured.");
        _from = section["From"] ?? throw new InvalidOperationException("Mfa:Otp:Smtp:From is not configured.");
        _port = section.GetValue("Port", 587);
        _enableSsl = section.GetValue("EnableSsl", true);
        _userName = section["UserName"];
        _password = section["Password"];
    }

    /// <inheritdoc />
    public OtpChannel Channel => OtpChannel.Email;

    /// <inheritdoc />
    public async Task SendAsync(OtpMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        var minutes = Math.Max(1, (int)Math.Round((message.ExpiresAt - DateTimeOffset.UtcNow).TotalMinutes));
        using var mail = new MailMessage(_from, message.Destination)
        {
            Subject = "Your verification code",
            Body = $"Your verification code is {message.Code}. It expires in {minutes} minutes. If you did not request it, ignore this email."
        };
        using var client = new SmtpClient(_host, _port) { EnableSsl = _enableSsl, Timeout = 15_000 };
        if (!string.IsNullOrEmpty(_userName))
        {
            client.Credentials = new NetworkCredential(_userName, _password);
        }

        await client.SendMailAsync(mail, cancellationToken);
    }
}

/// <summary>Delivers email one-time codes to an HTTP mail gateway configured in <c>Mfa:Otp:Webhook</c>.</summary>
public sealed class WebhookOtpSender : IOtpSender
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly Uri _url;
    private readonly string? _apiKey;

    /// <summary>Creates the webhook sender.</summary>
    /// <param name="httpClientFactory">HTTP client factory.</param>
    /// <param name="configuration">Configuration holding <c>Mfa:Otp:Webhook</c>.</param>
    public WebhookOtpSender(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        var section = configuration.GetSection("Mfa:Otp:Webhook");
        _url = new Uri(section["Url"] ?? throw new InvalidOperationException("Mfa:Otp:Webhook:Url is not configured."));
        if (_url.Scheme != Uri.UriSchemeHttps && !_url.IsLoopback)
        {
            throw new InvalidOperationException("Mfa:Otp:Webhook:Url must use HTTPS.");
        }

        _apiKey = section["ApiKey"];
    }

    /// <inheritdoc />
    public OtpChannel Channel => OtpChannel.Email;

    /// <inheritdoc />
    public async Task SendAsync(OtpMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var request = new HttpRequestMessage(HttpMethod.Post, _url)
        {
            Content = JsonContent.Create(new
            {
                message.TenantId,
                message.UserId,
                Channel = message.Channel.ToString(),
                message.Destination,
                message.Code,
                message.ExpiresAt,
                message.ChallengeRef
            })
        };
        if (!string.IsNullOrEmpty(_apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        }

        using var response = await _httpClientFactory.CreateClient(MfaServiceCollectionExtensions.HttpClientName)
            .SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}

/// <summary>Generation, verification, and dispatch for email one-time codes.</summary>
public sealed class OtpService
{
    /// <summary>Number of digits in a delivered code.</summary>
    public const int CodeLength = 6;

    private readonly Dictionary<OtpChannel, IOtpSender> _senders;
    private readonly EnvelopeCrypto _crypto;

    /// <summary>Creates the service.</summary>
    /// <param name="senders">Registered channel senders.</param>
    /// <param name="crypto">Crypto helper used to hash codes.</param>
    /// <param name="configuration">Configuration holding the <c>Mfa:Otp</c> section.</param>
    public OtpService(IEnumerable<IOtpSender> senders, EnvelopeCrypto crypto, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(senders);
        ArgumentNullException.ThrowIfNull(crypto);
        ArgumentNullException.ThrowIfNull(configuration);

        _senders = senders.ToDictionary(s => s.Channel);
        _crypto = crypto;
        var section = configuration.GetSection("Mfa:Otp");
        Lifetime = TimeSpan.FromSeconds(Math.Clamp(section.GetValue("LifetimeSeconds", 180), 180, 300));
        MaxAttempts = Math.Clamp(section.GetValue("MaxAttempts", 5), 1, 10);
    }

    /// <summary>Code lifetime, between 3 and 5 minutes.</summary>
    public TimeSpan Lifetime { get; }

    /// <summary>Maximum verification attempts per code.</summary>
    public int MaxAttempts { get; }

    /// <summary>Whether an email sender is registered.</summary>
    public bool IsAvailable => _senders.ContainsKey(OtpChannel.Email);

    /// <summary>Generates a code and its salted hash bound to a challenge.</summary>
    /// <param name="challengeId">Challenge identifier.</param>
    /// <returns>The plain code to deliver and the hash to store.</returns>
    public (string Code, SaltedHash Hash) Generate(string challengeId)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        return (code, _crypto.HashSecret(code, Context(MfaChallenge.ToRef(challengeId))));
    }

    /// <summary>Checks a code against the hash stored on a challenge.</summary>
    /// <param name="challenge">Challenge holding the hash.</param>
    /// <param name="code">Code entered by the user.</param>
    /// <returns><see langword="true"/> when the code matches.</returns>
    public bool Verify(MfaChallenge challenge, string? code)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        return challenge.Otp is not null
            && code is { Length: CodeLength }
            && code.All(char.IsAsciiDigit)
            && _crypto.VerifySecret(code, challenge.Otp, Context(challenge.Ref));
    }

    /// <summary>Delivers a code through the sender of its channel.</summary>
    /// <param name="message">Message to deliver.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <returns>A task that completes when the code was sent.</returns>
    public Task SendAsync(OtpMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(message.Destination);
        if (!_senders.TryGetValue(message.Channel, out var sender))
        {
            throw new InvalidOperationException($"No OTP sender is configured for {message.Channel}.");
        }

        return sender.SendAsync(message, cancellationToken);
    }

    private static string Context(string challengeRef) => "otp:" + challengeRef;
}
