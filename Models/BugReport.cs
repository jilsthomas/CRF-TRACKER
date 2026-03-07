




// ViewModel for Tester Bug Report Filter
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class BugReport
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int CRFId { get; set; }

        [ForeignKey("CRFId")]
        public virtual CRF CRF { get; set; } // Changed to virtual for lazy loading

        [Required]
        [StringLength(200)]
        public string BugTitle { get; set; } = string.Empty; // Initialize with default

        [Required]
        public string BugDescription { get; set; } = string.Empty; // Initialize with default

        [Required]
        [StringLength(20)]
        public string Severity { get; set; } = "Low"; // Initialize with default

        [Required]
        [StringLength(20)]
        public string Status { get; set; } = "Open"; // Open, Fixed, Closed, Rejected

        [Required]
        [StringLength(6)]
        public string ReportedByEmpCode { get; set; } = string.Empty; // Initialize with default

        public DateTime ReportedAt { get; set; }

        [StringLength(6)]
        public string? FixedByEmpCode { get; set; }

        public DateTime? FixedAt { get; set; }

        // New: Track if bug was found during UAT
        public bool FoundDuringUAT { get; set; } = false;

        public virtual ICollection<BugAttachment> Attachments { get; set; } = new List<BugAttachment>(); // Changed to virtual
    }

    public class BugAttachment
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int BugReportId { get; set; }

        [ForeignKey("BugReportId")]
        public virtual BugReport BugReport { get; set; } // Changed to virtual

        [Required]
        [StringLength(255)]
        public string FileName { get; set; } = string.Empty; // Initialize with default

        [Required]
        public byte[] FileData { get; set; } = Array.Empty<byte>(); // Initialize with default

        [Required]
        [StringLength(100)]
        public string FileType { get; set; } = "application/octet-stream"; // Initialize with default

        public long FileSize { get; set; }

        [Required]
        [StringLength(6)]
        public string UploadedByEmpCode { get; set; } = string.Empty; // Initialize with default

        public DateTime UploadedAt { get; set; }
    }

    public class BugReportViewModel
    {
        public string BugTitle { get; set; } = string.Empty;
        public string BugDescription { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public List<IFormFile> Attachments { get; set; } = new List<IFormFile>();
    }

    public class BugReportCollection
    {
        public int CRFId { get; set; }
        public string? Remarks { get; set; }
        public List<BugReportViewModel> Bugs { get; set; } = new List<BugReportViewModel>();
        public bool FoundDuringUAT { get; set; } = false;
    }


}