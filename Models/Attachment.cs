using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class Attachment
    {
        [Key]
        public int AttachmentId { get; set; }

        [Required]
        public int CrfId { get; set; }

        [Required]
        [StringLength(100)]
        [Column("FileName")]
        public string FileName { get; set; } = string.Empty;

        [Required]
        [Column("FileData")]
        public string FilePath { get; set; } = string.Empty;

        [Required]
        [StringLength(6)]
        [Column("EmpCode")]
        public string UploadedByEmpCode { get; set; } = string.Empty;

        [Required]
        [StringLength(50)]
        [Column("FileType")]
        public string FileType { get; set; } = string.Empty;

        [Required]
        [Column("FileSize")]
        public long FileSize { get; set; }

        [Required]
        [Column("UploadedAt")]
        public DateTime UploadedAt { get; set; } = DateTime.Now;

        [ForeignKey("CrfId")]
        public virtual CRF? CRF { get; set; }

        [NotMapped]
        public virtual EmpMaster? UploadedBy { get; set; }
    }
}