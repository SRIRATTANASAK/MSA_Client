using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


namespace MSA_Client.Models;

public class Machine
{
    public Guid MachineId { get; set; }
    public string MachineCode { get; set; } = "";
    public string MachineName { get; set; } = "";
    public string? MachineType { get; set; }
    public string? Location { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }  // optional (ถ้า query select มา)
    public bool IsSelected { get; set; }
    public bool IsVariable { get; set; } = true;
    public string DataTypeDisplay => IsVariable ? "Variable" : "Attribute";
}

