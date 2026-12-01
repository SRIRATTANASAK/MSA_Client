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

        private int _currentPage = 1;
        private int _totalPages = 1;
        private int _totalItems = 0;
        private List<dynamic> _allPendingStudies = new();
        private Dictionary<Guid, (bool XbarOoc, bool ROoc)> _stabilityMap = new();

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
                        m.machine_name as MachineName,
                        m.location as Location,
                        p.process_name as ProcessName,
                        pa.parameter_name as ParameterName
                      from msa.studies s
                      left join msa.control_numbers cn on cn.machine_id = s.machine_id
                      left join msa.machines m on m.machine_id = s.machine_id
                      left join msa.processes p on p.process_id = s.process_id
                      left join msa.parameters pa on pa.parameter_id = s.parameter_id
                      where s.status = 'PENDING'
                      order by s.created_date desc"
                );

                _allPendingStudies = pending.ToList();
                _totalItems = _allPendingStudies.Count;

                // Calculate stability OOC status if there are any stability studies
                var studyIds = _allPendingStudies.Select(p => (Guid)p.studyid).ToList();
                _stabilityMap = new Dictionary<Guid, (bool XbarOoc, bool ROoc)>();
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
                    _stabilityMap = stabilityDataList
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

                _currentPage = 1;
                UpdatePendingPage();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading pending approvals: " + ex.Message);
            }
        }

        private void UpdatePendingPage()
        {
            try
            {
                int limit = 15; // default
                if (LimitPendingBox != null && LimitPendingBox.SelectedItem is ComboBoxItem cbiPending)
                {
                    string? content = cbiPending.Content?.ToString();
                    if (content != null)
                    {
                        if (content.Equals("All", StringComparison.OrdinalIgnoreCase))
                            limit = -1;
                        else if (int.TryParse(content, out int val))
                            limit = val;
                    }
                }

                if (limit <= 0)
                {
                    _totalPages = 1;
                    _currentPage = 1;
                }
                else
                {
                    _totalPages = (int)Math.Ceiling((double)_totalItems / limit);
                    if (_totalPages < 1) _totalPages = 1;
                    if (_currentPage > _totalPages) _currentPage = _totalPages;
                    if (_currentPage < 1) _currentPage = 1;
                }

                var pagedList = _allPendingStudies;
                if (limit > 0)
                {
                    int skip = (_currentPage - 1) * limit;
                    pagedList = _allPendingStudies.Skip(skip).Take(limit).ToList();
                }

                var list = pagedList.Select(p =>
                {
                    var item = new PendingStudyItem
                    {
                        StudyId = p.studyid,
                        StudyType = ConvertStudyTypeDisplay(p.studytype),
                        CreatedBy = p.createdby,
                        CreatedDate = p.createddate,
                        NextDueDate = p.nextduedate,
                        ControlNo = p.controlno ?? "-",
                        MachineName = p.machinename ?? "-",
                        Location = p.location ?? "-",
                        ProcessName = p.processname ?? "-",
                        ParameterName = p.parametername ?? "-"
                    };
                    return item;
                }).ToList();

                // Populate badges using the calculated stability map
                for (int i = 0; i < list.Count; i++)
                {
                    var p = pagedList[i];
                    PopulateBadgeProperties(list[i], p.resultsummary, p.studytype, _stabilityMap);
                }

                PendingGrid.ItemsSource = list;

                // Update navigation labels and state
                if (CurrentPageText != null)
                {
                    CurrentPageText.Text = $"{_currentPage}/{_totalPages}";
                }
                if (TotalItemsText != null)
                {
                    TotalItemsText.Text = $"จำนวนข้อมูลทั้งหมด {_totalItems} รายการ";
                }
                if (PrevPageBtn != null)
                {
                    PrevPageBtn.IsEnabled = _currentPage > 1;
                }
                if (NextPageBtn != null)
                {
                    NextPageBtn.IsEnabled = _currentPage < _totalPages;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error updating page: " + ex.Message);
            }
        }

        private void PrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_currentPage > 1)
            {
                _currentPage--;
                UpdatePendingPage();
            }
        }

        private void NextPage_Click(object sender, RoutedEventArgs e)
        {
            if (_currentPage < _totalPages)
            {
                _currentPage++;
                UpdatePendingPage();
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
            catch
            {
            }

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
                            item.GrrBg = "#D1FAE5"; // Green
                            item.GrrFg = "#065F46";
                        }
                        else if (refPct >= 80.0)
                        {
                            item.GrrBg = "#FEF3C7"; // Yellow
                            item.GrrFg = "#92400E";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2"; // Red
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

                        // Bias Badge
                        item.GrrText = "Bias";
                        if (isBiasAccept)
                        {
                            item.GrrBg = "#D1FAE5"; // Green
                            item.GrrFg = "#065F46";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2"; // Red
                            item.GrrFg = "#991B1B";
                        }

                        // Linearity Badge
                        item.NdcText = "Line";
                        if (isLinearityAccept)
                        {
                            item.NdcBg = "#D1FAE5"; // Green
                            item.NdcFg = "#065F46";
                        }
                        else
                        {
                            item.NdcBg = "#FEE2E2"; // Red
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

                        // Badge 1: Xbar-Bar
                        item.GrrText = "Xbar-Bar";
                        if (!xbarOoc)
                        {
                            item.GrrBg = "#D1FAE5"; // Green
                            item.GrrFg = "#065F46";
                        }
                        else
                        {
                            item.GrrBg = "#FEE2E2"; // Red
                            item.GrrFg = "#991B1B";
                        }

                        // Badge 2: R-bar
                        item.NdcText = "R-bar";
                        if (!rOoc)
                        {
                            item.NdcBg = "#D1FAE5"; // Green
                            item.NdcFg = "#065F46";
                        }
                        else
                        {
                            item.NdcBg = "#FEE2E2"; // Red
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
                MessageBox.Show("กรุณาเลือกรายการที่ต้องการปฏิเสธอย่างน้อย 1 รายการ", "คำแนะนำ", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Show custom pop-up dialog
            var dialog = new RejectCommentWindow(selected)
            {
                Owner = Window.GetWindow(this)
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                    foreach (var item in selected)
                    {
                        string comment = dialog.RejectionComments[item.StudyId];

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
                    LoadPending();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Error rejecting: " + ex.Message);
                }
            }
        }

        private void PendingGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (PendingGrid.SelectedItem is PendingStudyItem selected)
            {
                var viewWindow = new MSAEvaluationWindow(selected.StudyId)
                {
                    Owner = Window.GetWindow(this)
                };
                viewWindow.ShowDialog();
            }
        }

        private void CriteriaLink_Click(object sender, RoutedEventArgs e)
        {
            var criteriaWin = new CriteriaWindow
            {
                Owner = Window.GetWindow(this)
            };
            criteriaWin.ShowDialog();
        }

        private void LimitPendingBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _currentPage = 1;
            if (IsLoaded)
                UpdatePendingPage();
        }
    }
}
