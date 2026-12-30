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
            IsBodyHtml = false,
            Body = $"مرحبًا {fullName}،\n\nرمز إعادة تعيين كلمة المرور الخاصة بك هو: {code}\n\nالرمز صالح لمدة 10 دقائق. إذا لم تطلب تغيير كلمة المرور، يمكنك تجاهل هذه الرسالة.\n\nCourseHub · جامعة 6 أكتوبر"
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
            IsBodyHtml = false,
            Body = $"رسالة جديدة من صفحة تواصل معنا في CourseHub\n\nالاسم: {name}\nالبريد الإلكتروني: {email}\n\nالرسالة:\n{body}"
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
        var safeName = WebUtility.HtmlEncode(fullName);
        var safeTitle = WebUtility.HtmlEncode(title);
        var safeBody = WebUtility.HtmlEncode(body);
        var safeUrl = WebUtility.HtmlEncode(actionUrl);
        var html = $"""
            <!doctype html><html lang="ar" dir="rtl"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head>
            <body style="margin:0;background:#f2f6fc;font-family:Tahoma,Arial,sans-serif;color:#19283d;direction:rtl">
              <div style="max-width:620px;margin:32px auto;padding:0 16px">
                <div style="overflow:hidden;border:1px solid #d9e5f4;border-radius:22px;background:#fff;box-shadow:0 12px 36px rgba(20,70,130,.10)">
                  <div style="padding:26px 30px;background:linear-gradient(125deg,#0759c7,#0ba8dd);color:#fff">
                    <div style="font-size:13px;opacity:.85">مكتبتك الدراسية</div><div style="margin-top:5px;font-size:26px;font-weight:800">CourseHub</div>
                  </div>
                  <div style="padding:30px">
                    <div style="font-size:15px;color:#53657b">أهلًا {safeName}،</div>
                    <h1 style="margin:12px 0;font-size:23px;line-height:1.5;color:#142b49">{safeTitle}</h1>
                    <p style="margin:0;color:#53657b;font-size:16px;line-height:1.9">{safeBody}</p>
                    <a href="{safeUrl}" style="display:inline-block;margin-top:24px;padding:13px 24px;border-radius:12px;background:#0759c7;color:#fff;text-decoration:none;font-weight:700">افتح CourseHub</a>
                  </div>
                  <div style="padding:16px 30px;border-top:1px solid #e6edf6;color:#8290a2;font-size:12px">وصلك الإيميل ده عشان فيه تحديث مهم يخص حسابك على CourseHub.</div>
                </div>
              </div>
            </body></html>
            """;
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
