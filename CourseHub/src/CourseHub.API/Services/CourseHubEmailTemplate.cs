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
            $"""<p class="email-greeting" style="margin:0 0 18px;color:#dbe7f3;font-size:16px;font-weight:bold"><span class="gmail-blend-screen"><span class="gmail-blend-difference">أهلًا {safeName}،</span></span></p>""";
        var codeBlock = string.IsNullOrWhiteSpace(code) ? "" :
            $"""<div class="email-code" dir="ltr" style="margin:22px auto;padding:14px 20px;max-width:240px;border:1px solid #36516d;border-radius:12px;background:#102235;background-image:linear-gradient(#102235,#102235);color:#ffffff;font-size:26px;font-weight:bold;letter-spacing:5px;text-align:center"><span class="gmail-blend-screen"><span class="gmail-blend-difference">{Encode(code)}</span></span></div>""";
        var action = string.IsNullOrWhiteSpace(actionText) || string.IsNullOrWhiteSpace(actionUrl) ? "" :
            $"""<table role="presentation" cellspacing="0" cellpadding="0" style="margin:28px auto 0"><tr><td class="email-action-cell" align="center" bgcolor="#0666d3" style="border-radius:14px;background:#0666d3;background-image:linear-gradient(#0666d3,#0666d3)"><a class="email-action" href="{Encode(actionUrl)}" style="display:inline-block;padding:16px 28px;border-radius:14px;background:#0666d3;background-image:linear-gradient(#0666d3,#0666d3);color:#ffffff;text-decoration:none;font-size:16px;font-weight:bold"><span class="gmail-blend-screen"><span class="gmail-blend-difference">{Encode(actionText)} &nbsp; &larr;</span></span></a></td></tr></table>""";

        var emailStyles = """
            <style>
                :root { color-scheme: dark only; supported-color-schemes: dark; }
                u + .body .gmail-blend-screen { background:#000; mix-blend-mode:screen; }
                u + .body .gmail-blend-difference { background:#000; mix-blend-mode:difference; }
                body, .email-background { background-color: #0d1c2b !important; background-image: linear-gradient(#0d1c2b,#0d1c2b) !important; }
                .email-card, .email-content, .email-footer { background-color: #142638 !important; background-image: linear-gradient(#142638,#142638) !important; }
                .email-header { background-color: #142e49 !important; background-image: linear-gradient(180deg,#193650,#11263b) !important; }
                .email-title, .email-brand, .email-code { color: #f1f6fc !important; }
                .email-greeting { color: #dbe7f3 !important; }
                .email-copy { color: #a8bacd !important; }
                .email-caption { color: #b3c9df !important; }
                .email-footer { color: #93a7bc !important; }
                .email-code { background-color: #102235 !important; background-image: linear-gradient(#102235,#102235) !important; }
                .email-action-cell, .email-action { background-color: #0666d3 !important; background-image: linear-gradient(#0666d3,#0666d3) !important; color: #ffffff !important; }
                @media (prefers-color-scheme: dark) {
                  body, .email-background { background-color: #0d1c2b !important; background-image: linear-gradient(#0d1c2b,#0d1c2b) !important; }
                  .email-card, .email-content, .email-footer { background-color: #142638 !important; background-image: linear-gradient(#142638,#142638) !important; }
                  .email-header { background-color: #142e49 !important; background-image: linear-gradient(180deg,#193650,#11263b) !important; }
                  .email-title, .email-brand, .email-code { color: #f1f6fc !important; }
                  .email-greeting { color: #dbe7f3 !important; }
                  .email-copy { color: #a8bacd !important; }
                  .email-caption { color: #b3c9df !important; }
                  .email-footer { color: #93a7bc !important; }
                  .email-code { background-color: #102235 !important; background-image: linear-gradient(#102235,#102235) !important; }
                  .email-action-cell, .email-action { background-color: #0666d3 !important; background-image: linear-gradient(#0666d3,#0666d3) !important; color: #ffffff !important; }
                }
                [data-ogsb] body, [data-ogsb] .email-background { background-color: #0d1c2b !important; }
                [data-ogsb] .email-card, [data-ogsb] .email-content, [data-ogsb] .email-footer { background-color: #142638 !important; }
                [data-ogsb] .email-header { background-color: #142e49 !important; }
                [data-ogsb] .email-code { background-color: #102235 !important; }
                [data-ogsb] .email-action-cell, [data-ogsb] .email-action { background-color: #0666d3 !important; }
                [data-ogsc] .email-title, [data-ogsc] .email-brand, [data-ogsc] .email-code, [data-ogsc] .email-action { color: #f1f6fc !important; }
                [data-ogsc] .email-greeting { color: #dbe7f3 !important; }
                [data-ogsc] .email-copy { color: #a8bacd !important; }
                [data-ogsc] .email-caption { color: #b3c9df !important; }
                [data-ogsc] .email-footer { color: #93a7bc !important; }
              </style>
            """;

        return $"""
            <!doctype html>
            <html lang="ar" dir="rtl">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width,initial-scale=1">
              <meta name="color-scheme" content="dark only">
              <meta name="supported-color-schemes" content="dark only">
              {emailStyles}
            </head>
            <body bgcolor="#0d1c2b" class="body" style="margin:0;padding:0;background:#0d1c2b;background-image:linear-gradient(#0d1c2b,#0d1c2b);font-family:Tahoma,Arial,sans-serif;direction:rtl;color-scheme:only dark;supported-color-schemes:dark">
              <table class="email-background" role="presentation" width="100%" cellspacing="0" cellpadding="0" bgcolor="#0d1c2b" style="background:#0d1c2b;background-image:linear-gradient(#0d1c2b,#0d1c2b)"><tr><td align="center" style="padding:12px 15px">
                <table class="email-card" role="presentation" width="100%" cellspacing="0" cellpadding="0" bgcolor="#142638" style="max-width:620px;border:1px solid #263d54;border-radius:20px;overflow:hidden;background:#142638;background-image:linear-gradient(#142638,#142638)">
                  <tr><td class="email-header" align="center" bgcolor="#142e49" style="padding:34px 20px 28px;background:#142e49;background-image:linear-gradient(180deg,#193650,#11263b);border-bottom:1px solid #2a4056">
                    <table role="presentation" cellspacing="0" cellpadding="0" dir="ltr" style="margin:0 auto"><tr>
                      <td valign="middle" style="padding-right:10px">{logo}</td>
                      <td class="email-brand" valign="middle" style="color:#ffffff;font-size:28px;font-weight:bold"><span class="gmail-blend-screen"><span class="gmail-blend-difference">CourseHub</span></span></td>
                    </tr></table>
                    <p class="email-caption" style="margin:13px 0 0;color:#b3c9df;font-size:15px"><span class="gmail-blend-screen"><span class="gmail-blend-difference">مكتبتك الدراسية</span></span></p>
                  </td></tr>
                  <tr><td class="email-content" align="center" dir="rtl" bgcolor="#142638" style="padding:34px 26px 38px;background:#142638;background-image:linear-gradient(#142638,#142638)">
                    {greeting}
                    <h1 class="email-title" style="margin:0 0 14px;color:#f1f6fc;font-size:26px;line-height:1.5;font-weight:bold"><span class="gmail-blend-screen"><span class="gmail-blend-difference">{safeTitle}</span></span></h1>
                    <p class="email-copy" style="margin:0;color:#a8bacd;font-size:16px;line-height:1.85;overflow-wrap:anywhere"><span class="gmail-blend-screen"><span class="gmail-blend-difference">{safeBody}</span></span></p>
                    {codeBlock}
                    {action}
                  </td></tr>
                  <tr><td class="email-footer" align="center" bgcolor="#142638" style="padding:20px 22px;border-top:1px solid #2a4056;background:#142638;background-image:linear-gradient(#142638,#142638);color:#93a7bc;font-size:13px;line-height:1.7">
                    <span class="gmail-blend-screen"><span class="gmail-blend-difference">وصلك الإيميل ده من CourseHub.</span></span>
                  </td></tr>
                </table>
              </td></tr></table>
            </body></html>
            """;
    }
}

