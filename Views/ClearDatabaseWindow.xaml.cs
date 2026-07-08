using System;
using System.Windows;
using System.Windows.Controls;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class ClearDatabaseWindow : Window
    {
        private readonly AuthService _auth = new();

        public ClearDatabaseWindow()
        {
            InitializeComponent();
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e)
        {
            CbMachine.IsChecked = true;
            CbProcess.IsChecked = true;
            CbParameter.IsChecked = true;
            CbMapping.IsChecked = true;
        }

        private void DeselectAll_Click(object sender, RoutedEventArgs e)
        {
            CbMachine.IsChecked = false;
            CbProcess.IsChecked = false;
            CbParameter.IsChecked = false;
            CbMapping.IsChecked = false;
        }

        private void ConfirmBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            BtnDelete.IsEnabled = (ConfirmBox.Text.Trim().ToUpper() == "CONFIRM");
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private async void Delete_Click(object sender, RoutedEventArgs e)
        {
            bool machine = CbMachine.IsChecked == true;
            bool process = CbProcess.IsChecked == true;
            bool parameter = CbParameter.IsChecked == true;
            bool mapping = CbMapping.IsChecked == true;

            if (!machine && !process && !parameter && !mapping)
            {
                MessageBox.Show("กรุณาเลือกตารางข้อมูลที่ต้องการลบอย่างน้อย 1 ตาราง", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show("คุณแน่ใจอย่างยิ่งที่จะลบข้อมูลที่เลือกทั้งหมดนี้?\nการดำเนินการนี้จะลบข้อมูลอย่างถาวรและไม่สามารถกู้คืนได้!", "ยืนยันการลบขั้นสุดท้าย (Final Confirmation)", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                this.IsEnabled = false;
                await _auth.ClearDatabaseTablesAsync(machine, process, parameter, mapping);
                MessageBox.Show("ล้างข้อมูลในฐานข้อมูลสำเร็จเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการล้างข้อมูล:\n" + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                this.IsEnabled = true;
            }
        }
    }
}
