using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using PatientManagementSystem.Data;
using PatientManagementSystem.DTOs;
using PatientManagementSystem.Helpers;
using PatientManagementSystem.Models;

namespace PatientManagementSystem.Services
{
    public interface IAuthService
    {
        Task<AuthResponseDto> Register(RegisterDto registerDto, string ipAddress);
        Task<AuthResponseDto> ProvisionStaffAsync(ProvisionStaffDto staffDto, string ipAddress);
        Task<AuthResponseDto> Login(LoginDto loginDto, string ipAddress);
        Task<AuthResponseDto> RefreshToken(string token, string refreshToken, string ipAddress);
        Task<bool> RevokeToken(string token, string ipAddress, string? refreshToken = null);
        Task<User?> GetUserById(Guid userId);
        Task<IEnumerable<User>> GetAllUsers(string? role = null);
    }

    public class AuthService : IAuthService
    {
        private readonly ApplicationDbContext _context;
        private readonly IJwtHelper _jwtHelper;
        private readonly ILogger<AuthService> _logger;
        private readonly JwtSettings _jwtSettings;

        public AuthService(ApplicationDbContext context, IJwtHelper jwtHelper, ILogger<AuthService> logger, JwtSettings jwtSettings)
        {
            _context = context;
            _jwtHelper = jwtHelper;
            _logger = logger;
            _jwtSettings = jwtSettings;
        }

        public async Task<AuthResponseDto> Register(RegisterDto registerDto, string ipAddress)
        {
            var normalizedEmail = registerDto.Email.Trim().ToLowerInvariant();
            var normalizedUsername = registerDto.Username.Trim();
            var normalizedUsernameLower = normalizedUsername.ToLowerInvariant();

            if (await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
                throw new ApplicationException("Email is already registered");

            if (await _context.Users.AnyAsync(u => u.Username.ToLower() == normalizedUsernameLower))
                throw new ApplicationException("Username is already taken");

            // Security: Public self-registration is strictly restricted to Patient accounts.
            if (!string.IsNullOrWhiteSpace(registerDto.Role) &&
                !registerDto.Role.Equals("Patient", StringComparison.OrdinalIgnoreCase))
            {
                throw new ApplicationException("Public registration is restricted to Patient accounts.");
            }

            var user = new User
            {
                Email = normalizedEmail,
                Username = normalizedUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(registerDto.Password),
                FirstName = registerDto.FirstName.Trim(),
                LastName = registerDto.LastName.Trim(),
                PhoneNumber = registerDto.PhoneNumber?.Trim(),
                Role = "Patient",
                IsActive = true
            };

            _context.Users.Add(user);

            var patient = new Patient
            {
                User = user,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Gender = "Not Specified",
                DateOfBirth = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Phone = user.PhoneNumber,
                CreatedAt = DateTime.UtcNow
            };
            _context.Patients.Add(patient);

            var token = _jwtHelper.GenerateToken(user);
            var refreshToken = _jwtHelper.GenerateRefreshToken(ipAddress);
            refreshToken.UserId = user.Id;

            user.RefreshTokens.Add(refreshToken);
            user.LastLogin = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return BuildAuthResponse(user, token, refreshToken);
        }

        public async Task<AuthResponseDto> ProvisionStaffAsync(ProvisionStaffDto staffDto, string ipAddress)
        {
            var normalizedEmail = staffDto.Email.Trim().ToLowerInvariant();
            var normalizedUsername = staffDto.Username.Trim();
            var normalizedUsernameLower = normalizedUsername.ToLowerInvariant();

            if (await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail))
                throw new ApplicationException("Email is already registered");

            if (await _context.Users.AnyAsync(u => u.Username.ToLower() == normalizedUsernameLower))
                throw new ApplicationException("Username is already taken");

            var allowedStaffRoles = new[] { "Admin", "Doctor", "Nurse" };
            if (!allowedStaffRoles.Contains(staffDto.Role))
                throw new ApplicationException("Invalid Staff Role");

            var user = new User
            {
                Email = normalizedEmail,
                Username = normalizedUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(staffDto.Password),
                FirstName = staffDto.FirstName.Trim(),
                LastName = staffDto.LastName.Trim(),
                PhoneNumber = staffDto.PhoneNumber?.Trim(),
                Role = staffDto.Role,
                IsActive = true
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return new AuthResponseDto
            {
                Id = user.Id,
                Email = user.Email,
                Username = user.Username,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Role = user.Role,
                IsActive = user.IsActive,
                CreatedAt = user.CreatedAt,
                UpdatedAt = user.UpdatedAt
            };
        }

        public async Task<AuthResponseDto> Login(LoginDto loginDto, string ipAddress)
        {
            var normalizedEmail = loginDto.Email.Trim().ToLowerInvariant();
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail);

            if (user == null || !BCrypt.Net.BCrypt.Verify(loginDto.Password, user.PasswordHash))
                throw new ApplicationException("Invalid email or password");

            if (!user.IsActive)
                throw new ApplicationException("Account is deactivated");

            var token = _jwtHelper.GenerateToken(user);
            var refreshToken = _jwtHelper.GenerateRefreshToken(ipAddress);

            refreshToken.UserId = user.Id;
            _context.RefreshTokens.Add(refreshToken);

            user.LastLogin = DateTime.UtcNow;
            _context.Entry(user).Property(u => u.LastLogin).IsModified = true;

            await _context.SaveChangesAsync();

            return BuildAuthResponse(user, token, refreshToken);
        }

        public async Task<AuthResponseDto> RefreshToken(string token, string refreshToken, string ipAddress)
        {
            var principal = _jwtHelper.GetPrincipalFromExpiredToken(token);
            if (principal == null)
                throw new ApplicationException("Invalid token");

            var nameIdentifierClaim = principal.FindFirst(ClaimTypes.NameIdentifier);
            if (nameIdentifierClaim == null || !Guid.TryParse(nameIdentifierClaim.Value, out var userId))
                throw new ApplicationException("Invalid token");

            var user = await _context.Users
                .Include(u => u.RefreshTokens)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null || !user.IsActive)
                throw new ApplicationException("Invalid token");

            var oldRefreshToken = user.RefreshTokens.FirstOrDefault(rt => rt.Token == refreshToken);

            if (oldRefreshToken == null || !oldRefreshToken.IsActive)
                throw new ApplicationException("Refresh token is invalid or already used");

            oldRefreshToken.Revoked = DateTime.UtcNow;
            oldRefreshToken.RevokedByIp = ipAddress;

            var newRefreshToken = _jwtHelper.GenerateRefreshToken(ipAddress);
            newRefreshToken.UserId = user.Id;

            oldRefreshToken.ReplacedByToken = newRefreshToken.Token;

            _context.Entry(oldRefreshToken).State = EntityState.Modified;
            _context.RefreshTokens.Add(newRefreshToken);

            await _context.SaveChangesAsync();

            var newToken = _jwtHelper.GenerateToken(user);

            return BuildAuthResponse(user, newToken, newRefreshToken);
        }

        public async Task<bool> RevokeToken(string token, string ipAddress, string? refreshToken = null)
        {
            var principal = _jwtHelper.GetPrincipalFromExpiredToken(token);
            if (principal == null) return false;

            var nameIdentifierClaim = principal.FindFirst(ClaimTypes.NameIdentifier);
            if (nameIdentifierClaim == null || !Guid.TryParse(nameIdentifierClaim.Value, out var userId))
                return false;

            var user = await _context.Users
                .Include(u => u.RefreshTokens)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null) return false;

            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                var target = user.RefreshTokens.FirstOrDefault(rt => rt.Token == refreshToken && rt.IsActive);
                if (target == null) return false;

                target.Revoked = DateTime.UtcNow;
                target.RevokedByIp = ipAddress;
                target.ReasonRevoked = "Revoked without replacement";
            }
            else
            {
                var activeTokens = user.RefreshTokens.Where(rt => rt.IsActive).ToList();
                if (activeTokens.Count == 0) return false;

                foreach (var activeToken in activeTokens)
                {
                    activeToken.Revoked = DateTime.UtcNow;
                    activeToken.RevokedByIp = ipAddress;
                    activeToken.ReasonRevoked = "Revoked without replacement";
                }
            }

            await _context.SaveChangesAsync();

            return true;
        }

        public async Task<User?> GetUserById(Guid userId)
        {
            return await _context.Users.FindAsync(userId);
        }

        public async Task<IEnumerable<User>> GetAllUsers(string? role = null)
        {
            var usersQuery = _context.Users.AsNoTracking().AsQueryable();
            
            if (!string.IsNullOrEmpty(role))
            {
                usersQuery = usersQuery.Where(u => u.Role == role);
            }

            return await usersQuery.ToListAsync();
        }

        private AuthResponseDto BuildAuthResponse(User user, string token, RefreshToken refreshToken)
        {
            return new AuthResponseDto
            {
                Id = user.Id,
                Email = user.Email,
                Username = user.Username,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Role = user.Role,
                Token = token,
                TokenExpires = DateTime.UtcNow.AddMinutes(_jwtSettings.TokenExpirationInMinutes),
                RefreshToken = refreshToken.Token,
                RefreshTokenExpires = refreshToken.Expires,
                IsActive = user.IsActive,
                CreatedAt = user.CreatedAt,
                UpdatedAt = user.UpdatedAt
            };
        }
    }
}
