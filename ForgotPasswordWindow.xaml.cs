using System;
using System.Windows;
using MSA_Client.Services;

namespace MSA_Client;

public partial class ForgotPasswordWindow : Window
{
    private readonly AuthService _auth = new();
    private readonly EmailService _email = new();

    public ForgotPasswordWindow()
    {
        InitializeComponent();
    }

    private async void Send_Click(object sender, RoutedEventArgs e)
    {
        var email = EmailBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(email))
        {
            MessageBox.Show("กรุณากรอก Email");
            return;
        }

        var token = Guid.NewGuid().ToString("N"); // token แบบไม่มีขีด คัดลอกง่าย
        var expire = DateTime.UtcNow.AddMinutes(15);

        try
        {
            // 1) สร้าง token เก็บใน DB
            var success = await _auth.CreateResetTokenAsync(email, token, expire);
            if (!success)
            {
                MessageBox.Show("ไม่พบ Email นี้ในระบบ");
                return;
            }

            // 2) ส่ง email จริง
            await _email.SendResetEmailAsync(email, token, expire);

            MessageBox.Show("ส่งอีเมลรีเซ็ตรหัสผ่านเรียบร้อยแล้ว กรุณาตรวจสอบกล่องจดหมาย");
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show("ส่งอีเมลไม่สำเร็จ: " + ex.Message);
        }
    }
}