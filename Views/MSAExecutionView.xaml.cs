using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class MSAExecutionView : UserControl
    {
        private readonly AuthService _auth = new AuthService();

        private User _currentUser = new();
        private string _defaultStudy = "Gage R&R";
        private Guid _controlId = Guid.Empty;

        public MSAExecutionView()
        {
            InitializeComponent();
            Loaded += View_Loaded;
        }

        public MSAExecutionView(User user, string defaultStudy = "Gage R&R")
        {
            InitializeComponent();
            _currentUser = user;
            _defaultStudy = defaultStudy;
            Loaded += View_Loaded;
        }

        // =========================
        // ✅ Initial Load
        // =========================
        private void View_Loaded(object sender, RoutedEventArgs e)
        {
            LoadMachines();
            StudyText.Text = _defaultStudy;
            NextDueText.Text = (_defaultStudy == "Stability Study") ? "3 Months" : "12 Months";

            if (_defaultStudy == "Gage R&R")
            {
                CalcMethodPanel.Visibility = Visibility.Visible;
                CalcMethodBox.SelectedIndex = -1;
                CalcMethodBox.IsEnabled = false;
            }
            else
            {
                CalcMethodPanel.Visibility = Visibility.Collapsed;
            }

            MappingTree.Visibility = Visibility.Collapsed;
            UpdateProceedButtonState();
        }

        // =========================
        // ✅ Load Machines (Control)
        // =========================
        private async void LoadMachines()
        {
            try
            {
                bool isVariable = (_defaultStudy != "Attribute Agreement");
                var machines = await _auth.GetMachinesByDataTypeAsync(isVariable);

                MachineBox.ItemsSource = machines;
                MachineBox.DisplayMemberPath = "MachineCode";
                MachineBox.SelectedValuePath = "MachineId";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Load machine error: " + ex.Message);
            }
        }

        // =========================
        // ✅ When Control Selected
        // =========================
        private async void MachineBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MachineBox.SelectedItem is not Machine m)
            {
                _controlId = Guid.Empty;
                MappingTree.ItemsSource = null;
                MappingTree.Visibility = Visibility.Collapsed;
                if (_defaultStudy == "Gage R&R")
                {
                    CalcMethodBox.SelectedIndex = -1;
                    CalcMethodBox.IsEnabled = false;
                }
                UpdateProceedButtonState();
                return;
            }

            try
            {
                var controls = await _auth.GetControlsByMachineAsync(m.MachineId, _currentUser);

                if (controls.Count == 0)
                {
                    MessageBox.Show("Machine นี้ไม่มี Control Number");
                    _controlId = Guid.Empty;
                    MappingTree.ItemsSource = null;
                    MappingTree.Visibility = Visibility.Collapsed;
                    if (_defaultStudy == "Gage R&R")
                    {
                        CalcMethodBox.SelectedIndex = -1;
                        CalcMethodBox.IsEnabled = false;
                    }
                    UpdateProceedButtonState();
                    return;
                }

                _controlId = controls[0].ControlId;

                if (_defaultStudy == "Gage R&R")
                {
                    CalcMethodBox.IsEnabled = true;
                    CalcMethodBox.SelectedIndex = -1;
                }

                MappingTree.ItemsSource = null;
                MappingTree.Visibility = Visibility.Collapsed;
                UpdateProceedButtonState();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Load control error: " + ex.Message);
            }
        }

        // =========================
        // ✅ Load Mapping + Group
        // =========================
        private async void LoadMapping()
        {
            try
            {
                if (_controlId == Guid.Empty)
                    return;

                var mapping = await _auth.GetMappingsAsync(_controlId);

                var grouped = mapping
                    .GroupBy(x => x.ProcessName)
                    .Select(g => new ProcessGroup
                    {
                        ProcessName = g.Key,
                        Parameters = g.Select(p => new ParameterItem
                        {
                            ParameterId = p.ParameterId,
                            ParameterName = p.ParameterName
                        }).ToList()
                    })
                    .ToList();

                MappingTree.ItemsSource = grouped;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Load mapping error: " + ex.Message);
            }
        }

        // =========================
        // ✅ Calculation Method Changed
        // =========================
        private void CalcMethodBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            MappingTree.ItemsSource = null;
            MappingTree.Visibility = Visibility.Collapsed;
            UpdateProceedButtonState();
        }

        // =========================
        // ✅ Update Proceed Button Enable State
        // =========================
        private void UpdateProceedButtonState()
        {
            bool hasControl = (MachineBox.SelectedItem != null && _controlId != Guid.Empty);
            if (_defaultStudy == "Gage R&R")
            {
                bool hasMethod = (CalcMethodBox.SelectedItem != null && CalcMethodBox.SelectedIndex >= 0);
                ProceedButton.IsEnabled = hasControl && hasMethod;
            }
            else
            {
                ProceedButton.IsEnabled = hasControl;
            }
        }

        // =========================
        // ✅ Proceed Clicked
        // =========================
        private void ProceedButton_Click(object sender, RoutedEventArgs e)
        {
            LoadMapping();
            MappingTree.Visibility = Visibility.Visible;
        }

        // =========================
        // ✅ Click Parameter
        // =========================
        private async void Parameter_Click(object sender, MouseButtonEventArgs e)
        {
            if ((sender as TextBlock)?.DataContext is not ParameterItem p)
                return;

            if (MachineBox.SelectedItem is not Machine m || m.MachineId == Guid.Empty)
            {
                MessageBox.Show("กรุณาเลือก Control Number (Machine) ก่อน", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string studyType = _defaultStudy ?? "Gage R&R";
            if (studyType == "Gage R&R")
            {
                if (CalcMethodBox.SelectedItem is ComboBoxItem selectedItem)
                {
                    studyType = selectedItem.Content?.ToString() ?? "Gage R&R (Xbar-R)";
                }
                else if (!string.IsNullOrEmpty(CalcMethodBox.Text))
                {
                    studyType = CalcMethodBox.Text;
                }
            }

            int nextDueMonths = (_defaultStudy == "Stability Study") ? 3 : 12;

            // Find matching Process Name in TreeView source
            string processName = "";
            if (MappingTree.ItemsSource is List<ProcessGroup> groupedList)
            {
                var group = groupedList.FirstOrDefault(g => g.Parameters.Any(param => param.ParameterId == p.ParameterId));
                if (group != null)
                {
                    processName = group.ProcessName;
                }
            }

            try
            {
                // Retrieve process entity
                var processes = await _auth.SearchProcessesAsync(m.MachineId, processName, "ALL");
                var proc = processes.FirstOrDefault(x => x.ProcessName == processName) ?? new Process { ProcessName = processName };

                // Retrieve parameter entity
                var parameters = await _auth.SearchParametersAsync(proc.ProcessId, p.ParameterName, "ALL");
                var paramObj = parameters.FirstOrDefault(x => x.ParameterId == p.ParameterId) ?? new Parameter { ParameterId = p.ParameterId, ParameterName = p.ParameterName };

                // Open dynamic template evaluation window
                var evalWindow = new MSAEvaluationWindow(_currentUser, m, proc, paramObj, studyType, nextDueMonths)
                {
                    Owner = Window.GetWindow(this)
                };

                evalWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading evaluation details: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}