using System.ComponentModel.DataAnnotations;

namespace CRFTracker.Models
{
    public class Statuses
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;
    }
}