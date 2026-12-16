using GameHub.Application.Common.Exceptions;
using GameHub.Application.Common.interfaces;
using GameHub.Application.Common.Models;
using GameHub.Application.DTOs.Auth;
using GameHub.Application.Resources;
using GameHub.Application.Services;
using GameHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;

namespace GameHub.Infrastructure.Services
{
    public class AuthService : IAuthService
    {
        private readonly IApplicationDbContext _context;
        private readonly ITokenService _tokenService;
        private readonly ICurrentUserService _currentUserService;
        public AuthService(IApplicationDbContext context, ITokenService tokenService, ICurrentUserService currentUserService)
        {
            _context = context;
            _tokenService = tokenService;
            _currentUserService = currentUserService;
        }
        public async Task<ApiResponse<AuthResponse>> RegisterAsync(RegisterRequest request)
        {
            // soft-deleted addresses never block re-registration (match login's view).
            // ToLower on both sides keeps the (case-insensitive on SQL Server,
            // case-sensitive on Postgres) comparison behaving the same everywhere.
            var email = request.Email.ToLower();
            if (await _context.Users.AnyAsync(u => u.Email.ToLower() == email && !u.IsDeleted))
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.EmailAlreadyRegistered, 400);
            if (request.Password != request.ConfirmPassword)
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.PasswordsDoNotMatch, 400);
            var user = new User
            {
                FirstName = request.FirstName,
                LastName = request.LastName,
                Email = request.Email,
                Phone = request.Phone,
                PasswordHash = PasswordHasher.Hash(request.Password),
                Role = Domain.Enums.Role.User,
                AccountStatus = Domain.Enums.AccountStatus.Active
            };
            _context.Users.Add(user);
            await _context.SaveChangeAsync();
            var accessToken = _tokenService.GenerateAccessToken(user);
            var refreshToken = _tokenService.GenerateRefreshToken();
            var refreshTokenEntity = new RefreshToken
            {
                Token = refreshToken,
                Created = DateTime.UtcNow,
                Expires = DateTime.UtcNow.AddDays(7),
                Revoked = false,
                UserId = user.Id
            };
            _context.RefreshTokens.Add(refreshTokenEntity);
            await _context.SaveChangeAsync();
            var authResponse = MapToAuthResponse(user, accessToken, refreshToken);
            return ApiResponse<AuthResponse>.Ok(authResponse, "Registration successful");
        }
        public async Task<ApiResponse<AuthResponse>> LoginAsync(LoginRequest request)
        {
            var email = request.Email.ToLower();
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email && !u.IsDeleted);
            if (user == null || !PasswordHasher.Verify(request.Password, user.PasswordHash))
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.InvalidEmailOrPassword, 401);
            if (user.AccountStatus == Domain.Enums.AccountStatus.Blocked)
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.AccountBlocked, 403);
            var accessToken = _tokenService.GenerateAccessToken(user);
            var refreshTokenString = _tokenService.GenerateRefreshToken();
            var refreshTokenEntity = new RefreshToken
            {
                Token = refreshTokenString,
                Created = DateTime.UtcNow,
                Expires = DateTime.UtcNow.AddDays(7),
                Revoked = false,
                UserId = user.Id
            };
            _context.RefreshTokens.Add(refreshTokenEntity);
            await _context.SaveChangeAsync();
            var authResponse = MapToAuthResponse(user, accessToken, refreshTokenString);
            return ApiResponse<AuthResponse>.Ok(authResponse, "Login successful");
        }
        public async Task Logout(int userId, string? jti = null)
        {
            var tokens = await _context.RefreshTokens.Where(rt => rt.UserId == userId && !rt.Revoked).ToListAsync();
            if (tokens.Any())
            {
                foreach (var t in tokens)
                {
                    t.Revoked = true;
                }
            }

            if (!string.IsNullOrEmpty(jti))
            {
                // Blacklist the current access token
                var blacklisted = new BlacklistedToken
                {
                    Jti = jti,
                    Expires = DateTime.UtcNow.AddMinutes(30)
                };
                _context.BlacklistedTokens.Add(blacklisted);
            }

            await _context.SaveChangeAsync();
        }
        public async Task<ApiResponse<AuthResponse>> UpdateProfileAsync(int userId, UpdateProfileRequest request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted)
                ?? throw new NotFoundException(ExceptionMessages.UserNotFound, userId);

            if (!string.Equals(user.Email, request.Email, StringComparison.OrdinalIgnoreCase))
            {
                var email = request.Email.ToLower();
                var exists = await _context.Users.AnyAsync(u => u.Email.ToLower() == email && u.Id != userId && !u.IsDeleted);
                if (exists)
                    return ApiResponse<AuthResponse>.Fail(ExceptionMessages.EmailAlreadyRegistered, 400);
            }

            user.FirstName = request.FirstName;
            user.LastName = request.LastName;
            user.Email = request.Email;
            user.Phone = request.Phone;

            await _context.SaveChangeAsync();

            return ApiResponse<AuthResponse>.Ok(MapToAuthResponse(user, null, null), "Profile updated successfully");
        }

        public async Task<ApiResponse<AuthResponse>> GetProfileAsync(int userId)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userId && !u.IsDeleted);
            if (user == null)
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.UserNotFound, 404);
            var authResponse = MapToAuthResponse(user, null, null);
            return ApiResponse<AuthResponse>.Ok(authResponse, "profile retrieved");
        }
        private static AuthResponse MapToAuthResponse(User user, string? accessToken, object? refreshToken)
        {
            return new AuthResponse
            {
                Id = user.Id,
                Email = user.Email,
                FirstName = user.FirstName,
                LastName = user.LastName ?? string.Empty,
                Phone = user.Phone,
                Role = user.Role.ToString(),
                Status = user.AccountStatus.ToString(),
                AccessToken = accessToken ?? string.Empty,
                RefreshToken = refreshToken as string ?? string.Empty,
            };
        }

        public async Task<ApiResponse<AuthResponse>> RefreshTokenAsync(string refreshToken)
        {
            if (string.IsNullOrEmpty(refreshToken))
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.RefreshTokenRequired, 400);

            var existing = await _context.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == refreshToken);
            if (existing == null || existing.Revoked || existing.Expires < DateTime.UtcNow)
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.InvalidOrExpiredRefreshToken, 401);

            var user = await _context.Users.FindAsync(existing.UserId);
            if (user == null || user.IsDeleted || user.AccountStatus == Domain.Enums.AccountStatus.Blocked)
                return ApiResponse<AuthResponse>.Fail(ExceptionMessages.InvalidOrExpiredRefreshToken, 401);

            // Revoke the old refresh token
            existing.Revoked = true;

            // Create a new refresh token
            var newRefreshToken = _tokenService.GenerateRefreshToken();
            var newRefreshTokenEntity = new RefreshToken
            {
                Token = newRefreshToken,
                Created = DateTime.UtcNow,
                Expires = DateTime.UtcNow.AddDays(7),
                Revoked = false,
                UserId = user.Id
            };
            _context.RefreshTokens.Add(newRefreshTokenEntity);

            var newAccessToken = _tokenService.GenerateAccessToken(user);
            await _context.SaveChangeAsync();

            var authResponse = MapToAuthResponse(user, newAccessToken, newRefreshToken);
            return ApiResponse<AuthResponse>.Ok(authResponse, "Token refreshed");
        }
    }
}
