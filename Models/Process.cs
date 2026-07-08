namespace MSA_Client.Models;

public class Process
{
    public Guid ProcessId { get; set; }
    public Guid MachineId { get; set; }

    public string ProcessCode { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public string? Remark { get; set; }

    public bool IsActive { get; set; }
    public bool IsSelected { get; set; }
}