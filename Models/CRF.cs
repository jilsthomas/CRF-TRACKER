using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class CRF
    {
        [Key]
        [Column("Id")]
        public int CRFId { get; set; }

        [Required(ErrorMessage = "CRF Type is required.")]
        [StringLength(50, ErrorMessage = "Type cannot exceed 50 characters.")]
        [Column("CrfType")]
        public string Type { get; set; } = string.Empty;

        [Required(ErrorMessage = "CRF Name is required.")]
        [StringLength(100, ErrorMessage = "Name cannot exceed 100 characters.")]
        [Column("CrfName")]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(1000, ErrorMessage = "Description cannot exceed 1000 characters.")]
        public string Description { get; set; } = string.Empty;

        [Required(ErrorMessage = "Priority is required.")]
        [StringLength(20, ErrorMessage = "Priority cannot exceed 20 characters.")]
        public string Priority { get; set; } = string.Empty;

        [Required(ErrorMessage = "Department is required.")]
        [StringLength(100, ErrorMessage = "Department cannot exceed 100 characters.")]
        public string Department { get; set; } = string.Empty;

        [Required(ErrorMessage = "Created By is required.")]
        [StringLength(6, ErrorMessage = "Employee Code cannot exceed 6 characters.")]
        [Column("CreatedByEmpCode")]
        public string CreatedByEmpCode { get; set; } = string.Empty;

        [StringLength(6, ErrorMessage = "Department Head Code cannot exceed 6 characters.")]
        [Column("DepartmentHeadEmpCode")]
        public string? DepartmentHeadEmpCode { get; set; }

        [StringLength(6, ErrorMessage = "Team Lead Code cannot exceed 6 characters.")]
        [Column("TeamLeadEmpCode")]
        public string? TeamLeadEmpCode { get; set; }

        [Required(ErrorMessage = "Status is required.")]
        public int StatusId { get; set; }

        [ForeignKey("StatusId")]
        public virtual Statuses? Status { get; set; }

        [NotMapped]
        public string StatusName { get; set; } = "Draft";

        [Required(ErrorMessage = "Requested Date is required.")]
        [Column("RequestedDate")]
        public DateTime RequestedDate { get; set; } = DateTime.Now;

        [Column("CompletionDate")]
        public DateTime? CompletionDate { get; set; }

        [Column("DevelopmentCompletedDate")]
        public DateTime? DevelopmentCompletedDate { get; set; }

        [Column("UatCompletedDate")]
        public DateTime? UatCompletedDate { get; set; }

        [Column("LiveAndClosedDate")]
        public DateTime? LiveAndClosedDate { get; set; }

        [Column("TargetLiveAndClosedDate")]
        public DateTime? TargetLiveAndClosedDate { get; set; }

        [Column("TargetDevelopmentEndDate")]
        public DateTime? TargetDevelopmentEndDate { get; set; }

        [StringLength(1000, ErrorMessage = "Remarks cannot exceed 1000 characters.")]
        public string? Remarks { get; set; }

        [Required(ErrorMessage = "Created At is required.")]
        [Column("CreatedAt")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [StringLength(20, ErrorMessage = "Dept Head Action cannot exceed 20 characters.")]
        [Column("DeptHeadAction")]
        public string? DeptHeadAction { get; set; }

        [StringLength(6, ErrorMessage = "Dept Head Action By cannot exceed 6 characters.")]
        [Column("DeptHeadActionBy")]
        public string? DeptHeadActionBy { get; set; }

        [Column("DeptHeadActionAt")]
        public DateTime? DeptHeadActionAt { get; set; }

        [StringLength(20, ErrorMessage = "CTO Action cannot exceed 20 characters.")]
        [Column("CtoAction")]
        public string? CtoAction { get; set; }

        [StringLength(6, ErrorMessage = "CTO Action By cannot exceed 6 characters.")]
        [Column("CtoActionBy")]
        public string? CtoActionBy { get; set; }

        [Column("CtoActionAt")]
        public DateTime? CtoActionAt { get; set; }

        [Column("DevelopmentStartDate")]
        public DateTime? DevelopmentStartDate { get; set; }

        public virtual ICollection<Remark> ReviewRemarks { get; set; } = new List<Remark>();
        public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();
        public virtual ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();
        public virtual ICollection<DeveloperAssignment> DeveloperAssignments { get; set; } = new List<DeveloperAssignment>();
        public virtual ICollection<TesterAssignment> TesterAssignments { get; set; } = new List<TesterAssignment>();
        public virtual ICollection<ToDoList> ToDoLists { get; set; } = new List<ToDoList>();

        /*        public virtual ICollection<BugReport> BugReports { get; set; } = new List<BugReport>();
         *        
        */
        // Navigation property for bug reports
        public virtual ICollection<BugReport> BugReports { get; set; } = new List<BugReport>();
    }
}