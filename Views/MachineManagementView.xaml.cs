using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using OfficeOpenXml;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class MachineManagementView : UserControl
    {
        private readonly AuthService _auth = new();
        private List<Machine> _machines = new();

        public MachineManagementView()
        {
            InitializeComponent();

            if (ActiveFilterBox != null)
                ActiveFilterBox.SelectedIndex = 0; // ALL

            LoadMachines();
        }

        // =========================
        // Load / Search / Filter
        // =========================
        private async void LoadMachines()
        {
            string keyword = SearchBox?.Text.Trim() ?? string.Empty;
            var activeItem = ActiveFilterBox?.SelectedItem as ComboBoxItem;
            string active = activeItem?.Content?.ToString() ?? "ALL";

            _machines = await _auth.SearchMachinesAsync(keyword, active);
            MachineGrid.ItemsSource = _machines;
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            LoadMachines();
        }

        private void ActiveFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
                LoadMachines();
        }

        // =========================
        // Add / Edit / Toggle (✅ ครบตาม XAML)
        // =========================
        private void AddMachine_Click(object sender, RoutedEventArgs e)
        {
            var win = new MachineEditWindow
            {
                Owner = Window.GetWindow(this)
            };

            if (win.ShowDialog() == true)
                LoadMachines();
        }

        private void EditMachine_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is Machine machine)
            {
                var win = new MachineEditWindow(machine)
                {
                    Owner = Window.GetWindow(this)
                };

                if (win.ShowDialog() == true)
                    LoadMachines();
            }
        }



        // =========================
        // Import Excel (Insert + Skip + Summary)
        // =========================
        private async void ImportMachine_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx"
            };

            if (dialog.ShowDialog() != true)
                return;

            int inserted = 0;
            int updated = 0; // ตามกติกาใหม่ = 0
            var duplicatedCodes = new List<string>();

            try
            {
                using var package = new ExcelPackage(new FileInfo(dialog.FileName));
                var sheet = package.Workbook.Worksheets[0];

                if (sheet.Dimension == null)
                {
                    MessageBox.Show("ไฟล์ Excel ว่าง");
                    return;
                }

                for (int row = 2; row <= sheet.Dimension.End.Row; row++)
                {
                    string machineCode = sheet.Cells[row, 1].Text.Trim();
                    if (string.IsNullOrWhiteSpace(machineCode))
                        continue;

                    bool exists = await _auth.IsMachineCodeExistsAsync(machineCode);

                    if (exists)
                    {
                        duplicatedCodes.Add(machineCode);
                        continue;
                    }

                    var machine = new Machine
                    {
                        MachineId = Guid.NewGuid(),
                        MachineCode = machineCode,
                        MachineName = sheet.Cells[row, 2].Text.Trim(),
                        MachineType = sheet.Cells[row, 3].Text.Trim(),
                        Location = sheet.Cells[row, 4].Text.Trim(),
                        IsActive = sheet.Cells[row, 5].Text.Trim().ToUpper() == "TRUE"
                    };

                    await _auth.CreateMachineAsync(machine);
                    inserted++;
                }

                var sb = new StringBuilder();
                sb.AppendLine("📥 Import เสร็จสิ้น\n");
                sb.AppendLine($"✅ เพิ่มใหม่: {inserted} รายการ");
                sb.AppendLine($"🔁 Update: {updated} รายการ");

                if (duplicatedCodes.Count > 0)
                {
                    sb.AppendLine("\n⚠️ MachineCode ที่ซ้ำ (ข้ามการ import):");
                    foreach (var code in duplicatedCodes)
                        sb.AppendLine($"- {code}");
                }

                MessageBox.Show(
                    sb.ToString(),
                    "Import Result",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );

                LoadMachines();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการ Import\n" + ex.Message);
            }
        }

        // =========================
        // Export Excel
        // =========================
        private async void ExportMachine_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = "Machine_List.xlsx"
            };

            if (dialog.ShowDialog() != true)
                return;

            var machines = await _auth.GetAllMachinesAsync();

            using var package = new ExcelPackage();
            var sheet = package.Workbook.Worksheets.Add("Machines");

            sheet.Cells[1, 1].Value = "MachineCode";
            sheet.Cells[1, 2].Value = "MachineName";
            sheet.Cells[1, 3].Value = "MachineType";
            sheet.Cells[1, 4].Value = "Location";
            sheet.Cells[1, 5].Value = "IsActive";

            int row = 2;
            foreach (var m in machines)
            {
                sheet.Cells[row, 1].Value = m.MachineCode;
                sheet.Cells[row, 2].Value = m.MachineName;
                sheet.Cells[row, 3].Value = m.MachineType;
                sheet.Cells[row, 4].Value = m.Location;
                sheet.Cells[row, 5].Value = m.IsActive ? "TRUE" : "FALSE";
                row++;
            }

            package.SaveAs(new FileInfo(dialog.FileName));
            MessageBox.Show("📤 Export Excel สำเร็จ");
        }

        private async void DeleteMachine_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is not Machine machine)
                return;

            if (MessageBox.Show("การลบอาจจะส่งผลต่อข้อมูลใน MSA หรือ MSA database ได้\nคุณแน่ใจหรือไม่ที่จะลบข้อมูลนี้?", "คำเตือน (Warning)",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                await _auth.DeleteMachineAsync(machine.MachineId);
                LoadMachines();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            var selectedRows = _machines.Where(x => x.IsSelected).ToList();
            if (selectedRows.Count == 0)
            {
                MessageBox.Show("กรุณาเลือกข้อมูลที่ต้องการลบอย่างน้อย 1 รายการ (Please select at least 1 item to delete)", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show("การลบอาจจะส่งผลต่อข้อมูลใน MSA หรือ MSA database ได้\nคุณแน่ใจหรือไม่ที่จะลบข้อมูลทั้งหมดที่เลือก?", "คำเตือน (Warning)",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                foreach (var row in selectedRows)
                {
                    await _auth.DeleteMachineAsync(row.MachineId);
                }
                LoadMachines();
                MessageBox.Show("ลบข้อมูลที่เลือกทั้งหมดเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
