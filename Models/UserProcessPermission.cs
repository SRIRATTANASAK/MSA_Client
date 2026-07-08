using System;

namespace MSA_Client.Models
{
    public class UserProcessPermission
    {
        public Guid ProcessId { get; set; }
        public string ProcessCode { get; set; } = "";
        public string ProcessName { get; set; } = "";
        public bool CanView { get; set; }
        public bool CanCreate { get; set; }
        public bool CanEdit { get; set; }
    }
}
