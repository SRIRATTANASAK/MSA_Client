using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class ControlMappingView : UserControl
    {
        private readonly AuthService _auth = new();

        private bool _suppress;
        private Guid _controlId = Guid.Empty;
        private bool? _controlIsVariable = null;

        private List<ControlProcessParameter> _mappings = new();
        private User _currentUser = new();

        public bool IsAdmin => _currentUser?.Role == "ADMIN";

        public ControlMappingView() : this(new User())
        {
        }

        public ControlMappingView(User currentUser)
        {
            InitializeComponent();
            _currentUser = currentUser;
            Loaded += View_Loaded;
        }

        private void View_Loaded(object sender, RoutedEventArgs e)
        {
            LoadMachines();
            LoadProcesses();
            LoadParameters();
            ValidateUI();
        }

        // =========================
        // ✅ Selected ID
        // =========================
        private Guid SelectedMachine =>
            MachineBox.SelectedItem is Machine m ? m.MachineId : Guid.Empty;

        private Guid SelectedProcess =>
            ProcessBox.SelectedItem is Process p ? p.ProcessId : Guid.Empty;

        private Guid SelectedParameter =>
            ParameterBox.SelectedItem is Parameter p ? p.ParameterId : Guid.Empty;

        // =========================
        // ✅ Load Machine
        // =========================
        private async void LoadMachines()
        {
            _suppress = true;

            var list = await _auth.GetAllMachinesAsync();

            list.Insert(0, new Machine
            {
                MachineId = Guid.Empty,
                MachineCode = "-- Select Machine --"
            });

            MachineBox.ItemsSource = list;
            MachineBox.SelectedIndex = 0;

            _suppress = false;
        }

        // =========================
        // ✅ Load Control
        // =========================
        private async void LoadControl()
        {
            _controlId = Guid.Empty;
            _controlIsVariable = null;

            if (SelectedMachine == Guid.Empty)
            {
                _suppress = true;
                DataTypeBox.SelectedIndex = 0;
                _suppress = false;
                UpdateDataTypeUI();
                ValidateUI();
                return;
            }

            var ctrls = await _auth.GetControlsByMachineAsync(SelectedMachine, _currentUser);

            if (ctrls.Count > 0)
            {
                var ctrl = ctrls[0];
                _controlId = ctrl.ControlId;
                _controlIsVariable = ctrl.IsVariable;
                ControlBox.Text = ctrl.ControlNo; // Load the actual control number
                
                // Fetch mappings inline to ensure we have the correct count immediately
                var mappings = await _auth.GetMappingsAsync(_controlId);
                _mappings = mappings;
                MappingGrid.ItemsSource = _mappings;
            }
            else
            {
                MappingGrid.ItemsSource = null;
                _mappings = new List<ControlProcessParameter>();
            }

            _suppress = true;
            DataTypeBox.SelectedIndex = 0;
            _suppress = false;

            UpdateDataTypeUI();
            ValidateUI();
        }

        // =========================
        // ✅ Load Process (MASTER)
        // =========================
        private async void LoadProcesses()
        {
            ProcessBox.ItemsSource =
                await _auth.SearchProcessesAsync(Guid.Empty, "", "ALL");

            ProcessBox.DisplayMemberPath = "ProcessName";
            ProcessBox.SelectedValuePath = "ProcessId";
        }

        // =========================
        // ✅ Load Parameter (MASTER)
        // =========================
        private async void LoadParameters()
        {
            ParameterBox.ItemsSource =
                await _auth.SearchParametersAsync(Guid.Empty, "", "ALL");

            ParameterBox.DisplayMemberPath = "ParameterName";
            ParameterBox.SelectedValuePath = "ParameterId";
        }

        // =========================
        // ✅ Load Mapping
        // =========================
        private async void LoadMappings()
        {
            if (_controlId == Guid.Empty)
            {
                MappingGrid.ItemsSource = null;
                return;
            }

            _mappings = await _auth.GetMappingsAsync(_controlId);
            MappingGrid.ItemsSource = _mappings;
        }

        // =========================
        // ✅ Event
        // =========================
        private void MachineBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;

            if (MachineBox.SelectedItem is Machine m && m.MachineId != Guid.Empty)
            {
                ControlBox.Text = m.MachineCode;

                _suppress = true;
                DataTypeBox.SelectedIndex = m.IsVariable ? 1 : 2;
                _suppress = false;
                UpdateDataTypeUI();

                LoadControl();
            }
            else
            {
                ControlBox.Text = "";
                _controlId = Guid.Empty;
                _suppress = true;
                DataTypeBox.SelectedIndex = 0;
                _suppress = false;
                MappingGrid.ItemsSource = null;
                _mappings = new List<ControlProcessParameter>();
                UpdateDataTypeUI();
                ValidateUI();
            }
        }

        private void ProcessBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;

            ValidateUI();
        }

        private void ParameterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;

            ValidateUI();
        }

        private void DataTypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress) return;

            UpdateDataTypeUI();
            ValidateUI();
        }

        private void UpdateDataTypeUI()
        {
            if (DataTypeBox.SelectedItem is ComboBoxItem selected)
            {
                string? typeStr = selected.Content?.ToString();
                if (typeStr == "Variable")
                {
                    GrrLabel.Visibility = Visibility.Visible;
                    NextDueDatePicker.Visibility = Visibility.Visible;
                    LinearityLabel.Visibility = Visibility.Visible;
                    LinearityDueDatePicker.Visibility = Visibility.Visible;
                    StabilityLabel.Visibility = Visibility.Visible;
                    StabilityDueDatePicker.Visibility = Visibility.Visible;

                    AttributeLabel.Visibility = Visibility.Collapsed;
                    AttributeDueDatePicker.Visibility = Visibility.Collapsed;

                    if (GrrDueColumn != null) GrrDueColumn.Visibility = Visibility.Visible;
                    if (LinearityDueColumn != null) LinearityDueColumn.Visibility = Visibility.Visible;
                    if (StabilityDueColumn != null) StabilityDueColumn.Visibility = Visibility.Visible;
                    if (AttributeDueColumn != null) AttributeDueColumn.Visibility = Visibility.Collapsed;
                }
                else if (typeStr == "Attribute")
                {
                    GrrLabel.Visibility = Visibility.Collapsed;
                    NextDueDatePicker.Visibility = Visibility.Collapsed;
                    LinearityLabel.Visibility = Visibility.Collapsed;
                    LinearityDueDatePicker.Visibility = Visibility.Collapsed;
                    StabilityLabel.Visibility = Visibility.Collapsed;
                    StabilityDueDatePicker.Visibility = Visibility.Collapsed;

                    AttributeLabel.Visibility = Visibility.Visible;
                    AttributeDueDatePicker.Visibility = Visibility.Visible;

                    if (GrrDueColumn != null) GrrDueColumn.Visibility = Visibility.Collapsed;
                    if (LinearityDueColumn != null) LinearityDueColumn.Visibility = Visibility.Collapsed;
                    if (StabilityDueColumn != null) StabilityDueColumn.Visibility = Visibility.Collapsed;
                    if (AttributeDueColumn != null) AttributeDueColumn.Visibility = Visibility.Visible;
                }
                else
                {
                    GrrLabel.Visibility = Visibility.Collapsed;
                    NextDueDatePicker.Visibility = Visibility.Collapsed;
                    LinearityLabel.Visibility = Visibility.Collapsed;
                    LinearityDueDatePicker.Visibility = Visibility.Collapsed;
                    StabilityLabel.Visibility = Visibility.Collapsed;
                    StabilityDueDatePicker.Visibility = Visibility.Collapsed;

                    AttributeLabel.Visibility = Visibility.Collapsed;
                    AttributeDueDatePicker.Visibility = Visibility.Collapsed;

                    if (GrrDueColumn != null) GrrDueColumn.Visibility = Visibility.Visible;
                    if (LinearityDueColumn != null) LinearityDueColumn.Visibility = Visibility.Visible;
                    if (StabilityDueColumn != null) StabilityDueColumn.Visibility = Visibility.Visible;
                    if (AttributeDueColumn != null) AttributeDueColumn.Visibility = Visibility.Visible;
                }
            }
            else
            {
                GrrLabel.Visibility = Visibility.Collapsed;
                NextDueDatePicker.Visibility = Visibility.Collapsed;
                LinearityLabel.Visibility = Visibility.Collapsed;
                LinearityDueDatePicker.Visibility = Visibility.Collapsed;
                StabilityLabel.Visibility = Visibility.Collapsed;
                StabilityDueDatePicker.Visibility = Visibility.Collapsed;

                AttributeLabel.Visibility = Visibility.Collapsed;
                AttributeDueDatePicker.Visibility = Visibility.Collapsed;

                if (GrrDueColumn != null) GrrDueColumn.Visibility = Visibility.Visible;
                if (LinearityDueColumn != null) LinearityDueColumn.Visibility = Visibility.Visible;
                if (StabilityDueColumn != null) StabilityDueColumn.Visibility = Visibility.Visible;
                if (AttributeDueColumn != null) AttributeDueColumn.Visibility = Visibility.Visible;
            }
        }

        // =========================
        // ✅ Validate UI
        // =========================
        private void ValidateUI()
        {
            bool hasMachine = SelectedMachine != Guid.Empty;
            ControlBox.IsEnabled = hasMachine;

            ProcessBox.IsEnabled = hasMachine;
            bool hasProcess = SelectedProcess != Guid.Empty;

            ParameterBox.IsEnabled = hasMachine && hasProcess;
            bool hasParameter = SelectedParameter != Guid.Empty;

            DataTypeBox.IsEnabled = false;

            if (hasMachine)
            {
                if (MachineBox.SelectedItem is Machine m)
                {
                    _suppress = true;
                    DataTypeBox.SelectedIndex = m.IsVariable ? 1 : 2;
                    _suppress = false;
                    UpdateDataTypeUI();
                }
            }
            else
            {
                // Reset DataTypeBox to unselected and hide DatePickers if no machine is selected
                if (DataTypeBox.SelectedIndex != 0)
                {
                    _suppress = true;
                    DataTypeBox.SelectedIndex = 0;
                    _suppress = false;
                    UpdateDataTypeUI();
                }
            }

            bool hasDataType = DataTypeBox.SelectedIndex > 0;
            bool ready = hasMachine && hasProcess && hasParameter && hasDataType;
            AddMappingButton.IsEnabled = ready;

            if (ready)
                CheckDuplicate();
            else
                AddMappingButton.Content = "➕ Add Mapping";
        }

        // =========================
        // ✅ Check Duplicate
        // =========================
        private void CheckDuplicate()
        {
            bool dup = _mappings.Any(x =>
                x.ProcessId == SelectedProcess &&
                x.ParameterId == SelectedParameter);

            if (dup)
            {
                AddMappingButton.IsEnabled = false;
                AddMappingButton.Content = "⚠ Duplicate";
            }
            else
            {
                AddMappingButton.Content = "➕ Add Mapping";
            }
        }

        // =========================
        // ✅ Add Mapping
        // =========================
        private async void AddMapping_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedMachine == Guid.Empty)
            {
                MessageBox.Show("กรุณาเลือก Machine");
                return;
            }

            if (string.IsNullOrWhiteSpace(ControlBox.Text))
            {
                MessageBox.Show("กรุณากรอก Control No");
                return;
            }

            if (SelectedProcess == Guid.Empty || SelectedParameter == Guid.Empty)
            {
                MessageBox.Show("กรุณาเลือก Process / Parameter");
                return;
            }

            if (DataTypeBox.SelectedIndex <= 0)
            {
                MessageBox.Show("กรุณาเลือก Data Type");
                return;
            }

            if (_currentUser.Role != "ADMIN")
            {
                bool hasPermission = await _auth.HasProcessPermissionAsync(_currentUser.UserId, SelectedProcess, "can_create");
                if (!hasPermission)
                {
                    MessageBox.Show("คุณไม่มีสิทธิ์เพิ่ม Mapping สำหรับกระบวนการนี้ (Permission Denied)");
                    return;
                }
            }

            bool isVariable = (DataTypeBox.SelectedIndex == 1);

            try
            {
                if (_controlId == Guid.Empty)
                {
                    // Create a new Control Number record
                    var newControlId = Guid.NewGuid();
                    var ctrl = new ControlNumber
                    {
                        ControlId = newControlId,
                        MachineId = SelectedMachine,
                        ControlNo = ControlBox.Text.Trim(),
                        Description = MachineBox.SelectedItem is Machine mach ? mach.MachineName : "",
                        IsActive = true,
                        IsVariable = isVariable
                    };
                    await _auth.CreateControlNumberAsync(ctrl);
                    _controlId = newControlId;
                }
                else
                {
                    // Update variable type to match chosen type
                    await _auth.UpdateControlVariableTypeAsync(_controlId, isVariable);
                }

                // กันซ้ำ (load to verify duplicate mappings)
                LoadMappings();
                if (_mappings.Any(x => x.ProcessId == SelectedProcess && x.ParameterId == SelectedParameter))
                {
                    MessageBox.Show("❗ Mapping ซ้ำ");
                    return;
                }

                DateTime? nextDueDateGrr = null;
                DateTime? nextDueDateLinearity = null;
                DateTime? nextDueDateStability = null;
                DateTime? nextDueDateAttribute = null;

                if (isVariable)
                {
                    nextDueDateGrr = NextDueDatePicker.SelectedDate;
                    nextDueDateLinearity = LinearityDueDatePicker.SelectedDate;
                    nextDueDateStability = StabilityDueDatePicker.SelectedDate;
                }
                else
                {
                    nextDueDateAttribute = AttributeDueDatePicker.SelectedDate;
                }

                await _auth.AddMappingAsync(
                    _controlId, 
                    SelectedProcess, 
                    SelectedParameter, 
                    null, 
                    null,
                    nextDueDateGrr,
                    nextDueDateLinearity,
                    nextDueDateStability,
                    nextDueDateAttribute
                );

                // Clear dates and inputs after successful add, leaving only Control No (Machine)
                _controlIsVariable = isVariable;

                _suppress = true;
                ProcessBox.SelectedIndex = -1;
                ParameterBox.SelectedIndex = -1;
                if (MachineBox.SelectedItem is Machine m && m.MachineId != Guid.Empty)
                {
                    DataTypeBox.SelectedIndex = m.IsVariable ? 1 : 2;
                }
                else
                {
                    DataTypeBox.SelectedIndex = 0;
                }

                NextDueDatePicker.SelectedDate = null;
                LinearityDueDatePicker.SelectedDate = null;
                StabilityDueDatePicker.SelectedDate = null;
                AttributeDueDatePicker.SelectedDate = null;
                _suppress = false;

                LoadMappings();
                UpdateDataTypeUI();
                ValidateUI();
                MessageBox.Show("เพิ่ม Control Mapping สำเร็จ", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("❌ Error: " + ex.Message);
            }
        }

        private async void EditMapping_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is not ControlProcessParameter row)
                return;

            if (_currentUser.Role != "ADMIN")
            {
                bool hasPermission = await _auth.HasProcessPermissionAsync(_currentUser.UserId, row.ProcessId, "can_edit");
                if (!hasPermission)
                {
                    MessageBox.Show("คุณไม่มีสิทธิ์แก้ไข Mapping สำหรับกระบวนการนี้ (Permission Denied)");
                    return;
                }
            }

            var win = new MappingEditWindow(row, _currentUser)
            {
                Owner = Window.GetWindow(this)
            };

            if (win.ShowDialog() == true)
            {
                LoadMappings();
            }
        }

        private async void StatusCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox cb && cb.DataContext is ControlProcessParameter row)
            {
                if (_currentUser.Role != "ADMIN")
                {
                    MessageBox.Show("คุณไม่มีสิทธิ์แก้ไขสถานะ (Permission Denied)");
                    cb.IsChecked = !cb.IsChecked;
                    return;
                }

                try
                {
                    await _auth.UpdateMappingAsync(row.CppId, row.ProcessId, row.ParameterId, row.PerformDate, row.NextDueDate, cb.IsChecked == true);
                    row.IsActive = cb.IsChecked == true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("❌ Error: " + ex.Message);
                    cb.IsChecked = !cb.IsChecked;
                }
            }
        }

        // =========================
        // ✅ Delete
        // =========================
        private async void DeleteMapping_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is not ControlProcessParameter row)
                return;

            if (_currentUser.Role != "ADMIN")
            {
                bool hasPermission = await _auth.HasProcessPermissionAsync(_currentUser.UserId, row.ProcessId, "can_edit");
                if (!hasPermission)
                {
                    MessageBox.Show("คุณไม่มีสิทธิ์ลบ Mapping สำหรับกระบวนการนี้ (Permission Denied)");
                    return;
                }
            }

            if (MessageBox.Show("การลบอาจจะส่งผลเสียต่อข้อมูลในการทำ MSA\nคุณแน่ใจหรือไม่ที่จะลบข้อมูลนี้?", "คำเตือน (Warning)",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            await _auth.DeleteMappingAsync(row.CppId);
            LoadMappings();
        }

        private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            var selectedRows = _mappings.Where(x => x.IsSelected).ToList();
            if (selectedRows.Count == 0)
            {
                MessageBox.Show("กรุณาเลือกข้อมูลที่ต้องการลบอย่างน้อย 1 รายการ (Please select at least 1 item to delete)", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (_currentUser.Role != "ADMIN")
            {
                foreach (var row in selectedRows)
                {
                    bool hasPermission = await _auth.HasProcessPermissionAsync(_currentUser.UserId, row.ProcessId, "can_edit");
                    if (!hasPermission)
                    {
                        MessageBox.Show($"คุณไม่มีสิทธิ์ลบ Mapping สำหรับกระบวนการ {row.ProcessName} (Permission Denied)");
                        return;
                    }
                }
            }

            if (MessageBox.Show("การลบอาจจะส่งผลเสียต่อข้อมูลในการทำ MSA\nคุณแน่ใจหรือไม่ที่จะลบข้อมูลทั้งหมดที่เลือก?", "คำเตือน (Warning)",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            try
            {
                foreach (var row in selectedRows)
                {
                    await _auth.DeleteMappingAsync(row.CppId);
                }
                LoadMappings();
                MessageBox.Show("ลบข้อมูลที่เลือกทั้งหมดเรียบร้อยแล้ว", "สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("เกิดข้อผิดพลาดในการลบข้อมูล: " + ex.Message, "ข้อผิดพลาด", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}