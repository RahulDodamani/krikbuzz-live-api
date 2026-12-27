using KrikbuzzLive.Data;
using KrikbuzzLive.Models;
using KrikbuzzLive.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static KrikbuzzLive.DTOs.ContractDtos;

namespace KrikbuzzLive.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController(AppDbContext db, JwtService jwtService) : ControllerBase
    {

        [HttpPost("signup")]
        public async Task<IActionResult> Signup([FromBody] SignupRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password) || string.IsNullOrWhiteSpace(req.Name))
                return BadRequest(new { error = "Email, password, and name are required." });

            var normalizedEmail = req.Email.Trim().ToLowerInvariant();
            if (await db.Users.AnyAsync(u => u.Email == normalizedEmail))
                return Conflict(new { error = "Email already registered." });

            var role = req.Role == "admin" ? "admin" : "fan";
            var user = new User
            {
                Name = req.Name.Trim(),
                Email = normalizedEmail,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
                Role = role
            };

            db.Users.Add(user);
            await db.SaveChangesAsync();

            var token = jwtService.GenerateToken(user);
            return Ok(new AuthResponse(token, new UserDto(user.Id, user.Email, user.Name, user.Role)));
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest req)
        {
            var normalizedEmail = req.Email.Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);

            if (user is null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
                return Unauthorized(new { error = "Invalid credentials." });

            var token = jwtService.GenerateToken(user);
            return Ok(new AuthResponse(token, new UserDto(user.Id, user.Email, user.Name, user.Role)));
        }
    }
}
