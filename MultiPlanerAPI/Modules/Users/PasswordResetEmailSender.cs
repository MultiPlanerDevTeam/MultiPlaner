using MultiPlanerAPI.Modules.Notifications;

namespace MultiPlanerAPI.Modules.Users;

public interface IPasswordResetEmailSender
{
    Task SendAsync(string recipient, string resetUrl, CancellationToken cancellationToken);
}

public sealed class SmtpPasswordResetEmailSender(IEmailSender emailSender) : IPasswordResetEmailSender
{
    public Task SendAsync(string recipient, string resetUrl, CancellationToken cancellationToken)
    {
        var message = EmailTemplates.BuildPasswordReset(recipient, resetUrl);
        return emailSender.SendAsync(message, cancellationToken);
    }
}
