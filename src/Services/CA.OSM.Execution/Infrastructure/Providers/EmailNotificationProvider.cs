using System.Net;
using System.Net.Mail;

namespace CA.OSM.Execution.Infrastructure.Providers;

/// <summary>Sends email through SMTP configured in <c>Osm:Providers:Smtp</c>. Works with Amazon SES SMTP endpoints.</summary>
public sealed class EmailNotificationProvider : INotificationProvider
{
    private readonly string? _host;
    private readonly int _port;
    private readonly bool _ssl;
    private readonly string? _from;
    private readonly string? _user;
    private readonly string? _password;

    /// <summary>Creates the provider.</summary>
    /// <param name="configuration">Configuration.</param>
    public EmailNotificationProvider(IConfiguration configuration)
    {
        var section = configuration.GetSection("Osm:Providers:Smtp");
        if (ProviderHttp.Has(section, "Host", "From"))
        {
            _host = section["Host"];
            _from = section["From"];
        }
        _port = section.GetValue("Port", 587);
        _ssl = section.GetValue("EnableSsl", true);
        _user = section["UserName"];
        _password = section["Password"];
    }

    /// <inheritdoc />
    public string ChannelCode => Channels.Email;

    /// <inheritdoc />
    public async Task<ProviderResult> SendAsync(NotificationRequest request, CancellationToken ct)
    {
        if (_host is null || _from is null) return ProviderResult.Failed("PROVIDER_NOT_CONFIGURED");
        if (!MailAddress.TryCreate(request.Address, out var to)) return ProviderResult.Failed("INVALID_EMAIL", invalidTarget: true);

        using var mail = new MailMessage(new MailAddress(_from), to)
        {
            Subject = request.Title.ReplaceLineEndings(" "),
            Body = request.Body,
            IsBodyHtml = request.Body.TrimStart().StartsWith('<')
        };
        using var client = new SmtpClient(_host, _port) { EnableSsl = _ssl, Timeout = 20_000 };
        if (!string.IsNullOrEmpty(_user)) client.Credentials = new NetworkCredential(_user, _password);

        try
        {
            await client.SendMailAsync(mail, ct);
            return ProviderResult.Sent();
        }
        catch (SmtpFailedRecipientException)
        {
            return new ProviderResult(DeliveryStatus.Bounced, ErrorCode: "SMTP_RECIPIENT", InvalidTarget: true);
        }
        catch (SmtpException ex)
        {
            var code = (int)ex.StatusCode;
            return ProviderResult.Failed($"SMTP_{code}", transient: code is >= 400 and < 500 || ex.StatusCode == SmtpStatusCode.GeneralFailure);
        }
    }
}
