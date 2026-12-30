using System.Net;

namespace CourseHub.Services;

internal static class CourseHubEmailTemplate
{
    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? "");

    public static string Render(string? name, string title, string body, string websiteUrl,
        string? actionText = null, string? actionUrl = null, string? code = null)
    {
        var safeName = Encode(name);
        var safeTitle = Encode(title);
        var safeBody = Encode(body).Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "<br>");
        var logoUrl = Uri.TryCreate(websiteUrl.TrimEnd('/') + "/", UriKind.Absolute, out var site)
            ? new Uri(site, "assets/coursehub-logo-mark.png").AbsoluteUri : "";
        var logo = string.IsNullOrEmpty(logoUrl) ? "" :
            $"""<img src="{Encode(logoUrl)}" width="42" height="42" alt="" style="display:block;border:0;width:42px;height:42px">""";
        var greeting = string.IsNullOrWhiteSpace(name) ? "" :
            $"""<p style="margin:0 0 18px;color:#dbe7f3;font-size:16px;font-weight:bold">أهلًا {safeName}،</p>""";
        var codeBlock = string.IsNullOrWhiteSpace(code) ? "" :
            $"""<div dir="ltr" style="margin:22px auto;padding:14px 20px;max-width:240px;border:1px solid #36516d;border-radius:12px;background:#102235;color:#ffffff;font-size:26px;font-weight:bold;letter-spacing:5px;text-align:center">{Encode(code)}</div>""";
        var action = string.IsNullOrWhiteSpace(actionText) || string.IsNullOrWhiteSpace(actionUrl) ? "" :
            $"""<table role="presentation" cellspacing="0" cellpadding="0" style="margin:28px auto 0"><tr><td align="center" bgcolor="#0666d3" style="border-radius:14px"><a href="{Encode(actionUrl)}" style="display:inline-block;padding:16px 28px;border-radius:14px;background:#0666d3;color:#ffffff;text-decoration:none;font-size:16px;font-weight:bold">{Encode(actionText)} &nbsp; &larr;</a></td></tr></table>""";

        return $"""
            <!doctype html>
            <html lang="ar" dir="rtl">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head>
            <body style="margin:0;padding:0;background:#0d1c2b;font-family:Tahoma,Arial,sans-serif;direction:rtl">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" bgcolor="#0d1c2b" style="background:#0d1c2b"><tr><td align="center" style="padding:12px 15px">
                <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:620px;border:1px solid #263d54;border-radius:20px;overflow:hidden;background:#142638">
                  <tr><td align="center" bgcolor="#142e49" style="padding:34px 20px 28px;background:#142e49;background-image:linear-gradient(180deg,#193650,#11263b);border-bottom:1px solid #2a4056">
                    <table role="presentation" cellspacing="0" cellpadding="0" dir="ltr" style="margin:0 auto"><tr>
                      <td valign="middle" style="padding-right:10px">{logo}</td>
                      <td valign="middle" style="color:#ffffff;font-size:28px;font-weight:bold">CourseHub</td>
                    </tr></table>
                    <p style="margin:13px 0 0;color:#b3c9df;font-size:15px">مكتبتك الدراسية</p>
                  </td></tr>
                  <tr><td align="center" dir="rtl" style="padding:34px 26px 38px;background:#142638">
                    {greeting}
                    <h1 style="margin:0 0 14px;color:#f1f6fc;font-size:26px;line-height:1.5;font-weight:bold">{safeTitle}</h1>
                    <p style="margin:0;color:#a8bacd;font-size:16px;line-height:1.85;overflow-wrap:anywhere">{safeBody}</p>
                    {codeBlock}
                    {action}
                  </td></tr>
                  <tr><td align="center" style="padding:20px 22px;border-top:1px solid #2a4056;background:#142638;color:#93a7bc;font-size:13px;line-height:1.7">
                    وصلك الإيميل ده من CourseHub.
                  </td></tr>
                </table>
              </td></tr></table>
            </body></html>
            """;
    }
}

