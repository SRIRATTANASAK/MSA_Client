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
            int skippedMissingInfo = 0;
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

                int codeCol = -1;
                int nameCol = -1;
                int typeCol = -1;
                int dataTypeCol = -1;
                int locationCol = -1;
                int activeCol = -1;

                for (int col = 1; col <= sheet.Dimension.End.Column; col++)
                {
                    string header = sheet.Cells[1, col].Text.Trim().ToLower();
                    if (header == "machinecode" || header == "machine code" || header == "code") codeCol = col;
                    else if (header == "machinename" || header == "machine name" || header == "name") nameCol = col;
                    else if (header == "machinetype" || header == "machine type" || header == "type") typeCol = col;
                    else if (header == "datatype" || header == "data type") dataTypeCol = col;
                    else if (header == "location") locationCol = col;
                    else if (header == "isactive" || header == "active") activeCol = col;
                }

                if (codeCol == -1 || nameCol == -1 || dataTypeCol == -1)
                {
                    MessageBox.Show("ไม่สามารถ Import ได้เนื่องจากไม่พบคอลัมน์สำคัญ (Machine Code, Machine Name หรือ Data Type) ในไฟล์ Excel", "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                for (int row = 2; row <= sheet.Dimension.End.Row; row++)
                {
                    string machineCode = sheet.Cells[row, codeCol].Text.Trim();
                    string machineName = sheet.Cells[row, nameCol].Text.Trim();
                    string dataTypeStr = sheet.Cells[row, dataTypeCol].Text.Trim().ToLower();

                    if (string.IsNullOrWhiteSpace(machineCode) || string.IsNullOrWhiteSpace(machineName) || string.IsNullOrWhiteSpace(dataTypeStr))
                    {
                        skippedMissingInfo++;
                        continue;
                    }

                    bool isVariable = true;
                    if (dataTypeStr == "attribute" || dataTypeStr == "attribute data")
                    {
                        isVariable = false;
                    }
                    else if (dataTypeStr == "variable" || dataTypeStr == "variable data")
                    {
                        isVariable = true;
                    }
                    else
                    {
                        skippedMissingInfo++;
                        continue;
                    }

                    bool exists = await _auth.IsMachineCodeExistsAsync(machineCode);

                    if (exists)
                    {
                        duplicatedCodes.Add(machineCode);
                        continue;
                    }

                    string? machineType = (typeCol != -1 && !string.IsNullOrWhiteSpace(sheet.Cells[row, typeCol].Text))
                        ? sheet.Cells[row, typeCol].Text.Trim()
                        : null;

                    string? location = (locationCol != -1 && !string.IsNullOrWhiteSpace(sheet.Cells[row, locationCol].Text))
                        ? sheet.Cells[row, locationCol].Text.Trim()
                        : null;

                    bool isActive = true;
                    if (activeCol != -1)
                    {
                        string activeText = sheet.Cells[row, activeCol].Text.Trim().ToUpper();
                        if (activeText == "FALSE")
                        {
                            isActive = false;
                        }
                    }

                    var machine = new Machine
                    {
                        MachineId = Guid.NewGuid(),
                        MachineCode = machineCode,
                        MachineName = machineName,
                        MachineType = machineType,
                        Location = location,
                        IsVariable = isVariable,
                        IsActive = isActive
                    };

                    await _auth.CreateMachineAsync(machine);
                    inserted++;
                }

                var sb = new StringBuilder();
                sb.AppendLine("📥 Import เสร็จสิ้น\n");
                sb.AppendLine($"✅ เพิ่มใหม่: {inserted} รายการ");
                if (skippedMissingInfo > 0)
                {
                    sb.AppendLine($"⚠️ ข้ามเนื่องจากข้อมูลสำคัญว่าง (Machine Code/Name): {skippedMissingInfo} รายการ");
                }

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
            sheet.Cells[1, 4].Value = "DataType";
            sheet.Cells[1, 5].Value = "Location";
            sheet.Cells[1, 6].Value = "IsActive";

            int row = 2;
            foreach (var m in machines)
            {
                sheet.Cells[row, 1].Value = m.MachineCode;
                sheet.Cells[row, 2].Value = m.MachineName;
                sheet.Cells[row, 3].Value = m.MachineType;
                sheet.Cells[row, 4].Value = m.DataTypeDisplay;
                sheet.Cells[row, 5].Value = m.Location;
                sheet.Cells[row, 6].Value = m.IsActive ? "TRUE" : "FALSE";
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
