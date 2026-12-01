using CanteenX.API.Data;
using CanteenX.API.DTOs;
using CanteenX.API.Model;
using CanteenX.API.Services.Audit;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace CanteenX.API.Services.Auth
{
    public class AuthService : IAuthService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailService _emailService;
        private readonly IConfiguration _configuration;
        private readonly CanteenxdbContext _context;
        private readonly IAuditLogService _auditLog;

        // Constants for magic strings
        private const string RoleStudent = "Student";
        private const string RoleAdmin = "Admin";
        private const string RoleCanteenOwner = "CanteenOwner";
        private const string RoleCanteenStaff = "CanteenStaff";
        private const string ProviderGoogle = "Google";

        public AuthService(
            CanteenxdbContext context,
            UserManager<ApplicationUser> userManager,
            IEmailService emailService,
            IConfiguration configuration,
            IAuditLogService auditLog)
        {
            _context = context;
            _userManager = userManager;
            _emailService = emailService;
            _configuration = configuration;
            _auditLog = auditLog;
        }

        public Task<AuthResponseDto> RegisterAdminAsync(RegisterDto dto) =>
            RegisterUserInternalAsync(dto, RoleCanteenStaff);

        public Task<AuthResponseDto> RegisterAsync(RegisterDto dto) =>
            RegisterUserInternalAsync(dto, RoleStudent);

        public async Task<AuthResponseDto> LoginAsync(LoginDto dto)
        {
            var loginValue = dto.EmailOrPhone.Trim();
            var user = loginValue.Contains('@')
                ? await _userManager.FindByEmailAsync(loginValue.ToLower())
                : await _userManager.Users.FirstOrDefaultAsync(u => u.PhoneNumber == loginValue);

            if (user == null || !await _userManager.CheckPasswordAsync(user, dto.Password))
                return FailedAuthResponse("Invalid email/phone or password.");

            if (!user.IsActive)
                return FailedAuthResponse("Your account has been deactivated.");

            var roles = await _userManager.GetRolesAsync(user);

            // Maintenance Mode Check (Admin, CanteenOwner, CanteenStaff allowed rahenge)
            var (isBlocked, maintenanceMsg) = await CheckMaintenanceBlockAsync(roles);
            if (isBlocked)
                return FailedAuthResponse(maintenanceMsg);

            var role = roles.FirstOrDefault() ?? RoleStudent;
            var token = await GenerateJwtTokenAsync(user, dto.RememberMe);
            var refreshToken = await CreateAndSaveRefreshTokenAsync(user.Id);

            await _auditLog.LogAsync(
                user.Id,
                user.FullName ?? user.Email ?? "User",
                role,
                "UserLogin",
                "Account",
                user.Id,
                $"{role} logged in using credentials ({user.Email ?? user.PhoneNumber}).");

            return SuccessAuthResponse("Login successful.", token, refreshToken, user, role);
        }

        public async Task<AuthResponseDto?> GoogleLoginAsync(string idToken)
        {
            var payload = await ValidateGoogleTokenAsync(idToken);
            if (payload?.Email == null) return null;

            var user = await _userManager.FindByEmailAsync(payload.Email);
            bool isNewUser = false;

            // Agar naya user hai aur Maintenance Mode ON hai, toh auto-register block karein
            if (user == null)
            {
                var (isBlockedNew, maintenanceMsgNew) = await CheckMaintenanceBlockAsync(new[] { RoleStudent });
                if (isBlockedNew)
                    return FailedAuthResponse(maintenanceMsgNew);

                user = CreateNewApplicationUser(payload.Email, payload.Name);
                if (!(await _userManager.CreateAsync(user)).Succeeded) return null;
                await _userManager.AddToRoleAsync(user, RoleStudent);
                isNewUser = true;
            }

            if (!user.IsActive) return null;

            var roles = await _userManager.GetRolesAsync(user);

            // Existing student ke liye Maintenance Mode Check
            var (isBlocked, maintenanceMsg) = await CheckMaintenanceBlockAsync(roles);
            if (isBlocked)
                return FailedAuthResponse(maintenanceMsg);

            // Link Google account if not linked
            var existingLogin = await _userManager.FindByLoginAsync(ProviderGoogle, payload.Subject);
            if (existingLogin == null)
                await _userManager.AddLoginAsync(user, new UserLoginInfo(ProviderGoogle, payload.Subject, ProviderGoogle));

            var role = roles.FirstOrDefault() ?? RoleStudent;
            var token = await GenerateJwtTokenAsync(user);
            var refreshToken = await CreateAndSaveRefreshTokenAsync(user.Id);

            await _auditLog.LogAsync(
                user.Id,
                user.FullName ?? user.Email ?? "User",
                role,
                isNewUser ? "UserRegister" : "UserLogin",
                "Account",
                user.Id,
                isNewUser
                    ? $"New {role} auto-registered and logged in via Google ({user.Email})."
                    : $"{role} logged in via Google ({user.Email}).");

            return SuccessAuthResponse("Google login successful.", token, refreshToken, user, role);
        }

        public async Task<AuthResponseDto?> GoogleRegisterAsync(string idToken)
        {
            var (isBlocked, maintenanceMsg) = await CheckMaintenanceBlockAsync(new[] { RoleStudent });
            if (isBlocked)
                return FailedAuthResponse(maintenanceMsg);

            var payload = await ValidateGoogleTokenAsync(idToken);
            if (payload?.Email == null) return FailedAuthResponse("Invalid Google token or email not found.");

            if (await _userManager.FindByEmailAsync(payload.Email) != null)
                return FailedAuthResponse("Account with this Google email already exists. Please login.");

            var user = CreateNewApplicationUser(payload.Email, payload.Name);
            var createResult = await _userManager.CreateAsync(user);

            if (!createResult.Succeeded)
                return FailedAuthResponse(string.Join(", ", createResult.Errors.Select(e => e.Description)));

            await _userManager.AddLoginAsync(user, new UserLoginInfo(ProviderGoogle, payload.Subject, ProviderGoogle));
            var roleResult = await _userManager.AddToRoleAsync(user, RoleStudent);

            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                return FailedAuthResponse("Unable to assign Student role.");
            }

            var token = await GenerateJwtTokenAsync(user);
            var refreshToken = await CreateAndSaveRefreshTokenAsync(user.Id);

            await _auditLog.LogAsync(
                user.Id,
                user.FullName ?? user.Email ?? "User",
                RoleStudent,
                "UserRegister",
                "Account",
                user.Id,
                $"New Student registered via Google ({user.Email}).");

            return SuccessAuthResponse("Google registration successful.", token, refreshToken, user, RoleStudent);
        }

        public async Task<bool> ForgotPasswordAsync(string email)
        {
            var user = await _userManager.FindByEmailAsync(email);
            if (user == null) return false;

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);

            var frontendUrl = _configuration["AppSettings:FrontendUrl"]
                ?? throw new InvalidOperationException("Frontend URL is missing.");

            var resetLink = $"{frontendUrl}/Account/ResetPassword?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";
            _ = Task.Run(async () =>
            {
                try
                {
                    await _emailService.SendPasswordResetEmailAsync(user.Email!, resetLink);
                }
                catch (Exception)
                {
                }
            });

            return true;
        }

        public async Task<bool> ResetPasswordAsync(ResetPasswordDto dto)
        {
            var user = await _userManager.FindByEmailAsync(dto.Email);
            if (user == null) return false;

            var result = await _userManager.ResetPasswordAsync(user, Uri.UnescapeDataString(dto.Token), dto.NewPassword);

            if (result.Succeeded)
            {
                var roles = await _userManager.GetRolesAsync(user);
                var role = roles.FirstOrDefault() ?? RoleStudent;

                await _auditLog.LogAsync(
                    user.Id,
                    user.FullName ?? user.Email ?? "User",
                    role,
                    "PasswordReset",
                    "Account",
                    user.Id,
                    $"{role} reset their password via reset link ({user.Email}).");
            }

            return result.Succeeded;
        }

        public async Task<bool> ValidateResetTokenAsync(string email, string token)
        {
            var user = await _userManager.FindByEmailAsync(email);
            if (user == null) return false;

            return await _userManager.VerifyUserTokenAsync(
                user, _userManager.Options.Tokens.PasswordResetTokenProvider, "ResetPassword", token);
        }

        public async Task<AuthResponseDto> RefreshTokenAsync(RefreshTokenRequestDto dto)
        {
            var storedToken = await _context.RefreshTokens
                .Include(r => r.User)
                .FirstOrDefaultAsync(r => r.TokenHash == dto.RefreshToken);

            if (storedToken == null)
                return FailedAuthResponse("Invalid refresh token.");

            if (storedToken.ExpiresAt < DateTime.UtcNow)
                return FailedAuthResponse("Refresh token has expired. Please login again.");

            if (storedToken.RevokedAt != null)
                return FailedAuthResponse("Refresh token has been revoked. Security breach potential.");

            var user = storedToken.User;
            if (user == null || !user.IsActive)
                return FailedAuthResponse("User account is inactive or not found.");

            var roles = await _userManager.GetRolesAsync(user);

            // Maintenance Mode mein student ka token refresh bhi block karein
            var (isBlocked, maintenanceMsg) = await CheckMaintenanceBlockAsync(roles);
            if (isBlocked)
                return FailedAuthResponse(maintenanceMsg);

            storedToken.RevokedAt = DateTime.UtcNow;

            var role = roles.FirstOrDefault() ?? RoleStudent;
            var newJwtToken = await GenerateJwtTokenAsync(user);
            var newRefreshToken = await CreateAndSaveRefreshTokenAsync(user.Id);

            storedToken.ReplacedByTokenHash = newRefreshToken;
            _context.RefreshTokens.Update(storedToken);
            await _context.SaveChangesAsync();

            return SuccessAuthResponse("Token refreshed successfully.", newJwtToken, newRefreshToken, user, role);
        }

        public async Task<bool> RevokeRefreshTokenAsync(string token)
        {
            var storedToken = await _context.RefreshTokens
                .Include(r => r.User)
                .FirstOrDefaultAsync(r => r.TokenHash == token);

            if (storedToken == null) return false;

            var user = storedToken.User;

            _context.RefreshTokens.Remove(storedToken);
            await _context.SaveChangesAsync();

            if (user != null)
            {
                var roles = await _userManager.GetRolesAsync(user);
                var role = roles.FirstOrDefault() ?? RoleStudent;

                await _auditLog.LogAsync(
                    user.Id,
                    user.FullName ?? user.Email ?? "User",
                    role,
                    "UserLogout",
                    "Account",
                    user.Id,
                    $"{role} logged out ({user.Email}).");
            }

            return true;
        }

        // =====================================================
        // PRIVATE HELPER METHODS
        // =====================================================

        private async Task<(bool IsBlocked, string Message)> CheckMaintenanceBlockAsync(IEnumerable<string> roles)
        {
            bool isPrivileged = roles.Any(r =>
                r.Equals(RoleAdmin, StringComparison.OrdinalIgnoreCase) ||
                r.Equals(RoleCanteenOwner, StringComparison.OrdinalIgnoreCase) ||
                r.Equals(RoleCanteenStaff, StringComparison.OrdinalIgnoreCase));

            if (isPrivileged)
                return (false, string.Empty);

            var settings = await _context.SystemSettings
                .AsNoTracking()
                .OrderBy(s => s.SettingId)
                .FirstOrDefaultAsync();

            if (settings != null && settings.IsMaintenanceMode)
            {
                var msg = string.IsNullOrWhiteSpace(settings.MaintenanceMessage)
                    ? "CanteenX is currently under scheduled maintenance. Please try again later."
                    : settings.MaintenanceMessage;

                return (true, msg);
            }

            return (false, string.Empty);
        }

        private async Task<AuthResponseDto> RegisterUserInternalAsync(RegisterDto dto, string role)
        {
            var (isBlocked, maintenanceMsg) = await CheckMaintenanceBlockAsync(new[] { role });
            if (isBlocked)
                return FailedAuthResponse(maintenanceMsg);

            var email = dto.Email.Trim().ToLower();
            var phone = dto.PhoneNumber?.Trim();

            if (await _userManager.FindByEmailAsync(email) != null)
                return FailedAuthResponse("An account with this email already exists.");

            if (!string.IsNullOrWhiteSpace(phone))
            {
                var phoneExists = await _userManager.Users.AnyAsync(u => u.PhoneNumber == phone);
                if (phoneExists)
                    return FailedAuthResponse("An account with this phone number already exists.");
            }

            var user = new ApplicationUser
            {
                FullName = dto.FullName.Trim(),
                Email = email,
                UserName = email,
                PhoneNumber = phone,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            var result = await _userManager.CreateAsync(user, dto.Password);
            if (!result.Succeeded)
                return FailedAuthResponse(string.Join(", ", result.Errors.Select(e => e.Description)));

            var roleResult = await _userManager.AddToRoleAsync(user, role);
            if (!roleResult.Succeeded)
            {
                await _userManager.DeleteAsync(user);
                return FailedAuthResponse($"Unable to assign role. {string.Join(", ", roleResult.Errors.Select(e => e.Description))}");
            }

            var token = await GenerateJwtTokenAsync(user);
            var refreshToken = await CreateAndSaveRefreshTokenAsync(user.Id);

            await _auditLog.LogAsync(
                user.Id,
                user.FullName ?? user.Email ?? "User",
                role,
                "UserRegister",
                "Account",
                user.Id,
                $"New {role} account registered ({user.Email}).");

            return SuccessAuthResponse("Registration successful.", token, refreshToken, user, role);
        }

        private async Task<string> GenerateJwtTokenAsync(ApplicationUser user, bool rememberMe = false)
        {
            var roles = await _userManager.GetRolesAsync(user);
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, user.Id),
                new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
                new(ClaimTypes.NameIdentifier, user.Id),
                new(ClaimTypes.Name, user.FullName)
            };

            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

            var jwtKey = _configuration["Jwt:Key"] ?? throw new InvalidOperationException("JWT Key is missing.");
            var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)), SecurityAlgorithms.HmacSha256);
            var expiryMinutes = rememberMe ? 43200 : _configuration.GetValue<int>("Jwt:ExpiryMinutes");

            var token = new JwtSecurityToken(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(expiryMinutes),
                signingCredentials: credentials
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        private async Task<GoogleJsonWebSignature.Payload?> ValidateGoogleTokenAsync(string idToken)
        {
            var clientId = _configuration["Authentication:Google:ClientId"]
                ?? throw new InvalidOperationException("Google ClientId is missing.");
            try
            {
                return await GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings { Audience = new[] { clientId } });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"GOOGLE TOKEN ERROR: {ex.Message}");
                return null;
            }
        }

        private ApplicationUser CreateNewApplicationUser(string email, string? name) => new()
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = string.IsNullOrWhiteSpace(name) ? email.Split('@')[0] : name,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        private AuthResponseDto FailedAuthResponse(string message) => new()
        {
            Success = false,
            Message = message
        };

        private AuthResponseDto SuccessAuthResponse(string message, string token, string refreshToken, ApplicationUser user, string role) => new()
        {
            Success = true,
            Message = message,
            AccessToken = token,
            RefreshToken = refreshToken,
            User = new UserInfoDto
            {
                Id = user.Id,
                FullName = user.FullName ?? string.Empty,
                Email = user.Email ?? string.Empty,
                PhoneNumber = user.PhoneNumber,
                Role = role
            }
        };

        private async Task<string> CreateAndSaveRefreshTokenAsync(string userId)
        {
            var randomNumber = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(randomNumber);
            }
            var refreshTokenString = Convert.ToBase64String(randomNumber);

            var refreshToken = new RefreshToken
            {
                UserId = userId,
                TokenHash = refreshTokenString,
                ExpiresAt = DateTime.UtcNow.AddDays(7),
                CreatedAt = DateTime.UtcNow
            };

            _context.RefreshTokens.Add(refreshToken);
            await _context.SaveChangesAsync();

            return refreshTokenString;
        }
    }
}