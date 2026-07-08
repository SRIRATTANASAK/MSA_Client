using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

using MSA_Client.Models;
using MSA_Client.Services;


namespace MSA_Client.Views;

public partial class ChangePasswordWindow : Window
{
    private readonly AuthService _auth = new();
    private readonly User _user;

    public ChangePasswordWindow(User user)
    {
        InitializeComponent();
        // MessageBox.Show("CHANGE PASSWORD WINDOW OPENED ✅");
        _user = user;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var p1 = NewPasswordBox.Password;
        var p2 = ConfirmPasswordBox.Password;

        if (p1 != p2)
        {
            MessageBox.Show("รหัสผ่านไม่ตรงกัน");
            return;
        }

        // ✅ ใช้ Password Policy ที่พี่ทำไว้แล้ว
        if (!PasswordPolicy.Validate(p1, out var error))
        {
            MessageBox.Show(error);
            return;
        }

        var hash = BCrypt.Net.BCrypt.HashPassword(p1);
        await _auth.ChangePasswordAfterLoginAsync(_user.UserId, hash);

        MessageBox.Show("เปลี่ยนรหัสผ่านเรียบร้อยแล้ว");
        DialogResult = true;
        Close();
    }
}
