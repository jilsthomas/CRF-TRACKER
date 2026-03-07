using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using CRFTracker.Data;
using CRFTracker.Models;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using CRFTracker.Services;
using Microsoft.AspNetCore.Authentication;

namespace CRFTracker.Controllers
{
    public class AccountController : Controller
    {
        private readonly CustomUserManager _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ILogger<AccountController> _logger;
        private readonly ApplicationDbContext _context;
        private readonly SessionTimeoutService _sessionTimeoutService;

        public AccountController(
            CustomUserManager userManager,
            SignInManager<ApplicationUser> signInManager,
            ILogger<AccountController> logger,
            ApplicationDbContext context,
            SessionTimeoutService sessionTimeoutService)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _logger = logger;
            _context = context;
            _sessionTimeoutService = sessionTimeoutService;
        }

        // GET: /Account/Login
        [HttpGet]
        public IActionResult Login(string returnUrl = null, bool? timeout = false)
        {
            // Clear any existing session/cookies
            HttpContext.Session.Clear();
            Response.Cookies.Delete(".CRFTracker.Session");
            Response.Cookies.Delete(".CRFTracker.Auth");

            // Clear all authentication cookies
            var cookieNames = new[] {
                ".AspNetCore.Identity.Application",
                ".AspNetCore.Auth",
                ".AspNetCore.Session",
                "ARRAffinity",
                "ARRAffinitySameSite"
            };

            foreach (var cookie in cookieNames)
            {
                Response.Cookies.Delete(cookie);
            }

            // Clear browser cache headers
            Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            Response.Headers["Pragma"] = "no-cache";
            Response.Headers["Expires"] = "0";

            ViewData["ReturnUrl"] = returnUrl;

            if (timeout == true)
            {
                TempData["Warning"] = "Your session has expired due to inactivity. Please log in again.";
            }

            return View();
        }

        // POST: /Account/Login
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string empCode, string password, string returnUrl = null)
        {
            try
            {
                _logger.LogInformation("Login attempt for EmpCode: {EmpCode}", empCode);

                // Validate inputs
                if (string.IsNullOrEmpty(empCode) || string.IsNullOrEmpty(password))
                {
                    ModelState.AddModelError("", "Enter EMP_CODE and password");
                    _logger.LogWarning("Login failed: Empty EMP_CODE or password");
                    return View();
                }

                // Convert empCode to uppercase for consistency
                empCode = empCode.Trim().ToUpper();

                // Check if user exists in EmpMaster
                var employee = await _context.EmpMaster
                    .FirstOrDefaultAsync(e => e.EmpCode.ToUpper() == empCode);

                if (employee == null)
                {
                    ModelState.AddModelError("", "Invalid credentials or user not found.");
                    _logger.LogWarning("Login failed: Employee not found for EmpCode: {EmpCode}", empCode);
                    return View();
                }

                // Authenticate using CustomUserManager
                var result = await _userManager.CustomLoginAsync(empCode, password);

                if (result.Succeeded)
                {
                    var user = await _userManager.FindByNameAsync(empCode);

                    if (user == null)
                    {
                        ModelState.AddModelError("", "User account not found.");
                        _logger.LogWarning("Login failed: User account not found for EmpCode: {EmpCode}", empCode);
                        return View();
                    }

                    // Get user's roles
                    var roles = await _userManager.GetRolesAsync(user);

                    // Clear any existing session
                    HttpContext.Session.Clear();

                    // Initialize session
                    await InitializeSessionForUser(user, employee);

                    // Sign in the user with authentication properties
                    var authProperties = new AuthenticationProperties
                    {
                        IsPersistent = false,
                        ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(30),
                        AllowRefresh = true
                    };

                    await _signInManager.SignInAsync(user, authProperties);

                    // Clear any timeout messages
                    TempData.Remove("Warning");

                    // Set session activity
                    await _sessionTimeoutService.UpdateLastActivityAsync(HttpContext);

                    // Log successful login
                    _logger.LogInformation("Successful login for EmpCode: {EmpCode}, Name: {EmpName}, Role(s): {Roles}",
                        empCode, employee.EmpName, string.Join(", ", roles));

                    // Set welcome message
                    TempData["Success"] = $"Welcome back, {employee.EmpName}!";
                    TempData["ShowWelcomeAnimation"] = "True";
                    TempData["WelcomeMessage"] = $"Welcome back, {employee.EmpName}!";

                    // Redirect to appropriate dashboard based on role
                    return RedirectToRoleDashboard(roles, returnUrl);
                }
                else
                {
                    var errorMessage = result.Errors.FirstOrDefault()?.Description ?? "Login failed. Please check your credentials.";
                    ModelState.AddModelError("", errorMessage);

                    // Log failed login attempt
                    _logger.LogWarning("Login failed for EmpCode: {EmpCode}. Error: {Error}",
                        empCode, errorMessage);

                    return View();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Login error for EmpCode: {EmpCode}", empCode);
                ModelState.AddModelError("", "An error occurred during login. Please try again.");
                return View();
            }
        }

        // Initialize session for authenticated user
        private async Task InitializeSessionForUser(ApplicationUser user, EmpMaster employee)
        {
            try
            {
                // Clear existing session
                HttpContext.Session.Clear();

                // Set user info in session
                HttpContext.Session.SetString("UserId", user.Id);
                HttpContext.Session.SetString("UserEmpCode", user.UserName);
                HttpContext.Session.SetString("UserName", employee?.EmpName ?? user.UserName);

                // Get roles
                var roles = await _userManager.GetRolesAsync(user);
                HttpContext.Session.SetString("UserRoles", JsonSerializer.Serialize(roles));

                // Initialize session timeout tracking
                await _sessionTimeoutService.UpdateLastActivityAsync(HttpContext);

                // Set session timeout value
                HttpContext.Session.SetInt32("SessionTimeout", 30);

                _logger.LogDebug("Session initialized for user: {EmpCode}", user.UserName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error initializing session for user: {EmpCode}", user.UserName);
            }
        }

        // Redirect user to appropriate dashboard based on role
        private IActionResult RedirectToRoleDashboard(IList<string> roles, string returnUrl = null)
        {
            // If returnUrl is specified and local, redirect there
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            // Redirect based on highest privilege role
            if (roles.Contains("ADMIN"))
            {
                return RedirectToAction("AdminDashboard", "CRF");
            }
            else if (roles.Contains("CTO"))
            {
                return RedirectToAction("CtoDashboard", "CRF");
            }
            else if (roles.Contains("DEPARTMENTHEAD"))
            {
                return RedirectToAction("DeptHeadDashboard", "CRF");
            }
            else if (roles.Contains("TEAMLEAD"))
            {
                return RedirectToAction("TeamLeadDashboard", "CRF");
            }
            else if (roles.Contains("DEVELOPER"))
            {
                return RedirectToAction("DeveloperDashboard", "CRF");
            }
            else if (roles.Contains("TESTER"))
            {
                return RedirectToAction("TesterDashboard", "CRF");
            }
            else if (roles.Contains("USER"))
            {
                return RedirectToAction("UserDashboard", "CRF");
            }

            // Default fallback
            return RedirectToAction("Index", "Home");
        }

        // POST: /Account/Logout - ENHANCED VERSION
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout(bool? timeout = false)
        {
            var userEmpCode = User.Identity?.Name;

            try
            {
                // Get user before sign out
                var user = await _userManager.FindByNameAsync(userEmpCode);

                // Log logout action
                if (user != null)
                {
                    _logger.LogInformation("User logged out: {EmpCode}, Timeout: {Timeout}, IP: {IP}",
                        userEmpCode, timeout, HttpContext.Connection.RemoteIpAddress);
                }

                // IMPORTANT: Clear session FIRST
                HttpContext.Session.Clear();

                // Clear session timeout tracking
                await _sessionTimeoutService.UpdateLastActivityAsync(HttpContext);
                _sessionTimeoutService.ResetSessionTimer(HttpContext);

                // Sign out (this clears authentication cookie)
                await _signInManager.SignOutAsync();

                // Clear ALL cookies to prevent "back button" issue
                var cookieOptions = new CookieOptions
                {
                    Path = "/",
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    Expires = DateTime.Now.AddDays(-1) // Expire in the past
                };

                Response.Cookies.Delete(".CRFTracker.Session", cookieOptions);
                Response.Cookies.Delete(".CRFTracker.Auth", cookieOptions);
                Response.Cookies.Delete(".AspNetCore.Identity.Application", cookieOptions);
                Response.Cookies.Delete(".AspNetCore.Session", cookieOptions);
                Response.Cookies.Delete("ARRAffinity", cookieOptions);
                Response.Cookies.Delete("ARRAffinitySameSite", cookieOptions);

                // Clear browser cache headers
                Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
                Response.Headers["Pragma"] = "no-cache";
                Response.Headers["Expires"] = "0";

                // Add logout message
                if (timeout == true)
                {
                    TempData["Info"] = "You have been automatically logged out due to inactivity.";
                    return RedirectToAction("Login", new { timeout = true });
                }
                else
                {
                    TempData["Success"] = "You have been successfully logged out.";
                    return RedirectToAction("Login");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during logout for user: {EmpCode}", userEmpCode);
                // Even if error occurs, still redirect to login
                return RedirectToAction("Login");
            }
        }

        // GET: /Account/Logout (Fallback that posts to itself)
        [HttpGet]
        public IActionResult LogoutGet(bool? timeout = false)
        {
            // Render a page that auto-submits a POST request
            return View("AutoLogout", timeout);
        }

        // GET: /Account/CheckSession
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> CheckSession()
        {
            try
            {
                // Validate session using SessionTimeoutService
                var isValid = await _sessionTimeoutService.ValidateSessionAsync(HttpContext);

                if (!isValid)
                {
                    return Json(new { valid = false, message = "Session expired" });
                }

                return Json(new { valid = true, remainingSeconds = 1800 }); // 30 minutes
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking session for user: {User}", User.Identity?.Name);
                return Json(new { valid = false, message = "Session check failed" });
            }
        }

        // POST: /Account/KeepAlive
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> KeepAlive()
        {
            try
            {
                // Update last activity to keep session alive
                await _sessionTimeoutService.UpdateLastActivityAsync(HttpContext);

                return Json(new { success = true, timestamp = DateTime.Now.ToString("HH:mm:ss") });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in KeepAlive for user: {User}", User.Identity?.Name);
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST: /Account/ForceLogout (For session timeout)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForceLogout()
        {
            try
            {
                var userEmpCode = User.Identity?.Name;

                _logger.LogInformation("Force logout due to session timeout for user: {EmpCode}", userEmpCode);

                // Clear session
                HttpContext.Session.Clear();

                // Sign out
                await _signInManager.SignOutAsync();

                // Clear cookies
                var cookieOptions = new CookieOptions
                {
                    Path = "/",
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    Expires = DateTime.Now.AddDays(-1)
                };

                Response.Cookies.Delete(".CRFTracker.Session", cookieOptions);
                Response.Cookies.Delete(".CRFTracker.Auth", cookieOptions);
                Response.Cookies.Delete(".AspNetCore.Identity.Application", cookieOptions);

                return Json(new { success = true, redirectUrl = Url.Action("Login", new { timeout = true }) });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in ForceLogout");
                return Json(new { success = false, message = ex.Message });
            }
        }
    }

    // View Models
    public class ResetPasswordViewModel
    {
        [Required]
        public string EmpCode { get; set; }

        [Required]
        public string Token { get; set; }

        [Required]
        [DataType(DataType.Password)]
        [MinLength(6, ErrorMessage = "Password must be at least 6 characters long.")]
        public string NewPassword { get; set; }

        [Required]
        [DataType(DataType.Password)]
        [Compare("NewPassword", ErrorMessage = "The new password and confirmation password do not match.")]
        public string ConfirmPassword { get; set; }
    }

    public class ChangePasswordViewModel
    {
        [Required]
        [DataType(DataType.Password)]
        public string CurrentPassword { get; set; }

        [Required]
        [DataType(DataType.Password)]
        [MinLength(6, ErrorMessage = "New password must be at least 6 characters long.")]
        public string NewPassword { get; set; }

        [Required]
        [DataType(DataType.Password)]
        [Compare("NewPassword", ErrorMessage = "The new password and confirmation password do not match.")]
        public string ConfirmPassword { get; set; }
    }

    public class UserProfileViewModel
    {
        public string EmpCode { get; set; }
        public string EmpName { get; set; }
        public string Email { get; set; }
        public string Department { get; set; }
        public List<string> Roles { get; set; }
    }
}