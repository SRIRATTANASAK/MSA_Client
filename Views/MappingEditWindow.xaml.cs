using System;
using System.Windows;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class MappingEditWindow : Window
    {
        private readonly AuthService _auth = new();
        private readonly ControlProcessParameter _mapping;
        private readonly User _currentUser;

        public MappingEditWindow(ControlProcessParameter mapping, User currentUser)
        {
            InitializeComponent();
            _mapping = mapping;
            _currentUser = currentUser;
            Title = "Edit Control Mapping";
            Loaded += MappingEditWindow_Loaded;
        }

        private async void MappingEditWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // Load Master lists
                var processes = await _auth.SearchProcessesAsync(Guid.Empty, "", "ALL");
                ProcessBox.ItemsSource = processes;

                var parameters = await _auth.SearchParametersAsync(Guid.Empty, "", "ALL");
                ParameterBox.ItemsSource = parameters;

                // Bind initial values
                ControlNoBox.Text = _mapping.ControlNo;
                ProcessBox.SelectedValue = _mapping.ProcessId;
                ParameterBox.SelectedValue = _mapping.ParameterId;
                IsActiveCheckBox.IsChecked = _mapping.IsActive;
                IsActiveCheckBox.IsEnabled = _currentUser?.Role == "ADMIN";

                if (_mapping.IsVariable)
                {
                    VariableDuePanel.Visibility = Visibility.Visible;
                    AttributeDuePanel.Visibility = Visibility.Collapsed;

                    GrrDueDatePicker.SelectedDate = _mapping.NextDueDateGrr;
                    LinearityDueDatePicker.SelectedDate = _mapping.NextDueDateLinearity;
                    StabilityDueDatePicker.SelectedDate = _mapping.NextDueDateStability;
                }
                else
                {
                    VariableDuePanel.Visibility = Visibility.Collapsed;
                    AttributeDuePanel.Visibility = Visibility.Visible;

                    AttributeDueDatePicker.SelectedDate = _mapping.NextDueDateAttribute;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading data: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (ProcessBox.SelectedValue == null)
            {
                MessageBox.Show("กรุณาเลือก Process", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (ParameterBox.SelectedValue == null)
            {
                MessageBox.Show("กรุณาเลือก Parameter", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Guid processId = (Guid)ProcessBox.SelectedValue;
            Guid parameterId = (Guid)ParameterBox.SelectedValue;
            bool isActive = IsActiveCheckBox.IsChecked == true;

            DateTime? nextDueDateGrr = null;
            DateTime? nextDueDateLinearity = null;
            DateTime? nextDueDateStability = null;
            DateTime? nextDueDateAttribute = null;

            if (_mapping.IsVariable)
            {
                nextDueDateGrr = GrrDueDatePicker.SelectedDate;
                nextDueDateLinearity = LinearityDueDatePicker.SelectedDate;
                nextDueDateStability = StabilityDueDatePicker.SelectedDate;
            }
            else
            {
                nextDueDateAttribute = AttributeDueDatePicker.SelectedDate;
            }

            // Check duplicate mapping only if it changed to a different process/parameter combo
            if (processId != _mapping.ProcessId || parameterId != _mapping.ParameterId)
            {
                bool exists = await _auth.MappingExistsAsync(_mapping.ControlId, processId, parameterId);
                if (exists)
                {
                    MessageBox.Show("❗ Mapping ซ้ำ มีการเชื่อมโยงข้อมูลนี้อยู่แล้วในระบบ", "แจ้งเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            try
            {
                await _auth.UpdateMappingAsync(
                    _mapping.CppId, 
                    processId, 
                    parameterId, 
                    _mapping.PerformDate, 
                    null, 
                    isActive,
                    nextDueDateGrr,
                    nextDueDateLinearity,
                    nextDueDateStability,
                    nextDueDateAttribute,
                    _mapping.PerformDateGrr,
                    _mapping.PerformDateLinearity,
                    _mapping.PerformDateStability,
                    _mapping.PerformDateAttribute
                );
                
                // Update local mapping object properties to reflect in grid
                _mapping.ProcessId = processId;
                _mapping.ParameterId = parameterId;
                _mapping.IsActive = isActive;

                _mapping.NextDueDateGrr = nextDueDateGrr;
                _mapping.NextDueDateLinearity = nextDueDateLinearity;
                _mapping.NextDueDateStability = nextDueDateStability;
                _mapping.NextDueDateAttribute = nextDueDateAttribute;

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("❌ Error: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
