using System;
using System.Windows;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class ParameterEditWindow : Window
    {
        private readonly AuthService _auth = new();
        private readonly Parameter? _parameter;

        public ParameterEditWindow()
        {
            InitializeComponent();
            Title = "Add Parameter";
            ValidateForm();
        }

        public ParameterEditWindow(Parameter parameter)
        {
            InitializeComponent();
            _parameter = parameter;

            ParameterCodeBox.Text = parameter.ParameterCode;
            ParameterNameBox.Text = parameter.ParameterName;
            MeasurementUnitBox.Text = parameter.MeasurementUnit;
            RemarkBox.Text = parameter.Remark;
            IsActiveCheckBox.IsChecked = parameter.IsActive;

            ValidateForm(); // ✅ สำคัญ
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ParameterCodeBox.Text) ||
                string.IsNullOrWhiteSpace(ParameterNameBox.Text))
            {
                MessageBox.Show("กรุณากรอกข้อมูล");
                return;
            }

            if (_parameter == null)
            {
                var p = new Parameter
                {
                    ParameterId = Guid.NewGuid(),
                    ParameterCode = ParameterCodeBox.Text.Trim(),
                    ParameterName = ParameterNameBox.Text.Trim(),
                    MeasurementUnit = MeasurementUnitBox.Text.Trim(),
                    Remark = RemarkBox.Text.Trim(),
                    IsActive = IsActiveCheckBox.IsChecked == true
                };

                await _auth.CreateParameterAsync(p);
            }
            else
            {
                _parameter.ParameterCode = ParameterCodeBox.Text.Trim();
                _parameter.ParameterName = ParameterNameBox.Text.Trim();
                _parameter.MeasurementUnit = MeasurementUnitBox.Text.Trim();
                _parameter.Remark = RemarkBox.Text.Trim();
                _parameter.IsActive = IsActiveCheckBox.IsChecked == true;

                await _auth.UpdateParameterAsync(_parameter);
            }

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
        private void Input_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            ValidateForm();
        }
        private void ValidateForm()
        {
            bool isValid =
                !string.IsNullOrWhiteSpace(ParameterCodeBox.Text) &&
                !string.IsNullOrWhiteSpace(ParameterNameBox.Text);

            SaveButton.IsEnabled = isValid;
        }
    }
}