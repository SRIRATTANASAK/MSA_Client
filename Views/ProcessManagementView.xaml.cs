using System;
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
    public partial class ProcessManagementView : UserControl
    {
        private readonly AuthService _auth = new();
        private User? _currentUser;
        private List<Process> _processes = new();

        public ProcessManagementView()
        {
            InitializeComponent();

            ActiveFilterBox.SelectedIndex = 0;
            LoadProcesses();
        }

        // ✅ Role Control
        public void InitRole(User user)
        {
            _currentUser = user;   // ✅ ✅ ✅ FIX สำคัญที่สุด

            if (user.Role != "ADMIN")
            {
                MainGrid.Visibility = Visibility.Collapsed;
                PlaceholderGrid.Visibility = Visibility.Visible;
            }
            else
            {
                MainGrid.Visibility = Visibility.Visible;
                PlaceholderGrid.Visibility = Visibility.Collapsed;
                LoadProcesses();   // ✅ แนะนำให้โหลดตรงนี้
            }

            AddProcessButton.IsEnabled = user.Role == "ADMIN";
        }


        // =========================
        // ✅ Load Processes 
        // =========================

        private async void LoadProcesses()
        {
            string keyword = SearchBox?.Text ?? "";
            var active = (ActiveFilterBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "ALL";

            _processes = await _auth.SearchProcessesAsync(Guid.Empty, keyword, active);
            ProcessGrid.ItemsSource = _processes;
        }

        // =========================
        // ✅ Events
        // =========================

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            LoadProcesses();
        }

        private void ActiveFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
                LoadProcesses();
        }

        // =========================
        // ✅ Add
        // =========================

        private void AddProcess_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser?.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            var win = new ProcessEditWindow();

            if (win.ShowDialog() == true)
                LoadProcesses();
        }

        // =========================
        // ✅ Edit
        // =========================

        private void EditProcess_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser?.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            if (((FrameworkElement)sender).DataContext is Process p)
            {
                var win = new ProcessEditWindow(p);

                if (win.ShowDialog() == true)
                    LoadProcesses();
            }
        }




        // ✅ Import
        private async void ImportProcess_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser?.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            var dialog = new OpenFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx"
            };

            if (dialog.ShowDialog() != true)
                return;

            int inserted = 0;
            int skippedMissingInfo = 0;
            int skippedDuplicates = 0;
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
                int remarkCol = -1;
                int activeCol = -1;

                for (int col = 1; col <= sheet.Dimension.End.Column; col++)
                {
                    string header = sheet.Cells[1, col].Text.Trim().ToLower();
                    if (header == "processcode" || header == "process code" || header == "code") codeCol = col;
                    else if (header == "processname" || header == "process name" || header == "name") nameCol = col;
                    else if (header == "remark" || header == "remarks" || header == "description") remarkCol = col;
                    else if (header == "isactive" || header == "active") activeCol = col;
                }

                if (codeCol == -1 || nameCol == -1)
                {
                    MessageBox.Show("ไม่สามารถ Import ได้เนื่องจากไม่พบคอลัมน์สำคัญ (Process Code หรือ Process Name) ในไฟล์ Excel", "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                for (int row = 2; row <= sheet.Dimension.End.Row; row++)
                {
                    string code = sheet.Cells[row, codeCol].Text.Trim();
                    string name = sheet.Cells[row, nameCol].Text.Trim();

                    if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                    {
                        skippedMissingInfo++;
                        continue;
                    }

                    bool exists = await _auth.IsProcessCodeExistsAsync(Guid.Empty, code);
                    if (exists)
                    {
                        skippedDuplicates++;
                        duplicatedCodes.Add(code);
                        continue;
                    }

                    string? remark = (remarkCol != -1 && !string.IsNullOrWhiteSpace(sheet.Cells[row, remarkCol].Text))
                        ? sheet.Cells[row, remarkCol].Text.Trim()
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

                    var p = new Process
                    {
                        ProcessId = Guid.NewGuid(),
                        ProcessCode = code,
                        ProcessName = name,
                        Remark = remark,
                        IsActive = isActive,
                        MachineId = Guid.Empty
                    };

                    await _auth.CreateProcessAsync(p);
                    inserted++;
                }

                var sb = new StringBuilder();
                sb.AppendLine("📥 Import เสร็จสิ้น\n");
                sb.AppendLine($"✅ เพิ่มใหม่: {inserted} รายการ");
                if (skippedMissingInfo > 0)
                {
                    sb.AppendLine($"⚠️ ข้ามเนื่องจากข้อมูลสำคัญว่าง (Process Code/Name): {skippedMissingInfo} รายการ");
                }
                if (skippedDuplicates > 0)
                {
                    sb.AppendLine($"🔁 ข้ามรหัสที่ซ้ำ: {skippedDuplicates} รายการ");
                }

                MessageBox.Show(
                    sb.ToString(),
                    "Import Result",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );

                LoadProcesses();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Import Error: " + ex.Message);
            }
        }

        // ✅ Export
        private async void ExportProcess_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                FileName = "Processes.xlsx"
            };

            if (dialog.ShowDialog() != true)
                return;

            var list =
                await _auth.SearchProcessesAsync(Guid.Empty, "", "ALL");

            using var package = new ExcelPackage();
            var sheet = package.Workbook.Worksheets.Add("Data");

            sheet.Cells[1, 1].Value = "Code";
            sheet.Cells[1, 2].Value = "Name";

            int r = 2;
            foreach (var p in list)
            {
                sheet.Cells[r, 1].Value = p.ProcessCode;
                sheet.Cells[r, 2].Value = p.ProcessName;
                r++;
            }

            package.SaveAs(new FileInfo(dialog.FileName));
            MessageBox.Show("Export Success");
        }

        private async void DeleteProcess_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser?.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            if (((FrameworkElement)sender).DataContext is not Process p)
                return;

            if (MessageBox.Show("การลบอาจจะส่งผลต่อข้อมูลใน MSA หรือ MSA database ได้\nคุณแน่ใจหรือไม่ที่จะลบข้อมูลนี้?", "คำเตือน (Warning)",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                await _auth.DeleteProcessAsync(p.ProcessId);
                LoadProcesses();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser?.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            var selectedRows = _processes.Where(x => x.IsSelected).ToList();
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
                    await _auth.DeleteProcessAsync(row.ProcessId);
                }
                LoadProcesses();
                MessageBox.Show("ลบข้อมูลที่เลือกทั้งหมดเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}