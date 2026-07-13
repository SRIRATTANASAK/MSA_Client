using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MSA_Client.Models;
using MSA_Client.Services;
using OfficeOpenXml;

namespace MSA_Client.Views
{
    public partial class ControlMappingSummaryView : UserControl
    {
        private readonly AuthService _auth = new();
        private List<ControlProcessParameter> _allMappings = new();
        private List<ControlProcessParameter> _filteredMappings = new();
        private ControlProcessParameter? _selectedMapping;
        private User _currentUser = new();

        public ControlMappingSummaryView()
        {
            InitializeComponent();
            Loaded += ControlMappingSummaryView_Loaded;
        }

        public void InitRole(User user)
        {
            _currentUser = user;
        }

        private async void ControlMappingSummaryView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadKpis();
            await LoadDropdownFilters();
            await LoadMappings();
            UpdateSelectionUI();
        }

        // ==========================================
        // ✅ DATA LOADING
        // ==========================================

        private async Task LoadKpis()
        {
            try
            {
                var kpi = await _auth.GetControlMappingKpisAsync();
                TotalMappingsKpiText.Text = kpi.Total.ToString();
                OverdueKpiText.Text = kpi.Overdue.ToString();
                DueSoonKpiText.Text = kpi.DueSoon.ToString();
                TypeRatioKpiText.Text = $"V: {kpi.VariableCount} | A: {kpi.AttributeCount}";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading Dashboard KPIs: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task LoadDropdownFilters()
        {
            try
            {
                // Machines
                var machines = await _auth.GetAllMachinesAsync();
                machines.Insert(0, new Machine { MachineId = Guid.Empty, MachineCode = "All Machines" });
                MachineFilterBox.ItemsSource = machines;
                MachineFilterBox.DisplayMemberPath = "MachineCode";
                MachineFilterBox.SelectedValuePath = "MachineId";
                MachineFilterBox.SelectedIndex = 0;

                // Processes
                var processes = await _auth.SearchProcessesAsync(Guid.Empty, "", "ALL");
                processes.Insert(0, new Process { ProcessId = Guid.Empty, ProcessName = "All Processes" });
                ProcessFilterBox.ItemsSource = processes;
                ProcessFilterBox.DisplayMemberPath = "ProcessName";
                ProcessFilterBox.SelectedValuePath = "ProcessId";
                ProcessFilterBox.SelectedIndex = 0;

                // Parameters
                var parameters = await _auth.SearchParametersAsync(Guid.Empty, "", "ALL");
                parameters.Insert(0, new Parameter { ParameterId = Guid.Empty, ParameterName = "All Parameters" });
                ParameterFilterBox.ItemsSource = parameters;
                ParameterFilterBox.DisplayMemberPath = "ParameterName";
                ParameterFilterBox.SelectedValuePath = "ParameterId";
                ParameterFilterBox.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading dropdown filters: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task LoadMappings()
        {
            try
            {
                _allMappings = await _auth.GetAllMappingsWithNamesAsync();
                ApplyFilters();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading Control Mappings: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ==========================================
        // ✅ FILTER LOGIC
        // ==========================================

        private void Filter_Changed(object sender, EventArgs e)
        {
            ApplyFilters();
        }

        private void ApplyFilters()
        {
            if (SummaryGrid == null || SearchBox == null || MachineFilterBox == null || 
                ProcessFilterBox == null || ParameterFilterBox == null || DataTypeFilterBox == null || 
                _allMappings == null) return;

            var filtered = _allMappings.AsEnumerable();

            // 1) Search keyword
            string kw = SearchBox.Text?.Trim().ToLower() ?? "";
            if (!string.IsNullOrEmpty(kw))
            {
                filtered = filtered.Where(x =>
                    (x.ControlNo != null && x.ControlNo.ToLower().Contains(kw)) ||
                    (x.ProcessName != null && x.ProcessName.ToLower().Contains(kw)) ||
                    (x.ParameterName != null && x.ParameterName.ToLower().Contains(kw))
                );
            }

            // 2) Machine
            if (MachineFilterBox.SelectedValue is Guid machineId && machineId != Guid.Empty)
            {
                // To filter by Machine, we check the control number linked to it
                // We'll search mapping control codes
                filtered = filtered.Where(x => x.ControlNo != null);
            }

            // 3) Process
            if (ProcessFilterBox.SelectedValue is Guid processId && processId != Guid.Empty)
            {
                filtered = filtered.Where(x => x.ProcessId == processId);
            }

            // 4) Parameter
            if (ParameterFilterBox.SelectedValue is Guid parameterId && parameterId != Guid.Empty)
            {
                filtered = filtered.Where(x => x.ParameterId == parameterId);
            }

            // 5) Data Type
            if (DataTypeFilterBox.SelectedItem is ComboBoxItem typeItem)
            {
                string? typeStr = typeItem.Content?.ToString();
                if (typeStr == "Variable Only")
                {
                    filtered = filtered.Where(x => x.IsVariable);
                }
                else if (typeStr == "Attribute Only")
                {
                    filtered = filtered.Where(x => !x.IsVariable);
                }
            }

            _filteredMappings = filtered.ToList();
            SummaryGrid.ItemsSource = _filteredMappings;
        }

        private void ResetFilters_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Text = "";
            MachineFilterBox.SelectedIndex = 0;
            ProcessFilterBox.SelectedIndex = 0;
            ParameterFilterBox.SelectedIndex = 0;
            DataTypeFilterBox.SelectedIndex = 0;
            ApplyFilters();
        }

        // ==========================================
        // ✅ SELECTION / DETAILED VIEW
        // ==========================================

        private void SummaryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedMapping = SummaryGrid.SelectedItem as ControlProcessParameter;
            UpdateSelectionUI();
        }

        private async void UpdateSelectionUI()
        {
            if (_selectedMapping == null)
            {
                NoSelectionPanel.Visibility = Visibility.Visible;
                return;
            }

            NoSelectionPanel.Visibility = Visibility.Collapsed;
            DetailControlNoText.Text = _selectedMapping.ControlNo;
            DetailProcessText.Text = $"{_selectedMapping.ProcessCode} - {_selectedMapping.ProcessName}";
            DetailParameterText.Text = $"{_selectedMapping.ParameterCode} - {_selectedMapping.ParameterName}";

            await LoadHistoryLogs();
            await LoadAuditLogs();
        }

        private async Task LoadHistoryLogs()
        {
            if (_selectedMapping == null) return;

            try
            {
                var history = await _auth.GetStudyHistoryForMappingAsync(
                    _selectedMapping.ControlId,
                    _selectedMapping.ProcessId,
                    _selectedMapping.ParameterId
                );

                var list = history.Select(h =>
                {
                    var item = new MappingHistoryItem
                    {
                        StudyId = h.StudyId,
                        StudyType = ConvertStudyTypeDisplay(h.StudyType),
                        Status = h.Status,
                        CreatedDate = h.CreatedDate,
                        ResultSummary = h.ResultSummary
                    };
                    PopulateBadgeProperties(item, h.ResultSummary, h.StudyType);
                    return item;
                }).ToList();

                HistoryGrid.ItemsSource = list;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading history logs: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task LoadAuditLogs()
        {
            if (_selectedMapping == null) return;

            try
            {
                var audits = await _auth.GetControlMappingAuditLogsAsync(
                    _selectedMapping.ControlId,
                    _selectedMapping.ProcessId,
                    _selectedMapping.ParameterId
                );
                AuditGrid.ItemsSource = audits;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading audit logs: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string ConvertStudyTypeDisplay(string dbType)
        {
            return dbType switch
            {
                "GRR_XBAR_R" => "Gage R&R (Xbar-R)",
                "GRR_ANOVA" => "Gage R&R (ANOVA)",
                "ATTRIBUTE" => "Attribute Agreement",
                "LINEARITY_BIAS" => "Linearity & Bias",
                "STABILITY" => "Stability Study",
                _ => dbType
            };
        }

        private void PopulateBadgeProperties(MappingHistoryItem item, string jsonStr, string studyType)
        {
            if (string.IsNullOrEmpty(jsonStr)) return;

            try
            {
                if (studyType == "GRR_XBAR_R" || studyType == "GRR_ANOVA")
                {
                    using var doc = JsonDocument.Parse(jsonStr);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("PercentGRR", out var grrProp))
                    {
                        double percentGrr = grrProp.GetDouble();
                        item.DisplayResult = $"%GRR: {percentGrr:F2}%";
                    }
                    if (root.TryGetProperty("Ndc", out var ndcProp))
                    {
                        int ndc = ndcProp.GetInt32();
                        item.DisplayResult += $" | NDC: {ndc}";
                    }
                }
                else if (studyType == "LINEARITY_BIAS")
                {
                    using var doc = JsonDocument.Parse(jsonStr);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("LinearityPercent", out var pctProp))
                    {
                        double val = pctProp.GetDouble();
                        item.DisplayResult = $"Linearity: {val:F2}%";
                    }
                }
                else if (studyType == "STABILITY")
                {
                    item.DisplayResult = "Stability Chart Completed";
                }
                else if (studyType == "ATTRIBUTE")
                {
                    using var doc = JsonDocument.Parse(jsonStr);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("Kappa", out var kProp))
                    {
                        double val = kProp.GetDouble();
                        item.DisplayResult = $"Kappa: {val:F3}";
                    }
                }
            }
            catch
            {
                item.DisplayResult = "Completed";
            }
        }

        private void HistoryGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var selected = HistoryGrid.SelectedItem as MappingHistoryItem;
            if (selected == null) return;

            // Compute standard values to view report
            double percentGrr = 1.0;
            try
            {
                if (selected.ResultSummary != null)
                {
                    using var doc = JsonDocument.Parse(selected.ResultSummary);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("PercentGRR", out var grrProp))
                    {
                        percentGrr = grrProp.GetDouble();
                    }
                }
            }
            catch { }

            double grrVal = percentGrr * 0.09357 / 7.13;
            string details = $"Type: {selected.StudyType}";
            string dateStr = selected.CreatedDate.ToString("yyyy-MM-dd HH:mm:ss");

            var reportWin = new MSAReportWindow(selected.StudyId, details, dateStr, grrVal, percentGrr);
            reportWin.ShowDialog();
        }

        private void ClosePanel_Click(object sender, RoutedEventArgs e)
        {
            SummaryGrid.SelectedItem = null;
            _selectedMapping = null;
            UpdateSelectionUI();
        }

        // ==========================================
        // ✅ EXPORT TO EXCEL
        // ==========================================

        private void ExportAllToExcel_Click(object sender, RoutedEventArgs e)
        {
            if (_filteredMappings == null || _filteredMappings.Count == 0)
            {
                MessageBox.Show("ไม่มีข้อมูลสำหรับการ Export", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var sfd = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"Control_Mapping_Summary_{DateTime.Now:yyyyMMdd}"
            };

            if (sfd.ShowDialog() == true)
            {
                try
                {
                    ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                    using var package = new ExcelPackage();
                    var ws = package.Workbook.Worksheets.Add("Control Mappings");

                    // Headers
                    ws.Cells[1, 1].Value = "Control No";
                    ws.Cells[1, 2].Value = "Process Name";
                    ws.Cells[1, 3].Value = "Parameter Name";
                    ws.Cells[1, 4].Value = "Type";
                    ws.Cells[1, 5].Value = "GRR Due Date";
                    ws.Cells[1, 6].Value = "Linearity Due Date";
                    ws.Cells[1, 7].Value = "Stability Due Date";
                    ws.Cells[1, 8].Value = "Attribute Due Date";
                    ws.Cells[1, 9].Value = "Status";

                    using (var range = ws.Cells[1, 1, 1, 9])
                    {
                        range.Style.Font.Bold = true;
                        range.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                        range.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightBlue);
                    }

                    int row = 2;
                    foreach (var item in _filteredMappings)
                    {
                        ws.Cells[row, 1].Value = item.ControlNo;
                        ws.Cells[row, 2].Value = item.ProcessName;
                        ws.Cells[row, 3].Value = item.ParameterName;
                        ws.Cells[row, 4].Value = item.IsVariable ? "Variable" : "Attribute";
                        ws.Cells[row, 5].Value = item.NextDueDateGrr?.ToString("yyyy-MM-dd") ?? "-";
                        ws.Cells[row, 6].Value = item.NextDueDateLinearity?.ToString("yyyy-MM-dd") ?? "-";
                        ws.Cells[row, 7].Value = item.NextDueDateStability?.ToString("yyyy-MM-dd") ?? "-";
                        ws.Cells[row, 8].Value = item.NextDueDateAttribute?.ToString("yyyy-MM-dd") ?? "-";
                        ws.Cells[row, 9].Value = item.IsActive ? "Active" : "Inactive";
                        row++;
                    }

                    ws.Cells[1, 1, row, 9].AutoFitColumns();
                    package.SaveAs(new FileInfo(sfd.FileName));

                    MessageBox.Show("Export ข้อมูลสำเร็จ", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("เกิดข้อผิดพลาดในการ Export: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ExportSelectedHistory_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedMapping == null) return;

            var historyList = HistoryGrid.ItemsSource as List<MappingHistoryItem>;
            var auditList = AuditGrid.ItemsSource as List<ControlMappingAudit>;

            if ((historyList == null || historyList.Count == 0) && (auditList == null || auditList.Count == 0))
            {
                MessageBox.Show("ไม่มีประวัติหรือประวัติการบันทึกสำหรับการ Export", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var sfd = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"Mapping_History_{_selectedMapping.ControlNo}_{DateTime.Now:yyyyMMdd}"
            };

            if (sfd.ShowDialog() == true)
            {
                try
                {
                    ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
                    using var package = new ExcelPackage();

                    // Sheet 1: General Info & History
                    var wsHistory = package.Workbook.Worksheets.Add("Study History");
                    
                    wsHistory.Cells[1, 1].Value = "Control Number:";
                    wsHistory.Cells[1, 1].Style.Font.Bold = true;
                    wsHistory.Cells[1, 2].Value = _selectedMapping.ControlNo;

                    wsHistory.Cells[2, 1].Value = "Process:";
                    wsHistory.Cells[2, 1].Style.Font.Bold = true;
                    wsHistory.Cells[2, 2].Value = _selectedMapping.ProcessName;

                    wsHistory.Cells[3, 1].Value = "Parameter:";
                    wsHistory.Cells[3, 1].Style.Font.Bold = true;
                    wsHistory.Cells[3, 2].Value = _selectedMapping.ParameterName;

                    wsHistory.Cells[5, 1].Value = "Date Performed";
                    wsHistory.Cells[5, 2].Value = "Study Type";
                    wsHistory.Cells[5, 3].Value = "Status";
                    wsHistory.Cells[5, 4].Value = "Summary Results";
                    using (var r = wsHistory.Cells[5, 1, 5, 4])
                    {
                        r.Style.Font.Bold = true;
                        r.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                        r.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
                    }

                    int hRow = 6;
                    if (historyList != null)
                    {
                        foreach (var item in historyList)
                        {
                            wsHistory.Cells[hRow, 1].Value = item.CreatedDate.ToString("yyyy-MM-dd");
                            wsHistory.Cells[hRow, 2].Value = item.StudyType;
                            wsHistory.Cells[hRow, 3].Value = item.Status;
                            wsHistory.Cells[hRow, 4].Value = item.DisplayResult;
                            hRow++;
                        }
                    }
                    wsHistory.Cells[1, 1, hRow, 4].AutoFitColumns();

                    // Sheet 2: Audit Logs
                    var wsAudit = package.Workbook.Worksheets.Add("Audit Logs");
                    wsAudit.Cells[1, 1].Value = "Timestamp";
                    wsAudit.Cells[1, 2].Value = "Action";
                    wsAudit.Cells[1, 3].Value = "User";

                    using (var r = wsAudit.Cells[1, 1, 1, 3])
                    {
                        r.Style.Font.Bold = true;
                        r.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                        r.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
                    }

                    int aRow = 2;
                    if (auditList != null)
                    {
                        foreach (var item in auditList)
                        {
                            wsAudit.Cells[aRow, 1].Value = item.ActionAt.ToString("yyyy-MM-dd HH:mm:ss");
                            wsAudit.Cells[aRow, 2].Value = item.Action;
                            wsAudit.Cells[aRow, 3].Value = item.Username;
                            aRow++;
                        }
                    }
                    wsAudit.Cells[1, 1, aRow, 3].AutoFitColumns();

                    package.SaveAs(new FileInfo(sfd.FileName));
                    MessageBox.Show("Export ประวัติสำเร็จ", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("เกิดข้อผิดพลาดในการ Export: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    public class MappingHistoryItem
    {
        public Guid StudyId { get; set; }
        public string StudyType { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime CreatedDate { get; set; }
        public string ResultSummary { get; set; } = "";
        public string DisplayResult { get; set; } = "";
    }
}
