using System;
using System.Collections.Generic;
using System.Windows;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class UserPermissionsWindow : Window
    {
        private readonly AuthService _auth = new();
        private readonly User _user;
        private List<UserProcessPermission> _permissions = new();

        public UserPermissionsWindow(User user)
        {
            InitializeComponent();
            _user = user;
            UserInfoText.Text = $"User: {user.Username} ({user.Email})";
            LoadPermissions();
        }

        private async void LoadPermissions()
        {
            try
            {
                _permissions = await _auth.GetUserProcessPermissionsAsync(_user.UserId);
                PermissionsGrid.ItemsSource = _permissions;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading permissions: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await _auth.SaveUserProcessPermissionsAsync(_user.UserId, _permissions);
                MessageBox.Show("บันทึกสิทธิ์การเข้าใช้งานเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving permissions: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
