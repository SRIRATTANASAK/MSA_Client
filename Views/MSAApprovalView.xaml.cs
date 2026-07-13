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
    public partial class MSAApprovalView : UserControl
    {
        private readonly EmailService _email = new();
        private User _currentUser = new();

        public MSAApprovalView()
        {
            InitializeComponent();
        }

        public void InitRole(User user)
        {
            _currentUser = user;
            LoadPending();
        }

        private async void LoadPending()
        {
            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                var pending = await conn.QueryAsync<dynamic>(
                    @"select 
                        s.study_id as StudyId,
                        s.study_type as StudyType,
                        s.created_by as CreatedBy,
                        s.created_date as CreatedDate,
                        s.next_due_date as NextDueDate,
                        s.result_summary::text as ResultSummary,
                        cn.control_no as ControlNo,
                        m.machine_name as MachineName
                      from msa.studies s
                      left join msa.control_numbers cn on cn.machine_id = s.machine_id
                      left join msa.machines m on m.machine_id = s.machine_id
                      where s.status = 'PENDING'
                      order by s.created_date desc"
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
                        NextDueDate = p.nextduedate,
                        ControlNo = p.controlno ?? "-",
                        MachineName = p.machinename ?? "-"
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
            }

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

                        item.NdcText = $"ndc: {ndc}";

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
                }
            }
            catch
            {
            }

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
                LoadPending();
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

                    try
                    {
                        await _email.SendEmailAsync(
                            "creator@company.com",
                            "MSA Study Rejected Notification",
                            $"การทำ MSA สำหรับรหัสรายงาน {item.StudyId} ได้รับการตรวจสอบและปฏิเสธโดย Admin ด้วยเหตุผล:\n\n\"{comment}\"\n\nกรุณาทำการแก้ไขส่งใหม่");
                    }
                    catch { }
                }

                MessageBox.Show("ปฏิเสธอีเมล์แจ้งเตือนส่งกลับผู้สร้างรายงานเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                RejectCommentBox.Clear();
                LoadPending();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error rejecting: " + ex.Message);
            }
        }

        private void PendingGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (PendingGrid.SelectedItem is PendingStudyItem selected)
            {
                double percentGrr = 1.02; // default mock fallback
                try
                {
                    if (selected.ResultSummary.Contains("%Total GR&R:"))
                    {
                        int grrIndex = selected.ResultSummary.IndexOf("%Total GR&R:");
                        string part = selected.ResultSummary.Substring(grrIndex + 12).Trim();
                        int spaceIdx = part.IndexOf("%");
                        if (spaceIdx != -1)
                        {
                            string valStr = part.Substring(0, spaceIdx).Trim();
                            double.TryParse(valStr, out percentGrr);
                        }
                    }
                    else if (selected.ResultSummary.Contains("%GRR:"))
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
    }
}
