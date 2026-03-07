using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    [Table("Remarks")]
    public class Remark
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        [Required]
        public int CRFId { get; set; }

        [Required]
        [StringLength(6)]
        public string EmpCode { get; set; } = string.Empty;

        [Required]
        [Column("Text")] // Map to "Text" column in database
        public string RemarkText { get; set; } = string.Empty;

        [Required]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("CRFId")]
        public virtual CRF? CRF { get; set; }
    }
}