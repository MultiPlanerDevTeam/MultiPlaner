using System.Net;

namespace MultiPlanerAPI.Modules.Notifications;

public static class EmailTemplates
{
    public static EmailMessage BuildPasswordReset(string recipient, string resetUrl)
    {
        var safeUrl = WebUtility.HtmlEncode(resetUrl);
        var plain =
            "Reset your MultiPlaner password\n\n" +
            $"Open this link to set a new password:\n{resetUrl}\n\n" +
            "This link expires in 1 hour. If you did not request a password reset, you can safely ignore this email.";

        var html = BuildLayout(
            "Reset your password",
            $"""
             <p style="margin:0 0 16px;color:#334155;font-size:15px;line-height:1.6;">
               We received a request to reset your MultiPlaner password. Click the button below to choose a new password.
             </p>
             <p style="margin:24px 0;">
               <a href="{safeUrl}" style="display:inline-block;padding:12px 24px;background:#111827;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;font-size:15px;">
                 Reset Password
               </a>
             </p>
             <p style="margin:0 0 12px;color:#64748b;font-size:13px;line-height:1.5;">
               Or copy and paste this link into your browser:<br/>
               <a href="{safeUrl}" style="color:#2563eb;word-break:break-all;">{safeUrl}</a>
             </p>
             <p style="margin:16px 0 0;color:#64748b;font-size:13px;line-height:1.5;">
               This link expires in 1 hour. If you did not request a password reset, you can safely ignore this email.
             </p>
             """);

        return new EmailMessage(recipient, "MultiPlaner password reset", plain, html);
    }

    public static EmailMessage BuildNotification(
        string recipient,
        string title,
        string body,
        string? absoluteActionUrl = null,
        string? roomName = null)
    {
        var safeTitle = WebUtility.HtmlEncode(title);
        var safeBody = WebUtility.HtmlEncode(body).Replace("\n", "<br/>");
        var roomBadge = string.IsNullOrWhiteSpace(roomName)
            ? string.Empty
            : $"""<p style="margin:0 0 12px;color:#64748b;font-size:12px;text-transform:uppercase;letter-spacing:0.06em;">{WebUtility.HtmlEncode(roomName)}</p>""";

        var ctaHtml = string.IsNullOrWhiteSpace(absoluteActionUrl)
            ? string.Empty
            : $"""
               <p style="margin:24px 0 0;">
                 <a href="{WebUtility.HtmlEncode(absoluteActionUrl)}" style="display:inline-block;padding:10px 20px;background:#111827;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:600;font-size:14px;">
                   Open in MultiPlaner
                 </a>
               </p>
               """;

        var plain = $"{title}\n\n{body}" +
                    (string.IsNullOrWhiteSpace(absoluteActionUrl) ? string.Empty : $"\n\nOpen: {absoluteActionUrl}");

        var html = BuildLayout(
            safeTitle,
            $"""
             {roomBadge}
             <p style="margin:0;color:#334155;font-size:15px;line-height:1.6;">{safeBody}</p>
             {ctaHtml}
             """);

        return new EmailMessage(recipient, $"MultiPlaner: {title}", plain, html);
    }

    private static string BuildLayout(string headingHtml, string contentHtml) =>
        $"""
         <!DOCTYPE html>
         <html lang="en">
         <head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1.0"/></head>
         <body style="margin:0;padding:24px;background:#f1f5f9;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;">
           <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:12px;border:1px solid #e2e8f0;overflow:hidden;">
             <tr>
               <td style="padding:20px 28px;background:#0f172a;color:#ffffff;font-size:18px;font-weight:700;">
                 MultiPlaner
               </td>
             </tr>
             <tr>
               <td style="padding:28px;">
                 <h1 style="margin:0 0 16px;font-size:20px;color:#0f172a;">{headingHtml}</h1>
                 {contentHtml}
               </td>
             </tr>
             <tr>
               <td style="padding:16px 28px;background:#f8fafc;color:#94a3b8;font-size:12px;border-top:1px solid #e2e8f0;">
                 You received this email from MultiPlaner. Manage your notification preferences in Account Settings.
               </td>
             </tr>
           </table>
         </body>
         </html>
         """;
}
