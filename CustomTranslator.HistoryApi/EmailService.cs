using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace CustomTranslator.HistoryApi;

public sealed class EmailService
{
    public string SmtpHost => Environment.GetEnvironmentVariable("SMTP_HOST") ?? "smtp.126.com";
    public int SmtpPort => int.TryParse(Environment.GetEnvironmentVariable("SMTP_PORT"), out var p) ? p : 465;
    public bool UseSsl => !string.Equals(Environment.GetEnvironmentVariable("SMTP_USE_SSL"), "false", StringComparison.OrdinalIgnoreCase);
    public string SmtpUser => (Environment.GetEnvironmentVariable("SMTP_USER") ?? string.Empty).Trim();
    public string SmtpPass => (Environment.GetEnvironmentVariable("SMTP_PASS") ?? string.Empty).Trim();
    public string DefaultRecipient => (Environment.GetEnvironmentVariable("SMTP_TO") ?? "xjtrab@126.com").Trim();

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(SmtpHost) &&
        !string.IsNullOrWhiteSpace(SmtpUser) &&
        !string.IsNullOrWhiteSpace(SmtpPass) &&
        !string.IsNullOrWhiteSpace(DefaultRecipient);

    public async Task<(bool Sent, string Message)> SendQuizAsync(
        string pdfPath, string subject, string body, string? toAddress = null, CancellationToken ct = default)
    {
        string recipient = string.IsNullOrWhiteSpace(toAddress) ? DefaultRecipient : toAddress.Trim();
        if (!IsConfigured)
        {
            return (false, "SMTP 未配置（缺少 SMTP_USER / SMTP_PASS），已仅生成并保存 PDF 文件");
        }

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(SmtpUser));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = subject;

        var builder = new BodyBuilder { TextBody = body };
        await builder.Attachments.AddAsync(pdfPath, ct);
        message.Body = builder.ToMessageBody();

        using var client = new SmtpClient();
        var secureOption = UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
        await client.ConnectAsync(SmtpHost, SmtpPort, secureOption, ct);
        await client.AuthenticateAsync(SmtpUser, SmtpPass, ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);

        return (true, $"已发送至 {recipient}");
    }
}
