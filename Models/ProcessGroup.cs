using System;
using System.Collections.Generic;

namespace MSA_Client.Models
{
    public class ProcessGroup
    {
        public string ProcessName { get; set; } = "";
        public List<ParameterItem> Parameters { get; set; } = new();
    }

    public class ParameterItem
    {
        public Guid ParameterId { get; set; }
        public string ParameterName { get; set; } = "";
    }
}