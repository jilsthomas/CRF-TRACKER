


using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class TesterAssignment
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int CRFId { get; set; }

        [Required]
        [StringLength(6)]
        public string TesterEmpCode { get; set; } = string.Empty;

        [Required]
        [StringLength(6)]
        public string AssignedByEmpCode { get; set; } = string.Empty;

        [Required]
        public DateTime AssignedAt { get; set; } = DateTime.Now;

        [ForeignKey("CRFId")]
        public virtual CRF? CRF { get; set; }

        [NotMapped]
        public virtual EmpMaster? Tester { get; set; }

        [NotMapped]
        public virtual EmpMaster? AssignedBy { get; set; }
    }


    // Add this to your Models folder or existing ViewModels file
    public class TeamLeadTesterCombinedViewModel
    {
        public CRF CRF { get; set; }
        public string CreatedByName { get; set; }
        public string DeptHeadName { get; set; }
        public string TeamLeadName { get; set; }
        public bool IsUserTesterForThisCRF { get; set; }
        public int BugCount { get; set; }
        public bool CanReportBugs { get; set; }
        public bool IsHistorical { get; set; }
        public TesterAssignment TesterAssignment { get; set; }
        public bool IsCreatedByCurrentUser { get; set; }
        public bool IsTeamLeadForCRF { get; set; }
    }
}