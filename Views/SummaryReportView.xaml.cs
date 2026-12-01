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
        }

        public void InitRole(User user)
        {
            _currentUser = user;
            LoadData();
        }

        private void LoadData()
        {
            LoadKPICards();
            LoadHistory();
        }

        private async void LoadKPICards()
        {
            try
            {
                DateTime? startDate = StartDatePicker.SelectedDate;
                DateTime? endDate = EndDatePicker.SelectedDate;

                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                
                string dateFilter = "";
                var queryParams = new DynamicParameters();
                
                if (startDate.HasValue)
                {
                    dateFilter += " and created_date >= @startDate";
                    queryParams.Add("startDate", startDate.Value);
                }
                if (endDate.HasValue)
                {
                    dateFilter += " and created_date < @endDateLimit";
                    queryParams.Add("endDateLimit", endDate.Value.AddDays(1));
                }

                // Total Studies count
                int totalStudies = await conn.ExecuteScalarAsync<int>(
                    $"select count(1) from msa.studies where status = 'APPROVED'{dateFilter}", queryParams);
                TotalStudiesText.Text = totalStudies.ToString();

                // GRR rate under 10%
                var grrRates = await conn.QueryAsync<string>(
                    $@"select result_summary::text from msa.studies 
                      where study_type in ('GRR_XBAR_R', 'GRR_ANOVA')
                        and status = 'APPROVED'{dateFilter}", queryParams);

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
                    $"select count(1) from msa.studies where next_due_date < NOW() and status = 'APPROVED'{dateFilter}", queryParams);
                OverdueCountText.Text = $"{overdue} Overdue";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading KPI cards: " + ex.Message);
            }
        }



        private async void LoadHistory()
        {
            try
            {
                string kw = $"%{SearchBox.Text.Trim()}%";
                DateTime? startDate = StartDatePicker.SelectedDate;
                DateTime? endDate = EndDatePicker.SelectedDate;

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
                        p.process_name as ProcessName,
                        pa.parameter_name as ParameterName
                    from msa.studies s
                    left join msa.control_numbers cn on cn.machine_id = s.machine_id
                    left join msa.machines m on m.machine_id = s.machine_id
                    left join msa.processes p on p.process_id = s.process_id
                    left join msa.parameters pa on pa.parameter_id = s.parameter_id
                    where s.status = 'APPROVED'
                      and (lower(s.created_by) like lower(@kw) 
                           or lower(coalesce(s.comments,'')) like lower(@kw)
                           or lower(coalesce(cn.control_no,'')) like lower(@kw)
                           or lower(coalesce(m.machine_name,'')) like lower(@kw)
                           or lower(coalesce(p.process_name,'')) like lower(@kw)
                           or lower(coalesce(pa.parameter_name,'')) like lower(@kw))";

                var queryParams = new DynamicParameters();
                queryParams.Add("kw", kw);

                if (startDate.HasValue)
                {
                    query += " and s.created_date >= @startDate";
                    queryParams.Add("startDate", startDate.Value);
                }
                if (endDate.HasValue)
                {
                    query += " and s.created_date < @endDateLimit";
                    queryParams.Add("endDateLimit", endDate.Value.AddDays(1));
                }

                query += " order by s.created_date desc";

                var history = await conn.QueryAsync<dynamic>(query, queryParams);
                var historyList = history.ToList();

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
                // Fallback to string replace if deserialization fails
            }

            // Cleans up json string for human readable preview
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
                        item.GrrText = $"%GRR: {percentGRR:F1}%";
                        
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
                // Fallback
            }

            // Fallback for non-GRR or error cases
            item.IsGrr = false;
            item.OtherText = item.ResultSummary;
        }



        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            LoadHistory();
        }

        private void DatePicker_SelectedDateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded)
                LoadData();
        }

        private void ClearDateBtn_Click(object sender, RoutedEventArgs e)
        {
            StartDatePicker.SelectedDate = null;
            EndDatePicker.SelectedDate = null;
            LoadData();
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

        private void CriteriaLink_Click(object sender, RoutedEventArgs e)
        {
            var criteriaWin = new CriteriaWindow
            {
                Owner = Window.GetWindow(this)
            };
            criteriaWin.ShowDialog();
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
        public string ControlNo { get; set; } = "";
        public string MachineName { get; set; } = "";
        public string Location { get; set; } = "";
        public string ProcessName { get; set; } = "";
        public string ParameterName { get; set; } = "";
        public bool IsOverdue => NextDueDate < DateTime.Now;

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

        // Computed helper properties for dynamic badges
        public bool HasBadge1 => !string.IsNullOrEmpty(GrrText);
        public bool HasBadge2 => !string.IsNullOrEmpty(NdcText);
        public bool HasBadges => HasBadge1 || HasBadge2;
        public bool HasNoBadges => !HasBadges;
    }

    public class PendingStudyItem : StudyResultItemBase
    {
        public bool IsSelected { get; set; }
    }

    public class HistoricalStudyItem : StudyResultItemBase
    {
        public bool IsSelected { get; set; }
        public string Status { get; set; } = "";
        public string? Comments { get; set; }
    }
}
