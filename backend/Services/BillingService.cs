using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PatientManagementSystem.Data;
using PatientManagementSystem.DTOs;
using PatientManagementSystem.Models;

namespace PatientManagementSystem.Services
{
    public class BillingService : IBillingService
    {
        private readonly ApplicationDbContext _context;
        private readonly IPaymentService _paymentService;
        private readonly ILogger<BillingService> _logger;

        public BillingService(ApplicationDbContext context, IPaymentService paymentService, ILogger<BillingService> logger)
        {
            _context = context;
            _paymentService = paymentService;
            _logger = logger;
        }

        public async Task<IEnumerable<InvoiceResponseDto>> GetInvoicesAsync(Guid? patientId, Guid userId, string userRole)
        {
            Patient? patientRecord = null;
            if (userRole.Equals("Patient", StringComparison.OrdinalIgnoreCase))
            {
                patientRecord = await _context.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId);
                if (patientRecord == null)
                {
                    throw new KeyNotFoundException("Patient record not found");
                }

                if (patientId.HasValue && patientId.Value != patientRecord.Id && patientId.Value != patientRecord.UserId)
                {
                    throw new UnauthorizedAccessException("You are not authorized to view billing records for another patient.");
                }
            }

            IQueryable<Invoice> query = _context.Invoices.AsNoTracking();

            if (userRole.Equals("Patient", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(i => i.PatientId == patientRecord!.Id);
            }
            else if (patientId.HasValue)
            {
                var targetPatient = await _context.Patients
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == patientId.Value || p.UserId == patientId.Value);

                query = targetPatient != null
                    ? query.Where(i => i.PatientId == targetPatient.Id)
                    : query.Where(i => i.PatientId == patientId.Value);
            }

            return await query
                .OrderByDescending(i => i.CreatedAt)
                .Select(i => new InvoiceResponseDto
                {
                    Id = i.Id,
                    PatientId = i.PatientId,
                    AppointmentId = i.AppointmentId,
                    Amount = i.Amount,
                    Currency = i.Currency,
                    Status = i.Status,
                    DueDate = i.DueDate,
                    CreatedAt = i.CreatedAt,
                    PaidAt = i.PaidAt
                })
                .ToListAsync();
        }

        public async Task<InvoiceResponseDto?> GetInvoiceByIdAsync(Guid id, Guid userId, string userRole)
        {
            var invoice = await _context.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id);
            if (invoice == null) return null;

            if (userRole.Equals("Patient", StringComparison.OrdinalIgnoreCase))
            {
                var patientRecord = await _context.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId);
                if (patientRecord == null || invoice.PatientId != patientRecord.Id)
                {
                    throw new UnauthorizedAccessException("You are not authorized to view this invoice.");
                }
            }

            return new InvoiceResponseDto
            {
                Id = invoice.Id,
                PatientId = invoice.PatientId,
                AppointmentId = invoice.AppointmentId,
                Amount = invoice.Amount,
                Currency = invoice.Currency,
                Status = invoice.Status,
                DueDate = invoice.DueDate,
                CreatedAt = invoice.CreatedAt,
                PaidAt = invoice.PaidAt
            };
        }

        public async Task<string> PayInvoiceAsync(Guid id, Guid userId, string userRole)
        {
            var invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == id);
            if (invoice == null)
            {
                throw new KeyNotFoundException("Invoice not found");
            }

            if (userRole.Equals("Patient", StringComparison.OrdinalIgnoreCase))
            {
                var patientRecord = await _context.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId);
                if (patientRecord == null || invoice.PatientId != patientRecord.Id)
                {
                    throw new UnauthorizedAccessException("You are not authorized to pay this invoice.");
                }
            }

            if (invoice.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            {
                throw new ApplicationException("Invoice is already paid.");
            }

            if (invoice.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
            {
                throw new ApplicationException("Cancelled invoices cannot be paid.");
            }

            // Security: Create a real PaymentIntent; settlement occurs ONLY via verified Stripe Webhook
            // or an explicit staff cash/POS MarkInvoicePaidAsync call. Never mark paid on creation or error.
            return await _paymentService.CreatePaymentIntentAsync(id);
        }

        public async Task<InvoiceResponseDto> MarkInvoicePaidAsync(Guid id, Guid staffUserId)
        {
            var invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == id);
            if (invoice == null)
            {
                throw new KeyNotFoundException("Invoice not found");
            }

            if (invoice.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            {
                throw new ApplicationException("Invoice is already paid.");
            }

            if (invoice.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
            {
                throw new ApplicationException("Cancelled invoices cannot be settled.");
            }

            invoice.Status = "Paid";
            invoice.PaidAt = DateTime.UtcNow;

            if (invoice.AppointmentId.HasValue)
            {
                var appointment = await _context.Appointments.FindAsync(invoice.AppointmentId.Value);
                if (appointment != null && appointment.Status == "PendingPayment")
                {
                    appointment.Status = "Scheduled";
                    appointment.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync();
            _logger.LogInformation("Invoice {InvoiceId} settled by staff user {StaffUserId}", invoice.Id, staffUserId);

            return new InvoiceResponseDto
            {
                Id = invoice.Id,
                PatientId = invoice.PatientId,
                AppointmentId = invoice.AppointmentId,
                Amount = invoice.Amount,
                Currency = invoice.Currency,
                Status = invoice.Status,
                DueDate = invoice.DueDate,
                CreatedAt = invoice.CreatedAt,
                PaidAt = invoice.PaidAt
            };
        }
    }
}
