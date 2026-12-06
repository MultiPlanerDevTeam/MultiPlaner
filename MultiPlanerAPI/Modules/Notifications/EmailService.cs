using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace MultiPlanerAPI.Modules.Notifications;

public sealed record EmailMessage(string Recipient, string Subject, string PlainTextBody, string HtmlBody);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

public sealed class MailKitEmailSender(IConfiguration configuration) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var host = configuration["Email:Smtp:Host"];
        var sender = configuration["Email:Smtp:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(sender))
        {
            throw new InvalidOperationException("Configure Email:Smtp:Host and Email:Smtp:From.");
        }

        var port = configuration.GetValue("Email:Smtp:Port", 25);
        var enableSsl = configuration.GetValue("Email:Smtp:EnableSsl", false);
        var senderName = configuration["Email:Smtp:FromName"] ?? "MultiPlaner";
        var user = configuration["Email:Smtp:User"];
        var password = configuration["Email:Smtp:Password"];

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(senderName, sender));
        mime.To.Add(MailboxAddress.Parse(message.Recipient));
        mime.Subject = message.Subject;

        var bodyBuilder = new BodyBuilder
        {
            TextBody = message.PlainTextBody,
            HtmlBody = message.HtmlBody
        };
        mime.Body = bodyBuilder.ToMessageBody();

        var socketOptions = enableSsl
            ? (port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls)
            : SecureSocketOptions.None;

        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, socketOptions, cancellationToken);
        if (!string.IsNullOrWhiteSpace(user))
        {
            await client.AuthenticateAsync(user, password ?? string.Empty, cancellationToken);
        }

        await client.SendAsync(FormatOptions.Default, new SendRequest(mime), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
