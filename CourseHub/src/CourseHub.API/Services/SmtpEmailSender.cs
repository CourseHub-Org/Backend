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
        var websiteUrl = configuration["Email:WebsiteUrl"] ?? "https://coursehub-org.github.io/Frontend/";
        var verificationUrl = $"{websiteUrl.TrimEnd('/')}/?verifyEmail={Uri.EscapeDataString(email)}#auth";

        using var message = new MailMessage
        {
            From = new MailAddress(fromAddress, fromName, Encoding.UTF8),
            Subject = "تأكيد البريد الإلكتروني - CourseHub",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true,
            Body = CourseHubEmailTemplate.Render(fullName, "تأكيد البريد الإلكتروني",
                "استخدم رمز التأكيد التالي لإكمال إنشاء حسابك. الرمز صالح لمدة 10 دقائق. إذا لم تطلب إنشاء حساب، يمكنك تجاهل الرسالة.",
                websiteUrl, actionText: "فتح صفحة تأكيد البريد", actionUrl: verificationUrl, code: code)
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

    public async Task SendPasswordResetCodeAsync(string email, string fullName, string code, CancellationToken ct)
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
            Subject = "إعادة تعيين كلمة المرور - CourseHub",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true,
            Body = CourseHubEmailTemplate.Render(fullName, "إعادة تعيين كلمة المرور",
                "استخدم الرمز التالي لإعادة تعيين كلمة المرور. الرمز صالح لمدة 10 دقائق. إذا لم تطلب تغيير كلمة المرور، يمكنك تجاهل الرسالة.",
                configuration["Email:WebsiteUrl"] ?? "https://coursehub-org.github.io/Frontend/", code: code)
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

    public async Task SendContactMessageAsync(string name, string email, string subject, string body, CancellationToken ct)
    {
        var host = configuration["Email:SmtpHost"];
        var username = configuration["Email:Username"];
        var password = configuration["Email:Password"];
        var fromAddress = configuration["Email:FromAddress"];
        var fromName = configuration["Email:FromName"] ?? "CourseHub";
        var toAddress = configuration["Contact:ToAddress"];

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fromAddress)
            || string.IsNullOrWhiteSpace(toAddress))
            throw new InvalidOperationException("SMTP contact email settings are incomplete.");

        var port = int.TryParse(configuration["Email:Port"], out var configuredPort) ? configuredPort : 587;
        var enableSsl = !bool.TryParse(configuration["Email:EnableSsl"], out var configuredSsl) || configuredSsl;
        using var mail = new MailMessage
        {
            From = new MailAddress(fromAddress, fromName, Encoding.UTF8),
            Subject = $"[CourseHub] {subject}",
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true,
            Body = CourseHubEmailTemplate.Render("فريق CourseHub", "رسالة جديدة من تواصل معنا",
                $"الاسم: {name}\nالبريد الإلكتروني: {email}\nالموضوع: {subject}\n\n{body}",
                configuration["Email:WebsiteUrl"] ?? "https://coursehub-org.github.io/Frontend/")
        };
        mail.To.Add(new MailAddress(toAddress));
        mail.ReplyToList.Add(new MailAddress(email, name, Encoding.UTF8));

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            Credentials = new NetworkCredential(username, password),
            Timeout = 15000
        };
        await client.SendMailAsync(mail, ct);
    }

    public async Task SendNotificationEmailAsync(string email, string fullName, string subject, string title, string body, string? link, CancellationToken ct)
    {
        var host = configuration["Email:SmtpHost"];
        var username = configuration["Email:Username"];
        var password = configuration["Email:Password"];
        var fromAddress = configuration["Email:FromAddress"];
        var fromName = configuration["Email:FromName"] ?? "CourseHub";
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fromAddress))
            throw new InvalidOperationException("SMTP notification email settings are incomplete.");

        var port = int.TryParse(configuration["Email:Port"], out var configuredPort) ? configuredPort : 587;
        var enableSsl = !bool.TryParse(configuration["Email:EnableSsl"], out var configuredSsl) || configuredSsl;
        var siteUrl = configuration["Email:WebsiteUrl"] ?? "https://coursehub-org.github.io/Frontend/";
        var actionUrl = Uri.TryCreate(siteUrl, UriKind.Absolute, out var siteUri) && !string.IsNullOrWhiteSpace(link)
            ? new Uri(siteUri, link).AbsoluteUri
            : siteUrl;
        var html = CourseHubEmailTemplate.Render(fullName, title, body, siteUrl, "افتح CourseHub", actionUrl);
        using var mail = new MailMessage
        {
            From = new MailAddress(fromAddress, fromName, Encoding.UTF8),
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true,
            Body = html
        };
        mail.To.Add(new MailAddress(email));
        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            Credentials = new NetworkCredential(username, password),
            Timeout = 15000
        };
        await client.SendMailAsync(mail, ct);
    }
}
