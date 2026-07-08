using System;
namespace MSA_Client.Models;

public class Parameter
{
    public Guid ParameterId { get; set; }
    public Guid ProcessId { get; set; }

    public string ParameterCode { get; set; } = "";
    public string ParameterName { get; set; } = "";
    public string? MeasurementUnit { get; set; }
    public string? Remark { get; set; }

    public bool IsActive { get; set; }
    public bool IsSelected { get; set; }
}