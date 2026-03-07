using CRFTracker.Data;
using CRFTracker.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace CRFTracker.Controllers
{
    [Authorize]
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly CustomUserManager _userManager;

        public HomeController(ILogger<HomeController> logger, CustomUserManager userManager)
        {
            _logger = logger;
            _userManager = userManager;
        }

        public IActionResult Index()
        {
            // Fetch EMP_CODE and role
            var empCode = User.Identity.Name;
            var role = _userManager.GetUserRole(empCode ?? string.Empty);

            ViewBag.User = empCode ?? "Unknown";
            ViewBag.Role = role;

            // Role-based redirect
            var upperRole = role.ToUpper();
            if (upperRole == "ADMIN")
            {
                return RedirectToAction("AdminDashboard", "CRF");
            }
            else if (upperRole == "DEPARTMENTHEAD" || upperRole == "DEPARTMENT HEAD")
            {
                return RedirectToAction("DeptHeadDashboard", "CRF");
            }
            else if (upperRole == "CTO")
            {
                return RedirectToAction("CtoDashboard", "CRF");
            }
            else if (upperRole == "TEAMLEAD" || upperRole == "TEAM LEAD")
            {
                return RedirectToAction("TeamLeadDashboard", "CRF");
            }
            else if (upperRole == "DEVELOPER")
            {
                return RedirectToAction("DeveloperDashboard", "CRF");
            }
            else if (upperRole == "TESTER")
            {
                return RedirectToAction("TesterDashboard", "CRF");
            }
            else if (upperRole == "USER")
            {
                return RedirectToAction("UserDashboard", "CRF");
            }
            else
            {
                // Fallback for unknown roles
                _logger.LogWarning($"Unknown role '{role}' for EMP_CODE: {empCode}. Redirecting to UserDashboard.");
                return RedirectToAction("UserDashboard", "CRF");
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}