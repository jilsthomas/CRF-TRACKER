
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class DeveloperAssignment
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int CRFId { get; set; }

        [Required]
        [StringLength(6)]
        public string DeveloperEmpCode { get; set; } = string.Empty;

        [Required]
        [StringLength(6)]
        public string AssignedByEmpCode { get; set; } = string.Empty;

        [Required]
        public DateTime AssignedAt { get; set; } = DateTime.Now;

        [ForeignKey("CRFId")]
        public virtual CRF? CRF { get; set; }

        [NotMapped]
        public virtual EmpMaster? Developer { get; set; }

        [NotMapped]
        public virtual EmpMaster? AssignedBy { get; set; }
    }
}