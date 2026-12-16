using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PatientManagementSystem.Data;
using PatientManagementSystem.Hubs;
using Microsoft.Extensions.Logging;
using System.Linq;

namespace PatientManagementSystem.Services
{
    public interface IReminderService
    {
        Task SendUpcomingAppointmentReminders();
    }

    public class ReminderService : IReminderService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ReminderService> _logger;
        private readonly IHubContext<NotificationHub>? _notificationHub;

        public ReminderService(
            ApplicationDbContext context,
            ILogger<ReminderService> logger,
            IHubContext<NotificationHub>? notificationHub = null)
        {
            _context = context;
            _logger = logger;
            _notificationHub = notificationHub;
        }

        public async Task SendUpcomingAppointmentReminders()
        {
            _logger.LogInformation("Checking for upcoming appointments to send reminders...");

            var tomorrowStart = DateTime.UtcNow.Date.AddDays(1);
            var tomorrowEnd = tomorrowStart.AddDays(1);

            var upcomingAppointments = await _context.Appointments
                .AsNoTracking()
                .Include(a => a.Patient)
                .Include(a => a.Doctor)
                .Where(a => a.Status == "Scheduled"
                    && a.AppointmentDate >= tomorrowStart
                    && a.AppointmentDate < tomorrowEnd)
                .ToListAsync();

            foreach (var appointment in upcomingAppointments)
            {
                var reminderText = $"Reminder: You have an appointment with Dr. {appointment.Doctor.LastName} tomorrow at {appointment.StartTime:hh\\:mm}.";

                if (_notificationHub != null && appointment.Patient.UserId.HasValue)
                {
                    await _notificationHub.Clients
                        .User(appointment.Patient.UserId.Value.ToString())
                        .SendAsync("ReceiveNotification", reminderText);
                }

                // Log opaque identifiers only — never log patient PII (name/email/phone)
                _logger.LogInformation(
                    "Appointment reminder dispatched for AppointmentId {AppointmentId}, PatientId {PatientId} scheduled at {Date} {Time}.",
                    appointment.Id,
                    appointment.PatientId,
                    appointment.AppointmentDate.ToString("yyyy-MM-dd"),
                    appointment.StartTime.ToString(@"hh\:mm")
                );
            }

            _logger.LogInformation("Reminder job completed. Sent {Count} reminders.", upcomingAppointments.Count);
        }
    }
}
