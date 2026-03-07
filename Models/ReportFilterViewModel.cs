using System.ComponentModel.DataAnnotations;

namespace CRFTracker.Models
{
    public class ReportFilterViewModel
    {
        [Display(Name = "Start Date")]
        [DataType(DataType.Date)]
        public DateTime? StartDate { get; set; }

        [Display(Name = "End Date")]
        [DataType(DataType.Date)]
        public DateTime? EndDate { get; set; }

        [Display(Name = "Department")]
        public string? Department { get; set; }

        [Display(Name = "Status")]
        public string? Status { get; set; }

        [Display(Name = "Priority")]
        public string? Priority { get; set; }

        [Display(Name = "Employee")]
        public string? EmployeeCode { get; set; }

        [Display(Name = "CRF Type")]
        public string? Type { get; set; }

        // For dropdown lists
        public List<string> Departments { get; set; } = new List<string>();
        public List<string> Statuses { get; set; } = new List<string>();
        public List<string> Priorities { get; set; } = new List<string>();
        public List<string> Types { get; set; } = new List<string>();
        public List<EmployeeViewModel> Employees { get; set; } = new List<EmployeeViewModel>();

        // Results
        public List<CRFReportViewModel> ReportData { get; set; } = new List<CRFReportViewModel>();
        public string UserRole { get; set; } = string.Empty;
    }

    public class CRFReportViewModel
    {
        public int CRFId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string CreatedBy { get; set; } = string.Empty;
        public string CreatedByName { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime? RequestedDate { get; set; }
        public string? DepartmentHead { get; set; }
        public string? TeamLead { get; set; }
        public string? Developers { get; set; }
        public string? Testers { get; set; }
        public DateTime? DevelopmentStartDate { get; set; }
        public DateTime? DevelopmentCompletedDate { get; set; }
        public DateTime? UatCompletedDate { get; set; }
        public DateTime? LiveAndClosedDate { get; set; }
        public string? DeptHeadAction { get; set; }
        public DateTime? DeptHeadActionAt { get; set; }
        public string? CtoAction { get; set; }
        public DateTime? CtoActionAt { get; set; }
    }
}