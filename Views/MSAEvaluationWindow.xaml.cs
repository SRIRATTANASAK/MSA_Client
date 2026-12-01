using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Text.Json;
using MSA_Client.Models;
using MSA_Client.Services;
using System.Windows.Media;
using System.Windows.Shapes;
using MSA_Client.Config;
using System.Windows.Input;
using Npgsql;
using Dapper;

namespace MSA_Client.Views
{
    public partial class MSAEvaluationWindow : Window
    {
        private readonly AuthService _auth = new();
        private User _user = null!;
        private Machine _machine = null!;
        private Process _process = null!;
        private Parameter _parameter = null!;
        private string _studyType = null!;
        private int _nextDueMonths;
        private ControlProcessParameter? _currentMapping;
        private DateTime _newNextDueDate;
        
        private DataTable? _dataTable;
        private readonly List<string> _operatorNames = new();
        private string[] _categories = { "Gage R&R", "Repeat", "Reprod", "Part-to-Part" };
        private double[] _contributions = { 7.13, 3.10, 4.03, 92.87 };
        private double[] _studyVars = { 26.70, 17.61, 20.06, 96.37 };
        private bool _hasTolerance = false;
        private bool _hasHistoricalData = false;
        private double? _loadedHistXbarbar = null;
        private double? _loadedHistRbar = null;
        private int _historicalMaxSubgroupNo = 0;

        // Drag-to-scroll and edge-scroll state
        private System.Windows.Point _dragStartPoint;
        private bool _isDragArmed;
        private bool _isDragging;
        private double _dragScrollH;
        private double _dragScrollV;
        private System.Windows.Threading.DispatcherTimer? _edgeScrollTimer;
        private double _scrollDirX;
        private double _scrollDirY;

        private Guid? _loadedStudyId;

        public MSAEvaluationWindow(Guid studyId)
        {
            InitializeComponent();
            _loadedStudyId = studyId;

            InitializeEdgeScrollTimer();
            Loaded += MSAEvaluationWindow_LoadedForView;
        }

        public MSAEvaluationWindow(User user, Machine machine, Process process, Parameter parameter, string studyType, int nextDueMonths)
        {
            InitializeComponent();
            _user = user;
            _machine = machine;
            _process = process;
            _parameter = parameter;
            _studyType = studyType;
            _nextDueMonths = nextDueMonths;

            InitializeUI();
            InitializeEdgeScrollTimer();
        }

        private async void MSAEvaluationWindow_LoadedForView(object sender, RoutedEventArgs e)
        {
            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                await conn.OpenAsync();

                // 1. Load study info
                var study = await conn.QueryFirstOrDefaultAsync<dynamic>(
                    @"select 
                        study_id, study_type, created_by, created_date, next_due_months, next_due_date,
                        operators_count, parts_count, trials_count, result_summary::text, comments,
                        machine_id, process_id, parameter_id
                      from msa.studies
                      where study_id = @studyId",
                    new { studyId = _loadedStudyId }
                );

                if (study == null)
                {
                    MessageBox.Show("ไม่พบข้อมูลรายงานที่ต้องการเปิด", "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
                    Close();
                    return;
                }

                string studyTypeDb = study.study_type;
                _studyType = studyTypeDb switch
                {
                    "GRR_XBAR_R" => "Gage R&R (Xbar-R)",
                    "GRR_ANOVA" => "Gage R&R (ANOVA)",
                    "ATTRIBUTE" => "Attribute Agreement",
                    "LINEARITY_BIAS" => "Linearity & Bias Study",
                    "STABILITY" => "Stability Study",
                    _ => "Gage R&R (Xbar-R)"
                };

                _nextDueMonths = study.next_due_months ?? 12;
                _newNextDueDate = study.next_due_date ?? DateTime.Now;

                // Load Machine, Process, Parameter
                var m = await conn.QueryFirstOrDefaultAsync<Machine>(
                    "select machine_id as MachineId, machine_code as MachineCode, machine_name as MachineName from msa.machines where machine_id = @id", new { id = study.machine_id });
                var proc = await conn.QueryFirstOrDefaultAsync<Process>(
                    "select process_id as ProcessId, process_name as ProcessName from msa.processes where process_id = @id", new { id = study.process_id });
                var paramObj = await conn.QueryFirstOrDefaultAsync<Parameter>(
                    "select parameter_id as ParameterId, parameter_name as ParameterName from msa.parameters where parameter_id = @id", new { id = study.parameter_id });

                _machine = m ?? new Machine();
                _process = proc ?? new Process();
                _parameter = paramObj ?? new Parameter();
                _user = new User { Username = study.created_by ?? "unknown" };

                // Setup header texts
                StudyTitleText.Text = $"{_studyType} Report & Graphical Summary";
                StudyDetailsText.Text = $"Machine: {_machine.MachineCode} | Process: {_process.ProcessName} | Parameter: {_parameter.ParameterName}";
                TimestampText.Text = $"Performdate: {DateToEnglishFormatConverter.Format(study.created_date)}";
                NextDueText.Text = $"Next Due: {_nextDueMonths} Months ({DateToEnglishFormatConverter.Format(_newNextDueDate)})";

                DateTime? studyDueDate = null;
                if (study.next_due_date != null)
                {
                    studyDueDate = ((DateTime)study.next_due_date).AddMonths(-_nextDueMonths);
                }

                DueDateText.Text = $"Due Date: {DateToEnglishFormatConverter.Format(studyDueDate)}";
                NextDueDateText.Text = $"Next Due Date: {DateToEnglishFormatConverter.Format(study.next_due_date)}";

                if (study.comments != null)
                {
                    TxtComment.Text = study.comments.ToString();
                }

                // Hide edit panel / buttons / inputs since we are in read-only / view mode
                BtnCalculateResults.Visibility = Visibility.Collapsed;
                BtnSubmitForApproval.Visibility = Visibility.Collapsed;
                ImportExcelBtn.Visibility = Visibility.Collapsed;
                ExportTemplateBtn.Visibility = Visibility.Collapsed;
                
                // Disable controls
                OperatorCountBox.IsEnabled = false;
                PartCountBox.IsEnabled = false;
                TrialCountBox.IsEnabled = false;
                SpecsCard.IsEnabled = false;
                CommentCard.IsEnabled = false;
                AppraisersCard.IsEnabled = false;
                ProcessMedianPanel.Visibility = Visibility.Collapsed;
                CalcMedianBtn.Visibility = Visibility.Collapsed;

                // Load data grid according to study type
                if (_studyType == "Linearity & Bias Study")
                {
                    OperatorPanel.Visibility = Visibility.Collapsed;
                    StudySetupCard.Visibility = Visibility.Visible;
                    CommentCard.Visibility = Visibility.Visible;

                    int parts = study.parts_count ?? 11;
                    int trials = study.trials_count ?? 12;
                    PartCountBox.Text = parts.ToString();
                    TrialCountBox.Text = trials.ToString();

                    // Reconstruct DataTable
                    _dataTable = new DataTable();
                    _dataTable.Columns.Add("Trials", typeof(string));
                    for (int p = 1; p <= parts; p++)
                    {
                        _dataTable.Columns.Add($"{p}", typeof(object));
                    }

                    // Query measurements
                    var measurements = (await conn.QueryAsync<dynamic>(
                        @"select part_no, trial_no, reference_value, measured_value
                          from msa.study_measurements
                          where study_id = @studyId
                          order by part_no, trial_no",
                        new { studyId = _loadedStudyId }
                    )).ToList();

                    // Trials rows
                    for (int t = 1; t <= trials; t++)
                    {
                        var row = _dataTable.NewRow();
                        row["Trials"] = $"{t}";
                        for (int p = 1; p <= parts; p++)
                        {
                            var mItem = measurements.FirstOrDefault(me => me.part_no == p && me.trial_no == t);
                            row[$"{p}"] = mItem != null ? Convert.ToDouble(mItem.measured_value) : 0.0;
                        }
                        _dataTable.Rows.Add(row);
                    }

                    // Observed Average row
                    var avgRow = _dataTable.NewRow();
                    avgRow["Trials"] = "Observed Average";
                    for (int p = 1; p <= parts; p++) avgRow[$"{p}"] = 0.0;
                    _dataTable.Rows.Add(avgRow);

                    // Reference Value row
                    var refRow = _dataTable.NewRow();
                    refRow["Trials"] = "Reference Value, x";
                    for (int p = 1; p <= parts; p++)
                    {
                        var mItem = measurements.FirstOrDefault(me => me.part_no == p);
                        refRow[$"{p}"] = mItem != null ? Convert.ToDouble(mItem.reference_value) : 0.0;
                    }
                    _dataTable.Rows.Add(refRow);

                    // Calculated rows
                    string[] calcRows = { "Bias, y", "Std Dev, \u03c3_repeatability", "Std Err, \u03c3_b", "test statistic, t", "p-value", "95% Upper Bounds", "95% Lower Bounds" };
                    foreach (var cr in calcRows)
                    {
                        var r = _dataTable.NewRow();
                        r["Trials"] = cr;
                        for (int p = 1; p <= parts; p++) r[$"{p}"] = 0.0;
                        _dataTable.Rows.Add(r);
                    }

                    var resRow = _dataTable.NewRow();
                    resRow["Trials"] = "Bias Results";
                    for (int p = 1; p <= parts; p++) resRow[$"{p}"] = "N/A";
                    _dataTable.Rows.Add(resRow);
                }
                else if (_studyType == "Gage R&R (Xbar-R)" || _studyType == "Gage R&R (ANOVA)")
                {
                    int parts = study.parts_count ?? 10;
                    int trials = study.trials_count ?? 3;
                    int operators = study.operators_count ?? 3;

                    PartCountBox.Text = parts.ToString();
                    TrialCountBox.Text = trials.ToString();
                    OperatorCountBox.Text = operators.ToString();

                    // Load measurements
                    var measurements = (await conn.QueryAsync<dynamic>(
                        @"select operator_name, part_no, trial_no, reference_value, measured_value
                          from msa.study_measurements
                          where study_id = @studyId
                          order by operator_name, part_no, trial_no",
                        new { studyId = _loadedStudyId }
                    )).ToList();

                    // Find operator names
                    var opNames = measurements
                        .Select(m => (string)(m.operator_name?.ToString() ?? ""))
                        .Where(n => !string.IsNullOrEmpty(n))
                        .Distinct()
                        .OrderBy(n => n)
                        .ToList();

                    while (opNames.Count < operators)
                    {
                        opNames.Add($"Operator#{opNames.Count + 1}");
                    }

                    _operatorNames.Clear();
                    _operatorNames.AddRange(opNames);

                    // Reconstruct DataTable
                    _dataTable = new DataTable();
                    _dataTable.Columns.Add("Parts", typeof(string));
                    for (int o = 1; o <= opNames.Count; o++)
                    {
                        for (int t = 1; t <= trials; t++)
                        {
                            _dataTable.Columns.Add($"Setup #{o}_Trial {t}", typeof(double));
                        }
                        _dataTable.Columns.Add($"Setup #{o}_Range", typeof(double));
                    }

                    for (int p = 1; p <= parts; p++)
                    {
                        var row = _dataTable.NewRow();
                        row["Parts"] = $"Part {p}";
                        for (int o = 1; o <= opNames.Count; o++)
                        {
                            string opName = opNames[o - 1];
                            for (int t = 1; t <= trials; t++)
                            {
                                var mItem = measurements.FirstOrDefault(me => me.operator_name == opName && me.part_no == p && me.trial_no == t);
                                row[$"Setup #{o}_Trial {t}"] = mItem != null ? Convert.ToDouble(mItem.measured_value) : 0.0;
                            }
                            row[$"Setup #{o}_Range"] = 0.0;
                        }
                        _dataTable.Rows.Add(row);
                    }

                    // Add Median and Mean rows
                    var medianRow = _dataTable.NewRow();
                    medianRow["Parts"] = "Median";
                    for (int c = 1; c < _dataTable.Columns.Count; c++) medianRow[c] = 0.0;
                    _dataTable.Rows.Add(medianRow);

                    var meanRow = _dataTable.NewRow();
                    meanRow["Parts"] = "Mean";
                    for (int c = 1; c < _dataTable.Columns.Count; c++) meanRow[c] = 0.0;
                    _dataTable.Rows.Add(meanRow);

                    // Build grouped header
                    _ = Dispatcher.BeginInvoke(new Action(() => BuildCustomHeaders(opNames.Count, trials)),
                        System.Windows.Threading.DispatcherPriority.Loaded);
                }
                else if (_studyType == "Stability Study")
                {
                    OperatorPanel.Visibility = Visibility.Collapsed;
                    PartPanel.Visibility = Visibility.Collapsed;
                    TrialPanel.Visibility = Visibility.Collapsed;
                    StudySetupCard.Visibility = Visibility.Collapsed;
                    SpecsCard.Visibility = Visibility.Collapsed;
                    CommentCard.Visibility = Visibility.Collapsed;
                    StabilityMetadataCard.Visibility = Visibility.Collapsed;
                    StabilityLimitsCard.Visibility = Visibility.Collapsed; // Hide input card
                    ActionsCard.Visibility = Visibility.Collapsed;

                    int trials = study.trials_count ?? 5;
                    PartCountBox.Text = (study.parts_count ?? 1).ToString();
                    TrialCountBox.Text = trials.ToString();

                    // Reconstruct DataTable
                    _dataTable = new DataTable();
                    _dataTable.Columns.Add("Subgroup_No", typeof(int));
                    _dataTable.Columns.Add("Sample_Time", typeof(DateTime));
                    for (int t = 1; t <= trials; t++)
                    {
                        _dataTable.Columns.Add($"Trial {t}", typeof(double));
                    }
                    _dataTable.Columns.Add("Average", typeof(double));
                    _dataTable.Columns.Add("Range", typeof(double));
                    _dataTable.Columns.Add("Results", typeof(string));
                    _dataTable.Columns.Add("CL_X", typeof(double));
                    _dataTable.Columns.Add("UCL_X", typeof(double));
                    _dataTable.Columns.Add("LCL_X", typeof(double));
                    _dataTable.Columns.Add("CL_R", typeof(double));
                    _dataTable.Columns.Add("UCL_R", typeof(double));
                    _dataTable.Columns.Add("LCL_R", typeof(double));
                    _dataTable.Columns.Add("Comment", typeof(string));

                    var rows = (await conn.QueryAsync<dynamic>(
                        @"select subgroup_no, sample_time, measured_value, cl_x, ucl_x, lcl_x, cl_r, ucl_r, lcl_r, trial_no, comment
                          from msa.study_stability_data 
                          where study_id = @studyId 
                          order by subgroup_no, coalesce(trial_no, 1)",
                        new { studyId = _loadedStudyId })).ToList();

                    if (rows.Count > 0)
                    {
                        var groups = rows
                            .GroupBy(r => new { SubgroupNo = (int)r.subgroup_no, SampleTime = (DateTime)r.sample_time })
                            .OrderBy(g => g.Key.SubgroupNo)
                            .ToList();

                        foreach (var g in groups)
                        {
                            var newRow = _dataTable.NewRow();
                            newRow["Subgroup_No"] = g.Key.SubgroupNo;
                            newRow["Sample_Time"] = g.Key.SampleTime;
                            
                            var vals = g.OrderBy(r => r.trial_no != null ? (int)r.trial_no : 1).ToList();
                            for (int t = 1; t <= trials; t++)
                            {
                                if (t - 1 < vals.Count)
                                    newRow[$"Trial {t}"] = Convert.ToDouble(vals[t - 1].measured_value);
                            }
                            
                            var first = vals.FirstOrDefault();
                            if (first != null)
                            {
                                newRow["CL_X"] = first.cl_x != null ? Convert.ToDouble(first.cl_x) : 0.0;
                                newRow["UCL_X"] = first.ucl_x != null ? Convert.ToDouble(first.ucl_x) : 0.0;
                                newRow["LCL_X"] = first.lcl_x != null ? Convert.ToDouble(first.lcl_x) : 0.0;
                                newRow["CL_R"] = first.cl_r != null ? Convert.ToDouble(first.cl_r) : 0.0;
                                newRow["UCL_R"] = first.ucl_r != null ? Convert.ToDouble(first.ucl_r) : 0.0;
                                newRow["LCL_R"] = first.lcl_r != null ? Convert.ToDouble(first.lcl_r) : 0.0;
                                newRow["Comment"] = first.comment?.ToString() ?? "";
                            }
                            _dataTable.Rows.Add(newRow);
                        }
                    }
                }
                else if (_studyType == "Attribute Agreement")
                {
                    int operators = study.operators_count ?? 3;
                    int parts = study.parts_count ?? 50;
                    int trials = study.trials_count ?? 3;

                    OperatorCountBox.Text = operators.ToString();
                    PartCountBox.Text = parts.ToString();
                    TrialCountBox.Text = trials.ToString();
                    StudySetupCard.Visibility = Visibility.Visible;
                    SpecsCard.Visibility = Visibility.Collapsed;
                    ProcessMedianPanel.Visibility = Visibility.Collapsed;
                    CalcMedianBtn.Visibility = Visibility.Collapsed;

                    _dataTable = new DataTable();
                    _dataTable.Columns.Add("Parts", typeof(string));
                    _dataTable.Columns.Add("Reference", typeof(double));

                    // Load measurements
                    var measurements = (await conn.QueryAsync<dynamic>(
                        @"select operator_name, part_no, trial_no, reference_value, measured_value
                          from msa.study_measurements
                          where study_id = @studyId
                          order by operator_name, part_no, trial_no",
                        new { studyId = _loadedStudyId }
                    )).ToList();

                    // Find operator names
                    var opNames = measurements
                        .Select(m => (string)(m.operator_name?.ToString() ?? ""))
                        .Where(n => !string.IsNullOrEmpty(n))
                        .Distinct()
                        .OrderBy(n => n)
                        .Cast<string>()
                        .ToList();

                    _operatorNames.Clear();
                    _operatorNames.AddRange(opNames);
                    while (_operatorNames.Count < operators)
                    {
                        _operatorNames.Add($"Appraiser {_operatorNames.Count + 1}");
                    }

                    // Build column headers
                    for (int o = 1; o <= operators; o++)
                    {
                        string opName = _operatorNames[o - 1];
                        for (int t = 1; t <= trials; t++)
                        {
                            _dataTable.Columns.Add($"{opName}_Trial {t}", typeof(double));
                        }
                    }

                    for (int p = 1; p <= parts; p++)
                    {
                        var row = _dataTable.NewRow();
                        row["Parts"] = $"{p}";
                        
                        var pMeas = measurements.Where(me => me.part_no == p).ToList();
                        var firstMeas = pMeas.FirstOrDefault();
                        row["Reference"] = firstMeas != null ? Convert.ToDouble(firstMeas.reference_value) : 0.0;

                        for (int o = 1; o <= operators; o++)
                        {
                            string opName = _operatorNames[o - 1];
                            var opMeas = pMeas.Where(me => me.operator_name == opName).OrderBy(me => me.trial_no).ToList();
                            for (int t = 1; t <= trials; t++)
                            {
                                if (t - 1 < opMeas.Count)
                                {
                                    row[$"{opName}_Trial {t}"] = Convert.ToDouble(opMeas[t - 1].measured_value);
                                }
                                else
                                {
                                    row[$"{opName}_Trial {t}"] = 0.0;
                                }
                            }
                        }
                        _dataTable.Rows.Add(row);
                    }
                }

                // Bind and Calculate
                if (DataGridTemplate != null && _dataTable != null)
                {
                    DataGridTemplate.ItemsSource = _dataTable.DefaultView;
                    DataGridTemplate.IsReadOnly = true;
                }

                // Load specification limit values from JSON
                if (study.result_summary != null)
                {
                    string rs = study.result_summary.ToString();
                    using var doc = JsonDocument.Parse(rs);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("SpecType", out var stProp))
                    {
                        string specType = stProp.GetString() ?? "Two-sided";
                        foreach (ComboBoxItem item in SpecTypeBox.Items)
                        {
                            if (item.Content?.ToString() == specType)
                            {
                                SpecTypeBox.SelectedItem = item;
                                break;
                            }
                        }
                    }
                    if (root.TryGetProperty("USL", out var uslProp)) UslBox.Text = uslProp.ToString();
                    if (root.TryGetProperty("LSL", out var lslProp)) LslBox.Text = lslProp.ToString();
                    if (root.TryGetProperty("Target", out var tProp)) TargetBox.Text = tProp.ToString();
                    if (root.TryGetProperty("Median", out var mProp)) MedianBox.Text = mProp.ToString();
                }

                // Run calculations
                Calculate_Click(this, new RoutedEventArgs());
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading report: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void InitializeEdgeScrollTimer()
        {
            _edgeScrollTimer = new System.Windows.Threading.DispatcherTimer();
            _edgeScrollTimer.Interval = TimeSpan.FromMilliseconds(50);
            _edgeScrollTimer.Tick += EdgeScrollTimer_Tick;
        }

        private async void InitializeUI()
        {
            StudyTitleText.Text = $"{_studyType} Data Collection";
            StudyDetailsText.Text = $"Machine: {_machine.MachineCode} | Process: {_process.ProcessName} | Parameter: {_parameter.ParameterName}";
            TimestampText.Text = $"Performdate: {DateToEnglishFormatConverter.Format(DateTime.Now)}";
            NextDueText.Text = $"Next Due: {_nextDueMonths} Months";

            await LoadMappingAndSetDatesAsync();

            // Adjust dimensions options visibility according to study type
            if (_studyType == "Linearity & Bias Study")
            {
                OperatorPanel.Visibility = Visibility.Collapsed;
                PartCountBox.Text = "11";
                TrialCountBox.Text = "12";
                StudySetupCard.Visibility = Visibility.Visible;
                CommentCard.Visibility = Visibility.Visible;
            }
            else if (_studyType == "Stability Study")
            {
                OperatorPanel.Visibility = Visibility.Collapsed;
                PartPanel.Visibility = Visibility.Collapsed;
                TrialPanel.Visibility = Visibility.Collapsed;
                StudySetupCard.Visibility = Visibility.Collapsed;
                SpecsCard.Visibility = Visibility.Collapsed;
                CommentCard.Visibility = Visibility.Collapsed;

                PartCountBox.Text = "1";
                TrialCountBox.Text = "5";

                StabilityMetadataCard.Visibility = Visibility.Collapsed;
                StabilityLimitsCard.Visibility = Visibility.Visible;
                HistTrialsPanel.Visibility = Visibility.Collapsed;
                ActionsCard.Visibility = Visibility.Collapsed;

                PopulateStabilityMetadata();
                LoadHistoricalStabilityStudy();
            }
            else if (_studyType == "Attribute Agreement")
            {
                OperatorCountBox.Text = "3";
                PartCountBox.Text = "50";
                TrialCountBox.Text = "3";
                StudySetupCard.Visibility = Visibility.Visible;
                
                // Hide specs limit config and median calculators
                SpecsCard.Visibility = Visibility.Collapsed;
                ProcessMedianPanel.Visibility = Visibility.Collapsed;
                CalcMedianBtn.Visibility = Visibility.Collapsed;

                // Show appraiser customization card
                AppraisersCard.Visibility = Visibility.Visible;
                CommentCard.Visibility = Visibility.Visible;

                OperatorCountBox.TextChanged += AppraiserCount_Changed;
                UpdateAppraisersConfigList();
            }
            else // GRR studies testy
            {
                OperatorCountBox.Text = "3";
                PartCountBox.Text = "10";
                TrialCountBox.Text = "3";
                StudySetupCard.Visibility = Visibility.Visible;
                CommentCard.Visibility = Visibility.Visible;
            }

            VariationComponentsCanvas.SizeChanged += (s, e) =>
            {
                if (ResultCard.Visibility == Visibility.Visible && _studyType != "Linearity & Bias Study" && _studyType != "Attribute Agreement")
                {
                    DrawInlineCharts();
                }
            };

            LinearityCanvas.SizeChanged += (s, e) =>
            {
                if (ResultCard.Visibility == Visibility.Visible && _studyType == "Linearity & Bias Study")
                {
                    DrawInlineCharts();
                }
            };

            AttributePartCanvas.SizeChanged += (s, e) =>
            {
                if (ResultCard.Visibility == Visibility.Visible && _studyType == "Attribute Agreement")
                {
                    DrawInlineCharts();
                }
            };

            AttributeRaterCanvas.SizeChanged += (s, e) =>
            {
                if (ResultCard.Visibility == Visibility.Visible && _studyType == "Attribute Agreement")
                {
                    DrawInlineCharts();
                }
            };

            DataGridTemplate.AutoGeneratingColumn += DataGridTemplate_AutoGeneratingColumn;
            DataGridTemplate.LayoutUpdated += SyncHeaderColumnWidths;
        }

        private async Task LoadMappingAndSetDatesAsync()
        {
            try
            {
                var controls = await _auth.GetControlsByMachineAsync(_machine.MachineId, _user);
                if (controls != null && controls.Count > 0)
                {
                    var controlId = controls[0].ControlId;
                    var mappings = await _auth.GetMappingsAsync(controlId);
                    _currentMapping = mappings.FirstOrDefault(x => x.ProcessId == _process.ProcessId && x.ParameterId == _parameter.ParameterId);
                }

                DateTime? dueMappingDate = null;
                if (_currentMapping != null)
                {
                    if (_currentMapping.IsVariable)
                    {
                        if (_studyType == "Stability Study")
                            dueMappingDate = _currentMapping.NextDueDateStability;
                        else if (_studyType == "Linearity & Bias Study")
                            dueMappingDate = _currentMapping.NextDueDateLinearity;
                        else
                            dueMappingDate = _currentMapping.NextDueDateGrr;
                    }
                    else
                    {
                        dueMappingDate = _currentMapping.NextDueDateAttribute;
                    }
                }

                // Show "Due Date"
                DueDateText.Text = $"Due Date: {DateToEnglishFormatConverter.Format(dueMappingDate)}";

                // Calculate new Next Due Date
                _newNextDueDate = (dueMappingDate ?? DateTime.Today).AddMonths(_nextDueMonths);

                // Show new Next Due Date
                NextDueDateText.Text = $"Next Due Date: {DateToEnglishFormatConverter.Format(_newNextDueDate)}";

                // Also update MetaNextDueBox if visible (Stability Study)
                if (MetaNextDueBox != null)
                {
                    MetaNextDueBox.Text = _newNextDueDate.ToString("MM/dd/yyyy");
                }
            }
            catch (Exception)
            {
                DueDateText.Text = "Due Date: -";
                NextDueDateText.Text = "Next Due Date: -";
            }
        }

        private async void PopulateStabilityMetadata()
        {
            MetaLocationBox.Text = _machine.Location ?? "";
            MetaDescriptionBox.Text = _machine.MachineName;
            MetaModelBox.Text = _machine.MachineType ?? "";
            MetaParameterBox.Text = _parameter.ParameterName;
            MetaOwnerBox.Text = _user.Username;
            MetaPerformerBox.Text = _user.Username;
            MetaAppraiserBox.Text = _user.Username;
            MetaPerformDateBox.Text = DateTime.Now.ToString("MM/dd/yyyy");
            MetaNextDueBox.Text = DateTime.Now.AddMonths(_nextDueMonths).ToString("MM/dd/yyyy");
            
            try
            {
                var auth = new AuthService();
                var controls = await auth.GetControlsByMachineAsync(_machine.MachineId, _user);
                if (controls != null && controls.Count > 0)
                {
                    MetaControlNoBox.Text = controls[0].ControlNo;
                }
                else
                {
                    MetaControlNoBox.Text = _machine.MachineCode;
                }
            }
            catch
            {
                MetaControlNoBox.Text = _machine.MachineCode;
            }
        }

        private void RecalculateStability()
        {
            if (_dataTable == null) return;

            int trials = 5;
            int.TryParse(TrialCountBox.Text, out trials);
            if (trials < 2) trials = 5;

            List<double> subgroupAverages = new List<double>();
            List<double> subgroupRanges = new List<double>();

            foreach (DataRow row in _dataTable.Rows)
            {
                if (row["Subgroup_No"] == DBNull.Value) continue;

                List<double> trialValues = new List<double>();
                for (int t = 1; t <= trials; t++)
                {
                    string colName = $"Trial {t}";
                    if (_dataTable.Columns.Contains(colName) && row[colName] != DBNull.Value && !string.IsNullOrEmpty(row[colName].ToString()))
                    {
                        if (double.TryParse(row[colName].ToString(), out double val))
                        {
                            trialValues.Add(val);
                        }
                    }
                }

                if (trialValues.Count == trials)
                {
                    double rowAvg = trialValues.Average();
                    double rowMin = trialValues.Min();
                    double rowMax = trialValues.Max();
                    double rowRange = rowMax - rowMin;

                    row["Average"] = Math.Round(rowAvg, 4);
                    row["Range"] = Math.Round(rowRange, 4);

                    subgroupAverages.Add(rowAvg);
                    subgroupRanges.Add(rowRange);
                }
                else
                {
                    row["Average"] = DBNull.Value;
                    row["Range"] = DBNull.Value;
                    row["Results"] = "";
                }
            }

            double limitXbarbar = 0;
            double limitRbar = 0;

            double histXbarbar = 0;
            double histRbar = 0;
            bool hasEnteredHist = double.TryParse(HistXbarbarBox.Text, out histXbarbar) &&
                                  double.TryParse(HistRbarBox.Text, out histRbar);

            bool canCalculate = false;

            if (hasEnteredHist)
            {
                limitXbarbar = histXbarbar;
                limitRbar = histRbar;
                canCalculate = true;
            }
            else if (_hasHistoricalData && _loadedHistXbarbar.HasValue && _loadedHistRbar.HasValue)
            {
                limitXbarbar = _loadedHistXbarbar.Value;
                limitRbar = _loadedHistRbar.Value;
                canCalculate = true;
            }

            if (!canCalculate)
            {
                foreach (DataRow row in _dataTable.Rows)
                {
                    if (row["Subgroup_No"] == DBNull.Value) continue;
                    row["Average"] = DBNull.Value;
                    row["Range"] = DBNull.Value;
                    row["Results"] = "";
                }
                TxtStabilityStatus.Text = "Waiting for limits...";
                StabilityStatusBorder.Background = System.Windows.Media.Brushes.LightGray;
                TxtStabilityStatus.Foreground = System.Windows.Media.Brushes.Black;
                StabilityXbarCanvas.Children.Clear();
                StabilityRCanvas.Children.Clear();
                return;
            }

            double A2 = 0.577; double D3 = 0; double D4 = 2.114;
            if (MsaConstants.SpcConstants.TryGetValue(5, out var f))
            {
                A2 = f.A2; D3 = f.D3; D4 = f.D4;
            }

            double uclX = limitXbarbar + A2 * limitRbar;
            double lclX = limitXbarbar - A2 * limitRbar;
            double uclR = D4 * limitRbar;
            double lclR = D3 * limitRbar;

            // Assign active limits to new rows (subgroup number > _historicalMaxSubgroupNo)
            foreach (DataRow row in _dataTable.Rows)
            {
                if (row["Subgroup_No"] == DBNull.Value) continue;
                int subgroupNo = Convert.ToInt32(row["Subgroup_No"]);

                if (subgroupNo > _historicalMaxSubgroupNo)
                {
                    row["CL_X"] = Math.Round(limitXbarbar, 4);
                    row["UCL_X"] = Math.Round(uclX, 4);
                    row["LCL_X"] = Math.Round(lclX, 4);
                    row["CL_R"] = Math.Round(limitRbar, 4);
                    row["UCL_R"] = Math.Round(uclR, 4);
                    row["LCL_R"] = Math.Round(lclR, 4);
                }
            }

            // Check OOC for each subgroup based on its own control limits
            bool isStable = true;
            List<double> clXList = new List<double>();
            List<double> uclXList = new List<double>();
            List<double> lclXList = new List<double>();
            List<double> clRList = new List<double>();
            List<double> uclRList = new List<double>();
            List<double> lclRList = new List<double>();

            foreach (DataRow row in _dataTable.Rows)
            {
                if (row["Subgroup_No"] == DBNull.Value) continue;

                if (row["Average"] != DBNull.Value && row["Range"] != DBNull.Value)
                {
                    double rowAvg = Convert.ToDouble(row["Average"]);
                    double rowRange = Convert.ToDouble(row["Range"]);
                    
                    double activeUclX = row.Table.Columns.Contains("UCL_X") && row["UCL_X"] != DBNull.Value ? Convert.ToDouble(row["UCL_X"]) : uclX;
                    double activeLclX = row.Table.Columns.Contains("LCL_X") && row["LCL_X"] != DBNull.Value ? Convert.ToDouble(row["LCL_X"]) : lclX;
                    double activeUclR = row.Table.Columns.Contains("UCL_R") && row["UCL_R"] != DBNull.Value ? Convert.ToDouble(row["UCL_R"]) : uclR;
                    double activeLclR = row.Table.Columns.Contains("LCL_R") && row["LCL_R"] != DBNull.Value ? Convert.ToDouble(row["LCL_R"]) : lclR;

                    clXList.Add(row.Table.Columns.Contains("CL_X") && row["CL_X"] != DBNull.Value ? Convert.ToDouble(row["CL_X"]) : limitXbarbar);
                    uclXList.Add(activeUclX);
                    lclXList.Add(activeLclX);
                    clRList.Add(row.Table.Columns.Contains("CL_R") && row["CL_R"] != DBNull.Value ? Convert.ToDouble(row["CL_R"]) : limitRbar);
                    uclRList.Add(activeUclR);
                    lclRList.Add(activeLclR);

                    if (rowAvg > activeUclX || rowAvg < activeLclX || rowRange > activeUclR || rowRange < activeLclR)
                    {
                        row["Results"] = "OOC";
                        isStable = false;
                    }
                    else
                    {
                        row["Results"] = "Pass";
                    }
                }
            }

            // Update UI Status
            if (isStable)
            {
                TxtStabilityStatus.Text = "Acceptable";
                StabilityStatusBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DCFCE7"));
                TxtStabilityStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#166534"));
            }
            else
            {
                TxtStabilityStatus.Text = "OOC = out-of-control";
                StabilityStatusBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2"));
                TxtStabilityStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B"));
            }

            // Draw charts
            StabilityXbarCanvas.Children.Clear();
            StabilityRCanvas.Children.Clear();
            DrawStabilityChart(StabilityXbarCanvas, subgroupAverages.ToArray(), clXList.ToArray(), uclXList.ToArray(), lclXList.ToArray(), "Average", true);
            DrawStabilityChart(StabilityRCanvas, subgroupRanges.ToArray(), clRList.ToArray(), uclRList.ToArray(), lclRList.ToArray(), "Range", false);
        }

        private void HistBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            ValidateHistFields();
            if (BtnCalculateResults != null && BtnCalculateResults.IsEnabled && !string.IsNullOrEmpty(HistXbarbarBox.Text) && !string.IsNullOrEmpty(HistRbarBox.Text))
            {
                RecalculateStability();
            }
            else if (BtnCalculateResults != null && BtnCalculateResults.IsEnabled && string.IsNullOrEmpty(HistXbarbarBox.Text) && string.IsNullOrEmpty(HistRbarBox.Text))
            {
                RecalculateStability();
            }
        }

        private void ValidateHistFields()
        {
            if (_studyType != "Stability Study" || HistXbarbarBox == null || HistRbarBox == null || BtnCalculateResults == null || BtnSubmitForApproval == null || TxtHistWarning == null) return;

            string xVal = HistXbarbarBox.Text.Trim();
            string rVal = HistRbarBox.Text.Trim();

            bool hasX = !string.IsNullOrEmpty(xVal);
            bool hasR = !string.IsNullOrEmpty(rVal);

            if (!_hasHistoricalData)
            {
                if (!hasX || !hasR)
                {
                    BtnCalculateResults.IsEnabled = false;
                    BtnSubmitForApproval.IsEnabled = false;
                    TxtHistWarning.Text = "* กรุณากรอกข้อมูล Hist Xbar-bar และ Hist R-bar เนื่องจากยังไม่มีข้อมูลเก่าในระบบ";
                    TxtHistWarning.Visibility = Visibility.Visible;
                }
                else
                {
                    bool xValid = double.TryParse(xVal, out _);
                    bool rValid = double.TryParse(rVal, out _);

                    if (!xValid || !rValid)
                    {
                        BtnCalculateResults.IsEnabled = false;
                        BtnSubmitForApproval.IsEnabled = false;
                        TxtHistWarning.Text = "* ค่า Hist Xbar-bar และ Hist R-bar ต้องเป็นตัวเลขที่ถูกต้อง";
                        TxtHistWarning.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        BtnCalculateResults.IsEnabled = true;
                        BtnSubmitForApproval.IsEnabled = true;
                        TxtHistWarning.Visibility = Visibility.Collapsed;
                    }
                }
            }
            else
            {
                if (hasX != hasR)
                {
                    BtnCalculateResults.IsEnabled = false;
                    BtnSubmitForApproval.IsEnabled = false;
                    TxtHistWarning.Text = "* กรุณากรอกข้อมูลให้ครบทั้ง Hist Xbar-bar และ Hist R-bar หรือปล่อยว่างทั้งคู่";
                    TxtHistWarning.Visibility = Visibility.Visible;
                }
                else if (hasX && hasR)
                {
                    bool xValid = double.TryParse(xVal, out _);
                    bool rValid = double.TryParse(rVal, out _);

                    if (!xValid || !rValid)
                    {
                        BtnCalculateResults.IsEnabled = false;
                        BtnSubmitForApproval.IsEnabled = false;
                        TxtHistWarning.Text = "* ค่า Hist Xbar-bar และ Hist R-bar ต้องเป็นตัวเลขที่ถูกต้อง";
                        TxtHistWarning.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        BtnCalculateResults.IsEnabled = true;
                        BtnSubmitForApproval.IsEnabled = true;
                        TxtHistWarning.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    BtnCalculateResults.IsEnabled = true;
                    BtnSubmitForApproval.IsEnabled = true;
                    TxtHistWarning.Visibility = Visibility.Collapsed;
                }
            }
        }

        private async void LoadHistoricalStabilityStudy()
        {
            try
            {
                _hasHistoricalData = false;
                _loadedHistXbarbar = null;
                _loadedHistRbar = null;
                _historicalMaxSubgroupNo = 0;

                using var conn = new NpgsqlConnection(MSA_Client.Config.AppConfig.ConnectionString);
                await conn.OpenAsync();
                
                var latestStudy = await conn.QueryFirstOrDefaultAsync<dynamic>(
                    @"select study_id, trials_count, result_summary from msa.studies 
                       where machine_id = @machineId and process_id = @processId and parameter_id = @parameterId and study_type = 'STABILITY' 
                       order by created_date desc limit 1",
                    new
                    {
                        machineId = _machine.MachineId,
                        processId = _process.ProcessId,
                        parameterId = _parameter.ParameterId
                    });
                
                bool historyLoaded = false;
                if (latestStudy != null)
                {
                    Guid studyId = latestStudy.study_id;
                    int n = latestStudy.trials_count ?? 5;
                    
                    var rows = (await conn.QueryAsync<dynamic>(
                        @"select subgroup_no, sample_time, measured_value, cl_x, ucl_x, lcl_x, cl_r, ucl_r, lcl_r, trial_no 
                          from msa.study_stability_data 
                          where study_id = @studyId 
                          order by subgroup_no, coalesce(trial_no, 1)",
                        new { studyId })).ToList();
                    
                    if (rows.Count > 0)
                    {
                        var groups = rows
                            .GroupBy(r => new { SubgroupNo = (int)r.subgroup_no, SampleTime = (DateTime)r.sample_time })
                            .OrderBy(g => g.Key.SubgroupNo)
                            .ToList();
                        
                        _historicalMaxSubgroupNo = groups.Count > 0 ? groups.Max(g => g.Key.SubgroupNo) : 0;
                        _dataTable = new DataTable();
                        _dataTable.Columns.Add("Subgroup_No", typeof(int));
                        _dataTable.Columns.Add("Sample_Time", typeof(DateTime));
                        for (int t = 1; t <= n; t++)
                        {
                            _dataTable.Columns.Add($"Trial {t}", typeof(double));
                        }
                        _dataTable.Columns.Add("Average", typeof(double));
                        _dataTable.Columns.Add("Range", typeof(double));
                        _dataTable.Columns.Add("Results", typeof(string));
                        _dataTable.Columns.Add("CL_X", typeof(double));
                        _dataTable.Columns.Add("UCL_X", typeof(double));
                        _dataTable.Columns.Add("LCL_X", typeof(double));
                        _dataTable.Columns.Add("CL_R", typeof(double));
                        _dataTable.Columns.Add("UCL_R", typeof(double));
                        _dataTable.Columns.Add("LCL_R", typeof(double));
                        _dataTable.Columns.Add("Comment", typeof(string));

                        foreach (var g in groups)
                        {
                            var newRow = _dataTable.NewRow();
                            newRow["Subgroup_No"] = g.Key.SubgroupNo;
                            newRow["Sample_Time"] = g.Key.SampleTime;
                            
                            var vals = g.OrderBy(r => r.trial_no != null ? (int)r.trial_no : 1)
                                        .Select(r => Convert.ToDouble(r.measured_value))
                                        .ToList();
                            for (int t = 1; t <= n; t++)
                            {
                                if (t - 1 < vals.Count)
                                    newRow[$"Trial {t}"] = vals[t - 1];
                                else
                                    newRow[$"Trial {t}"] = 0.0;
                            }
                            
                            newRow["Average"] = 0.0;
                            newRow["Range"] = 0.0;
                            newRow["Results"] = "";
                            
                            var first = g.First();
                            newRow["CL_X"] = first.cl_x != null ? Convert.ToDouble(first.cl_x) : DBNull.Value;
                            newRow["UCL_X"] = first.ucl_x != null ? Convert.ToDouble(first.ucl_x) : DBNull.Value;
                            newRow["LCL_X"] = first.lcl_x != null ? Convert.ToDouble(first.lcl_x) : DBNull.Value;
                            newRow["CL_R"] = first.cl_r != null ? Convert.ToDouble(first.cl_r) : DBNull.Value;
                            newRow["UCL_R"] = first.ucl_r != null ? Convert.ToDouble(first.ucl_r) : DBNull.Value;
                            newRow["LCL_R"] = first.lcl_r != null ? Convert.ToDouble(first.lcl_r) : DBNull.Value;
                            newRow["Comment"] = (first.comment != null && first.comment != DBNull.Value) ? first.comment.ToString() : DBNull.Value;

                            _dataTable.Rows.Add(newRow);
                        }

                        // Add a new blank row to receive the new measurement data
                        int nextSubgroupNo = groups.Count > 0 ? groups.Max(g => g.Key.SubgroupNo) + 1 : 1;
                        var freshRow = _dataTable.NewRow();
                        freshRow["Subgroup_No"] = nextSubgroupNo;
                        freshRow["Sample_Time"] = DateTime.Now;
                        for (int t = 1; t <= n; t++)
                        {
                            freshRow[$"Trial {t}"] = DBNull.Value;
                        }
                        freshRow["Average"] = DBNull.Value;
                        freshRow["Range"] = DBNull.Value;
                        freshRow["Results"] = "";
                        freshRow["CL_X"] = DBNull.Value;
                        freshRow["UCL_X"] = DBNull.Value;
                        freshRow["LCL_X"] = DBNull.Value;
                        freshRow["CL_R"] = DBNull.Value;
                        freshRow["UCL_R"] = DBNull.Value;
                        freshRow["LCL_R"] = DBNull.Value;
                        freshRow["Comment"] = DBNull.Value;
                        _dataTable.Rows.Add(freshRow);

                        PartCountBox.Text = (groups.Count + 1).ToString();
                        TrialCountBox.Text = n.ToString();
                        
                        if (latestStudy.result_summary != null)
                        {
                            string summaryStr = latestStudy.result_summary.ToString();
                            try
                            {
                                var summaryObj = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(summaryStr);
                                if (summaryObj != null)
                                {
                                    if (summaryObj.TryGetValue("Historical_Xbarbar", out var xb) && xb != null)
                                    {
                                        HistXbarbarBox.Text = xb.ToString();
                                        if (double.TryParse(xb.ToString(), out double xVal)) _loadedHistXbarbar = xVal;
                                    }
                                    if (summaryObj.TryGetValue("Historical_Rbar", out var rb) && rb != null)
                                    {
                                        HistRbarBox.Text = rb.ToString();
                                        if (double.TryParse(rb.ToString(), out double rVal)) _loadedHistRbar = rVal;
                                    }
                                    if (_loadedHistXbarbar.HasValue && _loadedHistRbar.HasValue)
                                    {
                                        _hasHistoricalData = true;
                                    }
                                    if (summaryObj.TryGetValue("Historical_Trials", out var tr) && tr != null) HistTrialsBox.Text = tr.ToString();
                                    if (summaryObj.TryGetValue("Remarks", out var rem) && rem != null) TxtStabilityRemarks.Text = rem.ToString();
                                    
                                    if (summaryObj.TryGetValue("Location", out var loc) && loc != null) MetaLocationBox.Text = loc.ToString();
                                    if (summaryObj.TryGetValue("ControlNo", out var cNo) && cNo != null) MetaControlNoBox.Text = cNo.ToString();
                                    if (summaryObj.TryGetValue("Description", out var desc) && desc != null) MetaDescriptionBox.Text = desc.ToString();
                                    if (summaryObj.TryGetValue("Model", out var model) && model != null) MetaModelBox.Text = model.ToString();
                                    if (summaryObj.TryGetValue("PartName", out var pName) && pName != null) MetaPartNameBox.Text = pName.ToString();
                                    if (summaryObj.TryGetValue("Owner", out var owner) && owner != null) MetaOwnerBox.Text = owner.ToString();
                                    if (summaryObj.TryGetValue("Performer", out var perf) && perf != null) MetaPerformerBox.Text = perf.ToString();
                                    if (summaryObj.TryGetValue("Appraiser", out var app) && app != null) MetaAppraiserBox.Text = app.ToString();
                                }
                            }
                            catch { }
                        }
                        
                        DataGridTemplate.ItemsSource = _dataTable.DefaultView;
                        DataGridTemplate.CellEditEnding -= DataGridTemplate_CellEditEnding;
                        DataGridTemplate.CellEditEnding += DataGridTemplate_CellEditEnding;
                        
                        RecalculateStability();
                        historyLoaded = true;
                    }
                }

                if (!historyLoaded)
                {
                    int n = 5;
                    _dataTable = new DataTable();
                    _dataTable.Columns.Add("Subgroup_No", typeof(int));
                    _dataTable.Columns.Add("Sample_Time", typeof(DateTime));
                    for (int t = 1; t <= n; t++)
                    {
                        _dataTable.Columns.Add($"Trial {t}", typeof(double));
                    }
                    _dataTable.Columns.Add("Average", typeof(double));
                    _dataTable.Columns.Add("Range", typeof(double));
                    _dataTable.Columns.Add("Results", typeof(string));
                    _dataTable.Columns.Add("CL_X", typeof(double));
                    _dataTable.Columns.Add("UCL_X", typeof(double));
                    _dataTable.Columns.Add("LCL_X", typeof(double));
                    _dataTable.Columns.Add("CL_R", typeof(double));
                    _dataTable.Columns.Add("UCL_R", typeof(double));
                    _dataTable.Columns.Add("LCL_R", typeof(double));
                    _dataTable.Columns.Add("Comment", typeof(string));

                    var freshRow = _dataTable.NewRow();
                    freshRow["Subgroup_No"] = 1;
                    freshRow["Sample_Time"] = DateTime.Now;
                    for (int t = 1; t <= n; t++)
                    {
                        freshRow[$"Trial {t}"] = DBNull.Value;
                    }
                    freshRow["Average"] = DBNull.Value;
                    freshRow["Range"] = DBNull.Value;
                    freshRow["Results"] = "";
                    freshRow["CL_X"] = DBNull.Value;
                    freshRow["UCL_X"] = DBNull.Value;
                    freshRow["LCL_X"] = DBNull.Value;
                    freshRow["CL_R"] = DBNull.Value;
                    freshRow["UCL_R"] = DBNull.Value;
                    freshRow["LCL_R"] = DBNull.Value;
                    freshRow["Comment"] = DBNull.Value;
                    _dataTable.Rows.Add(freshRow);

                    PartCountBox.Text = "1";
                    TrialCountBox.Text = n.ToString();

                    DataGridTemplate.ItemsSource = _dataTable.DefaultView;
                    DataGridTemplate.CellEditEnding -= DataGridTemplate_CellEditEnding;
                    DataGridTemplate.CellEditEnding += DataGridTemplate_CellEditEnding;

                    RecalculateStability();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Load historical stability study failed: " + ex.Message);
            }
        }

        private void AppraiserCount_Changed(object sender, TextChangedEventArgs e)
        {
            UpdateAppraisersConfigList();
        }

        private void UpdateAppraisersConfigList()
        {
            if (AppraisersListPanel == null) return;
            AppraisersListPanel.Children.Clear();
            if (!int.TryParse(OperatorCountBox.Text, out int count) || count < 1) count = 3;
            for (int i = 0; i < count; i++)
            {
                string defaultName = $"Appraiser {Convert.ToChar('A' + i)}";
                string defaultDetail = "";

                if (i < _operatorNames.Count)
                {
                    string opName = _operatorNames[i];
                    if (opName.Contains(" (") && opName.EndsWith(")"))
                    {
                        int idx = opName.IndexOf(" (");
                        defaultName = opName.Substring(0, idx);
                        defaultDetail = opName.Substring(idx + 2, opName.Length - idx - 3);
                    }
                    else
                    {
                        defaultName = opName;
                    }
                }

                var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var lbl = new TextBlock
                {
                    Text = $"Appraiser {i + 1}:",
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55))
                };
                Grid.SetColumn(lbl, 0);
                grid.Children.Add(lbl);

                var nameBox = new TextBox
                {
                    Name = $"AppraiserName_{i}",
                    Text = defaultName,
                    Margin = new Thickness(0, 0, 6, 0),
                    Height = 24,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(4, 0, 4, 0)
                };
                Grid.SetColumn(nameBox, 1);
                grid.Children.Add(nameBox);

                var detailBox = new TextBox
                {
                    Name = $"AppraiserDetail_{i}",
                    Text = defaultDetail,
                    Height = 24,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(4, 0, 4, 0)
                };
                Grid.SetColumn(detailBox, 2);
                grid.Children.Add(detailBox);

                AppraisersListPanel.Children.Add(grid);
            }
        }

        private List<string> GetAppraiserNames()
        {
            var names = new List<string>();
            if (AppraisersListPanel == null) return names;
            foreach (Grid grid in AppraisersListPanel.Children)
            {
                var nameBox = grid.Children.OfType<TextBox>().FirstOrDefault(tb => tb.Name != null && tb.Name.StartsWith("AppraiserName_"));
                var detailBox = grid.Children.OfType<TextBox>().FirstOrDefault(tb => tb.Name != null && tb.Name.StartsWith("AppraiserDetail_"));
                if (nameBox != null)
                {
                    string name = string.IsNullOrWhiteSpace(nameBox.Text) ? $"Appraiser {names.Count + 1}" : nameBox.Text;
                    string detail = detailBox != null ? detailBox.Text : "";
                    if (!string.IsNullOrWhiteSpace(detail))
                    {
                        names.Add($"{name} ({detail})");
                    }
                    else
                    {
                        names.Add(name);
                    }
                }
            }
            return names;
        }

        private void SpecTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (UslBox == null || LslBox == null || TargetBox == null || MedianBox == null || CalcMedianBtn == null) return;
            var selectedItem = SpecTypeBox.SelectedItem as ComboBoxItem;
            if (selectedItem == null) return;

            string selected = selectedItem.Content?.ToString() ?? "";
            if (selected == "Two-sided")
            {
                UslBox.IsEnabled = true;
                LslBox.IsEnabled = true;
                TargetBox.IsEnabled = false;
                TargetBox.Text = "";
                MedianBox.IsEnabled = false;
                MedianBox.Text = "";
                CalcMedianBtn.IsEnabled = false;
            }
            else if (selected == "One-sided Upper (USL)")
            {
                UslBox.IsEnabled = true;
                LslBox.IsEnabled = false;
                LslBox.Text = "";
                TargetBox.IsEnabled = true;
                MedianBox.IsEnabled = true;
                CalcMedianBtn.IsEnabled = true;
            }
            else if (selected == "One-sided Lower (LSL)")
            {
                UslBox.IsEnabled = false;
                LslBox.IsEnabled = true;
                UslBox.Text = "";
                TargetBox.IsEnabled = true;
                MedianBox.IsEnabled = true;
                CalcMedianBtn.IsEnabled = true;
            }
        }

        private void CalcMedian_Click(object sender, RoutedEventArgs e)
        {
            var calcWindow = new ProcessMedianCalculatorWindow();
            calcWindow.Owner = this;
            if (calcWindow.ShowDialog() == true && calcWindow.CalculatedMedian.HasValue)
            {
                MedianBox.Text = calcWindow.CalculatedMedian.Value.ToString("F4");
            }
        }

        private void GenerateTemplate_Click(object sender, RoutedEventArgs e)
        {
            _dataTable = new DataTable();

            if (_studyType == "Linearity & Bias Study")
            {
                if (!int.TryParse(PartCountBox.Text, out int parts) || !int.TryParse(TrialCountBox.Text, out int trials))
                {
                    MessageBox.Show("Please enter valid parts and trials counts.");
                    return;
                }

                _dataTable.Columns.Add("Trials", typeof(string));
                for (int p = 1; p <= parts; p++)
                {
                    _dataTable.Columns.Add($"{p}", typeof(object));
                }

                // Trials rows (editable)
                for (int t = 1; t <= trials; t++)
                {
                    var row = _dataTable.NewRow();
                    row["Trials"] = $"{t}";
                    for (int p = 1; p <= parts; p++)
                        row[$"{p}"] = 0.0;
                    _dataTable.Rows.Add(row);
                }

                // Observed Average row (calculated)
                var avgRow = _dataTable.NewRow();
                avgRow["Trials"] = "Observed Average";
                for (int p = 1; p <= parts; p++)
                    avgRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(avgRow);

                // Reference Value row (editable)
                var refRow = _dataTable.NewRow();
                refRow["Trials"] = "Reference Value, x";
                for (int p = 1; p <= parts; p++)
                    refRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(refRow);

                // Bias, y row (calculated)
                var biasRow = _dataTable.NewRow();
                biasRow["Trials"] = "Bias, y";
                for (int p = 1; p <= parts; p++)
                    biasRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(biasRow);

                // Std Dev, σ_repeatability row (calculated)
                var stdDevRow = _dataTable.NewRow();
                stdDevRow["Trials"] = "Std Dev, σ_repeatability";
                for (int p = 1; p <= parts; p++)
                    stdDevRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(stdDevRow);

                // Std Err, σ_b row (calculated)
                var stdErrRow = _dataTable.NewRow();
                stdErrRow["Trials"] = "Std Err, σ_b";
                for (int p = 1; p <= parts; p++)
                    stdErrRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(stdErrRow);

                // test statistic, t row (calculated)
                var tStatRow = _dataTable.NewRow();
                tStatRow["Trials"] = "test statistic, t";
                for (int p = 1; p <= parts; p++)
                    tStatRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(tStatRow);

                // p-value row (calculated)
                var pValRow = _dataTable.NewRow();
                pValRow["Trials"] = "p-value";
                for (int p = 1; p <= parts; p++)
                    pValRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(pValRow);

                // 95% Upper Bounds row (calculated)
                var upperRow = _dataTable.NewRow();
                upperRow["Trials"] = "95% Upper Bounds";
                for (int p = 1; p <= parts; p++)
                    upperRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(upperRow);

                // 95% Lower Bounds row (calculated)
                var lowerRow = _dataTable.NewRow();
                lowerRow["Trials"] = "95% Lower Bounds";
                for (int p = 1; p <= parts; p++)
                    lowerRow[$"{p}"] = 0.0;
                _dataTable.Rows.Add(lowerRow);

                // Bias Results row (calculated)
                var resultRow = _dataTable.NewRow();
                resultRow["Trials"] = "Bias Results";
                for (int p = 1; p <= parts; p++)
                    resultRow[$"{p}"] = "N/A";
                _dataTable.Rows.Add(resultRow);
            }
            else if (_studyType == "Stability Study")
            {
                _historicalMaxSubgroupNo = 0;
                if (_dataTable != null && _dataTable.Rows.Count > 0)
                {
                    var result = MessageBox.Show(
                        "การสร้าง Template ใหม่จะล้างข้อมูล Stability Study เดิมที่ดึงมาจากประวัติครั้งก่อน\nคุณต้องการสร้างใหม่และล้างข้อมูลเดิมจริงหรือไม่?",
                        "ยืนยันการสร้าง Template ใหม่ (Confirm Template Generation)",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (result != MessageBoxResult.Yes)
                    {
                        return;
                    }
                }

                if (!int.TryParse(PartCountBox.Text, out int subgroups) || subgroups < 1)
                {
                    MessageBox.Show("Please enter a valid number of subgroups (at least 1).", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (!int.TryParse(TrialCountBox.Text, out int trials) || trials < 2 || trials > 10)
                {
                    MessageBox.Show("Subgroup size (trials) must be between 2 and 10.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                if (_dataTable == null) return;

                _dataTable.Columns.Add("Subgroup_No", typeof(int));
                _dataTable.Columns.Add("Sample_Time", typeof(DateTime));
                for (int t = 1; t <= trials; t++)
                {
                    _dataTable.Columns.Add($"Trial {t}", typeof(double));
                }
                _dataTable.Columns.Add("Average", typeof(double));
                _dataTable.Columns.Add("Range", typeof(double));
                _dataTable.Columns.Add("Results", typeof(string));
                _dataTable.Columns.Add("Comment", typeof(string));

                for (int s = 1; s <= subgroups; s++)
                {
                    var row = _dataTable.NewRow();
                    row["Subgroup_No"] = s;
                    row["Sample_Time"] = DateTime.Now.AddDays(-subgroups + s);
                    for (int t = 1; t <= trials; t++)
                    {
                        row[$"Trial {t}"] = 0.0;
                    }
                    row["Average"] = 0.0;
                    row["Range"] = 0.0;
                    row["Results"] = "";
                    row["Comment"] = DBNull.Value;
                    _dataTable.Rows.Add(row);
                }
            }
            else if (_studyType == "Attribute Agreement")
            {
                if (!int.TryParse(OperatorCountBox.Text, out int operators) || 
                    !int.TryParse(PartCountBox.Text, out int parts) || 
                    !int.TryParse(TrialCountBox.Text, out int trials))
                {
                    MessageBox.Show("Please enter valid appraisers, parts, and trials counts.");
                    return;
                }

                if (parts < 50)
                {
                    MessageBox.Show("Number of parts must be at least 50.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (trials < 3)
                {
                    MessageBox.Show("Number of trials must be at least 3.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var appraisers = GetAppraiserNames();
                _operatorNames.Clear();
                _operatorNames.AddRange(appraisers);

                _dataTable.Columns.Add("Parts", typeof(string));
                _dataTable.Columns.Add("Reference", typeof(double));

                for (int o = 0; o < operators; o++)
                {
                    string appName = appraisers[o];
                    for (int t = 1; t <= trials; t++)
                    {
                        _dataTable.Columns.Add($"{appName}_Trial {t}", typeof(double));
                    }
                }

                for (int p = 1; p <= parts; p++)
                {
                    var row = _dataTable.NewRow();
                    row["Parts"] = $"{p}";
                    row["Reference"] = 0.0;
                    for (int c = 2; c < _dataTable.Columns.Count; c++)
                    {
                        row[c] = 0.0;
                    }
                    _dataTable.Rows.Add(row);
                }
            }
            else // GRR (Xbar-R, ANOVA, Attribute)
            {
                if (!int.TryParse(OperatorCountBox.Text, out int operators) || 
                    !int.TryParse(PartCountBox.Text, out int parts) || 
                    !int.TryParse(TrialCountBox.Text, out int trials))
                {
                    MessageBox.Show("Please enter valid operator, parts, and trials counts.");
                    return;
                }

                _operatorNames.Clear();
                for (int o = 1; o <= operators; o++)
                {
                    _operatorNames.Add($"Operator#{o}");
                }

                // First column is the row header (Site / Part)
                _dataTable.Columns.Add("Parts", typeof(string));

                // Add columns for each operator's trials and range
                for (int o = 1; o <= operators; o++)
                {
                    for (int t = 1; t <= trials; t++)
                    {
                        // Dynamic column names: "Setup {o}_Trial {t}"
                        _dataTable.Columns.Add($"Setup #{o}_Trial {t}", typeof(double));
                    }
                    // Range column for this operator
                    _dataTable.Columns.Add($"Setup #{o}_Range", typeof(double));
                }

                // Add Part rows (e.g. Part 1 to Part N)
                for (int p = 1; p <= parts; p++)
                {
                    var row = _dataTable.NewRow();
                    row["Parts"] = $"Part {p}";
                    // Initialize with 0.0 values
                    for (int c = 1; c < _dataTable.Columns.Count; c++)
                    {
                        row[c] = 0.0;
                    }
                    _dataTable.Rows.Add(row);
                }

                // Add bottom summary rows (Median, Mean)
                var medianRow = _dataTable.NewRow();
                medianRow["Parts"] = "Median";
                for (int c = 1; c < _dataTable.Columns.Count; c++)
                {
                    medianRow[c] = 0.0;
                }
                _dataTable.Rows.Add(medianRow);

                var meanRow = _dataTable.NewRow();
                meanRow["Parts"] = "Mean";
                for (int c = 1; c < _dataTable.Columns.Count; c++)
                {
                    meanRow[c] = 0.0;
                }
                _dataTable.Rows.Add(meanRow);
            }

            DataGridTemplate.ItemsSource = _dataTable.DefaultView;
            DataGridTemplate.CellEditEnding -= DataGridTemplate_CellEditEnding;
            DataGridTemplate.CellEditEnding += DataGridTemplate_CellEditEnding;
            ResultCard.Visibility = Visibility.Collapsed;

            // Build grouped header for GRR study
            if (_studyType != "Linearity & Bias Study" && _studyType != "Stability Study")
            {
                int operators = int.Parse(OperatorCountBox.Text);
                int trials = int.Parse(TrialCountBox.Text);
                Dispatcher.BeginInvoke(new Action(() => BuildCustomHeaders(operators, trials)),
                    System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        private void DataGridTemplate_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
        {
            // Delay invocation slightly so the cell value is committed to the DataTable row
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (_studyType == "Stability Study")
                    {
                        RecalculateStability();
                        DataGridTemplate.Items.Refresh();
                    }
                    else
                    {
                        PerformCalculations();
                        if (ResultCard.Visibility == Visibility.Visible)
                        {
                            DrawInlineCharts();
                            DataGridTemplate.Items.Refresh();
                        }
                    }
                }
                catch { }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void DataGridTemplate_AutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            e.Column.CanUserResize = true;

            if (e.PropertyName == "Trials")
            {
                e.Column.Width = 140;
            }
            else if (e.PropertyName == "Parts")
            {
                e.Column.Width = 80;
            }
            else if (e.PropertyName == "Sample_Time" || e.PropertyName == "SampleTime")
            {
                e.Column.Width = 150;
            }
            else if (e.PropertyName == "Comment")
            {
                e.Column.Width = 180;
                e.Column.Header = "Comment";
            }
            else if (e.PropertyName.EndsWith("_Range"))
            {
                e.Column.Width = 60;
            }
            else
            {
                e.Column.Width = 80;
            }

            if (e.Column is DataGridTextColumn textCol)
            {
                var centerStyle = new Style(typeof(TextBlock));
                centerStyle.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
                centerStyle.Setters.Add(new Setter(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center));
                textCol.ElementStyle = centerStyle;

                var editStyle = new Style(typeof(TextBox));
                editStyle.Setters.Add(new Setter(TextBox.TextAlignmentProperty, TextAlignment.Center));
                editStyle.Setters.Add(new Setter(TextBox.HorizontalAlignmentProperty, HorizontalAlignment.Stretch));
                textCol.EditingElementStyle = editStyle;
            }
        }

        private void SyncHeaderColumnWidths(object? sender, EventArgs e)
        {
            if (DataGridTemplate.Columns.Count == 0) return;

            // Ensure HeaderGrid has matching column definitions
            while (HeaderGrid.ColumnDefinitions.Count < DataGridTemplate.Columns.Count)
            {
                HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition());
            }
            while (HeaderGrid.ColumnDefinitions.Count > DataGridTemplate.Columns.Count)
            {
                HeaderGrid.ColumnDefinitions.RemoveAt(HeaderGrid.ColumnDefinitions.Count - 1);
            }

            for (int i = 0; i < DataGridTemplate.Columns.Count; i++)
            {
                double actualWidth = DataGridTemplate.Columns[i].ActualWidth;
                if (actualWidth > 0)
                {
                    HeaderGrid.ColumnDefinitions[i].Width = new GridLength(actualWidth);
                }
            }
        }

        private void BuildCustomHeaders(int operators, int trials)
        {
            if (_studyType == "Attribute Agreement")
            {
                double attrPartColWidth = 65;
                double attrRefColWidth = 75;
                double attrTrialColWidth = 72;

                HeaderGrid.Children.Clear();
                HeaderGrid.RowDefinitions.Clear();
                HeaderGrid.ColumnDefinitions.Clear();

                HeaderGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
                HeaderGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });

                // Part column
                HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(attrPartColWidth) });
                // Reference column
                HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(attrRefColWidth) });

                for (int o = 1; o <= operators; o++)
                {
                    for (int t = 1; t <= trials; t++)
                    {
                        HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(attrTrialColWidth) });
                    }
                }

                // Row 0/1 cell for "Parts"
                var partCell = new Border
                {
                    BorderBrush = System.Windows.Media.Brushes.LightGray,
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E3A8A")),
                    Child = new TextBlock
                    {
                        Text = "Part #",
                        Foreground = System.Windows.Media.Brushes.White,
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Grid.SetRow(partCell, 0); Grid.SetColumn(partCell, 0); Grid.SetRowSpan(partCell, 2);
                HeaderGrid.Children.Add(partCell);

                // Row 0/1 cell for "Reference"
                var refCell = new Border
                {
                    BorderBrush = System.Windows.Media.Brushes.LightGray,
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E3A8A")),
                    Child = new TextBlock
                    {
                        Text = "Reference",
                        Foreground = System.Windows.Media.Brushes.White,
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Grid.SetRow(refCell, 0); Grid.SetColumn(refCell, 1); Grid.SetRowSpan(refCell, 2);
                HeaderGrid.Children.Add(refCell);

                var appraisers = GetAppraiserNames();
                while (appraisers.Count < operators)
                {
                    appraisers.Add($"Appraiser {Convert.ToChar('A' + appraisers.Count)}");
                }

                int attrGridColOffset = 2;
                for (int o = 1; o <= operators; o++)
                {
                    string initialName = appraisers[o - 1];
                    var txt = new TextBox
                    {
                        Text = initialName,
                        Foreground = System.Windows.Media.Brushes.White,
                        Background = System.Windows.Media.Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        TextAlignment = TextAlignment.Center
                    };

                    int opIdx = o - 1;
                    txt.LostFocus += (s, ev) =>
                    {
                        if (opIdx >= 0 && opIdx < _operatorNames.Count)
                        {
                            _operatorNames[opIdx] = txt.Text;
                        }
                    };

                    var operatorCell = new Border
                    {
                        BorderBrush = System.Windows.Media.Brushes.White,
                        BorderThickness = new Thickness(1, 1, 1, 1),
                        Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E3A8A")),
                        Child = txt
                    };
                    Grid.SetRow(operatorCell, 0);
                    Grid.SetColumn(operatorCell, attrGridColOffset);
                    Grid.SetColumnSpan(operatorCell, trials);
                    HeaderGrid.Children.Add(operatorCell);

                    for (int t = 1; t <= trials; t++)
                    {
                        var trialCell = new Border
                        {
                            BorderBrush = System.Windows.Media.Brushes.LightGray,
                            BorderThickness = new Thickness(0, 0, 1, 1),
                            Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#3B6CC5")),
                            Child = new TextBlock
                            {
                                Text = $"Trial {t}",
                                Foreground = System.Windows.Media.Brushes.White,
                                FontSize = 10,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        };
                        Grid.SetRow(trialCell, 1);
                        Grid.SetColumn(trialCell, attrGridColOffset + t - 1);
                        HeaderGrid.Children.Add(trialCell);
                    }

                    attrGridColOffset += trials;
                }

                if (DataGridTemplate.Columns.Count > 0)
                {
                    DataGridTemplate.Columns[0].Width = new DataGridLength(attrPartColWidth);
                    if (DataGridTemplate.Columns.Count > 1)
                        DataGridTemplate.Columns[1].Width = new DataGridLength(attrRefColWidth);

                    int colIdx = 2;
                    for (int o = 1; o <= operators; o++)
                    {
                        for (int t = 1; t <= trials; t++)
                        {
                            if (colIdx < DataGridTemplate.Columns.Count)
                            {
                                DataGridTemplate.Columns[colIdx].Width = new DataGridLength(attrTrialColWidth);
                                colIdx++;
                            }
                        }
                    }
                }

                DataGridTemplate.HeadersVisibility = DataGridHeadersVisibility.None;
                return;
            }

            // Column widths: first column (Part) + for each operator: trials + 1 (Range)
            int totalDataCols = operators * (trials + 1); // trials + Range per operator
            double partColWidth = 65;
            double trialColWidth = 72;
            double rangeColWidth = 60;

            HeaderGrid.Children.Clear();
            HeaderGrid.RowDefinitions.Clear();
            HeaderGrid.ColumnDefinitions.Clear();

            // Define rows: Row0=Operator, Row1=Trial/Range
            HeaderGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            HeaderGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });

            // Part label column
            HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(partColWidth) });
            // Data columns
            for (int o = 1; o <= operators; o++)
                for (int c = 0; c <= trials; c++) // trials + 1 Range
                    HeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c < trials ? trialColWidth : rangeColWidth) });

            // Row 0 empty cell for "Parts" column
            var emptyCell = new Border
            {
                BorderBrush = System.Windows.Media.Brushes.LightGray,
                BorderThickness = new Thickness(0, 0, 1, 1),
                Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E3A8A"))
            };
            Grid.SetRow(emptyCell, 0); Grid.SetColumn(emptyCell, 0); Grid.SetRowSpan(emptyCell, 2);
            HeaderGrid.Children.Add(emptyCell);

            // Row 0: Operator#N spanning (trials + 1) columns per operator
            int gridColOffset = 1;
            for (int o = 1; o <= operators; o++)
            {
                string initialName = (o - 1 < _operatorNames.Count) ? _operatorNames[o - 1] : $"Operator#{o}";
                var txt = new TextBox
                {
                    Text = initialName,
                    Foreground = System.Windows.Media.Brushes.White,
                    Background = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    FontWeight = FontWeights.Bold,
                    FontSize = 11,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                };
                int opIdx = o - 1;
                txt.LostFocus += (s, ev) =>
                {
                    if (opIdx >= 0 && opIdx < _operatorNames.Count)
                    {
                        _operatorNames[opIdx] = txt.Text;
                    }
                };

                var operatorCell = new Border
                {
                    BorderBrush = System.Windows.Media.Brushes.White,
                    BorderThickness = new Thickness(1, 1, 1, 1),
                    Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E3A8A")),
                    Child = txt
                };
                Grid.SetRow(operatorCell, 0);
                Grid.SetColumn(operatorCell, gridColOffset);
                Grid.SetColumnSpan(operatorCell, trials + 1);
                HeaderGrid.Children.Add(operatorCell);

                // Row 1: Trial 1, Trial 2, ... Trial N, Range
                for (int t = 1; t <= trials; t++)
                {
                    var trialCell = new Border
                    {
                        BorderBrush = System.Windows.Media.Brushes.LightGray,
                        BorderThickness = new Thickness(0, 0, 1, 1),
                        Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#3B6CC5")),
                        Child = new TextBlock
                        {
                            Text = $"Trial {t}",
                            Foreground = System.Windows.Media.Brushes.White,
                            FontSize = 10,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    Grid.SetRow(trialCell, 1);
                    Grid.SetColumn(trialCell, gridColOffset + t - 1);
                    HeaderGrid.Children.Add(trialCell);
                }
                // Range column header
                var rangeCell = new Border
                {
                    BorderBrush = System.Windows.Media.Brushes.LightGray,
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#3B6CC5")),
                    Child = new TextBlock
                    {
                        Text = "Range",
                        Foreground = System.Windows.Media.Brushes.White,
                        FontSize = 10,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Grid.SetRow(rangeCell, 1);
                Grid.SetColumn(rangeCell, gridColOffset + trials);
                HeaderGrid.Children.Add(rangeCell);

                gridColOffset += trials + 1;
            }

            // Sync DataGridTemplate column widths to match HeaderGrid
            if (DataGridTemplate.Columns.Count > 0)
            {
                DataGridTemplate.Columns[0].Width = new DataGridLength(partColWidth);
                int colIdx = 1;
                for (int o = 1; o <= operators; o++)
                {
                    for (int c = 0; c <= trials; c++)
                    {
                        if (colIdx < DataGridTemplate.Columns.Count)
                        {
                            DataGridTemplate.Columns[colIdx].Width = new DataGridLength(c < trials ? trialColWidth : rangeColWidth);
                            colIdx++;
                        }
                    }
                }
            }

            // Hide default DataGrid column headers to avoid duplication
            DataGridTemplate.HeadersVisibility = DataGridHeadersVisibility.None;
        }

        // ── Drag-to-scroll ──────────────────────────────────────────────────────

        private void DataScrollViewer_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource != null)
            {
                var dep = e.OriginalSource as DependencyObject;
                while (dep != null && dep != DataScrollViewer)
                {
                    if (dep is System.Windows.Controls.Primitives.DataGridColumnHeader ||
                        dep is System.Windows.Controls.Primitives.ScrollBar ||
                        dep is System.Windows.Controls.Primitives.Thumb ||
                        dep is TextBox ||
                        dep == HeaderGrid)
                    {
                        return;
                    }
                    if (dep is Visual || dep is System.Windows.Media.Media3D.Visual3D)
                    {
                        dep = VisualTreeHelper.GetParent(dep);
                    }
                    else if (dep is FrameworkContentElement fce)
                    {
                        dep = fce.Parent;
                    }
                    else
                    {
                        dep = LogicalTreeHelper.GetParent(dep);
                    }
                }
            }

            if (e.ChangedButton == MouseButton.Left)
            {
                _isDragArmed    = true;
                _isDragging     = false;
                _dragStartPoint = e.GetPosition(DataScrollViewer);
                _dragScrollH    = DataScrollViewer.HorizontalOffset;
                _dragScrollV    = DataScrollViewer.VerticalOffset;
            }
        }

        private void DataScrollViewer_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragArmed || e.LeftButton != MouseButtonState.Pressed)
            {
                _edgeScrollTimer?.Stop();
                return;
            }

            var current = e.GetPosition(DataScrollViewer);
            double dx = _dragStartPoint.X - current.X;
            double dy = _dragStartPoint.Y - current.Y;

            // Engage drag only after a 5-pixel threshold to preserve normal cell clicks
            if (!_isDragging && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5))
            {
                _isDragging = true;
                DataScrollViewer.CaptureMouse();
                DataScrollViewer.Cursor = Cursors.Hand;
            }

            if (_isDragging)
            {
                DataScrollViewer.ScrollToHorizontalOffset(_dragScrollH + dx);
                DataScrollViewer.ScrollToVerticalOffset(_dragScrollV + dy);
                e.Handled = true;

                // Check for edge auto-scrolling
                CheckEdgeScroll(current);
            }
        }

        private void CheckEdgeScroll(System.Windows.Point mousePos)
        {
            if (_edgeScrollTimer == null) return;

            double tolerance = 30; // pixels from edge
            double scrollSpeed = 15; // pixels per tick

            _scrollDirX = 0;
            _scrollDirY = 0;

            if (mousePos.X < tolerance)
            {
                _scrollDirX = -scrollSpeed;
            }
            else if (mousePos.X > DataScrollViewer.ViewportWidth - tolerance)
            {
                _scrollDirX = scrollSpeed;
            }

            if (mousePos.Y < tolerance)
            {
                _scrollDirY = -scrollSpeed;
            }
            else if (mousePos.Y > DataScrollViewer.ViewportHeight - tolerance)
            {
                _scrollDirY = scrollSpeed;
            }

            if (_scrollDirX != 0 || _scrollDirY != 0)
            {
                if (!_edgeScrollTimer.IsEnabled)
                    _edgeScrollTimer.Start();
            }
            else
            {
                _edgeScrollTimer.Stop();
            }
        }

        private void EdgeScrollTimer_Tick(object? sender, EventArgs e)
        {
            if (System.Windows.Input.Mouse.LeftButton != MouseButtonState.Pressed)
            {
                _edgeScrollTimer?.Stop();
                return;
            }

            double nextH = DataScrollViewer.HorizontalOffset + _scrollDirX;
            double nextV = DataScrollViewer.VerticalOffset + _scrollDirY;

            DataScrollViewer.ScrollToHorizontalOffset(nextH);
            DataScrollViewer.ScrollToVerticalOffset(nextV);
        }

        private void DataScrollViewer_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            _edgeScrollTimer?.Stop();

            if (_isDragging)
            {
                DataScrollViewer.ReleaseMouseCapture();
                DataScrollViewer.Cursor = Cursors.Arrow;
                e.Handled = true; // Prevent accidental cell-edit trigger after a drag
            }

            _isDragArmed = false;
            _isDragging  = false;
        }

        // ── Preview table ───────────────────────────────────────────────────────



        private void ExportExcel_Click(object sender, RoutedEventArgs e)
        {
            if (_dataTable == null)
            {
                MessageBox.Show("Please generate a template first.");
                return;
            }

            var saveFileDialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Excel Worksheets (*.xlsx)|*.xlsx",
                FileName = $"{_studyType.Replace(" ", "_")}_Template.xlsx"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    MsaExcelService.ExportTemplate(saveFileDialog.FileName, _studyType, _dataTable);
                    MessageBox.Show("Template exported successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Export failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ImportExcel_Click(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Excel Worksheets (*.xlsx)|*.xlsx"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                try
                {
                    var result = MsaExcelService.ImportTemplate(openFileDialog.FileName, _studyType);
                    _operatorNames.Clear();
                    _operatorNames.AddRange(result.operatorNames);

                    _dataTable = result.tempTable;

                    // Sync UI parameter boxes with imported template structure
                    if (_studyType == "Linearity & Bias Study")
                    {
                        PartCountBox.Text = (_dataTable.Columns.Count - 1).ToString();
                        TrialCountBox.Text = result.maxTrial.ToString();
                    }
                    else if (_studyType == "Stability Study")
                    {
                        // No parameter boxes to sync
                    }
                    else if (_studyType == "Attribute Agreement")
                    {
                        OperatorCountBox.Text = result.maxOp.ToString();
                        PartCountBox.Text = _dataTable.Rows.Count.ToString();
                        TrialCountBox.Text = result.maxTrial.ToString();
                        // Re-generate Appraisers list configuration items
                        UpdateAppraisersConfigList();
                    }
                    else // Gage R&R
                    {
                        OperatorCountBox.Text = result.maxOp.ToString();
                        PartCountBox.Text = (_dataTable.Rows.Count - 2).ToString(); // Exclude Median & Mean rows
                        TrialCountBox.Text = result.maxTrial.ToString();
                    }

                    DataGridTemplate.ItemsSource = _dataTable.DefaultView;
                    DataGridTemplate.CellEditEnding -= DataGridTemplate_CellEditEnding;
                    DataGridTemplate.CellEditEnding += DataGridTemplate_CellEditEnding;

                    // Automatically compute Ranges, Medians, and Means in the input grid
                    PerformCalculations();

                    if (_studyType != "Linearity & Bias Study" && _studyType != "Stability Study")
                    {
                        Dispatcher.BeginInvoke(new Action(() => {
                            BuildCustomHeaders(result.maxOp, result.maxTrial);
                        }), System.Windows.Threading.DispatcherPriority.Loaded);
                    }

                    ResultCard.Visibility = Visibility.Collapsed;

                    MessageBox.Show("นำเข้าข้อมูลเรียบร้อยแล้ว กรุณากดปุ่ม 'Calculate Results' เพื่อคำนวณผลลัพธ์และแสดงกราฟ (Data imported successfully! Please click 'Calculate Results' to compute.)", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Import failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private dynamic PerformCalculations()
        {
            if (_dataTable == null)
                throw new InvalidOperationException("No template or data loaded.");

            int operators = 0;
            int parts = 0;
            int trials = 0;

            if (_studyType == "Linearity & Bias Study")
            {
                int.TryParse(PartCountBox.Text, out parts);
                int.TryParse(TrialCountBox.Text, out trials);
            }
            else if (_studyType == "Stability Study")
            {
                int.TryParse(PartCountBox.Text, out parts);
                int.TryParse(TrialCountBox.Text, out trials);
            }
            else
            {
                int.TryParse(OperatorCountBox.Text, out operators);
                int.TryParse(PartCountBox.Text, out parts);
                int.TryParse(TrialCountBox.Text, out trials);
            }

            return MsaCalculator.PerformCalculations(_dataTable, _studyType, operators, parts, trials, _operatorNames);
        }

        private void Calculate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_studyType == "Linearity & Bias Study" || _studyType == "Gage R&R (Xbar-R)" || _studyType == "Gage R&R (ANOVA)")
                {
                    var specTypeItem = SpecTypeBox.SelectedItem as ComboBoxItem;
                    string specType = specTypeItem?.Content?.ToString() ?? "Two-sided";

                    if (specType.Contains("One-sided") || specType.Contains("One-side"))
                    {
                        if (!string.IsNullOrWhiteSpace(TargetBox.Text) && !string.IsNullOrWhiteSpace(MedianBox.Text))
                        {
                            MessageBox.Show("กรุณาเลือกใช้ Target(Optional) หรือ Process Median เพียงค่าเดียว", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }

                    double? usl = double.TryParse(UslBox.Text, out double u) ? u : (double?)null;
                    double? lsl = double.TryParse(LslBox.Text, out double l) ? l : (double?)null;
                    double? target = double.TryParse(TargetBox.Text, out double t) ? t : (double?)null;
                    double? median = double.TryParse(MedianBox.Text, out double m) ? m : (double?)null;

                    if (usl.HasValue && lsl.HasValue && usl.Value < lsl.Value)
                    {
                        MessageBox.Show("การกำหนดค่า USL และ LSL ผิดพลาด ไม่สามารถคำนวณต่อได้", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    if (usl.HasValue)
                    {
                        if ((target.HasValue && usl.Value < target.Value) || (median.HasValue && usl.Value < median.Value))
                        {
                            MessageBox.Show("การกำหนดค่า USL และ Target (Optional) หรือ Process Median ผิดพลาด ไม่สามารถคำนวณต่อได้", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }

                    if (lsl.HasValue)
                    {
                        if ((target.HasValue && lsl.Value > target.Value) || (median.HasValue && lsl.Value > median.Value))
                        {
                            MessageBox.Show("การกำหนดค่า LSL และ Target (Optional) หรือ Process Median ผิดพลาด ไม่สามารถคำนวณต่อได้", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }
                }

                var summary = PerformCalculations();
                ResultCard.Visibility = Visibility.Visible;

                if (_studyType == "Linearity & Bias Study")
                {
                    double slope = Convert.ToDouble(summary["Slope"]);
                    double intercept = Convert.ToDouble(summary["Intercept"]);
                    double rSquared = Convert.ToDouble(summary["RSquared"]);
                    double s = Convert.ToDouble(summary["StandardDeviationRepeatability"]);
                    double tSlope = Convert.ToDouble(summary["tSlope"]);
                    double tIntercept = Convert.ToDouble(summary["tIntercept"]);
                    double pSlope = Convert.ToDouble(summary["pSlope"]);
                    double pIntercept = Convert.ToDouble(summary["pIntercept"]);
                    double tCritical = Convert.ToDouble(summary["tCritical"]);

                    // Parse tolerance based on Spec Type (Two-sided vs. One-sided) and Target / Process Median
                    double tolerance = 0;
                    var specTypeItem = SpecTypeBox.SelectedItem as ComboBoxItem;
                    string specType = specTypeItem?.Content?.ToString() ?? "Two-sided";

                    if (specType == "Two-sided" || specType == "Two-side")
                    {
                        if (double.TryParse(UslBox.Text, out double usl) && double.TryParse(LslBox.Text, out double lsl))
                        {
                            tolerance = usl - lsl;
                        }
                    }
                    else if (specType.Contains("Upper") || specType.Contains("USL"))
                    {
                        if (double.TryParse(UslBox.Text, out double usl))
                        {
                            double refVal = 0;
                            if (double.TryParse(TargetBox.Text, out double target))
                            {
                                refVal = target;
                            }
                            else if (double.TryParse(MedianBox.Text, out double median))
                            {
                                refVal = median;
                            }

                            if (refVal != 0)
                            {
                                tolerance = 2.0 * Math.Abs(usl - refVal);
                            }
                        }
                    }
                    else if (specType.Contains("Lower") || specType.Contains("LSL"))
                    {
                        if (double.TryParse(LslBox.Text, out double lsl))
                        {
                            double refVal = 0;
                            if (double.TryParse(TargetBox.Text, out double target))
                            {
                                refVal = target;
                            }
                            else if (double.TryParse(MedianBox.Text, out double median))
                            {
                                refVal = median;
                            }

                            if (refVal != 0)
                            {
                                tolerance = 2.0 * Math.Abs(refVal - lsl);
                            }
                        }
                    }

                    double EV = 6.0 * s;
                    string percentEVStr = "-";
                    string evAcceptableStr = "-";
                    string specToleranceStr = "-";
                    string totalVarStr = "-";

                    if (tolerance > 0)
                    {
                        double percentEV = (EV / tolerance) * 100.0;
                        percentEVStr = $"{percentEV:F3}%";
                        evAcceptableStr = percentEV <= 10.0 ? "Acceptable" : (percentEV <= 30.0 ? "Conditionally Acceptable" : "Not Acceptable");
                        specToleranceStr = $"{tolerance:F3}";
                        totalVarStr = $"{(tolerance / 6.0):F3}";
                    }

                    // Check if all parts passed bias
                    bool allBiasPass = true;
                    if (_dataTable != null)
                    {
                        foreach (DataRow row in _dataTable.Rows)
                        {
                            if (row["Trials"]?.ToString() == "Bias Results")
                            {
                                for (int p = 1; p <= (_dataTable.Columns.Count - 1); p++)
                                {
                                    if (row[$"{p}"]?.ToString() == "Fail")
                                    {
                                        allBiasPass = false;
                                        break;
                                    }
                                }
                                break;
                            }
                        }
                    }

                    string biasAnalysisResult = allBiasPass ? "Acceptable" : "Not Acceptable";
                    string linearityAnalysisResult = (pSlope > 0.05 && pIntercept > 0.05) ? "Acceptable" : "Not Acceptable";

                    // Format all outputs to 3 decimal places (F3)
                    TxtInterceptCoef.Text = $"{intercept:F3}";
                    TxtInterceptTStat.Text = $"{Math.Abs(tIntercept):F3}";
                    TxtInterceptTCrit.Text = $"{tCritical:F3}";
                    TxtInterceptPVal.Text = $"{pIntercept:F3}";
                    if (pIntercept < 0.05)
                    {
                        BorderInterceptPVal.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2")); // light red
                        TxtInterceptPVal.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B")); // dark red
                    }
                    else
                    {
                        BorderInterceptPVal.Background = Brushes.White;
                        TxtInterceptPVal.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")); // default dark grey
                    }

                    TxtSlopeCoef.Text = $"{slope:F3}";
                    TxtSlopeTStat.Text = $"{Math.Abs(tSlope):F3}";
                    TxtSlopeTCrit.Text = $"{tCritical:F3}";
                    TxtSlopePVal.Text = $"{pSlope:F3}";
                    if (pSlope < 0.05)
                    {
                        BorderSlopePVal.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2")); // light red
                        TxtSlopePVal.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B")); // dark red
                    }
                    else
                    {
                        BorderSlopePVal.Background = Brushes.White;
                        TxtSlopePVal.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")); // default dark grey
                    }

                    TxtRSquared.Text = $"{rSquared:F3}";

                    TxtRepeatStdDev.Text = $"{s:F3}";
                    TxtSpecTolerance.Text = specToleranceStr;
                    TxtTotalVar.Text = totalVarStr;
                    TxtPercentEV.Text = percentEVStr;

                    // Set acceptance status border backgrounds & foregrounds
                    SetAcceptanceStatus(BorderAcceptEv, TxtAcceptEv, evAcceptableStr);
                    SetAcceptanceStatus(BorderAcceptBias, TxtAcceptBias, biasAnalysisResult);
                    SetAcceptanceStatus(BorderAcceptLinearity, TxtAcceptLinearity, linearityAnalysisResult);

                    // Show/Hide grids & charts
                    ResultSummaryText.Visibility = Visibility.Collapsed;
                    AnovaTableCard.Visibility = Visibility.Collapsed;
                    GrrChartsGrid.Visibility = Visibility.Collapsed;
                    GrrStatsGrid.Visibility = Visibility.Collapsed;

                    LinearityReportGrid.Visibility = Visibility.Visible;
                    LinearityEvGrid.Visibility = Visibility.Visible;
                    LinearityAcceptGrid.Visibility = Visibility.Visible;
                    LinearityPlotCard.Visibility = Visibility.Visible;

                    DrawInlineCharts();
                    DataGridTemplate.Items.Refresh();
                }
                else if (_studyType == "Stability Study")
                {
                    if (_dataTable == null) return;

                    // Hide Linearity & GRR UI elements
                    LinearityReportGrid.Visibility = Visibility.Collapsed;
                    LinearityEvGrid.Visibility = Visibility.Collapsed;
                    LinearityAcceptGrid.Visibility = Visibility.Collapsed;
                    LinearityPlotCard.Visibility = Visibility.Collapsed;

                    ResultSummaryText.Visibility = Visibility.Collapsed;
                    AnovaTableCard.Visibility = Visibility.Collapsed;
                    GrrChartsGrid.Visibility = Visibility.Collapsed;
                    GrrStatsGrid.Visibility = Visibility.Collapsed;

                    // Show Stability UI elements
                    StabilityChartsGrid.Visibility = Visibility.Visible;
                    StabilityResultCard.Visibility = Visibility.Visible;

                    RecalculateStability();
                }
                else if (_studyType == "Attribute Agreement")
                {
                    // Hide other UI sections
                    LinearityReportGrid.Visibility = Visibility.Collapsed;
                    LinearityEvGrid.Visibility = Visibility.Collapsed;
                    LinearityAcceptGrid.Visibility = Visibility.Collapsed;
                    LinearityPlotCard.Visibility = Visibility.Collapsed;
                    ResultSummaryText.Visibility = Visibility.Collapsed;
                    AnovaTableCard.Visibility = Visibility.Collapsed;
                    GrrChartsGrid.Visibility = Visibility.Collapsed;
                    GrrStatsGrid.Visibility = Visibility.Collapsed;

                    // Show Attribute MSA elements
                    AttributeReportPanel.Visibility = Visibility.Visible;
                    AttributeChartsGrid.Visibility = Visibility.Visible;

                    // Populate grids
                    var withinList = new List<AttributeAgreementItem>();
                    if (summary["WithinAppraiser"] is List<Dictionary<string, object>> list1)
                    {
                        foreach (var dict in list1)
                        {
                            withinList.Add(new AttributeAgreementItem
                            {
                                Appraiser = dict.ContainsKey("Appraiser") ? dict["Appraiser"]?.ToString() ?? "" : "",
                                Inspection = dict.ContainsKey("Inspection") ? Convert.ToInt32(dict["Inspection"]) : 0,
                                Match = dict.ContainsKey("Match") ? Convert.ToInt32(dict["Match"]) : 0,
                                Percent = dict.ContainsKey("Percent") ? Convert.ToDouble(dict["Percent"]) : 0.0
                            });
                        }
                    }
                    AttributeWithinGrid.ItemsSource = withinList;

                    var withinRefList = new List<AttributeAgreementItem>();
                    if (summary["WithinAppraiserRef"] is List<Dictionary<string, object>> list2)
                    {
                        foreach (var dict in list2)
                        {
                            withinRefList.Add(new AttributeAgreementItem
                            {
                                Appraiser = dict.ContainsKey("Appraiser") ? dict["Appraiser"]?.ToString() ?? "" : "",
                                Inspection = dict.ContainsKey("Inspection") ? Convert.ToInt32(dict["Inspection"]) : 0,
                                Match = dict.ContainsKey("Match") ? Convert.ToInt32(dict["Match"]) : 0,
                                Percent = dict.ContainsKey("Percent") ? Convert.ToDouble(dict["Percent"]) : 0.0
                            });
                        }
                    }
                    AttributeWithinRefGrid.ItemsSource = withinRefList;

                    var betweenList = new List<AttributeBetweenAgreementItem>
                    {
                        new AttributeBetweenAgreementItem
                        {
                            Type = "Agreement within and between appraisers",
                            Inspection = Convert.ToInt32(summary["BetweenAppraisersInspection"]),
                            Match = Convert.ToInt32(summary["BetweenAppraisersMatch"]),
                            Percent = Convert.ToDouble(summary["BetweenAppraisersPct"])
                        },
                        new AttributeBetweenAgreementItem
                        {
                            Type = "Agreement within and between appraisers and reference",
                            Inspection = Convert.ToInt32(summary["BetweenAppraisersRefInspection"]),
                            Match = Convert.ToInt32(summary["BetweenAppraisersRefMatch"]),
                            Percent = Convert.ToDouble(summary["BetweenAppraisersRefPct"])
                        }
                    };
                    AttributeBetweenGrid.ItemsSource = betweenList;

                    var kappaBetweenList = new List<KappaItem>();
                    if (summary["KappaBetween"] is List<Dictionary<string, object>> list3)
                    {
                        foreach (var dict in list3)
                        {
                            kappaBetweenList.Add(new KappaItem
                            {
                                Between = dict.ContainsKey("Between") ? dict["Between"]?.ToString() ?? "" : "",
                                Kappa = dict.ContainsKey("Kappa") ? Convert.ToDouble(dict["Kappa"]) : 0.0,
                                Result = dict.ContainsKey("Result") ? dict["Result"]?.ToString() ?? "" : ""
                            });
                        }
                    }
                    AttributeKappaBetweenGrid.ItemsSource = kappaBetweenList;

                    var kappaRefList = new List<KappaItem>();
                    if (summary["KappaRef"] is List<Dictionary<string, object>> list4)
                    {
                        foreach (var dict in list4)
                        {
                            kappaRefList.Add(new KappaItem
                            {
                                Between = dict.ContainsKey("Between") ? dict["Between"]?.ToString() ?? "" : "",
                                Kappa = dict.ContainsKey("Kappa") ? Convert.ToDouble(dict["Kappa"]) : 0.0,
                                Result = dict.ContainsKey("Result") ? dict["Result"]?.ToString() ?? "" : ""
                            });
                        }
                    }
                    AttributeKappaRefGrid.ItemsSource = kappaRefList;

                    var effectivenessList = new List<EffectivenessItem>();
                    if (summary["EffectivenessList"] is List<Dictionary<string, object>> list5)
                    {
                        foreach (var dict in list5)
                        {
                            effectivenessList.Add(new EffectivenessItem
                            {
                                Appraiser = dict.ContainsKey("Appraiser") ? dict["Appraiser"]?.ToString() ?? "" : "",
                                GoodCorrect = dict.ContainsKey("GoodCorrect") ? Convert.ToInt32(dict["GoodCorrect"]) : 0,
                                BadCorrect = dict.ContainsKey("BadCorrect") ? Convert.ToInt32(dict["BadCorrect"]) : 0,
                                TotalCorrect = dict.ContainsKey("TotalCorrect") ? Convert.ToInt32(dict["TotalCorrect"]) : 0,
                                Miss = dict.ContainsKey("Miss") ? Convert.ToInt32(dict["Miss"]) : 0,
                                FalseAlarms = dict.ContainsKey("FalseAlarms") ? Convert.ToInt32(dict["FalseAlarms"]) : 0,
                                GrandTotal = dict.ContainsKey("GrandTotal") ? Convert.ToInt32(dict["GrandTotal"]) : 0,
                                Effectiveness = dict.ContainsKey("Effectiveness") ? Convert.ToDouble(dict["Effectiveness"]) : 0.0,
                                MissRate = dict.ContainsKey("MissRate") ? Convert.ToDouble(dict["MissRate"]) : 0.0,
                                FalseAlarmRate = dict.ContainsKey("FalseAlarmRate") ? Convert.ToDouble(dict["FalseAlarmRate"]) : 0.0,
                                EffectivenessResult = dict.ContainsKey("EffectivenessResult") ? dict["EffectivenessResult"]?.ToString() ?? "" : "",
                                MissResult = dict.ContainsKey("MissResult") ? dict["MissResult"]?.ToString() ?? "" : "",
                                FalseAlarmResult = dict.ContainsKey("FalseAlarmResult") ? dict["FalseAlarmResult"]?.ToString() ?? "" : ""
                            });
                        }
                    }
                    AttributeEffectivenessGrid.ItemsSource = effectivenessList;
                    AttributeEffectivenessSummaryGrid.ItemsSource = effectivenessList;

                    DrawInlineCharts();
                }
                else
                {
                    // Hide Linearity UI elements
                    LinearityReportGrid.Visibility = Visibility.Collapsed;
                    LinearityEvGrid.Visibility = Visibility.Collapsed;
                    LinearityAcceptGrid.Visibility = Visibility.Collapsed;
                    LinearityPlotCard.Visibility = Visibility.Collapsed;

                    // Show GRR UI elements
                    ResultSummaryText.Visibility = Visibility.Visible;
                    GrrChartsGrid.Visibility = Visibility.Visible;
                    GrrStatsGrid.Visibility = Visibility.Visible;
                    double varRepeat = Convert.ToDouble(summary["VarRepeat"]);
                    double varReprod = Convert.ToDouble(summary["VarReprod"]);
                    double varInteraction = Convert.ToDouble(summary["VarInteraction"]);
                    double varGRR    = Convert.ToDouble(summary["VarGRR"]);
                    double varPart   = Convert.ToDouble(summary["VarPart"]);
                    double varTotal  = Convert.ToDouble(summary["VarTotal"]);
                    double percentStudyVar = varTotal > 0 ? (Math.Sqrt(varGRR) / Math.Sqrt(varTotal)) * 100 : 0;

                    ResultSummaryText.Text = $"Average Range (R_bar): {summary["Range"]:F4}\n" +
                                             $"%Study Var (GRR): {percentStudyVar:F2}%";

                    if (_studyType == "Gage R&R (ANOVA)")
                    {
                        AnovaTableCard.Visibility = Visibility.Visible;
                        if (summary.ContainsKey("AnovaRowsWith"))
                        {
                            AnovaGrid.ItemsSource = summary["AnovaRowsWith"] as List<AnovaRowItem>;
                        }
                    }
                    else
                    {
                        AnovaTableCard.Visibility = Visibility.Collapsed;
                    }

                    PopulateInlineTables(varRepeat, varReprod, varInteraction, varGRR, varPart, varTotal);
                    DrawInlineCharts();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error calculating results: " + ex.Message);
            }
        }

        private void PopulateInlineTables(double varRepeat, double varReprod, double varInteraction, double varGRR, double varPart, double varTotal)
        {
            double varOperator = 0.0;
            double varOpPartInteraction = 0.0;

            if (_studyType == "Gage R&R (ANOVA)")
            {
                varOperator = Convert.ToDouble(PerformCalculations()["VarOperator"]);
                varOpPartInteraction = varInteraction; // varInteraction is varOpPartInteraction in ANOVA
            }

            // VarComp Table
            var varCompList = new List<VarCompItem>
            {
                new VarCompItem { Source = "Total Gage R&R",    VarComp = varGRR,    PercentContribution = varTotal > 0 ? varGRR    / varTotal * 100 : 0 },
                new VarCompItem { Source = "  Repeatability",   VarComp = varRepeat, PercentContribution = varTotal > 0 ? varRepeat / varTotal * 100 : 0 },
                new VarCompItem { Source = "  Reproducibility", VarComp = varReprod, PercentContribution = varTotal > 0 ? varReprod / varTotal * 100 : 0 }
            };

            if (_studyType == "Gage R&R (ANOVA)")
            {
                varCompList.Add(new VarCompItem { Source = "    Operator", VarComp = varOperator, PercentContribution = varTotal > 0 ? varOperator / varTotal * 100 : 0 });
                varCompList.Add(new VarCompItem { Source = "    Operator*Part", VarComp = varOpPartInteraction, PercentContribution = varTotal > 0 ? varOpPartInteraction / varTotal * 100 : 0 });
            }

            varCompList.Add(new VarCompItem { Source = "Part-to-Part",       VarComp = varPart,   PercentContribution = varTotal > 0 ? varPart   / varTotal * 100 : 0 });
            varCompList.Add(new VarCompItem { Source = "Total Variation",   VarComp = varTotal,  PercentContribution = 100.00 });

            VarCompGrid.ItemsSource = varCompList;
            // Calculate Tolerance (Specification Range) based on inputs
            double tolerance = 0;
            bool hasTolerance = false;
            double? parsedUsl = double.TryParse(UslBox.Text, out double uVal) ? uVal : null;
            double? parsedLsl = double.TryParse(LslBox.Text, out double lVal) ? lVal : null;
            double? parsedTarget = double.TryParse(TargetBox.Text, out double tVal) ? tVal : null;
            double? parsedMedian = double.TryParse(MedianBox.Text, out double mVal) ? mVal : null;

            var specTypeItem = SpecTypeBox.SelectedItem as ComboBoxItem;
            string specType = specTypeItem?.Content.ToString() ?? "Two-sided";

            if (specType == "Two-sided")
            {
                if (parsedUsl.HasValue && parsedLsl.HasValue)
                {
                    tolerance = parsedUsl.Value - parsedLsl.Value;
                    hasTolerance = true;
                }
            }
            else if (specType == "One-sided Upper (USL)")
            {
                if (parsedUsl.HasValue)
                {
                    if (parsedTarget.HasValue)
                    {
                        tolerance = 2.0 * (parsedUsl.Value - parsedTarget.Value);
                        hasTolerance = true;
                    }
                    else if (parsedMedian.HasValue)
                    {
                        tolerance = 2.0 * (parsedUsl.Value - parsedMedian.Value);
                        hasTolerance = true;
                    }
                }
            }
            else if (specType == "One-sided Lower (LSL)")
            {
                if (parsedLsl.HasValue)
                {
                    if (parsedTarget.HasValue)
                    {
                        tolerance = 2.0 * (parsedTarget.Value - parsedLsl.Value);
                        hasTolerance = true;
                    }
                    else if (parsedMedian.HasValue)
                    {
                        tolerance = 2.0 * (parsedMedian.Value - parsedLsl.Value);
                        hasTolerance = true;
                    }
                }
            }

            _hasTolerance = hasTolerance && tolerance > 0;
            if (PercentToleranceColumn != null)
            {
                PercentToleranceColumn.Visibility = _hasTolerance ? Visibility.Visible : Visibility.Collapsed;
            }

            // Study Var Table  (6 * SD)
            double grrSD        = Math.Sqrt(varGRR);
            double repeatSD     = Math.Sqrt(varRepeat);
            double reprodSD     = Math.Sqrt(varReprod);
            double operatorSD   = Math.Sqrt(varOperator);
            double interactionSD = Math.Sqrt(varOpPartInteraction);
            double partToPartSD = Math.Sqrt(varPart);
            double totalSD      = Math.Sqrt(varTotal);
            double k = 6.0;

            var studyVarList = new List<StudyVarItem>
            {
                new StudyVarItem 
                { 
                    Source = "Total Gage R&R",    
                    StdDev = grrSD,        
                    StudyVar = k * grrSD,        
                    PercentStudyVar = totalSD > 0 ? grrSD / totalSD * 100 : 0,
                    PercentTolerance = (hasTolerance && tolerance > 0) ? (k * grrSD / tolerance) * 100 : 0
                },
                new StudyVarItem 
                { 
                    Source = "  Repeatability",   
                    StdDev = repeatSD,     
                    StudyVar = k * repeatSD,     
                    PercentStudyVar = totalSD > 0 ? repeatSD / totalSD * 100 : 0,
                    PercentTolerance = (hasTolerance && tolerance > 0) ? (k * repeatSD / tolerance) * 100 : 0
                },
                new StudyVarItem 
                { 
                    Source = "  Reproducibility", 
                    StdDev = reprodSD,     
                    StudyVar = k * reprodSD,     
                    PercentStudyVar = totalSD > 0 ? reprodSD / totalSD * 100 : 0,
                    PercentTolerance = (hasTolerance && tolerance > 0) ? (k * reprodSD / tolerance) * 100 : 0
                }
            };

            if (_studyType == "Gage R&R (ANOVA)")
            {
                studyVarList.Add(new StudyVarItem 
                { 
                    Source = "    Operator", 
                    StdDev = operatorSD, 
                    StudyVar = k * operatorSD, 
                    PercentStudyVar = totalSD > 0 ? operatorSD / totalSD * 100 : 0,
                    PercentTolerance = (hasTolerance && tolerance > 0) ? (k * operatorSD / tolerance) * 100 : 0
                });
                studyVarList.Add(new StudyVarItem 
                { 
                    Source = "    Operator*Part", 
                    StdDev = interactionSD, 
                    StudyVar = k * interactionSD, 
                    PercentStudyVar = totalSD > 0 ? interactionSD / totalSD * 100 : 0,
                    PercentTolerance = (hasTolerance && tolerance > 0) ? (k * interactionSD / tolerance) * 100 : 0
                });
            }

            studyVarList.Add(new StudyVarItem 
            { 
                Source = "Part-to-Part",       
                StdDev = partToPartSD, 
                StudyVar = k * partToPartSD, 
                PercentStudyVar = totalSD > 0 ? partToPartSD / totalSD * 100 : 0,
                PercentTolerance = (hasTolerance && tolerance > 0) ? (k * partToPartSD / tolerance) * 100 : 0
            });
            studyVarList.Add(new StudyVarItem 
            { 
                Source = "Total Variation",   
                StdDev = totalSD,      
                StudyVar = k * totalSD,      
                PercentStudyVar = 100.00,
                PercentTolerance = (hasTolerance && tolerance > 0) ? (k * totalSD / tolerance) * 100 : 0
            });

            StudyVarGrid.ItemsSource = studyVarList;
            // ndc = 1.41 * (σ_part / σ_GRR)
            int ndc = grrSD > 0 ? Math.Max(1, (int)(1.41 * (partToPartSD / grrSD))) : 1;
            NdvsText.Text = $"Number of Distinct Categories (ndc) = {ndc}";

            // ndc evaluation
            if (ndc >= 5)
            {
                NdcEvalText.Text = "Capable";
                NdcEvalBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D1FAE5"));
                NdcEvalText.Foreground   = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#065F46"));
            }
            else
            {
                NdcEvalText.Text = "Not Capable";
                NdcEvalBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2"));
                NdcEvalText.Foreground   = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B"));
            }

            // GRR evaluation uses %Tolerance of Total Gage R&R if tolerance is present (hasTolerance is true and tolerance > 0), otherwise %Study Var
            double percentStudyVar = totalSD > 0 ? grrSD / totalSD * 100 : 0;
            double evaluationValue = percentStudyVar;
            if (hasTolerance && tolerance > 0)
            {
                evaluationValue = (k * grrSD / tolerance) * 100;
            }

            if (evaluationValue <= 10)
            {
                GrrEvalText.Text = "Capable";
                GrrEvalBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D1FAE5"));
                GrrEvalText.Foreground   = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#065F46"));
            }
            else if (evaluationValue <= 30)
            {
                GrrEvalText.Text = "Marginal";
                GrrEvalBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF3C7"));
                GrrEvalText.Foreground   = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#92400E"));
            }
            else
            {
                GrrEvalText.Text = "Not Capable";
                GrrEvalBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2"));
                GrrEvalText.Foreground   = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B"));
            }
        }

        private void DrawAttributeMsaCharts()
        {
            if (_dataTable == null || _dataTable.Rows.Count == 0) return;

            DrawAttributePartChart();
            DrawAttributeRaterChart();
        }

        private void DrawAttributePartChart()
        {
            var dt = _dataTable;
            if (dt == null) return;

            double paddingX = 50;
            double paddingY = 30;
            double w = AttributePartCanvas.ActualWidth;
            double h = AttributePartCanvas.ActualHeight;
            if (w == 0) w = 800;
            if (h == 0) h = 220;

            double graphW = w - paddingX - 20;
            double graphH = h - 2 * paddingY;

            for (int pct = 0; pct <= 100; pct += 20)
            {
                double y = paddingY + graphH - (pct / 100.0 * graphH);
                var line = new Line { X1 = paddingX, Y1 = y, X2 = w - 20, Y2 = y, Stroke = System.Windows.Media.Brushes.LightGray, StrokeThickness = 0.5 };
                AttributePartCanvas.Children.Add(line);

                var lbl = new TextBlock { Text = $"{pct}", FontSize = 9, Foreground = System.Windows.Media.Brushes.Gray };
                Canvas.SetLeft(lbl, paddingX - 25);
                Canvas.SetTop(lbl, y - 6);
                AttributePartCanvas.Children.Add(lbl);
            }

            var xAxisLine = new Line { X1 = paddingX, Y1 = paddingY + graphH, X2 = w - 20, Y2 = paddingY + graphH, Stroke = System.Windows.Media.Brushes.DarkGray, StrokeThickness = 1 };
            AttributePartCanvas.Children.Add(xAxisLine);

            int partsCount = dt.Rows.Count;
            double stepX = graphW / Math.Max(1, partsCount - 1);

            var pointsList = new List<Point>();
            for (int i = 0; i < partsCount; i++)
            {
                var row = dt.Rows[i];
                bool agree = true;
                int firstVal = -1;

                int trials = 3;
                int.TryParse(TrialCountBox.Text, out trials);

                for (int o = 0; o < _operatorNames.Count; o++)
                {
                    string appName = _operatorNames[o];
                    for (int t = 1; t <= trials; t++)
                    {
                        string colName = $"{appName}_Trial {t}";
                        if (dt.Columns.Contains(colName) && row[colName] != DBNull.Value)
                        {
                            int val = Convert.ToInt32(row[colName]);
                            if (firstVal == -1) firstVal = val;
                            else if (val != firstVal) agree = false;
                        }
                    }
                }

                double x = paddingX + i * stepX;
                double y = agree ? paddingY : paddingY + graphH;
                pointsList.Add(new Point(x, y));

                if (partsCount <= 50 || i % 2 == 0)
                {
                    var lbl = new TextBlock { Text = $"{i + 1}", FontSize = 9, Foreground = System.Windows.Media.Brushes.Gray };
                    Canvas.SetLeft(lbl, x - 5);
                    Canvas.SetTop(lbl, paddingY + graphH + 5);
                    AttributePartCanvas.Children.Add(lbl);
                }
            }

            for (int i = 0; i < pointsList.Count; i++)
            {
                var p = pointsList[i];
                var ellipse = new Ellipse { Width = 6, Height = 6, Fill = System.Windows.Media.Brushes.RoyalBlue, Margin = new Thickness(-3, -3, 0, 0) };
                Canvas.SetLeft(ellipse, p.X);
                Canvas.SetTop(ellipse, p.Y);
                AttributePartCanvas.Children.Add(ellipse);

                if (i > 0)
                {
                    var prev = pointsList[i - 1];
                    var line = new Line { X1 = prev.X, Y1 = prev.Y, X2 = p.X, Y2 = p.Y, Stroke = System.Windows.Media.Brushes.RoyalBlue, StrokeThickness = 1 };
                    AttributePartCanvas.Children.Add(line);
                }
            }
        }

        private void DrawAttributeRaterChart()
        {
            var dt = _dataTable;
            if (dt == null) return;

            double paddingX = 60;
            double paddingY = 30;
            double w = AttributeRaterCanvas.ActualWidth;
            double h = AttributeRaterCanvas.ActualHeight;
            if (w == 0) w = 800;
            if (h == 0) h = 250;

            double graphW = w - paddingX - 40;
            double graphH = h - 2 * paddingY;

            double minYVal = 40;
            double maxYVal = 100;

            for (double val = minYVal; val <= maxYVal; val += 10)
            {
                double y = paddingY + graphH - ((val - minYVal) / (maxYVal - minYVal) * graphH);
                var line = new Line { X1 = paddingX, Y1 = y, X2 = w - 40, Y2 = y, Stroke = System.Windows.Media.Brushes.LightGray, StrokeThickness = 0.5 };
                AttributeRaterCanvas.Children.Add(line);

                var lbl = new TextBlock { Text = $"{val}", FontSize = 9, Foreground = System.Windows.Media.Brushes.Gray };
                Canvas.SetLeft(lbl, paddingX - 25);
                Canvas.SetTop(lbl, y - 6);
                AttributeRaterCanvas.Children.Add(lbl);
            }

            var xAxisLine = new Line { X1 = paddingX, Y1 = paddingY + graphH, X2 = w - 40, Y2 = paddingY + graphH, Stroke = System.Windows.Media.Brushes.DarkGray, StrokeThickness = 1 };
            AttributeRaterCanvas.Children.Add(xAxisLine);

            int opsCount = _operatorNames.Count;
            if (opsCount == 0) return;

            double stepX = graphW / Math.Max(1, opsCount + 1);

            int trials = 3;
            int.TryParse(TrialCountBox.Text, out trials);
            int parts = dt.Rows.Count;

            for (int o = 0; o < opsCount; o++)
            {
                string appName = _operatorNames[o];

                int selfMatchCount = 0;
                for (int p = 0; p < parts; p++)
                {
                    var row = dt.Rows[p];
                    bool selfAgreed = true;
                    int appFirstVal = -1;

                    for (int t = 1; t <= trials; t++)
                    {
                        string colName = $"{appName}_Trial {t}";
                        if (dt.Columns.Contains(colName) && row[colName] != DBNull.Value)
                        {
                            int val = Convert.ToInt32(row[colName]);
                            if (appFirstVal == -1) appFirstVal = val;
                            else if (val != appFirstVal) selfAgreed = false;
                        }
                    }
                    if (selfAgreed) selfMatchCount++;
                }

                double pctMatch = parts > 0 ? (double)selfMatchCount / parts * 100.0 : 0.0;

                double matchRatio = parts > 0 ? (double)selfMatchCount / parts : 0.0;
                double z = 1.96;
                double lowerLimit = (matchRatio + z*z/(2*parts) - z*Math.Sqrt((matchRatio*(1-matchRatio) + z*z/(4*parts))/parts)) / (1 + z*z/parts) * 100.0;
                double upperLimit = 100.0;

                double x = paddingX + (o + 1) * stepX;
                double yCenter = paddingY + graphH - ((pctMatch - minYVal) / (maxYVal - minYVal) * graphH);
                double yMin = paddingY + graphH - ((lowerLimit - minYVal) / (maxYVal - minYVal) * graphH);
                double yMax = paddingY + graphH - ((upperLimit - minYVal) / (maxYVal - minYVal) * graphH);

                var intervalLine = new Line { X1 = x, Y1 = yMin, X2 = x, Y2 = yMax, Stroke = System.Windows.Media.Brushes.RoyalBlue, StrokeThickness = 1.5 };
                AttributeRaterCanvas.Children.Add(intervalLine);

                var topTick = new Line { X1 = x - 5, Y1 = yMax, X2 = x + 5, Y2 = yMax, Stroke = System.Windows.Media.Brushes.RoyalBlue, StrokeThickness = 1.5 };
                var bottomTick = new Line { X1 = x - 5, Y1 = yMin, X2 = x + 5, Y2 = yMin, Stroke = System.Windows.Media.Brushes.RoyalBlue, StrokeThickness = 1.5 };
                AttributeRaterCanvas.Children.Add(topTick);
                AttributeRaterCanvas.Children.Add(bottomTick);

                var pointMarker = new TextBlock
                {
                    Text = "x",
                    Foreground = System.Windows.Media.Brushes.RoyalBlue,
                    FontWeight = FontWeights.Bold,
                    FontSize = 14,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(-5, -9, 0, 0)
                };
                Canvas.SetLeft(pointMarker, x);
                Canvas.SetTop(pointMarker, yCenter);
                AttributeRaterCanvas.Children.Add(pointMarker);

                var lbl = new TextBlock { Text = appName, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = System.Windows.Media.Brushes.DarkSlateGray };
                Canvas.SetLeft(lbl, x - 15);
                Canvas.SetTop(lbl, paddingY + graphH + 5);
                AttributeRaterCanvas.Children.Add(lbl);
            }
        }

        private void DrawInlineCharts()
        {
            if (_studyType == "Stability Study")
            {
                StabilityXbarCanvas.Children.Clear();
                StabilityRCanvas.Children.Clear();

                if (_dataTable != null && _dataTable.Rows.Count > 0)
                {
                    List<double> averages = new List<double>();
                    List<double> ranges = new List<double>();

                    foreach (DataRow row in _dataTable.Rows)
                    {
                        if (row["Average"] != DBNull.Value && row["Range"] != DBNull.Value &&
                            !string.IsNullOrEmpty(row["Average"].ToString()) && !string.IsNullOrEmpty(row["Range"].ToString()))
                        {
                            averages.Add(Convert.ToDouble(row["Average"]));
                            ranges.Add(Convert.ToDouble(row["Range"]));
                        }
                    }

                    int trials = 5;
                    int.TryParse(TrialCountBox.Text, out trials);
                    if (trials < 2) trials = 5;

                    double limitXbarbar = 0;
                    double limitRbar = 0;
                    double uclX = 0;
                    double lclX = 0;
                    double uclR = 0;
                    double lclR = 0;

                    double histXbarbar = 0;
                    double histRbar = 0;
                    int histTrials = 0;
                    bool hasHist = double.TryParse(HistXbarbarBox.Text, out histXbarbar) &&
                                   double.TryParse(HistRbarBox.Text, out histRbar) &&
                                   int.TryParse(HistTrialsBox.Text, out histTrials) &&
                                   histTrials >= 2 && histTrials <= 10;

                    if (hasHist)
                    {
                        double A2 = 0.577; double D3 = 0; double D4 = 2.114;
                        if (MsaConstants.SpcConstants.TryGetValue(5, out var f))
                        {
                            A2 = f.A2; D3 = f.D3; D4 = f.D4;
                        }
                        limitXbarbar = histXbarbar;
                        limitRbar = histRbar;
                        uclX = limitXbarbar + A2 * limitRbar;
                        lclX = limitXbarbar - A2 * limitRbar;
                        uclR = D4 * limitRbar;
                        lclR = D3 * limitRbar;
                    }
                    else
                    {
                        limitXbarbar = averages.Count > 0 ? averages.Average() : 0.0;
                        limitRbar = ranges.Count > 0 ? ranges.Average() : 0.0;

                        double A2 = 0.577; double D3 = 0; double D4 = 2.114;
                        if (MsaConstants.SpcConstants.TryGetValue(5, out var f))
                        {
                            A2 = f.A2; D3 = f.D3; D4 = f.D4;
                        }
                        uclX = limitXbarbar + A2 * limitRbar;
                        lclX = limitXbarbar - A2 * limitRbar;
                        uclR = D4 * limitRbar;
                        lclR = D3 * limitRbar;
                    }

                    List<double> clXList = new List<double>();
                    List<double> uclXList = new List<double>();
                    List<double> lclXList = new List<double>();
                    List<double> clRList = new List<double>();
                    List<double> uclRList = new List<double>();
                    List<double> lclRList = new List<double>();

                    foreach (DataRow row in _dataTable.Rows)
                    {
                        if (row["Subgroup_No"] == DBNull.Value) continue;

                        if (row["Average"] != DBNull.Value && row["Range"] != DBNull.Value &&
                            !string.IsNullOrEmpty(row["Average"].ToString()) && !string.IsNullOrEmpty(row["Range"].ToString()))
                        {
                            double activeClX = row.Table.Columns.Contains("CL_X") && row["CL_X"] != DBNull.Value ? Convert.ToDouble(row["CL_X"]) : limitXbarbar;
                            double activeUclX = row.Table.Columns.Contains("UCL_X") && row["UCL_X"] != DBNull.Value ? Convert.ToDouble(row["UCL_X"]) : uclX;
                            double activeLclX = row.Table.Columns.Contains("LCL_X") && row["LCL_X"] != DBNull.Value ? Convert.ToDouble(row["LCL_X"]) : lclX;
                            double activeClR = row.Table.Columns.Contains("CL_R") && row["CL_R"] != DBNull.Value ? Convert.ToDouble(row["CL_R"]) : limitRbar;
                            double activeUclR = row.Table.Columns.Contains("UCL_R") && row["UCL_R"] != DBNull.Value ? Convert.ToDouble(row["UCL_R"]) : uclR;
                            double activeLclR = row.Table.Columns.Contains("LCL_R") && row["LCL_R"] != DBNull.Value ? Convert.ToDouble(row["LCL_R"]) : lclR;

                            clXList.Add(activeClX);
                            uclXList.Add(activeUclX);
                            lclXList.Add(activeLclX);
                            clRList.Add(activeClR);
                            uclRList.Add(activeUclR);
                            lclRList.Add(activeLclR);
                        }
                    }

                    DrawStabilityChart(StabilityXbarCanvas, averages.ToArray(), clXList.ToArray(), uclXList.ToArray(), lclXList.ToArray(), "Average", true);
                    DrawStabilityChart(StabilityRCanvas, ranges.ToArray(), clRList.ToArray(), uclRList.ToArray(), lclRList.ToArray(), "Range", false);
                }
                return;
            }

            if (_studyType == "Attribute Agreement")
            {
                AttributePartCanvas.Children.Clear();
                AttributeRaterCanvas.Children.Clear();
                DrawAttributeMsaCharts();
                return;
            }

            if (_studyType == "Linearity & Bias Study")
            {
                LinearityCanvas.Children.Clear();
                DrawLinearityChart(LinearityCanvas);
                return;
            }

            // Clear existing elements in canvases
            VariationComponentsCanvas.Children.Clear();
            MeasurementByPartCanvas.Children.Clear();
            RChartCanvas.Children.Clear();
            MeasurementByOperatorCanvas.Children.Clear();
            XbarChartCanvas.Children.Clear();
            InteractionCanvas.Children.Clear();

            DrawVariationComponentsChart(VariationComponentsCanvas);

            // Dynamic control charts data
            if (_dataTable != null && _dataTable.Rows.Count > 0)
            {
                int operators = 3;
                int parts = 10;
                int trials = 3;

                int.TryParse(OperatorCountBox.Text, out operators);
                int.TryParse(PartCountBox.Text, out parts);
                int.TryParse(TrialCountBox.Text, out trials);

                List<double[]> partMeasurementsList = new List<double[]>();
                List<double> partAveragesList = new List<double>();
                for (int p = 0; p < parts; p++)
                {
                    List<double> ms = new List<double>();
                    for (int o = 1; o <= operators; o++)
                    {
                        for (int t = 1; t <= trials; t++)
                        {
                            string trialCol = $"Setup #{o}_Trial {t}";
                            if (_dataTable.Columns.Contains(trialCol))
                            {
                                ms.Add(Convert.ToDouble(_dataTable.Rows[p][trialCol]));
                            }
                        }
                    }
                    partMeasurementsList.Add(ms.ToArray());
                    partAveragesList.Add(ms.Count > 0 ? ms.Average() : 0.0);
                }

                List<double[]> opMeasurementsList = new List<double[]>();
                List<double> opAveragesList = new List<double>();
                for (int o = 1; o <= operators; o++)
                {
                    List<double> ms = new List<double>();
                    for (int p = 0; p < parts; p++)
                    {
                        for (int t = 1; t <= trials; t++)
                        {
                            string trialCol = $"Setup #{o}_Trial {t}";
                            if (_dataTable.Columns.Contains(trialCol))
                            {
                                ms.Add(Convert.ToDouble(_dataTable.Rows[p][trialCol]));
                            }
                        }
                    }
                    opMeasurementsList.Add(ms.ToArray());
                    opAveragesList.Add(ms.Count > 0 ? ms.Average() : 0.0);
                }

                // Call line & scatter charts with actual data
                DrawLineChart(MeasurementByPartCanvas, partMeasurementsList.ToArray(), partAveragesList.ToArray(), parts);
                DrawScatterChart(MeasurementByOperatorCanvas, opMeasurementsList.ToArray(), opAveragesList.ToArray(), _operatorNames.ToArray());

                List<double> rPoints = new List<double>();
                List<double> xbarPoints = new List<double>();

                for (int o = 1; o <= operators; o++)
                {
                    for (int p = 0; p < parts; p++)
                    {
                        if (p < _dataTable.Rows.Count)
                        {
                            string rangeCol = $"Setup #{o}_Range";
                            if (_dataTable.Columns.Contains(rangeCol))
                            {
                                rPoints.Add(Convert.ToDouble(_dataTable.Rows[p][rangeCol]));
                            }

                            double sum = 0;
                            int count = 0;
                            for (int t = 1; t <= trials; t++)
                            {
                                string trialCol = $"Setup #{o}_Trial {t}";
                                if (_dataTable.Columns.Contains(trialCol))
                                {
                                    sum += Convert.ToDouble(_dataTable.Rows[p][trialCol]);
                                    count++;
                                }
                            }
                            if (count > 0)
                            {
                                xbarPoints.Add(sum / count);
                            }
                        }
                    }
                }

                // Compute control limits
                double rBar = rPoints.Count > 0 ? rPoints.Average() : 0.0;
                double D4 = trials switch { 2 => 3.267, 3 => 2.574, 4 => 2.282, 5 => 2.114, 6 => 2.004, _ => 2.574 };
                double D3 = 0.0;
                double uclR = D4 * rBar;
                double lclR = D3 * rBar;

                double xDoubleBar = xbarPoints.Count > 0 ? xbarPoints.Average() : 0.0;
                double A2 = trials switch { 2 => 1.880, 3 => 1.023, 4 => 0.729, 5 => 0.577, 6 => 0.483, _ => 1.023 };
                double uclX = xDoubleBar + A2 * rBar;
                double lclX = xDoubleBar - A2 * rBar;

                DrawControlChart(RChartCanvas, rPoints.ToArray(), rBar, uclR, lclR, "Sample Range", false, operators, parts);
                DrawControlChart(XbarChartCanvas, xbarPoints.ToArray(), xDoubleBar, uclX, lclX, "Sample Mean", true, operators, parts);
            }
            else
            {
                // Fallbacks if no data
                DrawLineChart(MeasurementByPartCanvas, new double[0][], new double[0], 10);
                DrawScatterChart(MeasurementByOperatorCanvas, new double[0][], new double[0], new[] { "A", "B", "C" });
                DrawControlChart(RChartCanvas, new[] { 0.35, 0.12, 0.17, 0.17, 0.12, 0.23, 0.16, 0.14, 0.27, 0.11 }, 0.18, 0.88, 0.0, "Sample Range", false, 1, 10);
                DrawControlChart(XbarChartCanvas, new[] { 0.19, 0.16, 0.21, 0.0, 0.11, 0.08, -0.22, -0.25, -0.28, 0.15 }, 0.001, 0.35, -0.34, "Sample Mean", true, 1, 10);
            }

            DrawInteractionChart(InteractionCanvas);
        }

        private void DrawVariationComponentsChart(Canvas canvas)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 150;

            // Set canvas background to Minitab-like beige
            canvas.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F3EFE3"));

            // Margins
            double leftMargin = 55;
            double rightMargin = 110;
            double topMargin = 25;
            double bottomMargin = 25;

            double plotWidth = width - leftMargin - rightMargin;
            double plotHeight = height - topMargin - bottomMargin;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            // Draw Title: "Components of Variation"
            TextBlock title = new TextBlock
            {
                Text = "Components of Variation",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center
            };
            Canvas.SetLeft(title, leftMargin + (plotWidth - 140) / 2);
            Canvas.SetTop(title, 4);
            canvas.Children.Add(title);

            // Draw Plot Area Rectangle
            Rectangle plotArea = new Rectangle
            {
                Width = plotWidth,
                Height = plotHeight,
                Fill = Brushes.White,
                Stroke = Brushes.Black,
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotArea, leftMargin);
            Canvas.SetTop(plotArea, topMargin);
            canvas.Children.Add(plotArea);

            // Draw Y-axis Label "Percent" (rotated & centered)
            Grid labelContainer = new Grid
            {
                Width = 30,
                Height = plotHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock yLabel = new TextBlock
            {
                Text = "Percent",
                FontWeight = FontWeights.Bold,
                FontSize = 9,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            yLabel.LayoutTransform = new RotateTransform(-90);
            labelContainer.Children.Add(yLabel);

            Canvas.SetLeft(labelContainer, 2);
            Canvas.SetTop(labelContainer, topMargin);
            canvas.Children.Add(labelContainer);

            // Draw Y-axis ticks, labels, and horizontal grid lines (every 10%)
            double[] yTicks = { 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };
            foreach (var tick in yTicks)
            {
                double yPos = topMargin + plotHeight - (tick / 100.0 * plotHeight);

                // Draw tick line on the left side of plot area
                Line tickLine = new Line
                {
                    X1 = leftMargin - 4,
                    X2 = leftMargin,
                    Y1 = yPos,
                    Y2 = yPos,
                    Stroke = Brushes.Black,
                    StrokeThickness = 1
                };
                canvas.Children.Add(tickLine);

                // Draw tick label
                TextBlock tickLabel = new TextBlock
                {
                    Text = tick.ToString(),
                    FontSize = 9,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(tickLabel, leftMargin - 25);
                Canvas.SetTop(tickLabel, yPos - 6);
                canvas.Children.Add(tickLabel);

                // Draw horizontal grid line inside the plot area for 10% to 90%
                if (tick > 0 && tick < 100)
                {
                    Line gridLine = new Line
                    {
                        X1 = leftMargin,
                        X2 = leftMargin + plotWidth,
                        Y1 = yPos,
                        Y2 = yPos,
                        Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D3D3D3")), // light gray
                        StrokeThickness = 0.6,
                        StrokeDashArray = new DoubleCollection(new double[] { 3, 3 })
                    };
                    canvas.Children.Add(gridLine);
                }
            }

            // Data values
            string[] categories = _categories;
            double[] contributions = _contributions;
            double[] studyVars = _studyVars;

            // Retrieve tolerance percentage array if tolerance calculation is enabled
            double[] toleranceVars = new double[categories.Length];
            if (StudyVarGrid.ItemsSource is List<StudyVarItem> studyVarList)
            {
                for (int i = 0; i < categories.Length; i++)
                {
                    string categoryName = categories[i].Trim();
                    // Match category to StudyVarItem
                    var matchedItem = studyVarList.FirstOrDefault(item => 
                        item.Source.Trim().Equals(categoryName, StringComparison.OrdinalIgnoreCase) ||
                        (categoryName.Equals("Repeat", StringComparison.OrdinalIgnoreCase) && item.Source.Trim().Equals("Repeatability", StringComparison.OrdinalIgnoreCase)) ||
                        (categoryName.Equals("Reprod", StringComparison.OrdinalIgnoreCase) && item.Source.Trim().Equals("Reproducibility", StringComparison.OrdinalIgnoreCase)));
                    
                    if (matchedItem != null)
                    {
                        toleranceVars[i] = matchedItem.PercentTolerance;
                    }
                }
            }

            // Draw Bars and X-axis labels
            double numCategories = categories.Length;
            double catWidth = plotWidth / numCategories;
            double barWidth = catWidth * 0.22;
            double barSpacing = catWidth * 0.03;

            Brush contributionBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D45500"));
            Brush studyVarBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#00FF00"));
            Brush toleranceBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0090FF")); // Sleek Blue

            for (int i = 0; i < numCategories; i++)
            {
                double catCenterX = leftMargin + (i * catWidth) + (catWidth / 2);

                // Draw X-axis label
                TextBlock xLabel = new TextBlock
                {
                    Text = categories[i],
                    FontSize = 9,
                    Foreground = Brushes.Black,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                Canvas.SetLeft(xLabel, catCenterX - 25);
                Canvas.SetTop(xLabel, topMargin + plotHeight + 4);
                canvas.Children.Add(xLabel);

                // Left bar: % Contribution
                double valCont = contributions[i];
                double barHeightCont = (valCont / 100.0) * plotHeight;
                if (barHeightCont < 1 && valCont > 0) barHeightCont = 1;
                Rectangle rectCont = new Rectangle
                {
                    Width = barWidth,
                    Height = barHeightCont,
                    Fill = contributionBrush,
                    Stroke = Brushes.Black,
                    StrokeThickness = 0.8
                };
                Canvas.SetLeft(rectCont, _hasTolerance ? (catCenterX - (1.5 * barWidth) - barSpacing) : (catCenterX - barWidth - (barSpacing / 2.0)));
                Canvas.SetTop(rectCont, topMargin + plotHeight - barHeightCont);
                canvas.Children.Add(rectCont);

                // Middle bar: % Study Var
                double valStudy = studyVars[i];
                double barHeightStudy = (valStudy / 100.0) * plotHeight;
                if (barHeightStudy < 1 && valStudy > 0) barHeightStudy = 1;
                Rectangle rectStudy = new Rectangle
                {
                    Width = barWidth,
                    Height = barHeightStudy,
                    Fill = studyVarBrush,
                    Stroke = Brushes.Black,
                    StrokeThickness = 0.8
                };
                Canvas.SetLeft(rectStudy, _hasTolerance ? (catCenterX - (0.5 * barWidth)) : (catCenterX + (barSpacing / 2.0)));
                Canvas.SetTop(rectStudy, topMargin + plotHeight - barHeightStudy);
                canvas.Children.Add(rectStudy);

                if (_hasTolerance)
                {
                    // Right bar: % Tolerance
                    double valToler = toleranceVars[i];
                    double barHeightToler = (valToler / 100.0) * plotHeight;
                    if (barHeightToler < 1 && valToler > 0) barHeightToler = 1;
                    Rectangle rectToler = new Rectangle
                    {
                        Width = barWidth,
                        Height = barHeightToler,
                        Fill = toleranceBrush,
                        Stroke = Brushes.Black,
                        StrokeThickness = 0.8
                    };
                    Canvas.SetLeft(rectToler, catCenterX + (0.5 * barWidth) + barSpacing);
                    Canvas.SetTop(rectToler, topMargin + plotHeight - barHeightToler);
                    canvas.Children.Add(rectToler);
                }
            }

            // Draw Legend Box
            double legendLeft = width - rightMargin + 10;
            double legendTop = topMargin + 5;
            double legendWidth = 95;
            double legendHeight = _hasTolerance ? 65 : 45;

            Rectangle legendBorder = new Rectangle
            {
                Width = legendWidth,
                Height = legendHeight,
                Stroke = Brushes.Black,
                StrokeThickness = 0.8,
                Fill = Brushes.Transparent
            };
            Canvas.SetLeft(legendBorder, legendLeft);
            Canvas.SetTop(legendBorder, legendTop);
            canvas.Children.Add(legendBorder);

            // Legend item 1: % Contribution
            Rectangle legColor1 = new Rectangle
            {
                Width = 10,
                Height = 10,
                Fill = contributionBrush,
                Stroke = Brushes.Black,
                StrokeThickness = 0.8
            };
            Canvas.SetLeft(legColor1, legendLeft + 5);
            Canvas.SetTop(legColor1, legendTop + 8);
            canvas.Children.Add(legColor1);

            TextBlock legText1 = new TextBlock
            {
                Text = "% Contribution",
                FontSize = 8.5,
                Foreground = Brushes.Black
            };
            Canvas.SetLeft(legText1, legendLeft + 20);
            Canvas.SetTop(legText1, legendTop + 6);
            canvas.Children.Add(legText1);

            // Legend item 2: % Study Var
            Rectangle legColor2 = new Rectangle
            {
                Width = 10,
                Height = 10,
                Fill = studyVarBrush,
                Stroke = Brushes.Black,
                StrokeThickness = 0.8
            };
            Canvas.SetLeft(legColor2, legendLeft + 5);
            Canvas.SetTop(legColor2, legendTop + 26);
            canvas.Children.Add(legColor2);

            TextBlock legText2 = new TextBlock
            {
                Text = "% Study Var",
                FontSize = 8.5,
                Foreground = Brushes.Black
            };
            Canvas.SetLeft(legText2, legendLeft + 20);
            Canvas.SetTop(legText2, legendTop + 24);
            canvas.Children.Add(legText2);

            if (_hasTolerance)
            {
                // Legend item 3: % Tolerance
                Rectangle legColor3 = new Rectangle
                {
                    Width = 10,
                    Height = 10,
                    Fill = toleranceBrush,
                    Stroke = Brushes.Black,
                    StrokeThickness = 0.8
                };
                Canvas.SetLeft(legColor3, legendLeft + 5);
                Canvas.SetTop(legColor3, legendTop + 44);
                canvas.Children.Add(legColor3);

                TextBlock legText3 = new TextBlock
                {
                    Text = "% Tolerance",
                    FontSize = 8.5,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(legText3, legendLeft + 20);
                Canvas.SetTop(legText3, legendTop + 42);
                canvas.Children.Add(legText3);
            }
        }

        private void DrawLineChart(Canvas canvas, double[][] allPoints, double[] averagePoints, int parts)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 150;

            canvas.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F3EFE3"));

            double leftMargin = 55;
            double rightMargin = 40;
            double topMargin = 25;
            double bottomMargin = 35;

            double plotWidth = width - leftMargin - rightMargin;
            double plotHeight = height - topMargin - bottomMargin;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            // Title
            TextBlock titleText = new TextBlock
            {
                Text = "Measurement by Part",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Canvas.SetLeft(titleText, leftMargin + (plotWidth - 140) / 2);
            Canvas.SetTop(titleText, 4);
            canvas.Children.Add(titleText);

            // Plot Area
            Rectangle plotArea = new Rectangle
            {
                Width = plotWidth,
                Height = plotHeight,
                Fill = Brushes.White,
                Stroke = Brushes.Black,
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotArea, leftMargin);
            Canvas.SetTop(plotArea, topMargin);
            canvas.Children.Add(plotArea);

            // X-axis label "Part"
            TextBlock xLabel = new TextBlock
            {
                Text = "Part",
                FontWeight = FontWeights.Bold,
                FontSize = 9.5,
                Foreground = Brushes.Black
            };
            Canvas.SetLeft(xLabel, leftMargin + (plotWidth - 25) / 2);
            Canvas.SetTop(xLabel, height - 16);
            canvas.Children.Add(xLabel);

            // Min/Max for Y scaling
            double yMax = allPoints.Length > 0 && allPoints.Any(p => p.Length > 0) ? allPoints.SelectMany(p => p).Max() : 2.0;
            double yMin = allPoints.Length > 0 && allPoints.Any(p => p.Length > 0) ? allPoints.SelectMany(p => p).Min() : -2.0;
            double span = yMax - yMin;
            if (span == 0) span = 1;
            yMax += span * 0.15;
            yMin -= span * 0.15;

            // Draw Y ticks
            double yStep = span / 4;
            if (yStep == 0) yStep = 1;
            for (double t = Math.Floor(yMin); t <= yMax; t += Math.Max(0.5, Math.Round(yStep, 1)))
            {
                double yPos = topMargin + plotHeight - ((t - yMin) / (yMax - yMin) * plotHeight);
                if (yPos < topMargin || yPos > topMargin + plotHeight) continue;

                Line tickLine = new Line { X1 = leftMargin - 4, X2 = leftMargin, Y1 = yPos, Y2 = yPos, Stroke = Brushes.Black, StrokeThickness = 1 };
                canvas.Children.Add(tickLine);

                TextBlock tickLabel = new TextBlock { Text = t.ToString("0.0"), FontSize = 8.5, Foreground = Brushes.Black };
                Canvas.SetLeft(tickLabel, leftMargin - 28); Canvas.SetTop(tickLabel, yPos - 6);
                canvas.Children.Add(tickLabel);
            }

            // Draw Points and connect averages
            if (parts > 0)
            {
                double xStep = plotWidth / (parts + 1);
                Polyline polyline = new Polyline { Stroke = Brushes.Black, StrokeThickness = 1.0 };

                for (int p = 0; p < parts; p++)
                {
                    double x = leftMargin + xStep * (p + 1);

                    // Plot individual measurement circles (hollow)
                    if (p < allPoints.Length)
                    {
                        foreach (double val in allPoints[p])
                        {
                            double y = topMargin + plotHeight - ((val - yMin) / (yMax - yMin) * plotHeight);
                            Ellipse pt = new Ellipse
                            {
                                Width = 6,
                                Height = 6,
                                Stroke = Brushes.Black,
                                StrokeThickness = 0.7,
                                Fill = Brushes.Transparent
                            };
                            Canvas.SetLeft(pt, x - 3);
                            Canvas.SetTop(pt, y - 3);
                            canvas.Children.Add(pt);
                        }
                    }

                    // Average point
                    if (p < averagePoints.Length)
                    {
                        double avgY = topMargin + plotHeight - ((averagePoints[p] - yMin) / (yMax - yMin) * plotHeight);
                        polyline.Points.Add(new Point(x, avgY));

                        // Solid circle for average
                        Ellipse avgDot = new Ellipse
                        {
                            Width = 4,
                            Height = 4,
                            Fill = Brushes.Black
                        };
                        Canvas.SetLeft(avgDot, x - 2);
                        Canvas.SetTop(avgDot, avgY - 2);
                        canvas.Children.Add(avgDot);
                    }

                    // X-axis Tick number
                    TextBlock tickLabel = new TextBlock
                    {
                        Text = (p + 1).ToString(),
                        FontSize = 8.5,
                        Foreground = Brushes.Black,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    Canvas.SetLeft(tickLabel, x - 3);
                    Canvas.SetTop(tickLabel, topMargin + plotHeight + 2);
                    canvas.Children.Add(tickLabel);
                }

                canvas.Children.Add(polyline);
            }
        }

        private void DrawStabilityChart(Canvas canvas, double[] points, double[] mean, double[]? ucl, double[]? lcl, string yTitle, bool isXbarChart)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 750;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 200;

            canvas.Background = System.Windows.Media.Brushes.White;
            canvas.Children.Clear();

            double leftMargin = 85;
            double rightMargin = 95;
            double topMargin = 25;
            double bottomMargin = 25;

            double plotWidth = width - leftMargin - rightMargin;
            double plotHeight = height - topMargin - bottomMargin;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            // Draw Plot Area Rectangle
            Rectangle plotArea = new Rectangle
            {
                Width = plotWidth,
                Height = plotHeight,
                Fill = System.Windows.Media.Brushes.White,
                Stroke = System.Windows.Media.Brushes.LightGray,
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotArea, leftMargin);
            Canvas.SetTop(plotArea, topMargin);
            canvas.Children.Add(plotArea);

            // Draw Y-axis Label
            Grid labelContainer = new Grid { Width = 30, Height = plotHeight };
            TextBlock yLabel = new TextBlock
            {
                Text = yTitle,
                FontWeight = FontWeights.Bold,
                FontSize = 9,
                Foreground = System.Windows.Media.Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            yLabel.LayoutTransform = new RotateTransform(-90);
            labelContainer.Children.Add(yLabel);
            Canvas.SetLeft(labelContainer, 3);
            Canvas.SetTop(labelContainer, topMargin);
            canvas.Children.Add(labelContainer);

            // Calculate Y scale range
            double yMax = points.Length > 0 ? points.Max() : 0.0;
            double yMin = points.Length > 0 ? points.Min() : 0.0;
            if (ucl != null && ucl.Length > 0) yMax = Math.Max(yMax, ucl.Max());
            if (lcl != null && lcl.Length > 0) yMin = Math.Min(yMin, lcl.Min());
            
            double span = yMax - yMin;
            if (span == 0) span = 1;
            yMax += span * 0.15;
            yMin -= span * 0.15;

            // Draw Y ticks and grid lines
            for (int i = 0; i <= 4; i++)
            {
                double tickVal = yMin + (yMax - yMin) * i / 4.0;
                double yPos = topMargin + plotHeight - (double)i / 4.0 * plotHeight;

                Line tickLine = new Line { X1 = leftMargin - 4, X2 = leftMargin, Y1 = yPos, Y2 = yPos, Stroke = System.Windows.Media.Brushes.Gray, StrokeThickness = 1 };
                canvas.Children.Add(tickLine);

                TextBlock tickLabel = new TextBlock { Text = tickVal.ToString("F4"), FontSize = 8.5, Foreground = System.Windows.Media.Brushes.DarkGray };
                Canvas.SetLeft(tickLabel, leftMargin - 50);
                Canvas.SetTop(tickLabel, yPos - 6);
                canvas.Children.Add(tickLabel);

                if (i > 0 && i < 4)
                {
                    Line gridLine = new Line
                    {
                        X1 = leftMargin,
                        X2 = leftMargin + plotWidth,
                        Y1 = yPos,
                        Y2 = yPos,
                        Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F1F5F9")),
                        StrokeThickness = 0.5
                    };
                    canvas.Children.Add(gridLine);
                }
            }

            double xStep = points.Length > 1 ? plotWidth / (points.Length - 1) : plotWidth;

            // Helper to draw step line for a limit array
            void DrawStepLimitLine(double[]? limitVals, System.Windows.Media.Brush strokeBrush, bool isDashed, string labelPrefix)
            {
                if (limitVals == null || limitVals.Length == 0) return;

                Polyline limitPoly = new Polyline
                {
                    Stroke = strokeBrush,
                    StrokeThickness = 1.0
                };
                if (isDashed)
                {
                    limitPoly.StrokeDashArray = new DoubleCollection(new double[] { 3, 3 });
                }

                for (int i = 0; i < points.Length; i++)
                {
                    double val = (i < limitVals.Length) ? limitVals[i] : limitVals[limitVals.Length - 1];
                    double x = leftMargin + xStep * i;
                    double y = topMargin + plotHeight - ((val - yMin) / (yMax - yMin) * plotHeight);

                    if (i > 0)
                    {
                        double prevVal = (i - 1 < limitVals.Length) ? limitVals[i - 1] : limitVals[limitVals.Length - 1];
                        if (val != prevVal)
                        {
                            // Create a vertical step at the current point
                            double yPrev = topMargin + plotHeight - ((prevVal - yMin) / (yMax - yMin) * plotHeight);
                            limitPoly.Points.Add(new Point(x, yPrev));
                        }
                    }
                    limitPoly.Points.Add(new Point(x, y));
                }
                canvas.Children.Add(limitPoly);

                // Draw Label at the end of the line
                double lastVal = limitVals[limitVals.Length - 1];
                double lastY = topMargin + plotHeight - ((lastVal - yMin) / (yMax - yMin) * plotHeight);
                if (lastY >= topMargin && lastY <= topMargin + plotHeight)
                {
                    TextBlock lbl = new TextBlock
                    {
                        Text = $"{labelPrefix}, {lastVal:F4}",
                        FontSize = 9,
                        Foreground = strokeBrush,
                        FontWeight = FontWeights.Bold
                    };
                    Canvas.SetLeft(lbl, leftMargin + plotWidth + 8);
                    Canvas.SetTop(lbl, lastY - 6);
                    canvas.Children.Add(lbl);
                }
            }

            DrawStepLimitLine(ucl, System.Windows.Media.Brushes.Red, false, "UCL");
            DrawStepLimitLine(mean, System.Windows.Media.Brushes.Green, true, "CL");
            DrawStepLimitLine(lcl, System.Windows.Media.Brushes.Red, false, "LCL");

            // Plot Data Points
            if (points.Length > 0)
            {
                Polyline polyline = new Polyline { Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E40AF")), StrokeThickness = 1.2 };

                for (int i = 0; i < points.Length; i++)
                {
                    double x = leftMargin + xStep * i;
                    double y = topMargin + plotHeight - ((points[i] - yMin) / (yMax - yMin) * plotHeight);
                    polyline.Points.Add(new Point(x, y));

                    double activeUcl = (ucl != null && i < ucl.Length) ? ucl[i] : (ucl != null && ucl.Length > 0 ? ucl[ucl.Length - 1] : 0.0);
                    double activeLcl = (lcl != null && i < lcl.Length) ? lcl[i] : (lcl != null && lcl.Length > 0 ? lcl[lcl.Length - 1] : 0.0);

                    bool isOOC = points[i] > activeUcl || points[i] < activeLcl;
                    Ellipse dot = new Ellipse
                    {
                        Width = isOOC ? 6 : 4,
                        Height = isOOC ? 6 : 4,
                        Fill = isOOC ? System.Windows.Media.Brushes.Red : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E40AF")),
                        Stroke = isOOC ? System.Windows.Media.Brushes.DarkRed : System.Windows.Media.Brushes.White,
                        StrokeThickness = isOOC ? 1.0 : 0.0
                    };
                    Canvas.SetLeft(dot, x - (isOOC ? 3 : 2));
                    Canvas.SetTop(dot, y - (isOOC ? 3 : 2));
                    canvas.Children.Add(dot);

                    if (points.Length <= 25 || i % 2 == 0 || i == points.Length - 1)
                    {
                        TextBlock xLbl = new TextBlock { Text = (i + 1).ToString(), FontSize = 8.5, Foreground = System.Windows.Media.Brushes.Black };
                        Canvas.SetLeft(xLbl, x - 4);
                        Canvas.SetTop(xLbl, topMargin + plotHeight + 4);
                        canvas.Children.Add(xLbl);
                    }
                }
                canvas.Children.Add(polyline);
            }
        }

        private void DrawControlChart(Canvas canvas, double[] points, double mean, double ucl, double lcl, string yTitle, bool isXbarChart, int operators, int parts)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 150;

            // Set canvas background to Minitab-like beige
            canvas.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F3EFE3"));

            // Margins
            double leftMargin = 75;
            double rightMargin = 95;
            double topMargin = 38;
            double bottomMargin = 20;

            double plotWidth = width - leftMargin - rightMargin;
            double plotHeight = height - topMargin - bottomMargin;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            // Draw Title
            TextBlock titleText = new TextBlock
            {
                Text = isXbarChart ? "Xbar Chart by Operator" : "R Chart by Operator",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center
            };
            Canvas.SetLeft(titleText, leftMargin + (plotWidth - 140) / 2);
            Canvas.SetTop(titleText, 4);
            canvas.Children.Add(titleText);

            // Draw Plot Area Rectangle
            Rectangle plotArea = new Rectangle
            {
                Width = plotWidth,
                Height = plotHeight,
                Fill = Brushes.White,
                Stroke = Brushes.Black,
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotArea, leftMargin);
            Canvas.SetTop(plotArea, topMargin);
            canvas.Children.Add(plotArea);

            // Draw Y-axis Label (rotated & centered)
            Grid labelContainer = new Grid
            {
                Width = 30,
                Height = plotHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock yLabel = new TextBlock
            {
                Text = yTitle,
                FontWeight = FontWeights.Bold,
                FontSize = 9,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            yLabel.LayoutTransform = new RotateTransform(-90);
            labelContainer.Children.Add(yLabel);

            Canvas.SetLeft(labelContainer, 5);
            Canvas.SetTop(labelContainer, topMargin);
            canvas.Children.Add(labelContainer);

            // Calculate Y scale range
            double yMax = Math.Max(points.Length > 0 ? points.Max() : 0.0, ucl);
            double yMin = Math.Min(points.Length > 0 ? points.Min() : 0.0, lcl);
            double span = yMax - yMin;
            if (span == 0) span = 1;
            yMax += span * 0.15;
            yMin -= span * 0.15;

            // Adjust Y-axis scale ticks and grid lines based on chart type
            List<double> yTicks = new List<double>();
            if (isXbarChart)
            {
                double step = Math.Round(span / 4, 1);
                if (step == 0) step = 0.5;
                double start = Math.Floor(yMin / step) * step;
                for (double t = start; t <= yMax; t += step)
                {
                    yTicks.Add(Math.Round(t, 2));
                }
            }
            else
            {
                double step = Math.Round(span / 3, 2);
                if (step == 0) step = 0.2;
                double start = Math.Max(0, Math.Floor(yMin / step) * step);
                for (double t = start; t <= yMax; t += step)
                {
                    yTicks.Add(Math.Round(t, 2));
                }
            }

            // Draw Y ticks and labels
            foreach (double tick in yTicks)
            {
                if (tick < yMin || tick > yMax) continue;
                double yPos = topMargin + plotHeight - ((tick - yMin) / (yMax - yMin) * plotHeight);

                Line tickLine = new Line
                {
                    X1 = leftMargin - 4,
                    X2 = leftMargin,
                    Y1 = yPos,
                    Y2 = yPos,
                    Stroke = Brushes.Black,
                    StrokeThickness = 1
                };
                canvas.Children.Add(tickLine);

                TextBlock tickLabel = new TextBlock
                {
                    Text = tick.ToString("0.0"),
                    FontSize = 9,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(tickLabel, leftMargin - 38);
                Canvas.SetTop(tickLabel, yPos - 6);
                canvas.Children.Add(tickLabel);
            }

            // Draw Control Limit Lines (Red for UCL/LCL, Green for Mean)
            double uclY = topMargin + plotHeight - ((ucl - yMin) / (yMax - yMin) * plotHeight);
            double meanY = topMargin + plotHeight - ((mean - yMin) / (yMax - yMin) * plotHeight);
            double lclY = topMargin + plotHeight - ((lcl - yMin) / (yMax - yMin) * plotHeight);

            if (uclY >= topMargin && uclY <= topMargin + plotHeight)
            {
                Line uclLine = new Line { X1 = leftMargin, X2 = leftMargin + plotWidth, Y1 = uclY, Y2 = uclY, Stroke = Brushes.Red, StrokeThickness = 0.8 };
                canvas.Children.Add(uclLine);
            }
            if (meanY >= topMargin && meanY <= topMargin + plotHeight)
            {
                Line meanLine = new Line { X1 = leftMargin, X2 = leftMargin + plotWidth, Y1 = meanY, Y2 = meanY, Stroke = Brushes.Green, StrokeThickness = 0.8 };
                canvas.Children.Add(meanLine);
            }
            if (lclY >= topMargin && lclY <= topMargin + plotHeight)
            {
                Line lclLine = new Line { X1 = leftMargin, X2 = leftMargin + plotWidth, Y1 = lclY, Y2 = lclY, Stroke = Brushes.Red, StrokeThickness = 0.8 };
                canvas.Children.Add(lclLine);
            }

            // Draw Labels on the Right Side
            double textLeft = leftMargin + plotWidth + 8;
            TextBlock uclLbl = new TextBlock { Text = $"UCL={ucl:F3}", FontSize = 9, Foreground = Brushes.Black };
            Canvas.SetLeft(uclLbl, textLeft); Canvas.SetTop(uclLbl, uclY - 6);
            canvas.Children.Add(uclLbl);

            string meanSymbol = isXbarChart ? "X\u0305\u0305" : "R\u0305"; 
            TextBlock meanLbl = new TextBlock { Text = $"{meanSymbol}={mean:F3}", FontSize = 9, Foreground = Brushes.Black };
            Canvas.SetLeft(meanLbl, textLeft); Canvas.SetTop(meanLbl, meanY - 6);
            canvas.Children.Add(meanLbl);

            TextBlock lclLbl = new TextBlock { Text = $"LCL={lcl:F3}", FontSize = 9, Foreground = Brushes.Black };
            Canvas.SetLeft(lclLbl, textLeft); Canvas.SetTop(lclLbl, lclY - 6);
            canvas.Children.Add(lclLbl);

            // Plot Data Points and Connect them with line
            if (points.Length > 0)
            {
                Polyline polyline = new Polyline { Stroke = Brushes.Black, StrokeThickness = 1.0 };
                double totalPoints = operators * parts;
                double xStep = plotWidth / (totalPoints + 1);

                for (int i = 0; i < points.Length; i++)
                {
                    double x = leftMargin + xStep * (i + 1);
                    double y = topMargin + plotHeight - ((points[i] - yMin) / (yMax - yMin) * plotHeight);
                    polyline.Points.Add(new Point(x, y));

                    Ellipse dot = new Ellipse
                    {
                        Width = 4,
                        Height = 4,
                        Fill = Brushes.Black
                    };
                    Canvas.SetLeft(dot, x - 2);
                    Canvas.SetTop(dot, y - 2);
                    canvas.Children.Add(dot);
                }
                canvas.Children.Add(polyline);

                // Draw Operator separators and titles
                for (int o = 1; o <= operators; o++)
                {
                    double opStartX = leftMargin + xStep * ((o - 1) * parts + 0.5);
                    double opEndX = leftMargin + xStep * (o * parts + 0.5);
                    double opCenterX = (opStartX + opEndX) / 2;

                    if (o < operators)
                    {
                        double sepX = leftMargin + xStep * (o * parts + 0.5);
                        Line separator = new Line
                        {
                            X1 = sepX,
                            X2 = sepX,
                            Y1 = topMargin,
                            Y2 = topMargin + plotHeight,
                            Stroke = Brushes.Blue,
                            StrokeThickness = 0.8,
                            StrokeDashArray = new DoubleCollection(new double[] { 4, 4 })
                        };
                        canvas.Children.Add(separator);
                    }

                    string opName = (o - 1 < _operatorNames.Count) ? _operatorNames[o - 1].Replace("Operator#", "") : o.ToString();
                    TextBlock opLabel = new TextBlock
                    {
                        Text = opName,
                        FontSize = 9,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.Black,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    Canvas.SetLeft(opLabel, opCenterX - 5);
                    Canvas.SetTop(opLabel, topMargin - 15);
                    canvas.Children.Add(opLabel);
                }
            }
        }

        private void DrawScatterChart(Canvas canvas, double[][] allPoints, double[] averagePoints, string[] operatorNames)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 150;

            canvas.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F3EFE3"));

            double leftMargin = 55;
            double rightMargin = 40;
            double topMargin = 25;
            double bottomMargin = 35;

            double plotWidth = width - leftMargin - rightMargin;
            double plotHeight = height - topMargin - bottomMargin;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            // Title
            TextBlock titleText = new TextBlock
            {
                Text = "Measurement by Operator",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Canvas.SetLeft(titleText, leftMargin + (plotWidth - 140) / 2);
            Canvas.SetTop(titleText, 4);
            canvas.Children.Add(titleText);

            // Plot Area
            Rectangle plotArea = new Rectangle
            {
                Width = plotWidth,
                Height = plotHeight,
                Fill = Brushes.White,
                Stroke = Brushes.Black,
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotArea, leftMargin);
            Canvas.SetTop(plotArea, topMargin);
            canvas.Children.Add(plotArea);

            // X-axis label "Operator"
            TextBlock xLabel = new TextBlock
            {
                Text = "Operator",
                FontWeight = FontWeights.Bold,
                FontSize = 9.5,
                Foreground = Brushes.Black
            };
            Canvas.SetLeft(xLabel, leftMargin + (plotWidth - 40) / 2);
            Canvas.SetTop(xLabel, height - 16);
            canvas.Children.Add(xLabel);

            // Min/Max for Y scaling
            double yMax = allPoints.Length > 0 && allPoints.Any(p => p.Length > 0) ? allPoints.SelectMany(p => p).Max() : 2.0;
            double yMin = allPoints.Length > 0 && allPoints.Any(p => p.Length > 0) ? allPoints.SelectMany(p => p).Min() : -2.0;
            double span = yMax - yMin;
            if (span == 0) span = 1;
            yMax += span * 0.15;
            yMin -= span * 0.15;

            // Draw Y ticks
            double yStep = span / 4;
            if (yStep == 0) yStep = 1;
            for (double t = Math.Floor(yMin); t <= yMax; t += Math.Max(0.5, Math.Round(yStep, 1)))
            {
                double yPos = topMargin + plotHeight - ((t - yMin) / (yMax - yMin) * plotHeight);
                if (yPos < topMargin || yPos > topMargin + plotHeight) continue;

                Line tickLine = new Line { X1 = leftMargin - 4, X2 = leftMargin, Y1 = yPos, Y2 = yPos, Stroke = Brushes.Black, StrokeThickness = 1 };
                canvas.Children.Add(tickLine);

                TextBlock tickLabel = new TextBlock { Text = t.ToString("0.0"), FontSize = 8.5, Foreground = Brushes.Black };
                Canvas.SetLeft(tickLabel, leftMargin - 28); Canvas.SetTop(tickLabel, yPos - 6);
                canvas.Children.Add(tickLabel);
            }

            // Draw Operator points and connect averages
            int numOps = allPoints.Length;
            if (numOps > 0)
            {
                double xStep = plotWidth / (numOps + 1);
                Polyline polyline = new Polyline { Stroke = Brushes.Black, StrokeThickness = 1.0 };

                for (int o = 0; o < numOps; o++)
                {
                    double x = leftMargin + xStep * (o + 1);

                    // Plot individual measurement circles (hollow)
                    foreach (double val in allPoints[o])
                    {
                        double y = topMargin + plotHeight - ((val - yMin) / (yMax - yMin) * plotHeight);
                        Ellipse pt = new Ellipse
                        {
                            Width = 6,
                            Height = 6,
                            Stroke = Brushes.Black,
                            StrokeThickness = 0.7,
                            Fill = Brushes.Transparent
                        };
                        Canvas.SetLeft(pt, x - 3);
                        Canvas.SetTop(pt, y - 3);
                        canvas.Children.Add(pt);
                    }

                    // Average point
                    if (o < averagePoints.Length)
                    {
                        double avgY = topMargin + plotHeight - ((averagePoints[o] - yMin) / (yMax - yMin) * plotHeight);
                        polyline.Points.Add(new Point(x, avgY));

                        // Solid circle for average
                        Ellipse avgDot = new Ellipse
                        {
                            Width = 4,
                            Height = 4,
                            Fill = Brushes.Black
                        };
                        Canvas.SetLeft(avgDot, x - 2);
                        Canvas.SetTop(avgDot, avgY - 2);
                        canvas.Children.Add(avgDot);
                    }

                    // X-axis Tick Operator Name
                    string opName = o < operatorNames.Length ? operatorNames[o].Replace("Operator#", "") : (o + 1).ToString();
                    TextBlock tickLabel = new TextBlock
                    {
                        Text = opName,
                        FontSize = 8.5,
                        Foreground = Brushes.Black,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    Canvas.SetLeft(tickLabel, x - 5);
                    Canvas.SetTop(tickLabel, topMargin + plotHeight + 2);
                    canvas.Children.Add(tickLabel);
                }

                canvas.Children.Add(polyline);
            }
        }

        private void DrawInteractionChart(Canvas canvas)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 150;

            canvas.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F3EFE3"));

            double leftMargin = 55;
            double rightMargin = 110;
            double topMargin = 25;
            double bottomMargin = 35;

            double plotWidth = width - leftMargin - rightMargin;
            double plotHeight = height - topMargin - bottomMargin;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            // Draw Title
            TextBlock titleText = new TextBlock
            {
                Text = "Operator * Part Interaction",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Canvas.SetLeft(titleText, leftMargin + (plotWidth - 160) / 2);
            Canvas.SetTop(titleText, 4);
            canvas.Children.Add(titleText);

            // Plot Area Rectangle
            Rectangle plotArea = new Rectangle
            {
                Width = plotWidth,
                Height = plotHeight,
                Fill = Brushes.White,
                Stroke = Brushes.Black,
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotArea, leftMargin);
            Canvas.SetTop(plotArea, topMargin);
            canvas.Children.Add(plotArea);

            // Draw Y-axis Label "Average" (rotated & centered)
            Grid labelContainer = new Grid
            {
                Width = 30,
                Height = plotHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock yLabel = new TextBlock
            {
                Text = "Average",
                FontWeight = FontWeights.Bold,
                FontSize = 9,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            yLabel.LayoutTransform = new RotateTransform(-90);
            labelContainer.Children.Add(yLabel);

            Canvas.SetLeft(labelContainer, 5);
            Canvas.SetTop(labelContainer, topMargin);
            canvas.Children.Add(labelContainer);

            // X-axis label "Part"
            TextBlock xLabel = new TextBlock
            {
                Text = "Part",
                FontWeight = FontWeights.Bold,
                FontSize = 9.5,
                Foreground = Brushes.Black
            };
            Canvas.SetLeft(xLabel, leftMargin + (plotWidth - 25) / 2);
            Canvas.SetTop(xLabel, height - 16);
            canvas.Children.Add(xLabel);

            // Extract Operator Part Averages
            int operators = 3;
            int parts = 10;
            int trials = 3;

            int.TryParse(OperatorCountBox.Text, out operators);
            int.TryParse(PartCountBox.Text, out parts);
            int.TryParse(TrialCountBox.Text, out trials);

            List<double[]> opPartAverages = new List<double[]>();

            if (_dataTable != null && _dataTable.Rows.Count > 0)
            {
                for (int o = 1; o <= operators; o++)
                {
                    List<double> ms = new List<double>();
                    for (int p = 0; p < parts; p++)
                    {
                        if (p < _dataTable.Rows.Count)
                        {
                            double sum = 0;
                            int count = 0;
                            for (int t = 1; t <= trials; t++)
                            {
                                string trialCol = $"Setup #{o}_Trial {t}";
                                if (_dataTable.Columns.Contains(trialCol))
                                {
                                    sum += Convert.ToDouble(_dataTable.Rows[p][trialCol]);
                                    count++;
                                }
                            }
                            ms.Add(count > 0 ? sum / count : 0.0);
                        }
                        else
                        {
                            ms.Add(0.0);
                        }
                    }
                    opPartAverages.Add(ms.ToArray());
                }
            }
            else
            {
                // Fallbacks if no data
                double[] op1 = { 0.1, -0.8, 1.1, 0.3, -1.0, -0.1, 0.4, -0.3, 1.9, -1.5 };
                double[] op2 = { 0.15, -0.75, 1.15, 0.35, -1.05, -0.05, 0.45, -0.25, 1.85, -1.55 };
                double[] op3 = { 0.05, -0.85, 1.05, 0.25, -0.95, -0.15, 0.35, -0.35, 1.95, -1.45 };
                opPartAverages.Add(op1);
                opPartAverages.Add(op2);
                opPartAverages.Add(op3);
            }

            // Min/Max for Y scaling
            double yMax = opPartAverages.SelectMany(a => a).Max();
            double yMin = opPartAverages.SelectMany(a => a).Min();
            double span = yMax - yMin;
            if (span == 0) span = 1;
            yMax += span * 0.15;
            yMin -= span * 0.15;

            // Draw Y ticks
            double yTickStep = span / 4;
            if (yTickStep == 0) yTickStep = 1;
            for (double t = Math.Floor(yMin); t <= yMax; t += Math.Max(0.5, Math.Round(yTickStep, 1)))
            {
                double yPos = topMargin + plotHeight - ((t - yMin) / (yMax - yMin) * plotHeight);
                if (yPos < topMargin || yPos > topMargin + plotHeight) continue;

                Line tickLine = new Line { X1 = leftMargin - 4, X2 = leftMargin, Y1 = yPos, Y2 = yPos, Stroke = Brushes.Black, StrokeThickness = 1 };
                canvas.Children.Add(tickLine);

                TextBlock tickLabel = new TextBlock { Text = t.ToString("0.0"), FontSize = 8.5, Foreground = Brushes.Black };
                Canvas.SetLeft(tickLabel, leftMargin - 28); Canvas.SetTop(tickLabel, yPos - 6);
                canvas.Children.Add(tickLabel);
            }

            // Draw Operator * Part lines
            Brush[] colors = { Brushes.Black, Brushes.Red, new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50")) };
            double xStep = plotWidth / (parts + 1);

            for (int o = 0; o < opPartAverages.Count; o++)
            {
                Brush brush = o < colors.Length ? colors[o] : Brushes.Blue;
                Polyline line = new Polyline { Stroke = brush, StrokeThickness = 1.0 };

                if (o == 1) // Operator B: red dashed line
                {
                    line.StrokeDashArray = new DoubleCollection(new double[] { 4, 3 });
                }
                else if (o == 2) // Operator C: green dashed line
                {
                    line.StrokeDashArray = new DoubleCollection(new double[] { 6, 4 });
                }

                for (int p = 0; p < parts; p++)
                {
                    double x = leftMargin + xStep * (p + 1);
                    double val = opPartAverages[o][p];
                    double y = topMargin + plotHeight - ((val - yMin) / (yMax - yMin) * plotHeight);
                    line.Points.Add(new Point(x, y));

                    // Markers
                    if (o == 0) // Black Circle
                    {
                        Ellipse pt = new Ellipse { Width = 6, Height = 6, Fill = brush };
                        Canvas.SetLeft(pt, x - 3); Canvas.SetTop(pt, y - 3);
                        canvas.Children.Add(pt);
                    }
                    else if (o == 1) // Red Square
                    {
                        Rectangle pt = new Rectangle { Width = 6, Height = 6, Fill = brush };
                        Canvas.SetLeft(pt, x - 3); Canvas.SetTop(pt, y - 3);
                        canvas.Children.Add(pt);
                    }
                    else // Green Diamond
                    {
                        Polygon pt = new Polygon { Fill = brush };
                        pt.Points.Add(new Point(x, y - 4.5));
                        pt.Points.Add(new Point(x + 4.5, y));
                        pt.Points.Add(new Point(x, y + 4.5));
                        pt.Points.Add(new Point(x - 4.5, y));
                        canvas.Children.Add(pt);
                    }

                    // X-axis Part labels
                    if (o == 0)
                    {
                        TextBlock tickLabel = new TextBlock
                        {
                            Text = (p + 1).ToString(),
                            FontSize = 8.5,
                            Foreground = Brushes.Black,
                            HorizontalAlignment = HorizontalAlignment.Center
                        };
                        Canvas.SetLeft(tickLabel, x - 3);
                        Canvas.SetTop(tickLabel, topMargin + plotHeight + 2);
                        canvas.Children.Add(tickLabel);
                    }
                }

                canvas.Children.Add(line);
            }

            // Draw Legend Box
            double legendLeft = width - rightMargin + 10;
            double legendTop = topMargin + 5;
            double legendWidth = 90;
            double legendHeight = 20 + (opPartAverages.Count * 18);

            Rectangle legendBorder = new Rectangle
            {
                Width = legendWidth,
                Height = legendHeight,
                Stroke = Brushes.Black,
                StrokeThickness = 0.8,
                Fill = Brushes.White
            };
            Canvas.SetLeft(legendBorder, legendLeft); Canvas.SetTop(legendBorder, legendTop);
            canvas.Children.Add(legendBorder);

            TextBlock legTitle = new TextBlock
            {
                Text = "Operator",
                FontWeight = FontWeights.Bold,
                FontSize = 8.5,
                Foreground = Brushes.Black
            };
            Canvas.SetLeft(legTitle, legendLeft + 5); Canvas.SetTop(legTitle, legendTop + 4);
            canvas.Children.Add(legTitle);

            for (int o = 0; o < opPartAverages.Count; o++)
            {
                double itemY = legendTop + 22 + (o * 18);
                Brush brush = o < colors.Length ? colors[o] : Brushes.Blue;

                if (o == 0) // Circle
                {
                    Ellipse pt = new Ellipse { Width = 6, Height = 6, Fill = brush };
                    Canvas.SetLeft(pt, legendLeft + 8); Canvas.SetTop(pt, itemY + 4);
                    canvas.Children.Add(pt);
                }
                else if (o == 1) // Square
                {
                    Rectangle pt = new Rectangle { Width = 6, Height = 6, Fill = brush };
                    Canvas.SetLeft(pt, legendLeft + 8); Canvas.SetTop(pt, itemY + 4);
                    canvas.Children.Add(pt);
                }
                else // Diamond
                {
                    Polygon pt = new Polygon { Fill = brush };
                    double cx = legendLeft + 11;
                    double cy = itemY + 7;
                    pt.Points.Add(new Point(cx, cy - 4.5));
                    pt.Points.Add(new Point(cx + 4.5, cy));
                    pt.Points.Add(new Point(cx, cy + 4.5));
                    pt.Points.Add(new Point(cx - 4.5, cy));
                    canvas.Children.Add(pt);
                }

                string opName = o < _operatorNames.Count ? _operatorNames[o].Replace("Operator#", "") : (o + 1).ToString();
                TextBlock legText = new TextBlock
                {
                    Text = opName,
                    FontSize = 8.5,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(legText, legendLeft + 22); Canvas.SetTop(legText, itemY + 1);
                canvas.Children.Add(legText);
            }
        }

        private async void Submit_Click(object sender, RoutedEventArgs e)
        {
            if (_dataTable == null || _dataTable.Rows.Count == 0)
            {
                MessageBox.Show("Please generate a template and input data first.");
                return;
            }

            if (_studyType == "Stability Study")
            {
                int trials = 5;
                int.TryParse(TrialCountBox.Text, out trials);
                if (trials < 2) trials = 5;

                for (int r = 0; r < _dataTable.Rows.Count; r++)
                {
                    var row = _dataTable.Rows[r];
                    if (row["Subgroup_No"] == DBNull.Value) continue;

                    for (int t = 1; t <= trials; t++)
                    {
                        string colName = $"Trial {t}";
                        if (row[colName] == DBNull.Value || string.IsNullOrWhiteSpace(row[colName].ToString()))
                        {
                            MessageBox.Show($"กรุณากรอกค่าการวัดให้ครบถ้วน ({trials} ค่า) สำหรับ Subgroup #{row["Subgroup_No"]} ก่อนทำการบันทึก", 
                                            "ข้อมูลไม่ครบถ้วน (Incomplete Data)", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }
                }
            }

            try
            {
                var summaryDict = PerformCalculations();

                if (_studyType == "Stability Study")
                {
                    summaryDict["Historical_Xbarbar"] = HistXbarbarBox.Text;
                    summaryDict["Historical_Rbar"] = HistRbarBox.Text;
                    summaryDict["Historical_Trials"] = HistTrialsBox.Text;
                    summaryDict["Remarks"] = TxtStabilityRemarks.Text;
                    summaryDict["Location"] = MetaLocationBox.Text;
                    summaryDict["ControlNo"] = MetaControlNoBox.Text;
                    summaryDict["Description"] = MetaDescriptionBox.Text;
                    summaryDict["Model"] = MetaModelBox.Text;
                    summaryDict["PartName"] = MetaPartNameBox.Text;
                    summaryDict["Owner"] = MetaOwnerBox.Text;
                    summaryDict["Performer"] = MetaPerformerBox.Text;
                    summaryDict["Appraiser"] = MetaAppraiserBox.Text;
                    summaryDict["PerformDate"] = MetaPerformDateBox.Text;
                    summaryDict["NextDueDate"] = MetaNextDueBox.Text;
                    summaryDict["StabilityStatus"] = TxtStabilityStatus.Text;
                }
                else
                {
                    summaryDict["SpecType"] = SpecTypeBox?.SelectedItem is ComboBoxItem specTypeItem ? specTypeItem.Content.ToString() : "Two-sided";
                    summaryDict["USL"] = UslBox?.Text;
                    summaryDict["LSL"] = LslBox?.Text;
                    summaryDict["Target"] = TargetBox?.Text;
                    summaryDict["Median"] = MedianBox?.Text;
                }

                string summaryJson = System.Text.Json.JsonSerializer.Serialize(summaryDict);

                int? opCount = int.TryParse(OperatorCountBox.Text, out int parsedOp) ? parsedOp : (int?)null;
                int? partCount = int.TryParse(PartCountBox.Text, out int parsedPart) ? parsedPart : (int?)null;
                int? trialCount = int.TryParse(TrialCountBox.Text, out int parsedTrial) ? parsedTrial : (int?)null;

                if (_currentMapping != null)
                {
                    if (_currentMapping.IsVariable)
                    {
                        if (_studyType == "Stability Study")
                        {
                            _currentMapping.PerformDateStability = DateTime.Today;
                            _currentMapping.NextDueDateStability = _newNextDueDate;
                        }
                        else if (_studyType == "Linearity & Bias Study")
                        {
                            _currentMapping.PerformDateLinearity = DateTime.Today;
                            _currentMapping.NextDueDateLinearity = _newNextDueDate;
                        }
                        else // Gage R&R
                        {
                            _currentMapping.PerformDateGrr = DateTime.Today;
                            _currentMapping.NextDueDateGrr = _newNextDueDate;
                        }
                    }
                    else
                    {
                        _currentMapping.PerformDateAttribute = DateTime.Today;
                        _currentMapping.NextDueDateAttribute = _newNextDueDate;
                    }

                    await _auth.UpdateMappingAsync(
                        _currentMapping.CppId,
                        _currentMapping.ProcessId,
                        _currentMapping.ParameterId,
                        _currentMapping.PerformDate,
                        _currentMapping.NextDueDate,
                        _currentMapping.IsActive,
                        _currentMapping.NextDueDateGrr,
                        _currentMapping.NextDueDateLinearity,
                        _currentMapping.NextDueDateStability,
                        _currentMapping.NextDueDateAttribute,
                        _currentMapping.PerformDateGrr,
                        _currentMapping.PerformDateLinearity,
                        _currentMapping.PerformDateStability,
                        _currentMapping.PerformDateAttribute
                    );
                }

                string? studyComment = (_studyType == "Stability Study") ? null : TxtComment.Text;
                await MsaDbService.SaveStudyAsync(
                    _studyType,
                    _dataTable,
                    _machine,
                    _process,
                    _parameter,
                    _user,
                    _nextDueMonths,
                    _newNextDueDate,
                    _operatorNames,
                    opCount,
                    partCount,
                    trialCount,
                    summaryJson,
                    studyComment);

                MessageBox.Show("ส่งข้อมูลให้ Admin ตรวจสอบเรียบร้อยแล้ว (Submitted for Admin Approval successfully)", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการบันทึกข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SetAcceptanceStatus(Border border, TextBlock textBlock, string status)
        {
            textBlock.Text = status;
            if (status == "-")
            {
                border.Background = Brushes.Transparent;
                textBlock.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
            }
            else if (status.Contains("Conditionally"))
            {
                border.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF9C3")); // light yellow
                textBlock.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#854D0E")); // dark yellow
            }
            else if (status.Contains("Not Acceptable") || status.Contains("Fail"))
            {
                border.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2")); // light red
                textBlock.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B")); // dark red
            }
            else // Acceptable / Pass
            {
                border.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DCFCE7")); // light green
                textBlock.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#166534")); // dark green
            }
        }

        private void DrawLinearityChart(Canvas canvas)
        {
            if (_dataTable == null) return;
            canvas.Children.Clear();

            int parts = 0;
            int trials = 0;
            int.TryParse(PartCountBox.Text, out parts);
            int.TryParse(TrialCountBox.Text, out trials);

            if (parts <= 0 || trials <= 0) return;

            // Find the Reference Value row
            DataRow? refRow = null;
            foreach (DataRow row in _dataTable.Rows)
            {
                if (row["Trials"]?.ToString() == "Reference Value, x")
                {
                    refRow = row;
                    break;
                }
            }
            if (refRow == null) return;

            // Gather data points (Reference Value, Bias)
            List<double> refValues = new();
            List<double> biasValues = new();
            List<(double X, double Y)> points = new();

            for (int p = 1; p <= parts; p++)
            {
                string colName = $"{p}";
                if (!_dataTable.Columns.Contains(colName)) continue;

                double xVal = 0;
                if (refRow[colName] == DBNull.Value || !double.TryParse(refRow[colName].ToString(), out xVal))
                {
                    continue;
                }

                for (int t = 0; t < trials; t++)
                {
                    if (t < _dataTable.Rows.Count)
                    {
                        string trialLabel = _dataTable.Rows[t]["Trials"]?.ToString() ?? "";
                        if (int.TryParse(trialLabel, out _))
                        {
                            double meas = 0;
                            if (_dataTable.Rows[t][colName] != DBNull.Value && double.TryParse(_dataTable.Rows[t][colName].ToString(), out meas))
                            {
                                double bias = meas - xVal;
                                refValues.Add(xVal);
                                biasValues.Add(bias);
                                points.Add((xVal, bias));
                            }
                        }
                    }
                }
            }

            if (points.Count == 0) return;

            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 300;

            double leftMargin = 60;
            double rightMargin = 40;
            double topMargin = 30;
            double bottomMargin = 45;

            double plotWidth = width - leftMargin - rightMargin;
            double plotHeight = height - topMargin - bottomMargin;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            // Draw Background Area
            Rectangle plotArea = new Rectangle
            {
                Width = plotWidth,
                Height = plotHeight,
                Fill = Brushes.White,
                Stroke = Brushes.Black,
                StrokeThickness = 1
            };
            Canvas.SetLeft(plotArea, leftMargin);
            Canvas.SetTop(plotArea, topMargin);
            canvas.Children.Add(plotArea);

            // Compute regression
            int N = refValues.Count;
            double xMean = refValues.Average();
            double yMean = biasValues.Average();

            double sumSqX = 0;
            double sumSqY = 0;
            double sumProduct = 0;

            for (int i = 0; i < N; i++)
            {
                double diffX = refValues[i] - xMean;
                double diffY = biasValues[i] - yMean;
                sumSqX += diffX * diffX;
                sumSqY += diffY * diffY;
                sumProduct += diffX * diffY;
            }

            double slope = sumSqX != 0 ? sumProduct / sumSqX : 0;
            double intercept = yMean - slope * xMean;

            double sse = sumSqY - slope * sumProduct;
            double dfRegression = N - 2;
            double s = dfRegression > 0 ? Math.Sqrt(Math.Max(0, sse / dfRegression)) : 0;
            double tCritical = dfRegression > 0 ? MsaCalculator.GetCriticalT(dfRegression, 0.975) : 0;

            // X scale bounds
            double xMin = refValues.Min();
            double xMax = refValues.Max();
            double xRange = xMax - xMin;
            if (xRange == 0) xRange = 1.0;
            xMin -= 0.1 * xRange;
            xMax += 0.1 * xRange;
            xRange = xMax - xMin;

            // Y scale bounds including 0, bias points, and CI bounds
            double yMin = 0.0;
            double yMax = 0.0;
            foreach (var pt in points)
            {
                if (pt.Y < yMin) yMin = pt.Y;
                if (pt.Y > yMax) yMax = pt.Y;
            }

            var distinctRefs = refValues.Distinct().OrderBy(x => x).ToList();
            foreach (double rx in distinctRefs)
            {
                double se = sumSqX != 0 ? s * Math.Sqrt((1.0 / N) + Math.Pow(rx - xMean, 2) / sumSqX) : 0;
                double ci = tCritical * se;
                double yFit = slope * rx + intercept;
                double yL = yFit - ci;
                double yU = yFit + ci;
                if (yL < yMin) yMin = yL;
                if (yU > yMax) yMax = yU;
            }

            double yRange = yMax - yMin;
            if (yRange == 0) yRange = 1.0;
            yMin -= 0.15 * yRange;
            yMax += 0.15 * yRange;
            yRange = yMax - yMin;

            Func<double, double> getXPixel = (x) => leftMargin + ((x - xMin) / xRange) * plotWidth;
            Func<double, double> getYPixel = (y) => topMargin + plotHeight - ((y - yMin) / yRange) * plotHeight;

            // Draw Grid Lines & Ticks
            // Horizontal lines
            for (int i = 0; i <= 4; i++)
            {
                double yVal = yMin + i * (yRange / 4.0);
                double yPos = getYPixel(yVal);

                // Grid line (excluding top and bottom)
                if (i > 0 && i < 4)
                {
                    Line gridLine = new Line
                    {
                        X1 = leftMargin,
                        X2 = leftMargin + plotWidth,
                        Y1 = yPos,
                        Y2 = yPos,
                        Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0")),
                        StrokeThickness = 0.6,
                        StrokeDashArray = new DoubleCollection(new double[] { 3, 3 })
                    };
                    canvas.Children.Add(gridLine);
                }

                // Tick
                Line tickLine = new Line
                {
                    X1 = leftMargin - 4,
                    X2 = leftMargin,
                    Y1 = yPos,
                    Y2 = yPos,
                    Stroke = Brushes.Black,
                    StrokeThickness = 1
                };
                canvas.Children.Add(tickLine);

                // Y label
                TextBlock tickLabel = new TextBlock
                {
                    Text = yVal.ToString("F3"),
                    FontSize = 9,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(tickLabel, leftMargin - 45);
                Canvas.SetTop(tickLabel, yPos - 6);
                canvas.Children.Add(tickLabel);
            }

            // X-Ticks at distinct reference values
            foreach (double rx in distinctRefs)
            {
                double xPos = getXPixel(rx);
                // Tick line
                Line tickLine = new Line
                {
                    X1 = xPos,
                    X2 = xPos,
                    Y1 = topMargin + plotHeight,
                    Y2 = topMargin + plotHeight + 4,
                    Stroke = Brushes.Black,
                    StrokeThickness = 1
                };
                canvas.Children.Add(tickLine);

                // Label
                TextBlock tickLabel = new TextBlock
                {
                    Text = rx.ToString("F1"),
                    FontSize = 9,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(tickLabel, xPos - 12);
                Canvas.SetTop(tickLabel, topMargin + plotHeight + 6);
                canvas.Children.Add(tickLabel);
            }

            // Zero Line (Bias = 0)
            if (yMin <= 0 && yMax >= 0)
            {
                double yZero = getYPixel(0.0);
                Line zeroLine = new Line
                {
                    X1 = leftMargin,
                    X2 = leftMargin + plotWidth,
                    Y1 = yZero,
                    Y2 = yZero,
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8")),
                    StrokeThickness = 1.2
                };
                canvas.Children.Add(zeroLine);
            }

            // Regression Line
            Line regLine = new Line
            {
                X1 = getXPixel(xMin),
                X2 = getXPixel(xMax),
                Y1 = getYPixel(slope * xMin + intercept),
                Y2 = getYPixel(slope * xMax + intercept),
                Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D4ED8")), // Royal Blue
                StrokeThickness = 2
            };
            canvas.Children.Add(regLine);

            // Confidence Intervals
            int steps = 60;
            double stepX = (xMax - xMin) / steps;
            PointCollection upperCiPoints = new PointCollection();
            PointCollection lowerCiPoints = new PointCollection();

            for (int i = 0; i <= steps; i++)
            {
                double rx = xMin + i * stepX;
                double se = sumSqX != 0 ? s * Math.Sqrt((1.0 / N) + Math.Pow(rx - xMean, 2) / sumSqX) : 0;
                double ci = tCritical * se;
                double yFit = slope * rx + intercept;

                upperCiPoints.Add(new System.Windows.Point(getXPixel(rx), getYPixel(yFit + ci)));
                lowerCiPoints.Add(new System.Windows.Point(getXPixel(rx), getYPixel(yFit - ci)));
            }

            for (int i = 0; i < steps; i++)
            {
                Line upperSegment = new Line
                {
                    X1 = upperCiPoints[i].X,
                    Y1 = upperCiPoints[i].Y,
                    X2 = upperCiPoints[i + 1].X,
                    Y2 = upperCiPoints[i + 1].Y,
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444")),
                    StrokeThickness = 1.2,
                    StrokeDashArray = new DoubleCollection(new double[] { 3, 3 })
                };
                canvas.Children.Add(upperSegment);

                Line lowerSegment = new Line
                {
                    X1 = lowerCiPoints[i].X,
                    Y1 = lowerCiPoints[i].Y,
                    X2 = lowerCiPoints[i + 1].X,
                    Y2 = lowerCiPoints[i + 1].Y,
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444")),
                    StrokeThickness = 1.2,
                    StrokeDashArray = new DoubleCollection(new double[] { 3, 3 })
                };
                canvas.Children.Add(lowerSegment);
            }

            // Draw Data Points
            foreach (var pt in points)
            {
                double px = getXPixel(pt.X);
                double py = getYPixel(pt.Y);

                Ellipse dot = new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444")),
                    Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B91C1C")),
                    StrokeThickness = 1
                };
                Canvas.SetLeft(dot, px - 3);
                Canvas.SetTop(dot, py - 3);
                canvas.Children.Add(dot);
            }

            // Labels
            TextBlock xl = new TextBlock
            {
                Text = "Reference Value",
                FontWeight = FontWeights.Bold,
                FontSize = 10,
                Foreground = Brushes.Black
            };
            Canvas.SetLeft(xl, leftMargin + (plotWidth - 80) / 2);
            Canvas.SetTop(xl, topMargin + plotHeight + 22);
            canvas.Children.Add(xl);

            Grid ylContainer = new Grid
            {
                Width = 20,
                Height = plotHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock yl = new TextBlock
            {
                Text = "Bias",
                FontWeight = FontWeights.Bold,
                FontSize = 10,
                Foreground = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            yl.LayoutTransform = new RotateTransform(-90);
            ylContainer.Children.Add(yl);
            Canvas.SetLeft(ylContainer, leftMargin - 58);
            Canvas.SetTop(ylContainer, topMargin);
            canvas.Children.Add(ylContainer);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }

    public class AnovaRowItem
    {
        public string Source { get; set; } = "";
        public int DF { get; set; }
        public double SS { get; set; }
        public double MS { get; set; }
        public string F { get; set; } = "";
        public string P { get; set; } = "";
    }

    public class AttributeAgreementItem
    {
        public string Appraiser { get; set; } = "";
        public int Inspection { get; set; }
        public int Match { get; set; }
        public double Percent { get; set; }
    }

    public class AttributeBetweenAgreementItem
    {
        public string Type { get; set; } = "";
        public int Inspection { get; set; }
        public int Match { get; set; }
        public double Percent { get; set; }
    }

    public class KappaItem
    {
        public string Between { get; set; } = "";
        public double Kappa { get; set; }
        public string Result { get; set; } = "";
    }

    public class EffectivenessItem
    {
        public string Appraiser { get; set; } = "";
        public int GoodCorrect { get; set; }
        public int BadCorrect { get; set; }
        public int TotalCorrect { get; set; }
        public int Miss { get; set; }
        public int FalseAlarms { get; set; }
        public int GrandTotal { get; set; }
        public double Effectiveness { get; set; }
        public double MissRate { get; set; }
        public double FalseAlarmRate { get; set; }
        public string EffectivenessResult { get; set; } = "";
        public string MissResult { get; set; } = "";
        public string FalseAlarmResult { get; set; } = "";
    }
}
