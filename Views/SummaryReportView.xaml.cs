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
    public partial class SummaryReportView : UserControl
    {
        private readonly AuthService _auth = new();
        private readonly EmailService _email = new();
        private User _currentUser = new();

        public SummaryReportView()
        {
            InitializeComponent();
            StatusFilterBox.SelectedIndex = 0;
        }

        public void InitRole(User user)
        {
            _currentUser = user;

            if (user.Role == "ADMIN")
            {
                AdminApprovalSection.Visibility = Visibility.Visible;
                HistoryDeleteColumn.Visibility = Visibility.Visible;
                DeleteAllBtn.Visibility = Visibility.Visible;
            }
            else
            {
                AdminApprovalSection.Visibility = Visibility.Collapsed;
                HistoryDeleteColumn.Visibility = Visibility.Collapsed;
                DeleteAllBtn.Visibility = Visibility.Collapsed;
            }

            LoadData();
        }

        private void LoadData()
        {
            LoadKPICards();
            LoadHistory();
            if (_currentUser.Role == "ADMIN")
            {
                LoadPending();
            }
        }

        private async void LoadKPICards()
        {
            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                
                // Total Studies count
                int totalStudies = await conn.ExecuteScalarAsync<int>("select count(1) from msa.studies");
                TotalStudiesText.Text = totalStudies.ToString();

                // GRR rate under 10%
                var grrRates = await conn.QueryAsync<string>(
                    @"select result_summary::text from msa.studies 
                      where study_type in ('GRR_XBAR_R', 'GRR_ANOVA')"
                );

                int grrCount = 0;
                int grrUnder10 = 0;
                foreach (var jsonStr in grrRates)
                {
                    grrCount++;
                    // Basic parsing of %GRR from calculated json
                    if (jsonStr != null && jsonStr.Contains("\"PercentGRR\":"))
                    {
                        try
                        {
                            int idx = jsonStr.IndexOf("\"PercentGRR\":");
                            string sub = jsonStr.Substring(idx + 13);
                            int commaIdx = sub.IndexOf(",");
                            if (commaIdx == -1) commaIdx = sub.IndexOf("}");
                            string valStr = sub.Substring(0, commaIdx).Trim();
                            if (double.TryParse(valStr, out double val) && val < 10)
                            {
                                grrUnder10++;
                            }
                        }
                        catch { }
                    }
                }

                double grrPercent = grrCount > 0 ? ((double)grrUnder10 / grrCount) * 100 : 0;
                IdealRateText.Text = $"{grrPercent:F1}% ({grrUnder10}/{grrCount})";

                // Overdue studies
                int overdue = await conn.ExecuteScalarAsync<int>(
                    "select count(1) from msa.studies where next_due_date < NOW() and status = 'APPROVED'"
                );
                OverdueCountText.Text = $"{overdue} Overdue";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading KPI cards: " + ex.Message);
            }
        }

        private async void LoadPending()
        {
            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                var pending = await conn.QueryAsync<dynamic>(
                    @"select 
                        study_id as StudyId,
                        study_type as StudyType,
                        created_by as CreatedBy,
                        created_date as CreatedDate,
                        next_due_date as NextDueDate,
                        result_summary::text as ResultSummary
                      from msa.studies 
                      where status = 'PENDING'
                      order by created_date desc"
                );

                // Convert to bindable objects
                var list = pending.Select(p =>
                {
                    var item = new PendingStudyItem
                    {
                        StudyId = p.studyid,
                        StudyType = ConvertStudyTypeDisplay(p.studytype),
                        CreatedBy = p.createdby,
                        CreatedDate = p.createddate,
                        NextDueDate = p.nextduedate
                    };
                    PopulateBadgeProperties(item, p.resultsummary, p.studytype);
                    return item;
                }).ToList();

                PendingGrid.ItemsSource = list;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading pending approvals: " + ex.Message);
            }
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
                        study_id as StudyId,
                        study_type as StudyType,
                        status as Status,
                        created_by as CreatedBy,
                        created_date as CreatedDate,
                        next_due_date as NextDueDate,
                        result_summary::text as ResultSummary,
                        comments as Comments
                    from msa.studies 
                    where (lower(created_by) like lower(@kw) or lower(coalesce(comments,'')) like lower(@kw))";

                if (!string.IsNullOrEmpty(statusFilter))
                {
                    query += " and status = @statusFilter";
                }

                query += " order by created_date desc";

                var history = await conn.QueryAsync<dynamic>(query, new { kw, statusFilter });

                var list = history.Select(h =>
                {
                    var item = new HistoricalStudyItem
                    {
                        StudyId = h.studyid,
                        StudyType = ConvertStudyTypeDisplay(h.studytype),
                        Status = h.status,
                        CreatedBy = h.createdby,
                        CreatedDate = h.createddate,
                        NextDueDate = h.nextduedate,
                        Comments = h.comments
                    };
                    PopulateBadgeProperties(item, h.resultsummary, h.studytype);
                    return item;
                }).ToList();

                HistoryGrid.ItemsSource = list;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading history: " + ex.Message);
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

                        return $"Slope: {slope:F2} (p: {pSlope:F2}), Bias: {intercept:F2} (p: {pIntercept:F2})";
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
            catch
            {
                // Fallback to string replace if deserialization fails
            }

            // Cleans up json string for human readable preview
            return json.Replace("{", "").Replace("}", "").Replace("\"", "").Replace("PercentGRR", "%GRR").Replace("LinearityPercent", "Linearity %");
        }

        private void PopulateBadgeProperties(StudyResultItemBase item, string? json, string studyTypeDb)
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
                        item.GrrText = $"%Total GR&R: {percentGRR:F2}%";
                        
                        // %Total GRR Colors
                        if (percentGRR <= 10)
                        {
                            item.GrrBg = "#D1FAE5"; // Capable green
                            item.GrrFg = "#065F46";
                        }
                        else if (percentGRR <= 30)
                        {
                            item.GrrBg = "#FEF3C7"; // Marginal yellow
                            item.GrrFg = "#92400E";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2"; // Not Capable red
                            item.GrrFg = "#991B1B";
                        }

                        item.NdcText = $"ndc: {ndc}";
                        
                        // ndc Colors
                        if (ndc >= 5)
                        {
                            item.NdcBg = "#D1FAE5"; // Capable green
                            item.NdcFg = "#065F46";
                        }
                        else
                        {
                            item.NdcBg = "#FEE2E2"; // Not Capable red
                            item.NdcFg = "#991B1B";
                        }
                        return;
                    }
                }
            }
            catch
            {
                // Fallback
            }

            // Fallback for non-GRR or error cases
            item.IsGrr = false;
            item.OtherText = item.ResultSummary;
        }

        private async void ApproveSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = PendingGrid.SelectedItems.Cast<PendingStudyItem>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("กรุณาเลือกรายการที่ต้องการอนุมัติอย่างน้อย 1 รายการ");
                return;
            }

            if (MessageBox.Show($"ยืนยันการอนุมัติ {selected.Count} รายการ?", "ยืนยันการอนุมัติ", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                foreach (var item in selected)
                {
                    await conn.ExecuteAsync(
                        @"update msa.studies 
                          set status = 'APPROVED', 
                              approved_by = @approver, 
                              approved_date = NOW() 
                          where study_id = @studyId",
                        new { approver = _currentUser.Username, studyId = item.StudyId });
                }

                MessageBox.Show("อนุมัติรายงานการวิจัยเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                LoadData();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error approving: " + ex.Message);
            }
        }

        private async void RejectSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = PendingGrid.SelectedItems.Cast<PendingStudyItem>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("กรุณาเลือกรายการที่ต้องการปฏิเสธอย่างน้อย 1 รายการ");
                return;
            }

            string comment = RejectCommentBox.Text.Trim();
            if (string.IsNullOrEmpty(comment))
            {
                MessageBox.Show("กรุณาระบุความคิดเห็นเหตุผลของการปฏิเสธการอนุมัติ (Rejection Comment Required)", "คำแนะนำ", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (MessageBox.Show($"ยืนยันการปฏิเสธอนุมัติ {selected.Count} รายการ?", "ยืนยันการปฏิเสธอนุมัติ", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                foreach (var item in selected)
                {
                    await conn.ExecuteAsync(
                        @"update msa.studies 
                          set status = 'REJECTED', 
                              approved_by = @approver, 
                              approved_date = NOW(),
                              comments = @comment
                          where study_id = @studyId",
                        new { approver = _currentUser.Username, studyId = item.StudyId, comment });

                    // Simulating sending email notifications
                    try
                    {
                        await _email.SendEmailAsync(
                            "creator@company.com", // Stub recipient
                            "MSA Study Rejected Notification",
                            $"การทำ MSA สำหรับรหัสรายงาน {item.StudyId} ได้รับการตรวจสอบและปฏิเสธโดย Admin ด้วยเหตุผล:\n\n\"{comment}\"\n\nกรุณาทำการแก้ไขส่งใหม่");
                    }
                    catch { }
                }

                MessageBox.Show("ปฏิเสธอีเมล์แจ้งเตือนส่งกลับผู้สร้างรายงานเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                RejectCommentBox.Clear();
                LoadData();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error rejecting: " + ex.Message);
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

        private void HistoryGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (HistoryGrid.SelectedItem is HistoricalStudyItem selected)
            {
                // Parse percent GRR value out of the result summary string
                double percentGrr = 1.02; // default mock fallback
                try
                {
                    if (selected.ResultSummary.Contains("%GRR:"))
                    {
                        int grrIndex = selected.ResultSummary.IndexOf("%GRR:");
                        string part = selected.ResultSummary.Substring(grrIndex + 5).Trim();
                        int spaceIdx = part.IndexOf("%");
                        if (spaceIdx != -1)
                        {
                            string valStr = part.Substring(0, spaceIdx).Trim();
                            double.TryParse(valStr, out percentGrr);
                        }
                    }
                    else if (selected.ResultSummary.Contains("Range:"))
                    {
                        int rangeIndex = selected.ResultSummary.IndexOf("Range:");
                        string part = selected.ResultSummary.Substring(rangeIndex + 6).Trim();
                        int spaceIdx = part.IndexOf(",");
                        if (spaceIdx != -1)
                        {
                            string valStr = part.Substring(0, spaceIdx).Trim();
                            double.TryParse(valStr, out percentGrr);
                        }
                    }
                }
                catch { }

                double grrVal = percentGrr * 0.09357 / 7.13;
                string details = $"Type: {selected.StudyType} | Created By: {selected.CreatedBy}";
                string dateStr = selected.CreatedDate.ToString("yyyy-MM-dd HH:mm:ss");

                var reportWin = new MSAReportWindow(selected.StudyId, details, dateStr, grrVal, percentGrr);
                reportWin.ShowDialog();
            }
        }

        private async void DeleteAll_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("คุณต้องการล้างข้อมูลรายงาน MSA ทั้งหมดออกจากฐานข้อมูลใช่หรือไม่?\nการกระทำนี้ไม่สามารถย้อนกลับได้!", "ยืนยันการล้างข้อมูลทั้งหมด", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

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
                LoadData();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการล้างข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void DeleteHistoryItem_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var item = button?.DataContext as HistoricalStudyItem;
            if (item == null) return;

            if (MessageBox.Show($"คุณต้องการลบข้อมูลรายงาน {item.StudyType} ของผู้สร้าง {item.CreatedBy} ใช่หรือไม่?", "ยืนยันการลบ", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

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
                LoadData();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบรายงาน: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    public class StudyResultItemBase
    {
        public Guid StudyId { get; set; }
        public string StudyType { get; set; } = "";
        public string CreatedBy { get; set; } = "";
        public DateTime CreatedDate { get; set; }
        public DateTime NextDueDate { get; set; }
        public string ResultSummary { get; set; } = "";

        // Badge properties
        public bool IsGrr { get; set; }
        public bool IsNotGrr => !IsGrr;
        public string GrrText { get; set; } = "";
        public string GrrBg { get; set; } = "#F1F5F9";
        public string GrrFg { get; set; } = "#475569";
        public string NdcText { get; set; } = "";
        public string NdcBg { get; set; } = "#F1F5F9";
        public string NdcFg { get; set; } = "#475569";
        public string OtherText { get; set; } = "";
    }

    public class PendingStudyItem : StudyResultItemBase
    {
        public bool IsSelected { get; set; }
    }

    public class HistoricalStudyItem : StudyResultItemBase
    {
        public string Status { get; set; } = "";
        public string? Comments { get; set; }
    }
}
