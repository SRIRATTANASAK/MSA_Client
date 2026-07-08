using System;
using System.Windows;
using System.Windows.Controls;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class UserEditWindow : Window
    {
        private readonly AuthService _auth = new();
        private readonly User? _editUser;

        public UserEditWindow()
        {
            InitializeComponent();
        }

        public UserEditWindow(User user)
        {
            InitializeComponent();

            _editUser = user;

            // ✅ Load Data
            UsernameBox.Text = user.Username;
            EmailBox.Text = user.Email;

            // ✅ Set Role Display
            SetRoleToComboBox(user.Role);

            UsernameBox.IsEnabled = false; // edit ห้ามแก้ username
        }

        // =========================
        // ✅ SET ROLE DISPLAY
        // =========================
        private void SetRoleToComboBox(string role)
        {
            foreach (ComboBoxItem item in RoleBox.Items)
            {
                string text = item.Content?.ToString() ?? "";

                if (role == "USER" && text == "Process Owner")
                {
                    RoleBox.SelectedItem = item;
                    return;
                }

                if (text == role)
                {
                    RoleBox.SelectedItem = item;
                    return;
                }
            }
        }

        // =========================
        // ✅ SAVE
        // =========================
        private async void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            string username = UsernameBox.Text.Trim();
            string email = EmailBox.Text.Trim();
            string roleDisplay = (RoleBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";

            if (string.IsNullOrWhiteSpace(username))
            {
                MessageBox.Show("กรุณากรอก Username");
                return;
            }

            if (string.IsNullOrWhiteSpace(roleDisplay))
            {
                MessageBox.Show("กรุณาเลือก Role");
                return;
            }

            // ✅ Convert Display → DB Value
            string role = ConvertDisplayToRole(roleDisplay);

            try
            {
                if (_editUser == null)
                {
                    // ✅ CREATE
                    var newUser = new User
                    {
                        UserId = Guid.NewGuid(),
                        Username = username,
                        Email = email,
                        Role = role
                    };

                    await _auth.CreateUserAsync(newUser, "123456"); // default password
                }
                else
                {
                    // ✅ UPDATE
                    _editUser.Email = email;
                    _editUser.Role = role;

                    await _auth.UpdateUserAsync(_editUser);
                }

                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error: " + ex.Message);
            }
        }

        // =========================
        // ✅ ROLE CONVERT
        // =========================
        private string ConvertDisplayToRole(string display)
        {
            return display switch
            {
                "Process Owner" => "USER",
                "ADMIN" => "ADMIN",
                "VIEWER" => "VIEWER",
                _ => display
            };
        }
        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("Save button clicked");

            // ตัวจริงควรเป็น logic save (ที่หนูให้ก่อนหน้านี้)
        }
    }
}