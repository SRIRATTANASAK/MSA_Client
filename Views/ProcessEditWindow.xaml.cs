using System;
using System.Windows;
using MSA_Client.Models;
using MSA_Client.Services;

namespace MSA_Client.Views
{
    public partial class ProcessEditWindow : Window
    {
        private readonly AuthService _auth = new();
        private readonly Process? _process;
        private readonly Guid? _machineId;

        // ✅ ADD PROCESS (MASTER)
        public ProcessEditWindow()
        {
            InitializeComponent();
            Title = "Add Process";
        }

        // ✅ EDIT PROCESS (MASTER)
        public ProcessEditWindow(Process process)
        {
            InitializeComponent();
            _process = process;

            Title = "Edit Process";
            ProcessCodeBox.Text = process.ProcessCode;
            ProcessNameBox.Text = process.ProcessName;
            RemarkBox.Text = process.Remark;
            IsActiveCheckBox.IsChecked = process.IsActive;
        }

        // ✅ ADD PROCESS (CONTROL MAPPING - เดิม)
        public ProcessEditWindow(Guid machineId)
        {
            InitializeComponent();
            _machineId = machineId;
            Title = "Add Process (Mapping)";
        }

        // ✅ EDIT PROCESS (CONTROL MAPPING - เดิม)
        public ProcessEditWindow(Guid machineId, Process process)
        {
            InitializeComponent();
            _machineId = machineId;
            _process = process;

            Title = "Edit Process (Mapping)";
            ProcessCodeBox.Text = process.ProcessCode;
            ProcessNameBox.Text = process.ProcessName;
            RemarkBox.Text = process.Remark;
            IsActiveCheckBox.IsChecked = process.IsActive;
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ProcessCodeBox.Text) ||
                string.IsNullOrWhiteSpace(ProcessNameBox.Text))
            {
                MessageBox.Show("กรุณากรอก Process Code และ Process Name");
                return;
            }

            if (_process == null)
            {
                var p = new Process
                {
                    ProcessId = Guid.NewGuid(),
                    ProcessCode = ProcessCodeBox.Text.Trim(),
                    ProcessName = ProcessNameBox.Text.Trim(),
                    Remark = RemarkBox.Text.Trim(),
                    IsActive = IsActiveCheckBox.IsChecked == true,
                    MachineId = _machineId ?? Guid.Empty
                };

                await _auth.CreateProcessAsync(p);
            }
            else
            {
                _process.ProcessCode = ProcessCodeBox.Text.Trim();
                _process.ProcessName = ProcessNameBox.Text.Trim();
                _process.Remark = RemarkBox.Text.Trim();
                _process.IsActive = IsActiveCheckBox.IsChecked == true;

                await _auth.UpdateProcessAsync(_process);
            }

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}