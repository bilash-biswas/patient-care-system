using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PatientManagementSystem.Data;
using PatientManagementSystem.DTOs;
using PatientManagementSystem.Models;
using PatientManagementSystem.Services;
using System.Security.Claims;
using Microsoft.Extensions.Caching.Distributed;

namespace PatientManagementSystem.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("fixed")]
    public class PatientsController : ControllerBase
    {
        private readonly IPatientService _patientService;
        private readonly ILogger<PatientsController> _logger;
        private readonly IMapper _mapper;

        public PatientsController(IPatientService patientService, ILogger<PatientsController> logger, IMapper mapper)
        {
            _patientService = patientService;
            _logger = logger;
            _mapper = mapper;
        }

        [HttpGet("me")]
        [Authorize(Roles = "Patient")]
        public async Task<IActionResult> GetMyProfile()
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userIdClaim) || !Guid.TryParse(userIdClaim, out var userId))
                    return Unauthorized(new { success = false, message = "User ID not found" });

                var patient = await _patientService.GetPatientByUserIdAsync(userId);
                if (patient == null)
                    return NotFound(new { success = false, message = "Patient profile not found" });

                var response = _mapper.Map<PatientResponseDto>(patient);
                return Ok(new { success = true, data = response });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting my profile");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet]
        [Authorize(Roles = "Admin,Doctor,Nurse")]
        public async Task<IActionResult> GetPatients([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            try
            {
                page = Math.Max(1, page);
                pageSize = Math.Clamp(pageSize, 1, 100);

                var (patients, totalCount) = await _patientService.GetPatientsAsync(search, page, pageSize);
                var response = _mapper.Map<List<PatientResponseDto>>(patients);

                return Ok(new
                {
                    success = true,
                    data = response,
                    pagination = new
                    {
                        page,
                        pageSize,
                        totalCount,
                        totalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting patients");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetPatient(Guid id)
        {
            try
            {
                var patient = await _patientService.GetPatientByIdAsync(id);
                if (patient == null)
                    return NotFound(new { success = false, message = "Patient not found" });

                if (!await CanAccessPatient(id))
                    return Forbid();

                var response = _mapper.Map<PatientResponseDto>(patient);
                return Ok(new { success = true, data = response });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting patient");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpPost]
        [Authorize(Roles = "Admin,Doctor,Nurse")]
        public async Task<IActionResult> CreatePatient(CreatePatientDto createPatientDto)
        {
            try
            {
                // Staff-created patients are decoupled from the staff member's UserId (nullable for walk-ins)
                var patient = await _patientService.CreatePatientAsync(createPatientDto, createPatientDto.UserId);
                var response = _mapper.Map<PatientResponseDto>(patient);

                return CreatedAtAction(nameof(GetPatient), new { id = patient.Id }, new { success = true, data = response });
            }
            catch (ApplicationException ex)
            {
                _logger.LogWarning(ex, "Validation failed during patient creation");
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating patient");
                return StatusCode(500, new { success = false, message = "Internal Server Error" });
            }
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin,Doctor,Nurse")]
        public async Task<IActionResult> UpdatePatient(Guid id, UpdatePatientDto updatePatientDto)
        {
            try
            {
                var patient = await _patientService.UpdatePatientAsync(id, updatePatientDto);
                if (patient == null)
                    return NotFound(new { success = false, message = "Patient not found" });

                var response = _mapper.Map<PatientResponseDto>(patient);

                return Ok(new { success = true, data = response });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating patient");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeletePatient(Guid id)
        {
            try
            {
                var result = await _patientService.DeletePatientAsync(id);
                if (!result)
                    return NotFound(new { success = false, message = "Patient not found" });

                return Ok(new { success = true, message = "Patient deleted successfully" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting patient");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet("{id}/appointments")]
        public async Task<IActionResult> GetPatientAppointments(Guid id)
        {
            try
            {
                if (!await CanAccessPatient(id))
                    return Forbid();

                var appointments = await _patientService.GetPatientAppointmentsAsync(id);
                var response = _mapper.Map<List<AppointmentResponseDto>>(appointments);
                
                return Ok(new { success = true, data = response });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting patient appointments");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        [HttpGet("{id}/medical-records")]
        public async Task<IActionResult> GetPatientMedicalRecords(Guid id)
        {
            try
            {
                if (!await CanAccessPatient(id))
                    return Forbid();

                var medicalRecords = await _patientService.GetPatientMedicalRecordsAsync(id);
                var response = _mapper.Map<List<MedicalRecordResponseDto>>(medicalRecords);
                
                return Ok(new { success = true, data = response });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting patient medical records");
                return StatusCode(500, new { success = false, message = "Internal server error" });
            }
        }

        private async Task<bool> CanAccessPatient(Guid patientId)
        {
            var userRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            if (userRole == "Admin" || userRole == "Doctor" || userRole == "Nurse")
                return true;

            var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out var userGuid)) return false;

            var userPatient = await _patientService.GetPatientByUserIdAsync(userGuid);
            return userPatient != null && userPatient.Id == patientId;
        }
    }
}
