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
    public partial class ParameterManagementView : UserControl
    {
        private readonly AuthService _auth = new AuthService();
        private User? _currentUser;
        private List<Parameter> _parameters = new();

        public ParameterManagementView()
        {
            InitializeComponent();

            ActiveFilterBox.SelectedIndex = 0;
        }

        // =========================
        // ✅ ROLE CONTROL
        // =========================
        public void InitRole(User user)
        {
            _currentUser = user;   // ✅ ✅ ✅ สำคัญที่สุด (ต้องมี)

            if (user.Role != "ADMIN")
            {
                MainGrid.Visibility = Visibility.Collapsed;
                PlaceholderGrid.Visibility = Visibility.Visible;
            }
            else
            {
                MainGrid.Visibility = Visibility.Visible;
                PlaceholderGrid.Visibility = Visibility.Collapsed;
                LoadParameters();
            }

            AddParameterButton.IsEnabled = user.Role == "ADMIN";
        }

        // =========================
        // ✅ LOAD DATA
        // =========================
        private async void LoadParameters()
        {
            try
            {
                string keyword = SearchBox?.Text ?? string.Empty;
                string active = (ActiveFilterBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "ALL";

                _parameters = await _auth.SearchParametersAsync(Guid.Empty, keyword, active);
                ParameterGrid.ItemsSource = _parameters;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Load Error: " + ex.Message);
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            LoadParameters();
        }

        private void ActiveFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
                LoadParameters();
        }

        // =========================
        // ✅ ADD
        // =========================
        private void AddParameter_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser == null || _currentUser.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            var win = new ParameterEditWindow();

            if (win.ShowDialog() == true)
                LoadParameters();
        }

        // =========================
        // ✅ EDIT
        // =========================
        private void EditParameter_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser == null || _currentUser.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            if ((sender as FrameworkElement)?.DataContext is Parameter p)
            {
                var win = new ParameterEditWindow(p);

                if (win.ShowDialog() == true)
                    LoadParameters();
            }
        }



        // =========================
        // ✅ IMPORT
        // =========================
        private async void ImportParameter_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser == null || _currentUser.Role != "ADMIN")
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
                    MessageBox.Show("ไฟล์ว่าง");
                    return;
                }

                int codeCol = -1;
                int nameCol = -1;
                int unitCol = -1;
                int remarkCol = -1;
                int activeCol = -1;

                for (int col = 1; col <= sheet.Dimension.End.Column; col++)
                {
                    string header = sheet.Cells[1, col].Text.Trim().ToLower();
                    if (header == "parametercode" || header == "parameter code" || header == "code") codeCol = col;
                    else if (header == "parametername" || header == "parameter name" || header == "name") nameCol = col;
                    else if (header == "unit" || header == "measurementunit" || header == "measurement unit") unitCol = col;
                    else if (header == "remark" || header == "remarks" || header == "description") remarkCol = col;
                    else if (header == "isactive" || header == "active") activeCol = col;
                }

                if (codeCol == -1 || nameCol == -1)
                {
                    MessageBox.Show("ไม่สามารถ Import ได้เนื่องจากไม่พบคอลัมน์สำคัญ (Parameter Code หรือ Parameter Name) ในไฟล์ Excel", "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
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

                    bool exists = await _auth.IsParameterCodeExistsAsync(Guid.Empty, code);
                    if (exists)
                    {
                        skippedDuplicates++;
                        duplicatedCodes.Add(code);
                        continue;
                    }

                    string? unit = (unitCol != -1 && !string.IsNullOrWhiteSpace(sheet.Cells[row, unitCol].Text))
                        ? sheet.Cells[row, unitCol].Text.Trim()
                        : null;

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

                    var parameter = new Parameter
                    {
                        ParameterId = Guid.NewGuid(),
                        ParameterCode = code,
                        ParameterName = name,
                        MeasurementUnit = unit,
                        Remark = remark,
                        ProcessId = Guid.Empty,
                        IsActive = isActive
                    };

                    await _auth.CreateParameterAsync(parameter);
                    inserted++;
                }

                var sb = new StringBuilder();
                sb.AppendLine("📥 Import เสร็จสิ้น\n");
                sb.AppendLine($"✅ เพิ่มใหม่: {inserted} รายการ");
                if (skippedMissingInfo > 0)
                {
                    sb.AppendLine($"⚠️ ข้ามเนื่องจากข้อมูลสำคัญว่าง (Parameter Code/Name): {skippedMissingInfo} รายการ");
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

                LoadParameters();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Import Error: " + ex.Message);
            }
        }

        // =========================
        // ✅ EXPORT
        // =========================
        private async void ExportParameter_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                FileName = "Parameters.xlsx"
            };

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                var list =
                    await _auth.SearchParametersAsync(Guid.Empty, "", "ALL");

                using var package = new ExcelPackage();
                var sheet = package.Workbook.Worksheets.Add("Parameters");

                sheet.Cells[1, 1].Value = "ParameterCode";
                sheet.Cells[1, 2].Value = "ParameterName";
                sheet.Cells[1, 3].Value = "MeasurementUnit";
                sheet.Cells[1, 4].Value = "Remark";

                int row = 2;
                foreach (var p in list)
                {
                    sheet.Cells[row, 1].Value = p.ParameterCode;
                    sheet.Cells[row, 2].Value = p.ParameterName;
                    sheet.Cells[row, 3].Value = p.MeasurementUnit;
                    sheet.Cells[row, 4].Value = p.Remark;
                    row++;
                }

                package.SaveAs(new FileInfo(dialog.FileName));
                MessageBox.Show("Export สำเร็จ");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Export Error: " + ex.Message);
            }
        }

        private async void DeleteParameter_Click(object sender, RoutedEventArgs e)
        {
            if (_currentUser?.Role != "ADMIN")
            {
                MessageBox.Show("Permission denied");
                return;
            }

            if (((FrameworkElement)sender).DataContext is not Parameter p)
                return;

            if (MessageBox.Show("การลบอาจจะส่งผลต่อข้อมูลใน MSA หรือ MSA database ได้\nคุณแน่ใจหรือไม่ที่จะลบข้อมูลนี้?", "คำเตือน (Warning)",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                await _auth.DeleteParameterAsync(p.ParameterId);
                LoadParameters();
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

            var selectedRows = _parameters.Where(x => x.IsSelected).ToList();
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
                    await _auth.DeleteParameterAsync(row.ParameterId);
                }
                LoadParameters();
                MessageBox.Show("ลบข้อมูลที่เลือกทั้งหมดเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
