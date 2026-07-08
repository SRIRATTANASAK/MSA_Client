namespace MSA_Client.Models;

public class ControlNumber
{
    public Guid ControlId { get; set; }
    public Guid MachineId { get; set; }

    public string ControlNo { get; set; } = "";
    public string? Description { get; set; }

    public bool IsActive { get; set; }
    public bool IsVariable { get; set; } = true;
}