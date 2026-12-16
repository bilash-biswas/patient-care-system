using System;
using System.ComponentModel.DataAnnotations;

namespace PatientManagementSystem.DTOs
{
    public class CreatePrescriptionDto
    {
        [Required]
        public Guid MedicalRecordId { get; set; }

        [Required]
        [MaxLength(200)]
        public string MedicationName { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string Dosage { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string Frequency { get; set; } = string.Empty;

        [Range(1, 365)]
        public int DurationDays { get; set; }
    }

    public class PrescriptionResponseDto
    {
        public Guid Id { get; set; }
        public Guid MedicalRecordId { get; set; }
        public Guid PatientId { get; set; }
        public string MedicationName { get; set; } = string.Empty;
        public string Dosage { get; set; } = string.Empty;
        public string Frequency { get; set; } = string.Empty;
        public int DurationDays { get; set; }
        public string Duration => $"{DurationDays} days";
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class RefillRequestResponseDto
    {
        public Guid Id { get; set; }
        public Guid PrescriptionId { get; set; }
        public string MedicationName { get; set; } = string.Empty;
        public Guid PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime RequestDate { get; set; }
        public DateTime? ProcessedDate { get; set; }
    }

    public class RefillDecisionDto
    {
        [Required]
        public string Status { get; set; } = string.Empty; // Approved, Denied
    }
}
