using System;
using System.Windows;
using System.Windows.Media;
using MSA_Client.Services;
using MSA_Client.Models;

namespace MSA_Client
{
    public partial class LoginWindow : Window
    {
        private readonly AuthService _auth = new();
        private bool _isPasswordVisible = false;

        public LoginWindow()
        {
            InitializeComponent();
            UsernameBox.Focus();
        }

        // ✅ ปุ่มเปิด / ปิด การแสดง password
        private void TogglePassword_Click(object sender, RoutedEventArgs e)
        {
            if (_isPasswordVisible)
            {
                PasswordBox.Password = PasswordTextBox.Text;
                PasswordTextBox.Visibility = Visibility.Collapsed;
                PasswordBox.Visibility = Visibility.Visible;

                EyeIcon.Fill = new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#9CA3AF"));
            }
            else
            {
                PasswordTextBox.Text = PasswordBox.Password;
                PasswordBox.Visibility = Visibility.Collapsed;
                PasswordTextBox.Visibility = Visibility.Visible;

                EyeIcon.Fill = new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#111827"));
            }

            _isPasswordVisible = !_isPasswordVisible;
        }

        // ✅ Login ที่ถูกต้อง (ใช้ DB + BCrypt)
        private async void Login_Click(object sender, RoutedEventArgs e)
        {
            StatusText.Text = string.Empty;

            string username = UsernameBox.Text.Trim();
            string password = _isPasswordVisible
                ? PasswordTextBox.Text
                : PasswordBox.Password;

            password = password.Trim();

            if (string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password))
            {
                StatusText.Text = "กรุณากรอก Username และ Password";
                return;
            }

            var user = await _auth.GetUserAsync(username);

            if (user == null)
            {
                StatusText.Text = "Username หรือ Password ไม่ถูกต้อง";
                return;
            }

            if (!user.IsActive)
            {
                StatusText.Text = "User ถูกปิดการใช้งาน";
                return;
            }

            if (!_auth.VerifyPassword(password, user.PasswordHash))
            {
                StatusText.Text = "Username หรือ Password ไม่ถูกต้อง";
                return;
            }

            // ✅ ✅ ✅ สำคัญที่สุด: เปิดหน้า MSA - admin
            var mainWindow = new MainWindow(user);
            mainWindow.Show();

            // ✅ ปิดหน้า Login
            this.Close();
        

    }
    }
}