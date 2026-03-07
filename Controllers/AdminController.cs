

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CRFTracker.Data;
using CRFTracker.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CRFTracker.Services;
using Microsoft.Extensions.Logging;
// Add this if you still have issues with ILogger
using static Microsoft.Extensions.Logging.LoggerExtensions;

namespace CRFTracker.Controllers
{
    [Authorize(Roles = "ADMIN")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly CustomUserManager _userManager;
        private readonly DepartmentHeadSyncService _syncService;
        private readonly ILogger<AdminController> _logger;

        // Complete list of all departments
        private readonly List<string> _allDepartments = new List<string>
        {
            "ADMIN",
            "AML KYC",
            "CFO OFFICE",
            "COLLATERAL",
            "COLLECTIONS & RECOVERY",
            "COMPLIANCE",
            "COO OFFICE",
            "CREDIT",
            "CREDIT MONITORING",
            "CRM",
            "EVP OFFICE",
            "FINANCE & ACCOUNTS",
            "HR DEPARTMENT",
            "HRM E",
            "HRM T",
            "INFORMATION SECURITY",
            "INFORMATION TECHNOLOGY",
            "INTERNAL AUDIT",
            "LEGAL",
            "LEGAL CORPORATE",
            "LEGAL RECOVERY",
            "MIS",
            "OPERATIONS",
            "PRODUCT AND STRATEGY",
            "RISK MANAGEMENT",
            "SALES",
            "SECRETARIAL DEPT",
            "SETTLEMENT",
            "TAXATION",
            "VIGILANCE"
        };

        public AdminController(
            ApplicationDbContext context,
            CustomUserManager userManager,
            DepartmentHeadSyncService syncService,
            ILogger<AdminController> logger)
        {
            _context = context;
            _userManager = userManager;
            _syncService = syncService;
            _logger = logger;
        }

        public async Task<IActionResult> Index(string search = "", string department = "", string role = "", int page = 1, int pageSize = 100)
        {
            var userName = User.Identity?.Name ?? "Unknown";
            _logger.LogInformation("Admin panel accessed by user: {User}", userName);

            // Build optimized query for ACTIVE and NOTICE PERIOD employees
            var baseQuery = _context.EmpMaster
                .Where(e => e.Status != null &&
                    (e.Status.ToUpper().Trim() == "ACTIVE" ||
                     e.Status.ToUpper().Replace(" ", "").Replace("-", "") == "NOTICEPERIOD" ||
                     (e.Status.ToUpper().Contains("NOTICE") && e.Status.ToUpper().Contains("PERIOD"))));

            // Apply search filter if provided
            if (!string.IsNullOrEmpty(search))
            {
                search = search.ToLower();
                baseQuery = baseQuery.Where(e =>
                    e.EmpName.ToLower().Contains(search) ||
                    e.EmpCode.ToLower().Contains(search));
            }

            // Apply department filter if provided
            if (!string.IsNullOrEmpty(department) && department != "All Departments")
            {
                baseQuery = baseQuery.Where(e => e.Department == department);
            }

            // Get total count for pagination (without loading all data)
            var totalCount = await baseQuery.CountAsync();
            ViewBag.TotalCount = totalCount;
            ViewBag.CurrentPage = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalPages = (int)System.Math.Ceiling(totalCount / (double)pageSize);

            // Apply pagination - only fetch the current page data
            var employees = await baseQuery
                .OrderBy(e => e.EmpName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            _logger.Log(LogLevel.Information, "Admin panel accessed by user: {User}", User.Identity?.Name);
            // Get credentials ONLY for the current page employees
            var empCodes = employees.Select(e => e.EmpCode).ToList();
            var pageCredentials = await _context.Credentials
                .Where(c => empCodes.Contains(c.EmpCode))
                .ToListAsync();

            // Group credentials by employee code
            var credentialsByEmpCode = pageCredentials
                .GroupBy(c => c.EmpCode)
                .ToDictionary(g => g.Key, g => g.ToList());

            var model = employees.Select(emp => new EmployeeRoleViewModel
            {
                EmpCode = emp.EmpCode,
                EmpName = emp.EmpName,
                Department = emp.Department ?? "Not Set",
                CurrentRoles = credentialsByEmpCode.ContainsKey(emp.EmpCode) ?
                    FormatRolesDisplay(credentialsByEmpCode[emp.EmpCode]) :
                    new List<string> { "USER (default)" }
            }).ToList();

            ViewBag.AvailableRoles = new List<string>
            {
                "USER",
                "DEPARTMENTHEAD",
                "CTO",
                "TEAMLEAD",
                "DEVELOPER",
                "TESTER",
                "ADMIN"
            };

            // Get ALL departments - predefined list + unique departments from database
            // Query only active/notice period employees for departments
            var dbDepartments = await _context.EmpMaster
                .Where(e => !string.IsNullOrEmpty(e.Department) &&
                    e.Status != null &&
                    (e.Status.ToUpper().Trim() == "ACTIVE" ||
                     e.Status.ToUpper().Replace(" ", "").Replace("-", "") == "NOTICEPERIOD" ||
                     (e.Status.ToUpper().Contains("NOTICE") && e.Status.ToUpper().Contains("PERIOD"))))
                .Select(e => e.Department.Trim())
                .Distinct()
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .OrderBy(d => d)
                .ToListAsync();

            // Combine predefined departments with database departments and remove duplicates
            var allDepartmentsList = _allDepartments
                .Union(dbDepartments, StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d)
                .ToList();

            ViewBag.Departments = allDepartmentsList;
            ViewBag.Search = search;
            ViewBag.SelectedDepartment = department;
            ViewBag.SelectedRole = role;
            ViewBag.PageSizes = new List<int> { 50, 100, 200, 500 };

            // Check if CTO already exists
            var existingCTO = await _context.Credentials
                .FirstOrDefaultAsync(c => c.Role == "CTO");
            ViewBag.CTOExists = existingCTO != null;

            return View(model);
        }

        [HttpPost]
        public async Task<IActionResult> SyncDepartmentHeads()
        {
            try
            {
                await _syncService.SyncDepartmentHeadsAsync();
                TempData["Success"] = "Department heads synced successfully from department_head_master!";
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error syncing department heads");
                TempData["Error"] = $"Error syncing department heads: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> AssignRole(string empCode, string role, List<string> departments = null)
        {
            if (string.IsNullOrEmpty(empCode) || string.IsNullOrEmpty(role))
            {
                TempData["Error"] = "Invalid input.";
                return RedirectToAction("Index");
            }

            // Validate employee exists and is active/notice period
            var employee = await _context.EmpMaster
                .FirstOrDefaultAsync(e => e.EmpCode == empCode &&
                    e.Status != null &&
                    (e.Status.ToUpper().Trim() == "ACTIVE" ||
                     e.Status.ToUpper().Replace(" ", "").Replace("-", "") == "NOTICEPERIOD" ||
                     (e.Status.ToUpper().Contains("NOTICE") && e.Status.ToUpper().Contains("PERIOD"))));
            if (employee == null)
            {
                TempData["Error"] = "Employee not found or not in active/notice period status.";
                return RedirectToAction("Index");
            }

            try
            {
                // Check for CTO limit (CTO should be exclusive)
                if (role == "CTO")
                {
                    var existingCTO = await _context.Credentials
                        .FirstOrDefaultAsync(c => c.Role == "CTO" && c.EmpCode != empCode);
                    if (existingCTO != null)
                    {
                        TempData["Error"] = "There can only be one CTO in the system. Please remove the existing CTO first.";
                        return RedirectToAction("Index");
                    }

                    // Remove all other roles when assigning CTO (CTO should be exclusive)
                    var existingCredentials = await _context.Credentials
                        .Where(c => c.EmpCode == empCode && c.Role != "CTO")
                        .ToListAsync();
                    _context.Credentials.RemoveRange(existingCredentials);
                }

                if (role == "DEPARTMENTHEAD" && (departments == null || !departments.Any()))
                {
                    TempData["Error"] = "Please select at least one department for DEPARTMENTHEAD role.";
                    return RedirectToAction("Index");
                }

                // Check if this role already exists for this employee
                bool roleExists = false;

                if (role == "DEPARTMENTHEAD")
                {
                    // Check if this department head role already exists
                    foreach (var dept in departments)
                    {
                        var existingDeptHead = await _context.Credentials
                            .FirstOrDefaultAsync(c => c.EmpCode == empCode &&
                                                   c.Role == "DEPARTMENTHEAD" &&
                                                   c.Department == dept.Trim());

                        if (existingDeptHead == null)
                        {
                            // Add new department head entry
                            var credential = new Credential
                            {
                                EmpCode = empCode,
                                Role = role,
                                Department = dept.Trim()
                            };
                            _context.Credentials.Add(credential);
                            _logger.LogInformation("Added department head role for {EmpCode} in {Department}", empCode, dept);
                        }
                        else
                        {
                            roleExists = true;
                        }
                    }
                }
                else
                {
                    // For non-department head roles
                    var existingRole = await _context.Credentials
                        .FirstOrDefaultAsync(c => c.EmpCode == empCode && c.Role == role);

                    if (existingRole == null)
                    {
                        // Add new role (allow multiple roles)
                        var credential = new Credential
                        {
                            EmpCode = empCode,
                            Role = role,
                            Department = "" // Empty string for non-department head roles
                        };
                        _context.Credentials.Add(credential);
                        _logger.LogInformation("Added role {Role} for {EmpCode}", role, empCode);
                    }
                    else
                    {
                        roleExists = true;
                    }
                }

                await _context.SaveChangesAsync();

                // Update user's primary role in Identity system (use the highest privilege role)
                var user = await _userManager.FindByNameAsync(empCode);
                if (user != null)
                {
                    // Get all roles for this user
                    var userRoles = await _context.Credentials
                        .Where(c => c.EmpCode == empCode)
                        .Select(c => c.Role)
                        .Distinct()
                        .ToListAsync();

                    // Determine primary role based on hierarchy
                    string primaryRole = DeterminePrimaryRole(userRoles);
                    user.CustomRole = primaryRole;
                    await _userManager.UpdateAsync(user);

                    _logger.LogInformation("Updated user {EmpCode} primary role to {Role} in Identity system", empCode, primaryRole);
                }

                var successMessage = roleExists
                    ? $"Role '{role}' already exists for {employee.EmpName} ({empCode})"
                    : (role == "DEPARTMENTHEAD"
                        ? $"Role '{role}' assigned to {employee.EmpName} ({empCode}) for departments: {string.Join(", ", departments)}"
                        : $"Role '{role}' assigned to {employee.EmpName} ({empCode})");

                TempData["Success"] = successMessage;
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error assigning role to {EmpCode}", empCode);
                TempData["Error"] = $"Error assigning role: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> RemoveRole(string empCode)
        {
            if (string.IsNullOrEmpty(empCode))
            {
                TempData["Error"] = "Invalid employee code.";
                return RedirectToAction("Index");
            }

            try
            {
                var credentials = await _context.Credentials
                    .Where(c => c.EmpCode == empCode)
                    .ToListAsync();

                if (credentials.Any())
                {
                    _context.Credentials.RemoveRange(credentials);
                    await _context.SaveChangesAsync();

                    // Update user role in Identity system
                    var user = await _userManager.FindByNameAsync(empCode);
                    if (user != null)
                    {
                        user.CustomRole = "USER";
                        await _userManager.UpdateAsync(user);
                    }

                    TempData["Success"] = $"All roles removed for employee {empCode}.";
                    _logger.LogInformation("Removed {Count} roles for {EmpCode}", credentials.Count, empCode);
                }
                else
                {
                    TempData["Error"] = "No roles assigned to this employee.";
                }
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error removing role for {EmpCode}", empCode);
                TempData["Error"] = $"Error removing role: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> RemoveSpecificRole(string empCode, string role, string department = null)
        {
            if (string.IsNullOrEmpty(empCode) || string.IsNullOrEmpty(role))
            {
                TempData["Error"] = "Invalid input.";
                return RedirectToAction("Index");
            }

            try
            {
                List<Credential> credentialsToRemove;

                if (role == "DEPARTMENTHEAD" && !string.IsNullOrEmpty(department))
                {
                    // Remove specific department head role
                    credentialsToRemove = await _context.Credentials
                        .Where(c => c.EmpCode == empCode &&
                                   c.Role == "DEPARTMENTHEAD" &&
                                   c.Department == department.Trim())
                        .ToListAsync();
                }
                else
                {
                    // Remove specific role
                    credentialsToRemove = await _context.Credentials
                        .Where(c => c.EmpCode == empCode && c.Role == role)
                        .ToListAsync();
                }

                if (credentialsToRemove.Any())
                {
                    _context.Credentials.RemoveRange(credentialsToRemove);
                    await _context.SaveChangesAsync();

                    // Update user's primary role in Identity system if needed
                    var remainingRoles = await _context.Credentials
                        .Where(c => c.EmpCode == empCode)
                        .Select(c => c.Role)
                        .Distinct()
                        .ToListAsync();

                    var user = await _userManager.FindByNameAsync(empCode);
                    if (user != null)
                    {
                        string primaryRole = DeterminePrimaryRole(remainingRoles);
                        user.CustomRole = primaryRole;
                        await _userManager.UpdateAsync(user);
                    }

                    var message = role == "DEPARTMENTHEAD" && !string.IsNullOrEmpty(department)
                        ? $"Department head role for '{department}' removed for employee {empCode}."
                        : $"Role '{role}' removed for employee {empCode}.";

                    TempData["Success"] = message;
                    _logger.LogInformation("Removed {Count} {Role} roles for {EmpCode}", credentialsToRemove.Count, role, empCode);
                }
                else
                {
                    TempData["Error"] = "Role not found for this employee.";
                }
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error removing specific role for {EmpCode}", empCode);
                TempData["Error"] = $"Error removing role: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> RemoveDepartmentHead(string empCode, string department)
        {
            if (string.IsNullOrEmpty(empCode) || string.IsNullOrEmpty(department))
            {
                TempData["Error"] = "Invalid input.";
                return RedirectToAction("Index");
            }

            try
            {
                var credentialsToRemove = await _context.Credentials
                    .Where(c => c.EmpCode == empCode &&
                               c.Role == "DEPARTMENTHEAD" &&
                               c.Department == department.Trim())
                    .ToListAsync();

                if (credentialsToRemove.Any())
                {
                    _context.Credentials.RemoveRange(credentialsToRemove);
                    await _context.SaveChangesAsync();

                    // Update user's primary role in Identity system if needed
                    var remainingRoles = await _context.Credentials
                        .Where(c => c.EmpCode == empCode)
                        .Select(c => c.Role)
                        .Distinct()
                        .ToListAsync();

                    var user = await _userManager.FindByNameAsync(empCode);
                    if (user != null)
                    {
                        string primaryRole = DeterminePrimaryRole(remainingRoles);
                        user.CustomRole = primaryRole;
                        await _userManager.UpdateAsync(user);
                    }

                    TempData["Success"] = $"Department head role for '{department}' removed for employee {empCode}.";
                    _logger.LogInformation("Removed department head role for {EmpCode} in {Department}", empCode, department);
                }
                else
                {
                    TempData["Error"] = "Department head role not found for this employee.";
                }
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error removing department head role for {EmpCode}", empCode);
                TempData["Error"] = $"Error removing department head role: {ex.Message}";
            }
            return RedirectToAction("Index");
        }

        private List<string> FormatRolesDisplay(List<Credential> credentials)
        {
            var rolesDisplay = new List<string>();
            foreach (var credential in credentials)
            {
                var display = credential.Role == "DEPARTMENTHEAD" && !string.IsNullOrEmpty(credential.Department)
                    ? $"{credential.Role} ({credential.Department})"
                    : credential.Role;
                rolesDisplay.Add(display);
            }
            return rolesDisplay;
        }

        // Helper method to determine primary role based on hierarchy
        private string DeterminePrimaryRole(List<string> roles)
        {
            // Role hierarchy (highest to lowest)
            var roleHierarchy = new List<string>
            {
                "ADMIN",
                "CTO",
                "DEPARTMENTHEAD",
                "TEAMLEAD",
                "DEVELOPER",
                "TESTER",
                "USER"
            };

            foreach (var role in roleHierarchy)
            {
                if (roles.Contains(role))
                    return role;
            }

            return "USER";
        }
    }

    public class EmployeeRoleViewModel
    {
        public string EmpCode { get; set; } = string.Empty;
        public string EmpName { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public List<string> CurrentRoles { get; set; } = new List<string> { "USER (default)" };
    }
}