using MSA_Client.Models;
using MSA_Client.Services;
using System;
using System.Windows;

namespace MSA_Client.Views;

public partial class MachineEditWindow : Window
{
    private readonly AuthService _auth = new();
    private readonly bool _isEdit;
    private readonly Machine _machine;

    public MachineEditWindow(Machine? machine = null)
    {
        InitializeComponent();

        if (machine == null)
        {
            _isEdit = false;
            _machine = new Machine { MachineId = Guid.NewGuid() };
            HeaderText.Text = "Add Machine";
        }
        else
        {
            _isEdit = true;
            _machine = machine;

            HeaderText.Text = "Edit Machine";
            CodeBox.Text = machine.MachineCode;
            CodeBox.IsEnabled = false; // ✅ แนะนำ
            NameBox.Text = machine.MachineName;
            TypeBox.Text = machine.MachineType;
            LocationBox.Text = machine.Location;
            DataTypeBox.SelectedIndex = machine.IsVariable ? 0 : 1;
        }

        if (!_isEdit)
        {
            DataTypeBox.SelectedIndex = 0; // Default to Variable
        }

        CodeBox.Focus();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(CodeBox.Text))
        {
            MessageBox.Show("Machine Code ห้ามว่าง");
            CodeBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            MessageBox.Show("Machine Name ห้ามว่าง");
            NameBox.Focus();
            return;
        }

        if (DataTypeBox.SelectedIndex < 0)
        {
            MessageBox.Show("กรุณาเลือก Data Type");
            DataTypeBox.Focus();
            return;
        }

        _machine.MachineCode = CodeBox.Text.Trim();
        _machine.MachineName = NameBox.Text.Trim();
        _machine.MachineType = string.IsNullOrWhiteSpace(TypeBox.Text) ? null : TypeBox.Text.Trim();
        _machine.Location = string.IsNullOrWhiteSpace(LocationBox.Text) ? null : LocationBox.Text.Trim();
        _machine.IsVariable = DataTypeBox.SelectedIndex == 0;

        var isDuplicate = await _auth.IsMachineCodeExistsAsync(
            _machine.MachineCode,
            _isEdit ? _machine.MachineId : null);

        if (isDuplicate)
        {
            MessageBox.Show("Machine Code นี้ถูกใช้งานแล้ว");
            CodeBox.Focus();
            return;
        }

        if (_isEdit)
            await _auth.UpdateMachineAsync(_machine);
        else
            await _auth.CreateMachineAsync(_machine);

        DialogResult = true;
        Close();
    }
}