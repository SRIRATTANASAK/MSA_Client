using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Text.Json;
using MSA_Client.Models;
using MSA_Client.Services;
using MSA_Client.Config;
using Npgsql;
using Dapper;

namespace MSA_Client.Views
{
    public partial class DataManagementView : UserControl
    {
        private User _currentUser = new();

        public DataManagementView()
        {
            InitializeComponent();
        }

        public void InitRole(User user)
        {
            _currentUser = user;
            StatusFilterBox.SelectedIndex = 0;
            LoadHistory();
        }

        private async void LoadHistory()
        {
            try
            {
                string kw = $"%{SearchBox.Text.Trim()}%";
                string statusFilter = (StatusFilterBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "ALL (Status)";
                if (statusFilter.Contains("ALL")) statusFilter = "";

                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                string query = @"
                    select 
                        s.study_id as StudyId,
                        s.study_type as StudyType,
                        s.status as Status,
                        s.created_by as CreatedBy,
                        s.created_date as CreatedDate,
                        s.next_due_date as NextDueDate,
                        s.result_summary::text as ResultSummary,
                        s.comments as Comments,
                        cn.control_no as ControlNo,
                        m.machine_name as MachineName,
                        m.location as Location,
                        p.process_name as ProcessName,
                        pa.parameter_name as ParameterName
                    from msa.studies s
                    left join msa.control_numbers cn on cn.machine_id = s.machine_id
                    left join msa.machines m on m.machine_id = s.machine_id
                    left join msa.processes p on p.process_id = s.process_id
                    left join msa.parameters pa on pa.parameter_id = s.parameter_id
                    where (lower(s.created_by) like lower(@kw) 
                           or lower(coalesce(s.comments,'')) like lower(@kw)
                           or lower(coalesce(cn.control_no,'')) like lower(@kw)
                           or lower(coalesce(m.machine_name,'')) like lower(@kw)
                           or lower(coalesce(p.process_name,'')) like lower(@kw)
                           or lower(coalesce(pa.parameter_name,'')) like lower(@kw))";

                if (!string.IsNullOrEmpty(statusFilter))
                {
                    query += " and s.status = @statusFilter";
                }

                query += " order by s.created_date desc";

                var history = await conn.QueryAsync<dynamic>(query, new { kw, statusFilter });

                int limit = 15; // default
                if (LimitHistoryBox != null && LimitHistoryBox.SelectedItem is ComboBoxItem cbiHistory)
                {
                    string? content = cbiHistory.Content?.ToString();
                    if (content != null)
                    {
                        if (content.Equals("All", StringComparison.OrdinalIgnoreCase))
                            limit = -1;
                        else if (int.TryParse(content, out int val))
                            limit = val;
                    }
                }

                var historyList = history.ToList();
                int totalCount = historyList.Count;

                if (limit > 0)
                {
                    historyList = historyList.Take(limit).ToList();
                }

                var list = historyList.Select(h =>
                {
                    var item = new HistoricalStudyItem
                    {
                        StudyId = h.studyid,
                        StudyType = ConvertStudyTypeDisplay(h.studytype),
                        Status = h.status,
                        CreatedBy = h.createdby,
                        CreatedDate = h.createddate,
                        NextDueDate = h.nextduedate,
                        Comments = h.comments,
                        ControlNo = h.controlno ?? "-",
                        MachineName = h.machinename ?? "-",
                        Location = h.location ?? "-",
                        ProcessName = h.processname ?? "-",
                        ParameterName = h.parametername ?? "-"
                    };
                    return item;
                }).ToList();

                // Calculate stability OOC status if there are any stability studies
                var studyIds = list.Select(i => i.StudyId).ToList();
                var stabilityMap = new Dictionary<Guid, (bool XbarOoc, bool ROoc)>();
                if (studyIds.Count > 0)
                {
                    var stabilityData = await conn.QueryAsync<dynamic>(
                        @"select 
                            study_id as StudyId, 
                            subgroup_no as SubgroupNo, 
                            measured_value as MeasuredValue, 
                            ucl_x as UclX, 
                            lcl_x as LclX, 
                            ucl_r as UclR, 
                            lcl_r as LclR 
                          from msa.study_stability_data 
                          where study_id = Any(@studyIds)",
                        new { studyIds = studyIds.ToArray() }
                    );

                    var stabilityDataList = stabilityData.ToList();
                    stabilityMap = stabilityDataList
                        .GroupBy(d => (Guid)d.studyid)
                        .ToDictionary(
                            g => g.Key,
                            g => {
                                bool xbarOoc = false;
                                bool rOoc = false;

                                var subgroups = g.GroupBy(d => (int)d.subgroupno);
                                foreach (var sg in subgroups)
                                {
                                    var first = sg.First();
                                    double? uclX = first.uclx != null ? Convert.ToDouble(first.uclx) : (double?)null;
                                    double? lclX = first.lclx != null ? Convert.ToDouble(first.lclx) : (double?)null;
                                    double? uclR = first.uclr != null ? Convert.ToDouble(first.uclr) : (double?)null;
                                    double? lclR = first.lclr != null ? Convert.ToDouble(first.lclr) : (double?)null;

                                    List<double> vals = sg.Select(d => Convert.ToDouble(d.measuredvalue)).Cast<double>().ToList();
                                    if (vals.Count > 0)
                                    {
                                        double avg = vals.Average();
                                        double r = vals.Max() - vals.Min();

                                        if (uclX.HasValue && lclX.HasValue)
                                        {
                                            if (avg > uclX.Value || avg < lclX.Value)
                                                xbarOoc = true;
                                        }
                                        if (uclR.HasValue && lclR.HasValue)
                                        {
                                            if (r > uclR.Value || r < lclR.Value)
                                                rOoc = true;
                                        }
                                    }
                                }
                                return (XbarOoc: xbarOoc, ROoc: rOoc);
                            }
                        );
                }

                // Populate badges using the calculated stability map
                for (int i = 0; i < list.Count; i++)
                {
                    var h = historyList[i];
                    PopulateBadgeProperties(list[i], h.resultsummary, h.studytype, stabilityMap);
                }

                HistoryGrid.ItemsSource = list;
                if (TotalItemsText != null)
                {
                    TotalItemsText.Text = $"จำนวนข้อมูลทั้งหมด {totalCount} รายการ";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading data management history: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string ConvertStudyTypeDisplay(string typeDb)
        {
            return typeDb switch
            {
                "GRR_XBAR_R" => "Gage R&R (Xbar-R)",
                "GRR_ANOVA" => "Gage R&R (ANOVA)",
                "ATTRIBUTE" => "Attribute Agreement",
                "LINEARITY_BIAS" => "Linearity & Bias Study",
                "STABILITY" => "Stability Study",
                _ => typeDb
            };
        }

        private string SimplifySummaryJson(string? json, string studyTypeDb)
        {
            if (string.IsNullOrEmpty(json)) return "N/A";

            try
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var dict = JsonSerializer.Deserialize<Dictionary<string, object>>(json, options);
                if (dict != null)
                {
                    double GetDouble(string key)
                    {
                        if (dict.TryGetValue(key, out var val) && val != null)
                        {
                            if (val is JsonElement elem)
                            {
                                if (elem.ValueKind == JsonValueKind.Number)
                                    return elem.GetDouble();
                                if (elem.ValueKind == JsonValueKind.String && double.TryParse(elem.GetString(), out double d))
                                    return d;
                            }
                            else if (double.TryParse(val.ToString(), out double d))
                            {
                                return d;
                            }
                        }
                        return 0;
                    }

                    if (studyTypeDb == "GRR_XBAR_R" || studyTypeDb == "GRR_ANOVA")
                    {
                        double varGRR = GetDouble("VarGRR");
                        double varTotal = GetDouble("VarTotal");
                        double varPart = GetDouble("VarPart");

                        double grrSD = Math.Sqrt(varGRR);
                        double totalSD = Math.Sqrt(varTotal);
                        double partToPartSD = Math.Sqrt(varPart);

                        double percentGRR = totalSD > 0 ? (grrSD / totalSD) * 100 : 0;
                        int ndc = grrSD > 0 ? Math.Max(1, (int)(1.41 * (partToPartSD / grrSD))) : 1;

                        return $"%Total GR&R: {percentGRR:F2}%, ndc: {ndc}";
                    }
                    else if (studyTypeDb == "LINEARITY_BIAS")
                    {
                        double slope = GetDouble("Slope");
                        double pSlope = GetDouble("pSlope");
                        double intercept = GetDouble("Intercept");
                        double pIntercept = GetDouble("pIntercept");

                        string linStatus = pSlope > 0.05 ? "Accept" : "Reject";
                        string biasStatus = pIntercept > 0.05 ? "Accept" : "Reject";

                        return $"Linearity: {linStatus} (p: {pSlope:F2}), Bias: {biasStatus} (p: {pIntercept:F2})";
                    }
                    else if (studyTypeDb == "STABILITY")
                    {
                        double xbb = GetDouble("Calculated_Xbarbar");
                        double rb = GetDouble("Calculated_Rbar");

                        return $"Xbar-bar: {xbb:F2}, R-bar: {rb:F2}";
                    }
                    else if (studyTypeDb == "ATTRIBUTE")
                    {
                        double betweenPct = GetDouble("BetweenAppraisersPct");
                        double refPct = GetDouble("BetweenAppraisersRefPct");

                        return $"Between: {betweenPct:F2}%, vs Ref: {refPct:F2}%";
                    }
                }
            }
            catch { }

            return json.Replace("{", "").Replace("}", "").Replace("\"", "").Replace("PercentGRR", "%GRR").Replace("LinearityPercent", "Linearity %");
        }

        private void PopulateBadgeProperties(StudyResultItemBase item, string? json, string studyTypeDb, Dictionary<Guid, (bool XbarOoc, bool ROoc)>? stabilityMap = null)
        {
            item.ResultSummary = SimplifySummaryJson(json, studyTypeDb);

            if (string.IsNullOrEmpty(json))
            {
                item.IsGrr = false;
                item.OtherText = "N/A";
                return;
            }

            try
            {
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var dict = JsonSerializer.Deserialize<Dictionary<string, object>>(json, options);
                if (dict != null)
                {
                    double GetDouble(string key)
                    {
                        if (dict.TryGetValue(key, out var val) && val != null)
                        {
                            if (val is JsonElement elem)
                            {
                                if (elem.ValueKind == JsonValueKind.Number)
                                    return elem.GetDouble();
                                if (elem.ValueKind == JsonValueKind.String && double.TryParse(elem.GetString(), out double d))
                                    return d;
                            }
                            else if (double.TryParse(val.ToString(), out double d))
                            {
                                return d;
                            }
                        }
                        return 0;
                    }

                    if (studyTypeDb == "GRR_XBAR_R" || studyTypeDb == "GRR_ANOVA")
                    {
                        double varGRR = GetDouble("VarGRR");
                        double varTotal = GetDouble("VarTotal");
                        double varPart = GetDouble("VarPart");

                        double grrSD = Math.Sqrt(varGRR);
                        double totalSD = Math.Sqrt(varTotal);
                        double partToPartSD = Math.Sqrt(varPart);

                        double percentGRR = totalSD > 0 ? (grrSD / totalSD) * 100 : 0;
                        int ndc = grrSD > 0 ? Math.Max(1, (int)(1.41 * (partToPartSD / grrSD))) : 1;

                        item.IsGrr = true;
                        item.GrrText = "%GR&R";

                        if (percentGRR <= 10)
                        {
                            item.GrrBg = "#D1FAE5";
                            item.GrrFg = "#065F46";
                        }
                        else if (percentGRR <= 30)
                        {
                            item.GrrBg = "#FEF3C7";
                            item.GrrFg = "#92400E";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2";
                            item.GrrFg = "#991B1B";
                        }

                        item.NdcText = "ndc";

                        if (ndc >= 5)
                        {
                            item.NdcBg = "#D1FAE5";
                            item.NdcFg = "#065F46";
                        }
                        else
                        {
                            item.NdcBg = "#FEE2E2";
                            item.NdcFg = "#991B1B";
                        }
                        return;
                    }
                    else if (studyTypeDb == "ATTRIBUTE")
                    {
                        double refPct = GetDouble("BetweenAppraisersRefPct");
                        item.GrrText = "%Effe";

                        if (refPct == 100.0)
                        {
                            item.GrrBg = "#D1FAE5";
                            item.GrrFg = "#065F46";
                        }
                        else if (refPct >= 80.0)
                        {
                            item.GrrBg = "#FEF3C7";
                            item.GrrFg = "#92400E";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2";
                            item.GrrFg = "#991B1B";
                        }

                        item.NdcText = "";
                        return;
                    }
                    else if (studyTypeDb == "LINEARITY_BIAS")
                    {
                        double pSlope = GetDouble("pSlope");
                        double pIntercept = GetDouble("pIntercept");

                        bool isLinearityAccept = pSlope > 0.05;
                        bool isBiasAccept = pIntercept > 0.05;

                        item.GrrText = "Bias";
                        if (isBiasAccept)
                        {
                            item.GrrBg = "#D1FAE5";
                            item.GrrFg = "#065F46";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2";
                            item.GrrFg = "#991B1B";
                        }

                        item.NdcText = "Line";
                        if (isLinearityAccept)
                        {
                            item.NdcBg = "#D1FAE5";
                            item.NdcFg = "#065F46";
                        }
                        else
                        {
                            item.NdcBg = "#FEE2E2";
                            item.NdcFg = "#991B1B";
                        }
                        return;
                    }
                    else if (studyTypeDb == "STABILITY")
                    {
                        bool xbarOoc = false;
                        bool rOoc = false;
                        if (stabilityMap != null && stabilityMap.TryGetValue(item.StudyId, out var ooc))
                        {
                            xbarOoc = ooc.XbarOoc;
                            rOoc = ooc.ROoc;
                        }

                        item.GrrText = "Xbar-Bar";
                        if (!xbarOoc)
                        {
                            item.GrrBg = "#D1FAE5";
                            item.GrrFg = "#065F46";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2";
                            item.GrrFg = "#991B1B";
                        }

                        item.NdcText = "R-bar";
                        if (!rOoc)
                        {
                            item.NdcBg = "#D1FAE5";
                            item.NdcFg = "#065F46";
                        }
                        else
                        {
                            item.NdcBg = "#FEE2E2";
                            item.NdcFg = "#991B1B";
                        }
                        return;
                    }
                }
            }
            catch { }

            item.IsGrr = false;
            item.OtherText = item.ResultSummary;
        }

        private void SelectAllCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox chk && HistoryGrid.ItemsSource is IEnumerable<HistoricalStudyItem> items)
            {
                bool isChecked = chk.IsChecked ?? false;
                foreach (var item in items)
                {
                    item.IsSelected = isChecked;
                }
                HistoryGrid.Items.Refresh();
            }
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            LoadHistory();
        }

        private void StatusFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
                LoadHistory();
        }

        private void LimitHistoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
                LoadHistory();
        }

        private void HistoryGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (HistoryGrid.SelectedItem is HistoricalStudyItem selected)
            {
                var viewWindow = new MSAEvaluationWindow(selected.StudyId)
                {
                    Owner = Window.GetWindow(this)
                };
                viewWindow.ShowDialog();
            }
        }

        private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            if (HistoryGrid.ItemsSource is not IEnumerable<HistoricalStudyItem> items) return;

            var selected = items.Where(x => x.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("กรุณาเลือกรายการที่ต้องการลบโดยการติ๊ก CheckBox อย่างน้อย 1 รายการ", "ข้อแนะนำ", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"⚠️ คำเตือน: คุณต้องการลบข้อมูลรายงานจำนวน {selected.Count} รายการที่เลือกใช่หรือไม่?\n\nการกระทำนี้จะลบข้อมูลออกจากฐานข้อมูลและไม่สามารถย้อนกลับได้!", 
                "คำเตือนการลบข้อมูล (Delete Confirmation)", 
                MessageBoxButton.YesNo, 
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                await conn.OpenAsync();
                using var tx = await conn.BeginTransactionAsync();
                try
                {
                    var studyIds = selected.Select(s => s.StudyId).ToArray();
                    await conn.ExecuteAsync("DELETE FROM msa.study_measurements WHERE study_id = Any(@studyIds)", new { studyIds }, tx);
                    await conn.ExecuteAsync("DELETE FROM msa.study_stability_data WHERE study_id = Any(@studyIds)", new { studyIds }, tx);
                    await conn.ExecuteAsync("DELETE FROM msa.studies WHERE study_id = Any(@studyIds)", new { studyIds }, tx);
                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }

                MessageBox.Show($"ลบข้อมูลรายงานจำนวน {selected.Count} รายการเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                LoadHistory();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void DeleteHistoryItem_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var item = button?.DataContext as HistoricalStudyItem;
            if (item == null) return;

            var confirm = MessageBox.Show(
                $"⚠️ คำเตือน: คุณต้องการลบข้อมูลรายงาน {item.StudyType} (Control No: {item.ControlNo}) ของผู้สร้าง {item.CreatedBy} ใช่หรือไม่?\n\nการกระทำนี้ไม่สามารถย้อนกลับได้!", 
                "คำเตือนการลบข้อมูล (Delete Confirmation)", 
                MessageBoxButton.YesNo, 
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                await conn.OpenAsync();
                using var tx = await conn.BeginTransactionAsync();
                try
                {
                    await conn.ExecuteAsync("DELETE FROM msa.study_measurements WHERE study_id = @studyId", new { studyId = item.StudyId }, tx);
                    await conn.ExecuteAsync("DELETE FROM msa.study_stability_data WHERE study_id = @studyId", new { studyId = item.StudyId }, tx);
                    await conn.ExecuteAsync("DELETE FROM msa.studies WHERE study_id = @studyId", new { studyId = item.StudyId }, tx);
                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }

                MessageBox.Show("ลบรายงานเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                LoadHistory();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบรายงาน: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void DeleteAll_Click(object sender, RoutedEventArgs e)
        {
            var confirm = MessageBox.Show(
                "⚠️ คำเตือนวิกฤต: คุณต้องการล้างข้อมูลรายงาน MSA ทั้งหมดออกจากฐานข้อมูลใช่หรือไม่?\n\nการกระทำนี้จะลบข้อมูลทั้งหมดและไม่สามารถย้อนกลับได้!", 
                "ยืนยันการล้างข้อมูลทั้งหมด (Delete All Confirmation)", 
                MessageBoxButton.YesNo, 
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes) return;

            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                await conn.OpenAsync();
                using var tx = await conn.BeginTransactionAsync();
                try
                {
                    await conn.ExecuteAsync("DELETE FROM msa.study_measurements", transaction: tx);
                    await conn.ExecuteAsync("DELETE FROM msa.study_stability_data", transaction: tx);
                    await conn.ExecuteAsync("DELETE FROM msa.studies", transaction: tx);
                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }

                MessageBox.Show("ล้างข้อมูลรายงานทั้งหมดเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                LoadHistory();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการล้างข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
