using System.Windows;
using System.Windows.Controls;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views;

public partial class UserManagementView : UserControl
{
    private readonly AuthService _auth = new();

    public UserManagementView()
    {
        InitializeComponent();
        RoleFilterBox.SelectedIndex = 0; // ALL
        LoadUsers();
    }

    private async void LoadUsers()
    {
        var keyword = SearchBox.Text.Trim();
        var roleItem = RoleFilterBox.SelectedItem as ComboBoxItem;
        var role = roleItem?.Content.ToString();

        UserGrid.ItemsSource = await _auth.SearchUsersAsync(keyword, role);
    }

    private void AddUser_Click(object sender, RoutedEventArgs e)
    {
        var win = new UserEditWindow
        {
            Owner = Window.GetWindow(this)
        };

        if (win.ShowDialog() == true)
            LoadUsers();
    }

    private void EditUser_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is User user)
        {
            var win = new UserEditWindow(user)
            {
                Owner = Window.GetWindow(this)
            };

            if (win.ShowDialog() == true)
                LoadUsers();
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        LoadUsers();
    }

    private void RoleFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded)
            LoadUsers();
    }

    private async void ResetPassword_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is User user)
        {
            var newPassword = "Welcome123";

            if (!PasswordPolicy.Validate(newPassword, out var error))
            {
                MessageBox.Show(error);
                return;
            }

            var newHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            await _auth.ResetUserPasswordAsync(user.UserId, newHash);

            MessageBox.Show($"Reset password ของ {user.Username} เป็น {newPassword}");
        }
    }

    private async void ToggleActive_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is User user)
        {
            await _auth.ToggleUserActiveAsync(user.UserId, !user.IsActive);
            LoadUsers();
        }
    }

    private async void DeleteUser_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is User user)
        {
            if (user.Role == "ADMIN")
            {
                MessageBox.Show("ไม่สามารถลบ Admin user ได้", "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var result = MessageBox.Show($"คุณแน่ใจหรือไม่ที่จะลบผู้ใช้งาน {user.Username}?", "ยืนยันการลบ", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    await _auth.DeleteUserAsync(user.UserId);
                    LoadUsers();
                    MessageBox.Show("ลบผู้ใช้งานเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (System.Exception ex)
                {
                    MessageBox.Show("เกิดข้อผิดพลาดในการลบผู้ใช้งาน: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    private void ManagePermissions_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is User user)
        {
            var win = new UserPermissionsWindow(user)
            {
                Owner = Window.GetWindow(this)
            };
            win.ShowDialog();
        }
    }

    private void ChangeBackground_Click(object sender, RoutedEventArgs e)
    {
        var openFileDialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "เลือกภาพพื้นหลัง (Select Background Image)",
            Filter = "Image Files (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|All Files (*.*)|*.*"
        };

        if (openFileDialog.ShowDialog() == true)
        {
            try
            {
                string sourceFile = openFileDialog.FileName;
                string destFolder = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images");
                if (!System.IO.Directory.Exists(destFolder))
                {
                    System.IO.Directory.CreateDirectory(destFolder);
                }

                string ext = System.IO.Path.GetExtension(sourceFile);
                string destFile = System.IO.Path.Combine(destFolder, "custom_background" + ext);

                // Copy selected file to Images folder
                System.IO.File.Copy(sourceFile, destFile, true);

                // Save custom path to setting file
                string settingFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "background_path.txt");
                System.IO.File.WriteAllText(settingFile, destFile);

                // Refresh Background Image on MainWindow
                if (Application.Current.MainWindow is MainWindow mainWin)
                {
                    mainWin.LoadBackgroundImage();
                }

                MessageBox.Show("เปลี่ยนภาพพื้นหลังเรียบร้อยแล้ว (Background changed successfully)", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (System.Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการเปลี่ยนภาพพื้นหลัง: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ClearDatabase_Click(object sender, RoutedEventArgs e)
    {
        var win = new ClearDatabaseWindow
        {
            Owner = Window.GetWindow(this)
        };
        win.ShowDialog();
    }
}