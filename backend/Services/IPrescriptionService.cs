using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PatientManagementSystem.DTOs;
using PatientManagementSystem.Models;

namespace PatientManagementSystem.Services
{
    public interface IPrescriptionService
    {
        Task<IEnumerable<Prescription>> GetPrescriptionsAsync(Guid? medicalRecordId, Guid? patientId, Guid userId, string userRole);
        
        Task<Prescription> CreatePrescriptionAsync(CreatePrescriptionDto dto, Guid actorUserId, string actorRole);
        
        Task<RefillRequest> RequestRefillAsync(Guid prescriptionId, Guid requestUserId);
        
        Task<IEnumerable<RefillRequest>> GetRefillRequestsAsync();

        Task<RefillRequest> ProcessRefillRequestAsync(Guid refillRequestId, string decision);
    }
}
