using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class AuditLog
    {
        [Key]
        public int AuditLogId { get; set; }

        [Required]
        public int CrfId { get; set; }

        [Required]
        public string Action { get; set; } = string.Empty;

        [Required]
        [StringLength(6)]
        public string EmpCode { get; set; } = string.Empty;

        [Required]
        public DateTime ActionDate { get; set; }

        [ForeignKey("CrfId")]
        public virtual CRF? CRF { get; set; }

        [NotMapped]
        public virtual EmpMaster? Emp { get; set; }
    }
}