using System.Net;
using System.Net.Mail;
using System.Text;
using CourseHub.BLL.Abstractions;

namespace CourseHub.Services;

public sealed class SmtpEmailSender(IConfiguration configuration) : IEmailSender
{
    public async Task SendRegistrationCodeAsync(string email, string fullName, string code, CancellationToken ct)
    {
        var host = configuration["Email:SmtpHost"];
        var username = configuration["Email:Username"];
        var password = configuration["Email:Password"];
        var fromAddress = configuration["Email:FromAddress"];
        var fromName = configuration["Email:FromName"] ?? "CourseHub";

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fromAddress))
            throw new InvalidOperationException("SMTP email settings are incomplete.");

        var port = int.TryParse(configuration["Email:Port"], out var configuredPort) ? configuredPort : 587;
        var enableSsl = !bool.TryParse(configuration["Email:EnableSsl"], out var configuredSsl) || configuredSsl;

        using var message = new MailMessage
        {
            From = new MailAddress(fromAddress, fromName, Encoding.UTF8),
            Subject = "تأكيد البريد الإلكتروني - CourseHub",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false,
            Body = $"مرحبًا {fullName}،\n\nرمز تأكيد بريدك الإلكتروني هو: {code}\n\nالرمز صالح لمدة 10 دقائق. إذا لم تطلب إنشاء حساب، يمكنك تجاهل هذه الرسالة.\n\nCourseHub · جامعة 6 أكتوبر"
        };
        message.To.Add(new MailAddress(email));

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            Credentials = new NetworkCredential(username, password),
            Timeout = 15000
        };
        await client.SendMailAsync(message, ct);
    }
}
