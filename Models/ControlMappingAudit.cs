using System;

namespace MSA_Client.Models;

public class ControlMappingAudit
{
    public Guid AuditId { get; set; }
    public string Action { get; set; } = string.Empty;   // "ADD" / "DELETE"

    public Guid ControlId { get; set; }
    public Guid ProcessId { get; set; }
    public Guid ParameterId { get; set; }

    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;

    public DateTime ActionAt { get; set; }
}