using System;
using System.ComponentModel.DataAnnotations;

namespace CRFTracker.Models
{
    public class ProfilePicture
    {
        [Key]
        public string EmpCode { get; set; }

        [Required]
        public byte[] PictureData { get; set; }

        [Required]
        [MaxLength(50)]
        public string ContentType { get; set; }

        public long FileSize { get; set; }

        public DateTime UploadedAt { get; set; }
    }
}