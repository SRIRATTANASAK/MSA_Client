namespace MSA_Client.Models;

public class ControlProcessParameter
{
    public Guid CppId { get; set; }
    public Guid ControlId { get; set; }
    public Guid ProcessId { get; set; }
    public Guid ParameterId { get; set; }
    public DateTime? PerformDate { get; set; }
    public DateTime? NextDueDate { get; set; }

    public DateTime? NextDueDateGrr { get; set; }
    public DateTime? NextDueDateLinearity { get; set; }
    public DateTime? NextDueDateStability { get; set; }
    public DateTime? NextDueDateAttribute { get; set; }

    public DateTime? PerformDateGrr { get; set; }
    public DateTime? PerformDateLinearity { get; set; }
    public DateTime? PerformDateStability { get; set; }
    public DateTime? PerformDateAttribute { get; set; }

    private bool _isVariable;
    public bool IsVariable
    {
        get
        {
            if (NextDueDateAttribute.HasValue || PerformDateAttribute.HasValue)
                return false;
            if (NextDueDateGrr.HasValue || NextDueDateLinearity.HasValue || NextDueDateStability.HasValue ||
                PerformDateGrr.HasValue || PerformDateLinearity.HasValue || PerformDateStability.HasValue)
                return true;
            return _isVariable;
        }
        set
        {
            _isVariable = value;
        }
    }

    // สำหรับแสดงผลใน DataGrid (ไม่ต้องมีใน DB)
    public string ControlNo { get; set; } = "";
    public string ProcessCode { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public string ParameterCode { get; set; } = "";
    public string ParameterName { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public bool IsSelected { get; set; }
    public string DataTypeDisplay => IsVariable ? "Variable" : "Attribute";

    public string GrrDueDisplay => NextDueDateGrr.HasValue 
        ? NextDueDateGrr.Value.ToString("MMM d,yyyy", System.Globalization.CultureInfo.InvariantCulture) 
        : "-";

    public string LinearityDueDisplay => NextDueDateLinearity.HasValue 
        ? NextDueDateLinearity.Value.ToString("MMM d,yyyy", System.Globalization.CultureInfo.InvariantCulture) 
        : "-";

    public string StabilityDueDisplay => NextDueDateStability.HasValue 
        ? NextDueDateStability.Value.ToString("MMM d,yyyy", System.Globalization.CultureInfo.InvariantCulture) 
        : "-";

    public string AttributeDueDisplay => NextDueDateAttribute.HasValue 
        ? NextDueDateAttribute.Value.ToString("MMM d,yyyy", System.Globalization.CultureInfo.InvariantCulture) 
        : "-";
}