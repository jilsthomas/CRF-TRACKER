

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using CRFTracker.Models;
using BCrypt.Net;
using Microsoft.EntityFrameworkCore;

namespace CRFTracker.Data
{
    public class CustomUserManager : UserManager<ApplicationUser>
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<CustomUserManager> _logger;

        public CustomUserManager(
            IUserStore<ApplicationUser> store,
            IOptions<IdentityOptions> optionsAccessor,
            IPasswordHasher<ApplicationUser> passwordHasher,
            IEnumerable<IUserValidator<ApplicationUser>> userValidators,
            IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
            ILookupNormalizer keyNormalizer,
            IdentityErrorDescriber errors,
            IServiceProvider services,
            ILogger<CustomUserManager> logger)
            : base(store, optionsAccessor, passwordHasher, userValidators, passwordValidators, keyNormalizer, errors, services, logger)
        {
            _context = services.CreateScope().ServiceProvider.GetRequiredService<ApplicationDbContext>();
            _logger = logger;
        }

        public async Task<IdentityResult> CustomLoginAsync(string empCode, string password)
        {
            try
            {
                _logger.LogInformation("Attempting login for EmpCode: {0}", empCode);

                // Query EmpMaster
                var emp = await _context.EmpMaster
                    .AsNoTracking()
                    .Where(e => e.EmpCode == empCode)
                    .Select(e => new { e.EmpCode, e.EmpName, e.EmpPass, e.MailId, e.EmpRole, e.Department })
                    .FirstOrDefaultAsync();

                if (emp == null)
                {
                    _logger.LogWarning("User not found in EmpMaster: {0}", empCode);
                    return IdentityResult.Failed(new IdentityError { Description = "User not found" });
                }

                // Verify password
                if (!BCrypt.Net.BCrypt.Verify(password, emp.EmpPass))
                {
                    _logger.LogWarning("Invalid password for user: {0}", empCode);
                    return IdentityResult.Failed(new IdentityError { Description = "Invalid password" });
                }

               

                // In CustomLoginAsync method, update the credential query:
                var credentials = await _context.Credentials
                    .AsNoTracking()
                    .Where(c => c.EmpCode == empCode)
                    .ToListAsync();

                string role;
                if (credentials.Any())
                {
                    // Since we now enforce single role per user, just take the first role
                    // For DEPARTMENTHEAD, it doesn't matter which one we take since they're all the same role
                    var primaryCredential = credentials.First();
                    role = primaryCredential.Role.ToUpper();
                    _logger.LogInformation("User {0} found in credentials with role: {1}", empCode, role);
                }
                else
                {
                    role = "USER"; // Default role for all emp_master users
                    _logger.LogInformation("User {0} not in credentials, defaulting to role: {1}", empCode, role);
                }
                // Ensure role exists in Identity system
                var roleExists = await _context.Roles.AnyAsync(r => r.Name == role);
                if (!roleExists)
                {
                    _logger.LogInformation("Creating role: {0}", role);
                    var identityRole = new IdentityRole { Name = role, NormalizedName = role.ToUpper() };
                    _context.Roles.Add(identityRole);
                    await _context.SaveChangesAsync();
                }

                // Find or create user
                var user = await FindByNameAsync(empCode);
                if (user == null)
                {
                    user = new ApplicationUser
                    {
                        UserName = empCode,
                        Email = emp.MailId ?? string.Empty,
                        EmpName = emp.EmpName,
                        Department = emp.Department,
                        EmpRole = emp.EmpRole,
                        FullEmpCode = empCode,
                        CustomRole = role,
                        SecurityStamp = Guid.NewGuid().ToString()
                    };
                    var createResult = await CreateAsync(user);
                    if (!createResult.Succeeded)
                    {
                        _logger.LogError("Failed to create user {0}: {1}", empCode, string.Join(", ", createResult.Errors.Select(e => e.Description)));
                        return createResult;
                    }
                    _logger.LogInformation("Created new user: {0}", empCode);
                }
                else
                {
                    user.CustomRole = role;
                    user.Email = emp.MailId ?? string.Empty;
                    user.EmpName = emp.EmpName;
                    user.Department = emp.Department;
                    user.EmpRole = emp.EmpRole;
                    await UpdateAsync(user);
                    _logger.LogInformation("Updated existing user: {0} with role: {1}", empCode, role);
                }

                // Remove all existing roles and assign the correct role
                var userRoles = await GetRolesAsync(user);
                if (userRoles.Any())
                {
                    var removeResult = await RemoveFromRolesAsync(user, userRoles);
                    if (!removeResult.Succeeded)
                    {
                        _logger.LogError("Failed to remove existing roles for user {0}: {1}", empCode, string.Join(", ", removeResult.Errors.Select(e => e.Description)));
                    }
                }

                // Assign the correct role
                var roleResult = await AddToRoleAsync(user, role);
                if (!roleResult.Succeeded)
                {
                    _logger.LogError("Failed to assign role {0} to user {1}: {2}", role, empCode, string.Join(", ", roleResult.Errors.Select(e => e.Description)));
                    return roleResult;
                }

                _logger.LogInformation("Successful login for user: {0} with role: {1}", empCode, role);
                return IdentityResult.Success;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in CustomLoginAsync for {0}: {1}", empCode, ex.Message);
                return IdentityResult.Failed(new IdentityError { Description = $"Login failed: {ex.Message}" });
            }
        }

        public string GetUserRole(string empCode)
        {
            _logger.LogInformation("Getting role for EmpCode: {0}", empCode);
            var user = _context.Users.FirstOrDefault(u => u.UserName == empCode);
            var role = user?.CustomRole ?? "USER";
            _logger.LogInformation("Role for {0}: {1}", empCode, role);
            return role;
        }
    }
}