using System;
using System.Windows;
using MSA_Client.Services;

namespace MSA_Client;

public partial class ResetPasswordWindow : Window
{
    private readonly AuthService _auth = new();
    private readonly string _token;

    public ResetPasswordWindow(string token)
    {
        InitializeComponent();
        _token = token;
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        var token = TokenBox.Text.Trim();
        var pwd1 = NewPasswordBox.Password;
        var pwd2 = ConfirmPasswordBox.Password;

        if (string.IsNullOrWhiteSpace(pwd1) || string.IsNullOrWhiteSpace(pwd2))
        {
            MessageBox.Show("กรุณากรอกรหัสผ่านให้ครบ");
            return;
        }

        if (pwd1 != pwd2)
        {
            MessageBox.Show("รหัสผ่านไม่ตรงกัน");
            return;
        }
        // ✅ Password Policy Check
        if (!PasswordPolicy.Validate(pwd1, out var error))
        {
            MessageBox.Show(error);
            return;
        }

        var hash = BCrypt.Net.BCrypt.HashPassword(pwd1);

        var success = await _auth.ResetPasswordAsync(_token, hash);

        if (!success)
        {
            MessageBox.Show("Token ไม่ถูกต้อง หรือหมดอายุ");
            return;
        }

        MessageBox.Show("ตั้งรหัสผ่านใหม่เรียบร้อยแล้ว");
        Close();
    }
}