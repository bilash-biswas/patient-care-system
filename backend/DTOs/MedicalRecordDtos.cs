using System.ComponentModel.DataAnnotations;

namespace PatientManagementSystem.DTOs
{
    public class CreateMedicalRecordDto
    {
        [Required]
        public Guid PatientId { get; set; }

        public Guid? DoctorId { get; set; }

        [Required]
        [MaxLength(200)]
        public string Diagnosis { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string Symptoms { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string Treatment { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Prescription { get; set; }

        [MaxLength(1000)]
        public string? Notes { get; set; }

        [Required]
        public DateTime VisitDate { get; set; }

        public DateTime? NextVisitDate { get; set; }

        [MaxLength(50)]
        public string? RecordType { get; set; }
    }

    public class UpdateMedicalRecordDto
    {
        [Required]
        [MaxLength(200)]
        public string Diagnosis { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string Symptoms { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string Treatment { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Prescription { get; set; }

        [MaxLength(1000)]
        public string? Notes { get; set; }

        public DateTime? VisitDate { get; set; }

        public DateTime? NextVisitDate { get; set; }

        [MaxLength(50)]
        public string? RecordType { get; set; }
    }

    public class MedicalRecordResponseDto
    {
        public Guid Id { get; set; }
        public Guid PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public Guid? DoctorId { get; set; }
        public string? DoctorName { get; set; }
        public string Diagnosis { get; set; } = string.Empty;
        public string Symptoms { get; set; } = string.Empty;
        public string Treatment { get; set; } = string.Empty;
        public string? Prescription { get; set; }
        public string? Notes { get; set; }
        public DateTime VisitDate { get; set; }
        public DateTime? NextVisitDate { get; set; }
        public string? RecordType { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
