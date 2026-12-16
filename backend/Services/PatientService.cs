using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using PatientManagementSystem.Data;
using PatientManagementSystem.DTOs;
using PatientManagementSystem.Models;

namespace PatientManagementSystem.Services
{
    public class PatientService : IPatientService
    {
        private readonly ApplicationDbContext _context;
        private readonly IMapper _mapper;

        public PatientService(ApplicationDbContext context, IMapper mapper)
        {
            _context = context;
            _mapper = mapper;
        }

        public async Task<(IEnumerable<Patient> Patients, int TotalCount)> GetPatientsAsync(string? search, int page, int pageSize)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);

            var query = _context.Patients.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var lowerSearch = search.Trim().ToLower();
                query = query.Where(p =>
                    p.FirstName.ToLower().Contains(lowerSearch) ||
                    p.LastName.ToLower().Contains(lowerSearch) ||
                    (p.Phone != null && p.Phone.ToLower().Contains(lowerSearch)) ||
                    (p.EmergencyContactName != null && p.EmergencyContactName.ToLower().Contains(lowerSearch)) ||
                    (p.EmergencyContactPhone != null && p.EmergencyContactPhone.ToLower().Contains(lowerSearch)));
            }

            var totalCount = await query.CountAsync();
            var patients = await query
                .OrderBy(p => p.LastName)
                .ThenBy(p => p.FirstName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (patients, totalCount);
        }

        public async Task<Patient?> GetPatientByIdAsync(Guid id)
        {
            return await _context.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<Patient> CreatePatientAsync(CreatePatientDto createPatientDto, Guid? linkedUserId = null)
        {
            var effectiveUserId = createPatientDto.UserId ?? linkedUserId;
            if (effectiveUserId.HasValue)
            {
                var alreadyLinked = await _context.Patients.AnyAsync(p => p.UserId == effectiveUserId.Value);
                if (alreadyLinked)
                {
                    throw new ApplicationException("A patient profile is already linked to this user account.");
                }
            }

            var patient = _mapper.Map<Patient>(createPatientDto);

            patient.UserId = effectiveUserId;
            patient.DateOfBirth = DateTime.SpecifyKind(patient.DateOfBirth, DateTimeKind.Utc);
            patient.CreatedAt = DateTime.UtcNow;
            patient.UpdatedAt = DateTime.UtcNow;

            _context.Patients.Add(patient);
            await _context.SaveChangesAsync();

            return patient;
        }

        public async Task<Patient?> UpdatePatientAsync(Guid id, UpdatePatientDto updatePatientDto)
        {
            var patient = await _context.Patients.FindAsync(id);
            if (patient == null) return null;

            _mapper.Map(updatePatientDto, patient);

            patient.DateOfBirth = DateTime.SpecifyKind(patient.DateOfBirth, DateTimeKind.Utc);
            patient.CreatedAt = DateTime.SpecifyKind(patient.CreatedAt, DateTimeKind.Utc);
            patient.UpdatedAt = DateTime.UtcNow;

            _context.Entry(patient).State = EntityState.Modified;
            await _context.SaveChangesAsync();

            return patient;
        }

        public async Task<bool> DeletePatientAsync(Guid id)
        {
            var patient = await _context.Patients.FindAsync(id);
            if (patient == null) return false;

            _context.Patients.Remove(patient);
            await _context.SaveChangesAsync();

            return true;
        }

        public async Task<IEnumerable<Appointment>> GetPatientAppointmentsAsync(Guid patientId)
        {
            return await _context.Appointments
                .AsNoTracking()
                .Include(a => a.Doctor)
                .Where(a => a.PatientId == patientId)
                .OrderByDescending(a => a.AppointmentDate)
                .ThenByDescending(a => a.StartTime)
                .ToListAsync();
        }

        public async Task<IEnumerable<MedicalRecord>> GetPatientMedicalRecordsAsync(Guid patientId)
        {
            return await _context.MedicalRecords
                .AsNoTracking()
                .Include(m => m.Doctor)
                .Where(m => m.PatientId == patientId)
                .OrderByDescending(m => m.VisitDate)
                .ToListAsync();
        }

        public async Task<Patient?> GetPatientByUserIdAsync(Guid userId)
        {
            return await _context.Patients
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.UserId == userId);
        }
    }
}
