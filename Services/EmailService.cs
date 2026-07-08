using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using MSA_Client.Config;

namespace MSA_Client.Services;

public class EmailService
{
    public async Task SendResetEmailAsync(string toEmail, string token, DateTime expireUtc)
    {
        var s = AppConfig.Email;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(s.FromName, s.FromEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = "MSA Password Reset";

        // ✅ สำหรับ Desktop app: ส่ง Token ให้ผู้ใช้คัดลอกมากรอกในโปรแกรม
        var expireLocal = expireUtc.ToLocalTime();

        var bodyText =
$@"สวัสดีค่ะ

มีการร้องขอรีเซ็ตรหัสผ่านสำหรับระบบ MSA

รหัสรีเซ็ต (Token):
{token}

หมดอายุเวลา: {expireLocal:yyyy-MM-dd HH:mm} (เวลาท้องถิ่น)

วิธีใช้งาน:
1) เปิดโปรแกรม MSA
2) ไปที่ Forgot password / Reset password
3) วาง Token แล้วตั้งรหัสผ่านใหม่

หากคุณไม่ได้เป็นผู้ร้องขอ กรุณาไม่ต้องดำเนินการใดๆ

ขอบคุณค่ะ
MSA System";

        message.Body = new TextPart("plain") { Text = bodyText };

        using var client = new SmtpClient();
        client.Timeout = 15000;

        var secure = s.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;

        await client.ConnectAsync(s.Host, s.Port, secure);
        if (!string.IsNullOrWhiteSpace(s.Username))
        {
            await client.AuthenticateAsync(s.Username, s.Password);
        }

        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }

    public async Task SendEmailAsync(string toEmail, string subject, string bodyText)
    {
        var s = AppConfig.Email;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(s.FromName, s.FromEmail));
        message.To.Add(MailboxAddress.Parse(toEmail));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = bodyText };

        using var client = new SmtpClient();
        client.Timeout = 15000;

        var secure = s.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;

        await client.ConnectAsync(s.Host, s.Port, secure);
        if (!string.IsNullOrWhiteSpace(s.Username))
        {
            await client.AuthenticateAsync(s.Username, s.Password);
        }

        await client.SendAsync(message);
        await client.DisconnectAsync(true);
    }
}