// Controllers/ProfileController.cs
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CRFTracker.Data;
using CRFTracker.Models;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using System.IO;
using Microsoft.AspNetCore.Hosting;
using System;

namespace CRFTracker.Controllers
{
    [Authorize]
    public class ProfileController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly CustomUserManager _userManager;
        private readonly ILogger<ProfileController> _logger;
        private readonly IWebHostEnvironment _environment;

        public ProfileController(
            ApplicationDbContext context,
            CustomUserManager userManager,
            ILogger<ProfileController> logger,
            IWebHostEnvironment environment)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
            _environment = environment;
        }

        // GET: Profile/GetProfile/{empCode}
        [HttpGet]
        public async Task<IActionResult> GetProfile(string empCode)
        {
            try
            {
                _logger.LogInformation("Getting profile for EmpCode: {EmpCode}, Requested by: {CurrentUser}",
                    empCode, User.Identity?.Name);

                if (string.IsNullOrEmpty(empCode))
                {
                    return Json(new { success = false, message = "Employee code is required." });
                }

                // Get employee details
                var employee = await _context.EmpMaster
                    .FirstOrDefaultAsync(e => e.EmpCode == empCode);

                if (employee == null)
                {
                    _logger.LogWarning("Employee not found for EmpCode: {EmpCode}", empCode);
                    return Json(new { success = false, message = "Employee not found." });
                }

                // Get role from credentials
                var credential = await _context.Credentials
                    .FirstOrDefaultAsync(c => c.EmpCode == empCode);

                string role = "USER";
                string roleDisplay = "USER";

                if (credential != null)
                {
                    role = credential.Role?.ToUpper() ?? "USER";

                    // Format display for department heads
                    if (role == "DEPARTMENTHEAD" && !string.IsNullOrEmpty(credential.Department))
                    {
                        roleDisplay = $"DEPARTMENT HEAD ({credential.Department})";
                    }
                    else
                    {
                        // Convert to display format (Title Case)
                        roleDisplay = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(role.ToLower());
                    }
                }

                // Get profile picture
                var profilePicture = await _context.ProfilePictures
                    .FirstOrDefaultAsync(pp => pp.EmpCode == empCode);

                var currentUserEmpCode = User.Identity?.Name;
                var isOwnProfile = currentUserEmpCode == empCode;

                // Generate a timestamp to prevent caching issues
                var timestamp = DateTime.Now.Ticks;

                var profileData = new
                {
                    success = true,
                    empCode = employee.EmpCode,
                    empName = employee.EmpName,
                    department = employee.Department ?? "Not Set",
                    role = role,
                    roleDisplay = roleDisplay,
                    email = employee.MailId ?? "Not Available",
                    phone = employee.Phone ?? "Not Available",
                    branch = employee.Branch ?? "Not Available",
                    joinDate = employee.JoinDate?.ToString("MMM dd, yyyy") ?? "Not Available",
                    hasProfilePicture = profilePicture != null,
                    profilePictureUrl = profilePicture != null
                        ? Url.Action("GetProfilePicture", "Profile", new { empCode = empCode, t = timestamp })
                        : null,
                    canEdit = isOwnProfile,
                    isOwnProfile = isOwnProfile,
                    timestamp = timestamp
                };

                _logger.LogInformation("Successfully loaded profile for {EmpCode} with role {Role}", empCode, role);
                return Json(profileData);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting profile for {EmpCode}", empCode);
                return Json(new { success = false, message = "Error loading profile." });
            }
        }

        // GET: Profile/GetProfilePicture/{empCode}
        [HttpGet]
        public async Task<IActionResult> GetProfilePicture(string empCode, long? t = null)
        {
            try
            {
                _logger.LogInformation("Getting profile picture for {EmpCode}", empCode);

                var profilePicture = await _context.ProfilePictures
                    .FirstOrDefaultAsync(pp => pp.EmpCode == empCode);

                if (profilePicture == null || profilePicture.PictureData == null || profilePicture.PictureData.Length == 0)
                {
                    _logger.LogInformation("No profile picture found for {EmpCode}, returning default avatar", empCode);
                    return File(GetDefaultAvatar(), "image/svg+xml");
                }

                _logger.LogInformation("Returning profile picture for {EmpCode}, size: {Size} bytes",
                    empCode, profilePicture.PictureData.Length);

                // Set cache control headers to prevent caching issues
                Response.Headers.Add("Cache-Control", "no-cache, no-store, must-revalidate");
                Response.Headers.Add("Pragma", "no-cache");
                Response.Headers.Add("Expires", "0");

                return File(profilePicture.PictureData, profilePicture.ContentType);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting profile picture for {EmpCode}", empCode);
                return File(GetDefaultAvatar(), "image/svg+xml");
            }
        }

        // POST: Profile/UploadProfilePicture
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(2 * 1024 * 1024)] // 2MB limit
        public async Task<IActionResult> UploadProfilePicture([FromForm] IFormFile profilePicture)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                return Json(new { success = false, message = "User not authenticated." });
            }

            if (profilePicture == null || profilePicture.Length == 0)
            {
                return Json(new { success = false, message = "No file selected." });
            }

            var allowedTypes = new[] { "image/jpeg", "image/png", "image/gif", "image/webp", "image/svg+xml" };
            var contentType = profilePicture.ContentType.ToLower();
            var fileExtension = Path.GetExtension(profilePicture.FileName).ToLower();

            // Check both content type and file extension
            if (!allowedTypes.Contains(contentType) ||
                !(fileExtension == ".jpg" || fileExtension == ".jpeg" || fileExtension == ".png" ||
                  fileExtension == ".gif" || fileExtension == ".webp" || fileExtension == ".svg"))
            {
                return Json(new
                {
                    success = false,
                    message = "Only JPEG, PNG, GIF, WebP, and SVG images are allowed."
                });
            }

            if (profilePicture.Length > 2 * 1024 * 1024) // 2MB
            {
                return Json(new
                {
                    success = false,
                    message = "Image size must be less than 2MB."
                });
            }

            try
            {
                using var memoryStream = new MemoryStream();
                await profilePicture.CopyToAsync(memoryStream);
                var pictureData = memoryStream.ToArray();

                // Verify the image data is valid (minimum 100 bytes for a valid image)
                if (pictureData.Length < 100)
                {
                    return Json(new { success = false, message = "Invalid image data or file too small." });
                }

                // Verify it's a valid image by checking magic numbers
                if (!IsValidImage(pictureData))
                {
                    return Json(new { success = false, message = "Invalid image file." });
                }

                var existingPicture = await _context.ProfilePictures
                    .FirstOrDefaultAsync(pp => pp.EmpCode == empCode);

                if (existingPicture != null)
                {
                    _logger.LogInformation("Updating existing profile picture for {EmpCode}, old size: {OldSize} bytes, new size: {NewSize} bytes",
                        empCode, existingPicture.PictureData?.Length ?? 0, pictureData.Length);

                    existingPicture.PictureData = pictureData;
                    existingPicture.ContentType = contentType;
                    existingPicture.FileSize = profilePicture.Length;
                    existingPicture.UploadedAt = DateTime.Now;
                }
                else
                {
                    _logger.LogInformation("Adding new profile picture for {EmpCode}, size: {Size} bytes",
                        empCode, pictureData.Length);

                    var newPicture = new ProfilePicture
                    {
                        EmpCode = empCode,
                        PictureData = pictureData,
                        ContentType = contentType,
                        FileSize = profilePicture.Length,
                        UploadedAt = DateTime.Now
                    };
                    _context.ProfilePictures.Add(newPicture);
                }

                await _context.SaveChangesAsync();
                _logger.LogInformation("Successfully saved profile picture for {EmpCode} to database", empCode);

                // Generate new timestamp to prevent caching
                var timestamp = DateTime.Now.Ticks;
                var pictureUrl = Url.Action("GetProfilePicture", "Profile", new { empCode = empCode, t = timestamp });

                return Json(new
                {
                    success = true,
                    message = "Profile picture updated successfully.",
                    pictureUrl = pictureUrl,
                    timestamp = timestamp
                });
            }
            catch (DbUpdateException dbEx)
            {
                _logger.LogError(dbEx, "Database error uploading profile picture for {EmpCode}", empCode);
                return Json(new
                {
                    success = false,
                    message = "Database error. Please try again.",
                    error = dbEx.InnerException?.Message ?? dbEx.Message
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading profile picture for {EmpCode}", empCode);
                return Json(new
                {
                    success = false,
                    message = "Error uploading profile picture. Please try again.",
                    error = ex.Message
                });
            }
        }

        // POST: Profile/DeleteProfilePicture
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteProfilePicture()
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                return Json(new { success = false, message = "User not authenticated." });
            }

            try
            {
                var profilePicture = await _context.ProfilePictures
                    .FirstOrDefaultAsync(pp => pp.EmpCode == empCode);

                if (profilePicture != null)
                {
                    _context.ProfilePictures.Remove(profilePicture);
                    await _context.SaveChangesAsync();
                    _logger.LogInformation("Deleted profile picture for {EmpCode}", empCode);
                }

                return Json(new
                {
                    success = true,
                    message = "Profile picture removed successfully."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting profile picture for {EmpCode}", empCode);
                return Json(new
                {
                    success = false,
                    message = "Error deleting profile picture.",
                    error = ex.Message
                });
            }
        }

        // GET: Profile/GetCurrentUserProfile
        [HttpGet]
        public async Task<IActionResult> GetCurrentUserProfile()
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                return Json(new { success = false, message = "User not authenticated." });
            }

            return await GetProfile(empCode);
        }

        private byte[] GetDefaultAvatar()
        {
            var svg = @"<svg width='100' height='100' viewBox='0 0 100 100' xmlns='http://www.w3.org/2000/svg'>
                <defs>
                    <linearGradient id='grad' x1='0%' y1='0%' x2='100%' y2='100%'>
                        <stop offset='0%' style='stop-color:#667eea;stop-opacity:1' />
                        <stop offset='100%' style='stop-color:#764ba2;stop-opacity:1' />
                    </linearGradient>
                </defs>
                <circle cx='50' cy='50' r='50' fill='url(#grad)' opacity='0.9'/>
                <circle cx='50' cy='40' r='18' fill='#1a202c'/>
                <path d='M30 75 Q50 55 70 75' fill='#1a202c'/>
            </svg>";
            return System.Text.Encoding.UTF8.GetBytes(svg);
        }

        private bool IsValidImage(byte[] data)
        {
            if (data == null || data.Length < 4)
                return false;

            // Check for JPEG
            if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
                return true;

            // Check for PNG
            if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47)
                return true;

            // Check for GIF
            if (data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46)
                return true;

            // Check for WebP (RIFF header)
            if (data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46 &&
                data[8] == 0x57 && data[9] == 0x45 && data[10] == 0x42 && data[11] == 0x50)
                return true;

            // Check for BMP
            if (data[0] == 0x42 && data[1] == 0x4D)
                return true;

            return false;
        }
    }
}