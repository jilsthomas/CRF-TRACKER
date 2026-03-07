using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CRFTracker.Data;
using CRFTracker.Models;
using System.Linq;
using ClosedXML.Excel;
using System.Drawing;

using Microsoft.Extensions.Logging;
using CRFTracker.Services;

namespace CRFTracker.Controllers
{


    [Authorize]
    public partial class CRFController : Controller  // Added 'partial' here
    {
        private readonly ApplicationDbContext _context;
        private readonly CustomUserManager _userManager;
        private readonly ILogger<CRFController> _logger;

        public CRFController(ApplicationDbContext context, CustomUserManager userManager, ILogger<CRFController> logger)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
        }

        private int GetStatusId(string statusName)
        {
            var status = _context.Statuses.FirstOrDefault(s => s.Name.ToUpper() == statusName.ToUpper());
            if (status == null)
            {
                _logger.LogError("Status '{StatusName}' not found in Statuses table.", statusName);
                throw new InvalidOperationException($"Status '{statusName}' not found.");
            }
            return status.Id;
        }

        private async Task LogAudit(int crfId, string action, string empCode)
        {
            _context.AuditLogs.Add(new AuditLog
            {
                CrfId = crfId,
                Action = action,
                EmpCode = empCode,
                ActionDate = DateTime.Now
            });
            await _context.SaveChangesAsync();
        }

        // Helper method to redirect to appropriate dashboard based on user role
        private IActionResult RedirectToDashboardByRole(string empCode)
        {
            var role = _userManager.GetUserRole(empCode);

            return role switch
            {
                "USER" => RedirectToAction("UserDashboard"),
                "DEPARTMENTHEAD" => RedirectToAction("DeptHeadDashboard"),
                "CTO" => RedirectToAction("CtoDashboard"),
                "TEAMLEAD" => RedirectToAction("TeamLeadDashboard"),
                "DEVELOPER" => RedirectToAction("DeveloperDashboard"),
                "TESTER" => RedirectToAction("TesterDashboard"),
                "ADMIN" => RedirectToAction("AdminDashboard"),
                _ => RedirectToAction("MyDrafts")
            };
        }
        // Helper to get CTO EmpCode
        private async Task<string> GetCtoEmpCode()
        {
            var cto = await _context.Credentials.FirstOrDefaultAsync(c => c.Role == "CTO");
            if (cto == null)
            {
                _logger.LogError("No CTO found in Credentials table.");
                throw new InvalidOperationException("No CTO found in Credentials table.");
            }
            return cto.EmpCode;
        }

        // Helper to get Team Lead EmpCode by department
        private async Task<string> GetTeamLeadEmpCode(string department)
        {
            var teamLead = await _context.Credentials.FirstOrDefaultAsync(c => c.Role == "TEAMLEAD" && c.Department == department);
            if (teamLead == null)
            {
                _logger.LogError("No Team Lead found for department: {Department}", department);
                throw new InvalidOperationException($"No Team Lead found for department: {department}.");
            }
            return teamLead.EmpCode;
        }



        // GET: CRF/Create
        public IActionResult Create()
        {
            ViewBag.Departments = _context.DepartmentHeadMaster.Select(d => d.Department).ToList();
            ViewBag.Priorities = new List<string> { "Low", "Medium", "High", "Critical" };
            ViewBag.Types = new List<string> { "New Module", "Existing Module" };
            _logger.LogInformation("Accessed Create page for user: {UserName}", User.Identity?.Name ?? "null");
            return View(new CRF());
        }







        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(100_000_000)] // 100MB limit
        public async Task<IActionResult> Create(CRF crf, List<IFormFile> attachments, string action)
        {
            _logger.LogInformation("Create POST called. Action: {Action}, EmpCode: {EmpCode}", action, User.Identity?.Name ?? "null");

            // Remove properties that shouldn't be bound from form
            ModelState.Remove("CreatedByEmpCode");
            ModelState.Remove("CreatedAt");
            ModelState.Remove("RequestedDate");
            ModelState.Remove("DeptHeadAction");
            ModelState.Remove("DeptHeadActionBy");
            ModelState.Remove("DeptHeadActionAt");
            ModelState.Remove("CtoAction");
            ModelState.Remove("CtoActionBy");
            ModelState.Remove("CtoActionAt");
            ModelState.Remove("TeamLeadEmpCode");
            ModelState.Remove("Status");
            ModelState.Remove("DepartmentHeadEmpCode");

            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null or empty.");
                TempData["Error"] = "User not authenticated. Please log in again.";
                return View(crf);
            }

            crf.CreatedByEmpCode = empCode;
            crf.CreatedAt = DateTime.Now;
            crf.RequestedDate = DateTime.Now;

            // Validate file size and type before processing
            if (attachments != null && attachments.Count > 0)
            {
                var maxFileSize = 10 * 1024 * 1024; // 10MB
                var allowedExtensions = new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".jpg", ".jpeg", ".png" };

                foreach (var file in attachments)
                {
                    if (file.Length > maxFileSize)
                    {
                        ModelState.AddModelError("", $"File '{file.FileName}' exceeds the 10MB size limit.");
                        _logger.LogWarning("File size exceeded: {FileName}, Size: {Size}", file.FileName, file.Length);
                    }

                    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                    if (!allowedExtensions.Contains(extension))
                    {
                        ModelState.AddModelError("", $"File '{file.FileName}' has invalid extension. Allowed: PDF, DOC, XLS, JPG, PNG.");
                        _logger.LogWarning("Invalid file extension: {FileName}, Extension: {Extension}", file.FileName, extension);
                    }
                }
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                _logger.LogWarning("ModelState invalid: {Errors}", string.Join("; ", errors));

                // Build user-friendly error message
                var errorList = errors.ToList();
                if (errorList.Any(e => e.Contains("file", StringComparison.OrdinalIgnoreCase) ||
                                       e.Contains("size", StringComparison.OrdinalIgnoreCase) ||
                                       e.Contains("extension", StringComparison.OrdinalIgnoreCase)))
                {
                    TempData["Error"] = string.Join(" ", errorList.Where(e =>
                        e.Contains("file", StringComparison.OrdinalIgnoreCase) ||
                        e.Contains("size", StringComparison.OrdinalIgnoreCase) ||
                        e.Contains("extension", StringComparison.OrdinalIgnoreCase)));
                }
                else
                {
                    TempData["Error"] = "Please correct the errors in the form.";
                }

                ViewBag.Departments = _context.DepartmentHeadMaster.Select(d => d.Department).ToList();
                ViewBag.Priorities = new List<string> { "Low", "Medium", "High", "Critical" };
                ViewBag.Types = new List<string> { "New Module", "Existing Module" };
                return View(crf);
            }

            try
            {
                if (action == "draft") // Save as Draft
                {
                    crf.StatusId = GetStatusId("Draft");
                    _context.CRFs.Add(crf);
                    await _context.SaveChangesAsync();

                    // Save initial remarks if provided
                    if (!string.IsNullOrWhiteSpace(crf.Remarks))
                    {
                        var remark = new Remark
                        {
                            CRFId = crf.CRFId,
                            EmpCode = empCode,
                            RemarkText = crf.Remarks.Trim(),
                            CreatedAt = DateTime.Now
                        };
                        _context.Remarks.Add(remark);
                        await _context.SaveChangesAsync();
                        _logger.LogInformation("Remark saved for CRF {CRFId} by {EmpCode}", crf.CRFId, empCode);
                    }

                    await LogAudit(crf.CRFId, "Saved as Draft", empCode);
                    _logger.LogInformation("CRF {CRFId} saved as draft by {EmpCode}", crf.CRFId, empCode);

                    TempData["Success"] = "CRF saved as draft.";
                    return RedirectToAction("MyDrafts");
                }
                else // Submit Request (default action)
                {
                    var role = _userManager.GetUserRole(empCode);
                    _logger.LogInformation("User role for {EmpCode}: {Role}", empCode, role);
                    crf.StatusId = GetStatusId("Pending");
                    if (role == "CTO")
                    {
                        crf.StatusId = GetStatusId("Approved");
                        crf.CtoAction = "Approved";
                        crf.CtoActionBy = empCode;
                        crf.CtoActionAt = DateTime.Now;
                    }
                    else if (role == "DEPARTMENTHEAD")
                    {
                        crf.StatusId = GetStatusId("Recommended");
                        crf.DeptHeadAction = "Recommended";
                        crf.DeptHeadActionBy = empCode;
                        crf.DeptHeadActionAt = DateTime.Now;
                    }
                    else
                    {
                        var deptHead = await _context.DepartmentHeadMaster.FirstOrDefaultAsync(d => d.Department == crf.Department);
                        if (deptHead != null)
                        {
                            crf.DepartmentHeadEmpCode = deptHead.ReportingEmpCode;
                        }
                        else
                        {
                            crf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                            _logger.LogWarning("No Department Head found for department: {Department}, defaulting to CTO", crf.Department);
                        }
                    }
                    _context.CRFs.Add(crf);
                    await _context.SaveChangesAsync();

                    // Save initial remarks if provided
                    if (!string.IsNullOrWhiteSpace(crf.Remarks))
                    {
                        var remark = new Remark
                        {
                            CRFId = crf.CRFId,
                            EmpCode = empCode,
                            RemarkText = crf.Remarks.Trim(),
                            CreatedAt = DateTime.Now
                        };
                        _context.Remarks.Add(remark);
                        await _context.SaveChangesAsync();
                        _logger.LogInformation("Remark saved for CRF {CRFId} by {EmpCode}", crf.CRFId, empCode);
                    }

                    await LogAudit(crf.CRFId, "Submitted", empCode);
                    _logger.LogInformation("CRF {CRFId} submitted by {EmpCode}", crf.CRFId, empCode);

                    // Save attachments if any (with error handling)
                    if (attachments != null && attachments.Count > 0)
                    {
                        try
                        {
                            await SaveAttachments(attachments, crf.CRFId);
                            TempData["Success"] = "CRF submitted successfully with attachments.";
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Error saving attachments for CRF {CRFId}", crf.CRFId);
                            TempData["Warning"] = "CRF submitted successfully, but there was an error saving attachments.";
                        }
                    }
                    else
                    {
                        TempData["Success"] = "CRF submitted successfully.";
                    }

                    // Redirect to role-specific dashboard instead of MyDrafts
                    return RedirectToDashboardByRole(empCode);
                }
            }
            catch (DbUpdateException dbEx)
            {
                // Database specific errors
                _logger.LogError(dbEx, "Database error saving CRF. Inner Exception: {InnerException}",
                    dbEx.InnerException?.Message);

                // Check for common database constraints
                if (dbEx.InnerException?.Message.Contains("String or binary data would be truncated") == true)
                {
                    TempData["Error"] = "One or more fields contain data that is too long. Please shorten your entries.";
                }
                else if (dbEx.InnerException?.Message.Contains("FK_") == true)
                {
                    TempData["Error"] = "Invalid data reference. Please check your selections.";
                }
                else
                {
                    TempData["Error"] = "Database error occurred. Please check your data and try again.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving CRF {CRFId}. Inner Exception: {InnerException}",
                    crf.CRFId, ex.InnerException?.Message);
                TempData["Error"] = $"An error occurred while saving the CRF: {ex.Message}. Please try again.";
            }

            ViewBag.Departments = _context.DepartmentHeadMaster.Select(d => d.Department).ToList();
            ViewBag.Priorities = new List<string> { "Low", "Medium", "High", "Critical" };
            ViewBag.Types = new List<string> { "New Module", "Existing Module" };
            return View(crf);
        }

        // POST: CRF/AddRemark
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddRemark(int crfId, string remarkText)
        {
            try
            {
                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    return Json(new { success = false, message = "User not authenticated." });
                }

                // Verify CRF exists
                var crf = await _context.CRFs.FindAsync(crfId);
                if (crf == null)
                {
                    return Json(new { success = false, message = "CRF not found." });
                }

                // Create and save remark
                var remark = new Remark
                {
                    CRFId = crfId,
                    EmpCode = empCode,
                    RemarkText = remarkText.Trim(),
                    CreatedAt = DateTime.Now
                };

                _context.Remarks.Add(remark);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "Remark added successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding remark for CRF {CRFId}", crfId);
                return Json(new
                {
                    success = false,
                    message = $"Error: {ex.Message}",
                    details = ex.InnerException?.Message
                });
            }
        }


        // GET: CRF/Edit
        public async Task<IActionResult> Edit(int id)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in Edit.");
                TempData["Error"] = "User not authenticated. Please log in again.";
                return RedirectToAction("Login", "Account");
            }

            var crf = await _context.CRFs.FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("MyDrafts");
            }

            // Allow edit if: user is creator AND (CRF is Draft OR Returned)
            // OR if user was the one who returned it (DeptHead or CTO)
            bool canEdit = crf.CreatedByEmpCode == empCode;
            bool isReturnedForEdit = crf.StatusId == GetStatusId("Returned");
            bool wasReturnedByCurrentUser = (crf.DeptHeadAction == "Returned" && crf.DeptHeadActionBy == empCode) ||
                                           (crf.CtoAction == "Returned" && crf.CtoActionBy == empCode);

            if (!canEdit && !wasReturnedByCurrentUser && !isReturnedForEdit)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not authorized to edit this CRF.";
                return RedirectToAction("MyDrafts");
            }

            ViewBag.Departments = _context.DepartmentHeadMaster.Select(d => d.Department).ToList();
            ViewBag.Priorities = new List<string> { "Low", "Medium", "High", "Critical" };
            ViewBag.Types = new List<string> { "New Module", "Existing Module" };

            // Store who returned it for workflow logic
            if (isReturnedForEdit)
            {
                ViewBag.ReturnedByDeptHead = !string.IsNullOrEmpty(crf.DeptHeadActionBy) && crf.DeptHeadAction == "Returned";
                ViewBag.ReturnedByCTO = !string.IsNullOrEmpty(crf.CtoActionBy) && crf.CtoAction == "Returned";
                ViewBag.ReturnedByEmpCode = crf.DeptHeadActionBy ?? crf.CtoActionBy;
            }

            _logger.LogInformation("Accessed Edit page for CRF {CRFId} by {EmpCode}", id, empCode);
            return View(crf);
        }







        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(100_000_000)]
        public async Task<IActionResult> Edit(CRF crf, List<IFormFile> attachments, bool isDraft = true)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in Edit POST.");
                TempData["Error"] = "User not authenticated. Please log in again.";
                return RedirectToAction("Login", "Account");
            }

            var existingCrf = await _context.CRFs.FirstOrDefaultAsync(c => c.CRFId == crf.CRFId);
            if (existingCrf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", crf.CRFId);
                TempData["Error"] = "CRF not found.";
                return RedirectToDashboardByRole(empCode);
            }

            // Check authorization
            bool isCreator = existingCrf.CreatedByEmpCode == empCode;
            bool isReturnedForEdit = existingCrf.StatusId == GetStatusId("Returned");
            bool wasReturnedByCurrentUser = (existingCrf.DeptHeadAction == "Returned" && existingCrf.DeptHeadActionBy == empCode) ||
                                           (existingCrf.CtoAction == "Returned" && existingCrf.CtoActionBy == empCode);

            if (!isCreator && !wasReturnedByCurrentUser && !isReturnedForEdit)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", crf.CRFId, empCode);
                TempData["Error"] = "You are not authorized to edit this CRF.";
                return RedirectToDashboardByRole(empCode);
            }

            // Remove properties that shouldn't be bound
            ModelState.Remove("CreatedByEmpCode");
            ModelState.Remove("CreatedAt");
            ModelState.Remove("RequestedDate");
            ModelState.Remove("DeptHeadAction");
            ModelState.Remove("DeptHeadActionBy");
            ModelState.Remove("DeptHeadActionAt");
            ModelState.Remove("CtoAction");
            ModelState.Remove("CtoActionBy");
            ModelState.Remove("CtoActionAt");
            ModelState.Remove("TeamLeadEmpCode");
            ModelState.Remove("Status");
            ModelState.Remove("DepartmentHeadEmpCode");

            // Validate file size and type
            if (attachments != null && attachments.Count > 0)
            {
                var maxFileSize = 10 * 1024 * 1024;
                var allowedExtensions = new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".jpg", ".jpeg", ".png" };

                foreach (var file in attachments)
                {
                    if (file.Length > maxFileSize)
                    {
                        ModelState.AddModelError("", $"File '{file.FileName}' exceeds the 10MB size limit.");
                        _logger.LogWarning("File size exceeded: {FileName}, Size: {Size}", file.FileName, file.Length);
                    }

                    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
                    if (!allowedExtensions.Contains(extension))
                    {
                        ModelState.AddModelError("", $"File '{file.FileName}' has invalid extension. Allowed: PDF, DOC, XLS, JPG, PNG.");
                        _logger.LogWarning("Invalid file extension: {FileName}, Extension: {Extension}", file.FileName, extension);
                    }
                }
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                _logger.LogWarning("ModelState invalid for CRF {CRFId}: {Errors}", crf.CRFId, string.Join("; ", errors));

                var errorList = errors.ToList();
                if (errorList.Any(e => e.Contains("file", StringComparison.OrdinalIgnoreCase) ||
                                       e.Contains("size", StringComparison.OrdinalIgnoreCase) ||
                                       e.Contains("extension", StringComparison.OrdinalIgnoreCase)))
                {
                    TempData["Error"] = string.Join(" ", errorList.Where(e =>
                        e.Contains("file", StringComparison.OrdinalIgnoreCase) ||
                        e.Contains("size", StringComparison.OrdinalIgnoreCase) ||
                        e.Contains("extension", StringComparison.OrdinalIgnoreCase)));
                }
                else
                {
                    TempData["Error"] = "Please correct the errors in the form.";
                }
            }
            else
            {
                try
                {
                    // Update the existing CRF fields
                    existingCrf.Type = crf.Type;
                    existingCrf.Name = crf.Name;
                    existingCrf.Description = crf.Description;
                    existingCrf.Priority = crf.Priority;
                    existingCrf.Department = crf.Department;
                    existingCrf.Remarks = crf.Remarks;

                    if (isDraft)
                    {
                        existingCrf.StatusId = GetStatusId("Draft");
                        await _context.SaveChangesAsync();

                        // Save updated remarks if changed
                        if (!string.IsNullOrWhiteSpace(crf.Remarks) && crf.Remarks != existingCrf.Remarks)
                        {
                            var remark = new Remark
                            {
                                CRFId = existingCrf.CRFId,
                                EmpCode = empCode,
                                RemarkText = crf.Remarks.Trim(),
                                CreatedAt = DateTime.Now
                            };
                            _context.Remarks.Add(remark);
                            await _context.SaveChangesAsync();
                        }

                        await LogAudit(existingCrf.CRFId, "Updated Draft", empCode);
                        _logger.LogInformation("CRF {CRFId} updated as draft by {EmpCode}", existingCrf.CRFId, empCode);
                        TempData["Success"] = "CRF updated as draft.";
                        return RedirectToAction("MyDrafts");
                    }
                    else
                    {
                        var role = _userManager.GetUserRole(empCode);
                        _logger.LogInformation("User role for {EmpCode}: {Role}", empCode, role);

                        // **WORKFLOW FIXED LOGIC:**
                        // 1. If Department Head returned the CRF, route back to same Department Head
                        // 2. If CTO returned the CRF, route directly to CTO (skip Department Head)
                        // 3. If no previous return, follow normal flow

                        bool wasReturnedByDeptHead = existingCrf.DeptHeadAction == "Returned" && !string.IsNullOrEmpty(existingCrf.DeptHeadActionBy);
                        bool wasReturnedByCTO = existingCrf.CtoAction == "Returned" && !string.IsNullOrEmpty(existingCrf.CtoActionBy);
                        bool wasPreviouslyRecommended = existingCrf.DeptHeadAction == "Recommended";

                        // Clear previous actions but preserve who returned it for routing
                        string returnedByEmpCode = null;
                        if (wasReturnedByDeptHead)
                        {
                            returnedByEmpCode = existingCrf.DeptHeadActionBy;
                        }
                        else if (wasReturnedByCTO)
                        {
                            returnedByEmpCode = existingCrf.CtoActionBy;
                        }

                        // Clear actions based on who is submitting
                        if (isCreator || role == "USER")
                        {
                            // Regular user submitting after return - clear only the action that returned it
                            if (wasReturnedByDeptHead)
                            {
                                existingCrf.DeptHeadAction = null;
                                existingCrf.DeptHeadActionBy = null;
                                existingCrf.DeptHeadActionAt = null;
                            }
                            else if (wasReturnedByCTO)
                            {
                                existingCrf.CtoAction = null;
                                existingCrf.CtoActionBy = null;
                                existingCrf.CtoActionAt = null;
                            }
                        }

                        // **ROUTING LOGIC**
                        if (wasReturnedByDeptHead)
                        {
                            // Route back to the same Department Head who returned it
                            existingCrf.StatusId = GetStatusId("Pending");
                            existingCrf.DepartmentHeadEmpCode = returnedByEmpCode;
                            _logger.LogInformation("CRF {CRFId} resubmitted after DeptHead return, routing back to same DeptHead: {EmpCode}",
                                existingCrf.CRFId, returnedByEmpCode);
                        }
                        else if (wasReturnedByCTO)
                        {
                            // Route directly to CTO who returned it (skip Department Head)
                            existingCrf.StatusId = GetStatusId("Pending");
                            existingCrf.DepartmentHeadEmpCode = returnedByEmpCode; // This should be CTO emp code
                            _logger.LogInformation("CRF {CRFId} resubmitted after CTO return, routing directly to CTO: {EmpCode}",
                                existingCrf.CRFId, returnedByEmpCode);
                        }
                        else if (wasPreviouslyRecommended)
                        {
                            // Already recommended by Department Head, go to CTO
                            existingCrf.StatusId = GetStatusId("Pending");
                            existingCrf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                            _logger.LogInformation("CRF {CRFId} previously recommended, routing to CTO", existingCrf.CRFId);
                        }
                        else if (role == "CTO")
                        {
                            // CTO is submitting - approve directly
                            existingCrf.StatusId = GetStatusId("Approved");
                            existingCrf.CtoAction = "Approved";
                            existingCrf.CtoActionBy = empCode;
                            existingCrf.CtoActionAt = DateTime.Now;
                        }
                        else if (role == "DEPARTMENTHEAD")
                        {
                            // Department Head is submitting - recommend
                            existingCrf.StatusId = GetStatusId("Recommended");
                            existingCrf.DeptHeadAction = "Recommended";
                            existingCrf.DeptHeadActionBy = empCode;
                            existingCrf.DeptHeadActionAt = DateTime.Now;
                            // Set CTO as next approver
                            existingCrf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                        }
                        else
                        {
                            // Regular user - assign to department head
                            existingCrf.StatusId = GetStatusId("Pending");
                            var deptHead = await _context.DepartmentHeadMaster.FirstOrDefaultAsync(d => d.Department == existingCrf.Department);
                            if (deptHead != null)
                            {
                                existingCrf.DepartmentHeadEmpCode = deptHead.ReportingEmpCode;
                            }
                            else
                            {
                                // For IT/IS departments, assign directly to CTO
                                existingCrf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                                _logger.LogWarning("No Department Head found for department: {Department}, defaulting to CTO", existingCrf.Department);
                            }
                        }

                        await _context.SaveChangesAsync();

                        // Save updated remarks if changed
                        if (!string.IsNullOrWhiteSpace(crf.Remarks) && crf.Remarks != existingCrf.Remarks)
                        {
                            var remark = new Remark
                            {
                                CRFId = existingCrf.CRFId,
                                EmpCode = empCode,
                                RemarkText = crf.Remarks.Trim(),
                                CreatedAt = DateTime.Now
                            };
                            _context.Remarks.Add(remark);
                            await _context.SaveChangesAsync();
                        }

                        await LogAudit(existingCrf.CRFId, "Submitted from Edit", empCode);
                        _logger.LogInformation("CRF {CRFId} submitted by {EmpCode}", existingCrf.CRFId, empCode);

                        // Save attachments if any
                        if (attachments != null && attachments.Count > 0)
                        {
                            try
                            {
                                await SaveAttachments(attachments, existingCrf.CRFId);
                                TempData["Success"] = "CRF submitted successfully with attachments.";
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error saving attachments for CRF {CRFId}", existingCrf.CRFId);
                                TempData["Warning"] = "CRF submitted successfully, but there was an error saving attachments.";
                            }
                        }
                        else
                        {
                            TempData["Success"] = "CRF submitted successfully.";
                        }

                        return RedirectToDashboardByRole(empCode);
                    }
                }
                catch (DbUpdateException dbEx)
                {
                    _logger.LogError(dbEx, "Database error updating CRF {CRFId}. Inner Exception: {InnerException}",
                        crf.CRFId, dbEx.InnerException?.Message);

                    if (dbEx.InnerException?.Message.Contains("String or binary data would be truncated") == true)
                    {
                        TempData["Error"] = "One or more fields contain data that is too long. Please shorten your entries.";
                    }
                    else if (dbEx.InnerException?.Message.Contains("FK_") == true)
                    {
                        TempData["Error"] = "Invalid data reference. Please check your selections.";
                    }
                    else
                    {
                        TempData["Error"] = "Database error occurred. Please check your data and try again.";
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error updating CRF {CRFId}", crf.CRFId);
                    TempData["Error"] = $"An error occurred while updating the CRF: {ex.Message}. Please try again.";
                }
            }

            // If we get here, there was an error - repopulate ViewBag
            ViewBag.Departments = _context.DepartmentHeadMaster.Select(d => d.Department).ToList();
            ViewBag.Priorities = new List<string> { "Low", "Medium", "High", "Critical" };
            ViewBag.Types = new List<string> { "New Module", "Existing Module" };
            return View(crf);
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitDraft(int id)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("MyDrafts");
            }

            var empCode = User.Identity?.Name;
            if (empCode != crf.CreatedByEmpCode)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not authorized to submit this CRF.";
                return RedirectToAction("MyDrafts");
            }

            try
            {
                var role = _userManager.GetUserRole(empCode);
                _logger.LogInformation("User role for {EmpCode}: {Role}", empCode, role);

                // **CHECK PREVIOUS ACTIONS BEFORE ROUTING**
                bool wasReturnedByDeptHead = crf.DeptHeadAction == "Returned" && !string.IsNullOrEmpty(crf.DeptHeadActionBy);
                bool wasReturnedByCTO = crf.CtoAction == "Returned" && !string.IsNullOrEmpty(crf.CtoActionBy);
                bool wasPreviouslyRecommended = crf.DeptHeadAction == "Recommended";

                if (wasReturnedByDeptHead)
                {
                    // Route back to the same Department Head who returned it
                    crf.StatusId = GetStatusId("Pending");
                    crf.DepartmentHeadEmpCode = crf.DeptHeadActionBy;
                    crf.DeptHeadAction = null;
                    crf.DeptHeadActionBy = null;
                    crf.DeptHeadActionAt = null;
                    _logger.LogInformation("Draft {CRFId} returned by DeptHead, routing back to same DeptHead: {EmpCode}",
                        crf.CRFId, crf.DeptHeadActionBy);
                }
                else if (wasReturnedByCTO)
                {
                    // Route directly to CTO who returned it
                    crf.StatusId = GetStatusId("Pending");
                    crf.DepartmentHeadEmpCode = crf.CtoActionBy;
                    crf.CtoAction = null;
                    crf.CtoActionBy = null;
                    crf.CtoActionAt = null;
                    _logger.LogInformation("Draft {CRFId} returned by CTO, routing directly to CTO: {EmpCode}",
                        crf.CRFId, crf.CtoActionBy);
                }
                else if (wasPreviouslyRecommended)
                {
                    // Already recommended by Department Head, go to CTO
                    crf.StatusId = GetStatusId("Pending");
                    crf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                    _logger.LogInformation("Draft {CRFId} previously recommended, routing to CTO", crf.CRFId);
                }
                else if (role == "CTO")
                {
                    crf.StatusId = GetStatusId("Approved");
                    crf.CtoAction = "Approved";
                    crf.CtoActionBy = empCode;
                    crf.CtoActionAt = DateTime.Now;
                }
                else if (role == "DEPARTMENTHEAD")
                {
                    crf.StatusId = GetStatusId("Recommended");
                    crf.DeptHeadAction = "Recommended";
                    crf.DeptHeadActionBy = empCode;
                    crf.DeptHeadActionAt = DateTime.Now;
                    // Set CTO as next approver
                    crf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                }
                else
                {
                    // Regular user - assign to department head
                    crf.StatusId = GetStatusId("Pending");
                    var deptHead = await _context.DepartmentHeadMaster.FirstOrDefaultAsync(d => d.Department == crf.Department);
                    if (deptHead != null)
                    {
                        crf.DepartmentHeadEmpCode = deptHead.ReportingEmpCode;
                    }
                    else
                    {
                        crf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                        _logger.LogWarning("No Department Head found for department: {Department}, defaulting to CTO", crf.Department);
                    }
                }

                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Submitted from Draft", empCode);
                _logger.LogInformation("CRF {CRFId} submitted from draft by {EmpCode}", crf.CRFId, empCode);
                TempData["Success"] = "CRF submitted successfully.";

                return RedirectToDashboardByRole(empCode);
            }
            catch (DbUpdateException dbEx)
            {
                _logger.LogError(dbEx, "Database error submitting draft CRF {CRFId}. Inner Exception: {InnerException}",
                    id, dbEx.InnerException?.Message);

                if (dbEx.InnerException?.Message.Contains("String or binary data would be truncated") == true)
                {
                    TempData["Error"] = "One or more fields contain data that is too long. Please edit the CRF and shorten your entries.";
                }
                else if (dbEx.InnerException?.Message.Contains("FK_") == true)
                {
                    TempData["Error"] = "Invalid data reference. Please edit the CRF and check your selections.";
                }
                else
                {
                    TempData["Error"] = "Database error occurred. Please try again or contact support.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting CRF {CRFId}", id);
                TempData["Error"] = "An error occurred while submitting the CRF. Please try again.";
            }
            return RedirectToAction("MyDrafts");
        }



        // POST: CRF/Delete - UPDATED with AJAX support
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    _logger.LogError("User.Identity.Name is null in Delete.");
                    return Json(new { success = false, message = "User not authenticated. Please log in again." });
                }

                var crf = await _context.CRFs
                    .Include(c => c.Status)
                    .FirstOrDefaultAsync(c => c.CRFId == id);

                if (crf == null)
                {
                    _logger.LogError("CRF {CRFId} not found.", id);
                    return Json(new { success = false, message = "CRF not found." });
                }

                // Check authorization
                if (crf.CreatedByEmpCode != empCode ||
                    (crf.Status?.Name != "Draft" && crf.Status?.Name != "Returned"))
                {
                    _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                    return Json(new { success = false, message = "You are not authorized to delete this CRF." });
                }

                // Get CRF name for logging before deletion
                var crfName = crf.Name;

                _context.CRFs.Remove(crf);
                await _context.SaveChangesAsync();

                await LogAudit(id, "Deleted Draft", empCode);
                _logger.LogInformation("CRF {CRFId} deleted by {EmpCode}", id, empCode);

                return Json(new
                {
                    success = true,
                    message = $"CRF '{crfName}' deleted successfully.",
                    crfId = id
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting CRF {CRFId}", id);
                return Json(new
                {
                    success = false,
                    message = "An error occurred while deleting the CRF. Please try again."
                });
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "DEPARTMENTHEAD,CTO")]
        public async Task<IActionResult> DeptHeadAction(int id, string action, string? remarks)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("DeptHeadDashboard");
            }

            var empCode = User.Identity?.Name;
            if (empCode != crf.DepartmentHeadEmpCode)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not authorized to perform this action.";
                return RedirectToAction("DeptHeadDashboard");
            }

            var statusName = crf.Status?.Name;
            if (statusName != "Pending" && statusName != "Returned")
            {
                _logger.LogError("CRF {CRFId} is in status {StatusName}, not actionable by Department Head {EmpCode}", id, statusName, empCode);
                TempData["Error"] = "CRF is not in a status that allows Department Head action.";
                return RedirectToAction("DeptHeadDashboard");
            }

            try
            {
                crf.DeptHeadAction = action;
                crf.DeptHeadActionBy = empCode;
                crf.DeptHeadActionAt = DateTime.Now;
                crf.StatusId = action switch
                {
                    "Recommended" => GetStatusId("Recommended"),
                    "Rejected" => GetStatusId("Rejected"),
                    "Returned" => GetStatusId("Returned"),
                    _ => throw new InvalidOperationException("Invalid action")
                };

                if (action == "Returned")
                {
                    crf.DepartmentHeadEmpCode = null; // Allow creator to edit
                                                      // IMPORTANT: Clear CTO action if it exists (in case CTO returned and user resubmitted)
                    crf.CtoAction = null;
                    crf.CtoActionBy = null;
                    crf.CtoActionAt = null;
                }
                else if (action == "Recommended")
                {
                    // When recommending, set next approver to CTO
                    crf.DepartmentHeadEmpCode = await GetCtoEmpCode();
                }

                // Save remarks separately if provided
                if (!string.IsNullOrWhiteSpace(remarks))
                {
                    var remark = new Remark
                    {
                        CRFId = crf.CRFId,
                        EmpCode = empCode,
                        RemarkText = remarks.Trim(),
                        CreatedAt = DateTime.Now
                    };
                    _context.Remarks.Add(remark);
                    _logger.LogInformation("Adding remark for CRF {CRFId} by {EmpCode}: {RemarkText}", crf.CRFId, empCode, remarks);
                }

                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, $"DeptHead {action}", empCode);
                _logger.LogInformation("CRF {CRFId} {Action} by Department Head {EmpCode}", crf.CRFId, action, empCode);
                TempData["Success"] = $"CRF {action} successfully.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing DeptHead action for CRF {CRFId}. Inner Exception: {InnerException}", id, ex.InnerException?.Message);
                TempData["Error"] = $"An error occurred: {ex.Message}. Please try again.";
            }
            return RedirectToAction("DeptHeadDashboard");
        }








        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "CTO")]
        public async Task<IActionResult> CtoAction(int id, string action, string? remarks, string? teamLeadEmpCode)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {0} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("CtoDashboard");
            }

            var empCode = User.Identity?.Name;
            var statusName = crf.Status?.Name;
            var ctoCode = await GetCtoEmpCode();

            // **FIXED: Simplified validation - check if CRF is actionable by CTO**
            bool isActionable = false;

            if (statusName == "Recommended")
            {
                isActionable = true;
                _logger.LogInformation("CRF {CRFId} is in Recommended status - actionable by CTO", crf.CRFId);
            }
            else if (statusName == "Pending" && crf.DepartmentHeadEmpCode == ctoCode)
            {
                isActionable = true;
                _logger.LogInformation("CRF {CRFId} is in Pending status with CTO as dept head - actionable by CTO", crf.CRFId);
            }
            else if (statusName == "Returned" && crf.CtoAction == "Returned" && crf.CtoActionBy == ctoCode)
            {
                isActionable = true;
                _logger.LogInformation("CRF {CRFId} is in Returned status and was returned by CTO - actionable by CTO", crf.CRFId);
            }

            if (!isActionable)
            {
                _logger.LogError("CRF {CRFId} is not actionable by CTO. Status: {Status}, DeptHeadEmpCode: {DeptHeadEmpCode}, CTO Code: {CtoCode}, CtoAction: {CtoAction}, CtoActionBy: {CtoActionBy}",
                    id, statusName, crf.DepartmentHeadEmpCode, ctoCode, crf.CtoAction, crf.CtoActionBy);
                TempData["Error"] = "CRF is not in a status that allows CTO action.";
                return RedirectToAction("CtoDashboard");
            }

            try
            {
                // Determine if this is a direct department head action (NEW IT/IS CRF)
                bool isDirectDeptHeadAction = statusName == "Pending" && crf.DepartmentHeadEmpCode == ctoCode && crf.DeptHeadAction == null;

                // Determine if this is a resubmitted return
                bool isResubmittedReturn = statusName == "Returned" && crf.CtoAction == "Returned" && crf.CtoActionBy == ctoCode;

                // Handle Return action
                if (action == "Returned")
                {
                    crf.CtoAction = "Returned";
                    crf.CtoActionBy = empCode;
                    crf.CtoActionAt = DateTime.Now;
                    crf.StatusId = GetStatusId("Returned");
                    crf.TeamLeadEmpCode = null; // Clear team lead if assigned

                    _logger.LogInformation("CRF {CRFId} returned by CTO {EmpCode}", crf.CRFId, empCode);
                }
                else if (isDirectDeptHeadAction)
                {
                    // **DIRECT DEPARTMENT HEAD ACTION - NEW IT/IS CRF**
                    // CTO is acting as Department Head for IT/IS Pending CRFs
                    // Complete both Department Head AND CTO approval in one step
                    crf.DeptHeadAction = "Recommended";
                    crf.DeptHeadActionBy = empCode;
                    crf.DeptHeadActionAt = DateTime.Now;

                    if (action == "Approved")
                    {
                        // Auto-approve as CTO since CTO is also acting as Department Head
                        crf.CtoAction = "Approved";
                        crf.CtoActionBy = empCode;
                        crf.CtoActionAt = DateTime.Now;
                        if (!string.IsNullOrEmpty(teamLeadEmpCode))
                        {
                            crf.TeamLeadEmpCode = teamLeadEmpCode;
                        }
                        crf.StatusId = GetStatusId("Approved");
                        _logger.LogInformation("CRF {CRFId} approved by CTO acting as Department Head with team lead assignment", crf.CRFId);
                    }
                    else if (action == "Rejected")
                    {
                        crf.CtoAction = "Rejected";
                        crf.CtoActionBy = empCode;
                        crf.CtoActionAt = DateTime.Now;
                        crf.StatusId = GetStatusId("Rejected");
                        _logger.LogInformation("CRF {CRFId} rejected by CTO acting as Department Head", crf.CRFId);
                    }
                    else
                    {
                        throw new InvalidOperationException("Invalid action");
                    }
                }
                else
                {
                    // **NORMAL CTO ACTION (for Recommended or Resubmitted Returned CRFs)**
                    crf.CtoAction = action;
                    crf.CtoActionBy = empCode;
                    crf.CtoActionAt = DateTime.Now;

                    if (action == "Approved")
                    {
                        if (string.IsNullOrEmpty(teamLeadEmpCode))
                        {
                            _logger.LogError("Team lead not selected for approval of CRF {0}.", id);
                            TempData["Error"] = "A team lead must be selected for approval.";
                            return RedirectToAction("CtoDashboard");
                        }
                        crf.TeamLeadEmpCode = teamLeadEmpCode;
                        crf.StatusId = GetStatusId("Approved");
                    }
                    else if (action == "Rejected")
                    {
                        crf.StatusId = GetStatusId("Rejected");
                    }
                    else if (action == "Returned")
                    {
                        // Already handled above
                    }
                    else
                    {
                        throw new InvalidOperationException("Invalid action");
                    }

                    if (isResubmittedReturn)
                    {
                        _logger.LogInformation("CRF {CRFId} {Action} by CTO after resubmission", crf.CRFId, action);
                    }
                    else
                    {
                        _logger.LogInformation("CRF {CRFId} {Action} by CTO", crf.CRFId, action);
                    }
                }

                // Save remarks separately if provided
                if (!string.IsNullOrWhiteSpace(remarks))
                {
                    var remark = new Remark
                    {
                        CRFId = crf.CRFId,
                        EmpCode = empCode,
                        RemarkText = remarks.Trim(),
                        CreatedAt = DateTime.Now
                    };
                    _context.Remarks.Add(remark);
                    _logger.LogInformation("Adding remark for CRF {CRFId} by {EmpCode}: {RemarkText}", crf.CRFId, empCode, remarks);
                }

                await _context.SaveChangesAsync();

                // Log appropriate audit message
                if (isDirectDeptHeadAction && action == "Approved")
                {
                    await LogAudit(crf.CRFId, "Approved as Department Head and CTO", empCode);
                    TempData["Success"] = "CRF approved successfully. Both Department Head recommendation and CTO approval completed.";
                }
                else if (isDirectDeptHeadAction && action == "Rejected")
                {
                    await LogAudit(crf.CRFId, "Rejected as Department Head and CTO", empCode);
                    TempData["Success"] = "CRF rejected successfully.";
                }
                else if (isResubmittedReturn)
                {
                    await LogAudit(crf.CRFId, $"CTO {action} (after resubmission)", empCode);
                    TempData["Success"] = $"CRF {action} successfully.";
                }
                else
                {
                    await LogAudit(crf.CRFId, $"CTO {action}", empCode);
                    TempData["Success"] = $"CRF {action} successfully.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing CTO action for CRF {0}. Inner Exception: {InnerException}", id, ex.InnerException?.Message);
                TempData["Error"] = $"An error occurred: {ex.Message}. Please try again.";
            }
            return RedirectToAction("CtoDashboard");
        }



        [HttpGet]
        public IActionResult DownloadAttachment(int attachmentId)
        {
            var attachment = _context.Attachments.FirstOrDefault(a => a.AttachmentId == attachmentId);
            if (attachment == null)
            {
                return NotFound();
            }

            var bytes = Convert.FromBase64String(attachment.FilePath);
            return File(bytes, attachment.FileType ?? "application/octet-stream", attachment.FileName);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "CTO")]
        public async Task<IActionResult> AssignTeamLead(int CRFId, string teamLeadEmpCode)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == CRFId);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", CRFId);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("CtoDashboard");
            }

            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null for AssignTeamLead, CRF {CRFId}.", CRFId);
                TempData["Error"] = "User not authenticated.";
                return RedirectToAction("Login", "Account");
            }

            try
            {
                crf.TeamLeadEmpCode = teamLeadEmpCode;
                crf.StatusId = GetStatusId("Approved");
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Assigned Team Lead", empCode);
                _logger.LogInformation("CRF {CRFId} assigned Team Lead {TeamLeadEmpCode} by CTO {EmpCode}", CRFId, teamLeadEmpCode, empCode);
                TempData["Success"] = "Team lead assigned successfully.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error assigning team lead for CRF {CRFId}", CRFId);
                TempData["Error"] = "An error occurred. Please try again.";
            }
            return RedirectToAction("CtoDashboard");
        }




        // POST: CRF/AssignDevelopersTesters - UPDATED to make all fields required
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TEAMLEAD")]
        public async Task<IActionResult> AssignDevelopersTesters(int CRFId,
            List<string> developerEmpCodes,
            List<string> testerEmpCodes,
            DateTime? DevelopmentStartDate,
            DateTime? TargetDevelopmentEndDate,
            DateTime? TargetLiveAndClosedDate)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == CRFId);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", CRFId);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("TeamLeadDashboard");
            }

            var empCode = User.Identity?.Name;
            if (empCode == null || crf.TeamLeadEmpCode == null || !empCode.ToUpper().Equals(crf.TeamLeadEmpCode.ToUpper()))
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", CRFId, empCode);
                TempData["Error"] = "You are not authorized to perform this action.";
                return RedirectToAction("TeamLeadDashboard");
            }

            try
            {
                // VALIDATION: Check if all required fields are provided
                if (developerEmpCodes == null || !developerEmpCodes.Any(code => !string.IsNullOrEmpty(code) && code != "NONE"))
                {
                    TempData["Error"] = "At least one developer must be selected.";
                    return RedirectToAction("TeamLeadDashboard");
                }

                if (testerEmpCodes == null || !testerEmpCodes.Any(code => !string.IsNullOrEmpty(code) && code != "NONE"))
                {
                    TempData["Error"] = "At least one tester must be selected.";
                    return RedirectToAction("TeamLeadDashboard");
                }

                if (!DevelopmentStartDate.HasValue)
                {
                    TempData["Error"] = "Development Start Date is required.";
                    return RedirectToAction("TeamLeadDashboard");
                }

                if (!TargetDevelopmentEndDate.HasValue)
                {
                    TempData["Error"] = "Target Development End Date is required.";
                    return RedirectToAction("TeamLeadDashboard");
                }

                if (!TargetLiveAndClosedDate.HasValue)
                {
                    TempData["Error"] = "Target Live and Close Date is required.";
                    return RedirectToAction("TeamLeadDashboard");
                }

                // Validate date logic
                if (DevelopmentStartDate >= TargetDevelopmentEndDate)
                {
                    TempData["Error"] = "Development Start Date must be before Target Development End Date.";
                    return RedirectToAction("TeamLeadDashboard");
                }

                if (TargetDevelopmentEndDate >= TargetLiveAndClosedDate)
                {
                    TempData["Error"] = "Target Development End Date must be before Target Live and Close Date.";
                    return RedirectToAction("TeamLeadDashboard");
                }

                // Update CRF status and dates
                crf.StatusId = GetStatusId("Development Started");
                crf.DevelopmentStartDate = DevelopmentStartDate;
                crf.TargetDevelopmentEndDate = TargetDevelopmentEndDate;
                crf.TargetLiveAndClosedDate = TargetLiveAndClosedDate;

                // Assign developers
                foreach (var devEmpCode in developerEmpCodes.Where(code => !string.IsNullOrEmpty(code) && code != "NONE"))
                {
                    _context.DeveloperAssignments.Add(new DeveloperAssignment
                    {
                        CRFId = crf.CRFId,
                        DeveloperEmpCode = devEmpCode,
                        AssignedByEmpCode = empCode,
                        AssignedAt = DateTime.Now
                    });
                }

                // Assign testers
                foreach (var tstEmpCode in testerEmpCodes.Where(code => !string.IsNullOrEmpty(code) && code != "NONE"))
                {
                    _context.TesterAssignments.Add(new TesterAssignment
                    {
                        CRFId = crf.CRFId,
                        TesterEmpCode = tstEmpCode,
                        AssignedByEmpCode = empCode,
                        AssignedAt = DateTime.Now
                    });
                }

                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Assigned Developers, Testers, and Target Dates", empCode);
                _logger.LogInformation("CRF {CRFId} assigned {DeveloperCount} developers, {TesterCount} testers, and target dates by Team Lead {EmpCode}",
                    crf.CRFId, developerEmpCodes.Count(code => code != "NONE"), testerEmpCodes.Count(code => code != "NONE"), empCode);
                TempData["Success"] = "Developers, testers, and target dates assigned successfully.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error assigning developers/testers or target dates for CRF {CRFId}", CRFId);
                TempData["Error"] = "An error occurred. Please try again.";
            }
            return RedirectToAction("TeamLeadDashboard");
        }


        // POST: CRF/MarkDevelopmentCompleted
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "DEVELOPER")]
        public async Task<IActionResult> MarkDevelopmentCompleted(int id)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("DeveloperDashboard");
            }

            var empCode = User.Identity?.Name;
            var assignment = await _context.DeveloperAssignments.FirstOrDefaultAsync(d => d.CRFId == id && d.DeveloperEmpCode == empCode);
            if (assignment == null)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not assigned to this CRF.";
                return RedirectToAction("DeveloperDashboard");
            }

            try
            {
                crf.StatusId = GetStatusId("Development Completed");
                crf.DevelopmentCompletedDate = DateTime.Now;
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Marked Development Completed", empCode);
                _logger.LogInformation("CRF {CRFId} marked as Development Completed by {EmpCode}", crf.CRFId, empCode);
                TempData["Success"] = "CRF marked as Development Completed.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking development completed for CRF {CRFId}", id);
                TempData["Error"] = "An error occurred. Please try again.";
            }
            return RedirectToAction("DeveloperDashboard");
        }



       

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TESTER,TEAMLEAD")]
        public async Task<IActionResult> MarkBugsFound(int id, string? remarks)
        {
            var empCode = User.Identity?.Name;
            var userRole = _userManager.GetUserRole(empCode);

            // Check if user is assigned as tester for this CRF OR is the Team Lead for this CRF
            var isAssignedAsTester = await _context.TesterAssignments
                .AnyAsync(t => t.CRFId == id && t.TesterEmpCode == empCode);

            var isTeamLeadForCRF = await _context.CRFs
                .AnyAsync(c => c.CRFId == id && c.TeamLeadEmpCode == empCode);

            // Allow if user is either assigned as tester OR is the Team Lead for this CRF (dual role scenario)
            if (!isAssignedAsTester && !isTeamLeadForCRF)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not assigned to this CRF.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            try
            {
                crf.StatusId = GetStatusId("Bugs Found");
                // Save remarks if provided
                if (!string.IsNullOrWhiteSpace(remarks))
                {
                    var remark = new Remark
                    {
                        CRFId = crf.CRFId,
                        EmpCode = empCode,
                        RemarkText = remarks.Trim(),
                        CreatedAt = DateTime.Now
                    };
                    _context.Remarks.Add(remark);
                }
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Marked Bugs Found", empCode);

                _logger.LogInformation("CRF {CRFId} marked as Bugs Found by {EmpCode}", crf.CRFId, empCode);
                TempData["Success"] = "CRF marked as Bugs Found.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking bugs found for CRF {CRFId}", id);
                TempData["Error"] = "An error occurred. Please try again.";
            }

            // Redirect based on user's primary role
            if (userRole == "TEAMLEAD")
                return RedirectToAction("TeamLeadDashboard");
            else
                return RedirectToAction("TesterDashboard");
        }

        // GET: CRF/TestRemarks
        public async Task<IActionResult> TestRemarks()
        {
            try
            {
                // Test creating a remark
                var testRemark = new Remark
                {
                    CRFId = 1, // Use an existing CRF ID
                    EmpCode = "TEST01",
                    RemarkText = "Test remark",
                    CreatedAt = DateTime.Now
                };

                _context.Remarks.Add(testRemark);
                await _context.SaveChangesAsync();

                return Content("Remark saved successfully!");
            }
            catch (Exception ex)
            {
                return Content($"Error: {ex.Message} - Inner: {ex.InnerException?.Message}");
            }
        }


        // GET: CRF/TestDatabase
        public async Task<IActionResult> TestDatabase()
        {
            try
            {
                var results = new List<string>();

                // Test 1: Check if we can connect to database
                results.Add("1. Testing database connection...");
                var canConnect = await _context.Database.CanConnectAsync();
                results.Add($"   Database connection: {(canConnect ? "SUCCESS" : "FAILED")}");

                if (canConnect)
                {
                    // Test 2: Check if Remarks table exists and has data
                    results.Add("2. Checking Remarks table...");
                    var remarkCount = await _context.Remarks.CountAsync();
                    results.Add($"   Remarks table exists with {remarkCount} records");

                    // Test 3: Check if CRFs table has data
                    results.Add("3. Checking CRFs table...");
                    var crfCount = await _context.CRFs.CountAsync();
                    results.Add($"   CRFs table exists with {crfCount} records");

                    // Test 4: Try to get the first CRF for testing
                    if (crfCount > 0)
                    {
                        var firstCrf = await _context.CRFs.FirstOrDefaultAsync();
                        results.Add($"   First CRF ID: {firstCrf?.CRFId}");

                        // Test 5: Try to add a test remark
                        results.Add("5. Testing remark creation...");
                        try
                        {
                            var testRemark = new Remark
                            {
                                CRFId = firstCrf.CRFId,
                                EmpCode = "TEST01",
                                RemarkText = "Test remark from diagnostic",
                                CreatedAt = DateTime.Now
                            };

                            _context.Remarks.Add(testRemark);
                            await _context.SaveChangesAsync();
                            results.Add("   Test remark creation: SUCCESS");

                            // Clean up
                            _context.Remarks.Remove(testRemark);
                            await _context.SaveChangesAsync();
                            results.Add("   Test remark cleanup: SUCCESS");
                        }
                        catch (Exception ex)
                        {
                            results.Add($"   Test remark creation: FAILED - {ex.Message}");
                            if (ex.InnerException != null)
                            {
                                results.Add($"   Inner Exception: {ex.InnerException.Message}");
                            }
                        }
                    }
                }

                return Content(string.Join("\n", results));
            }
            catch (Exception ex)
            {
                return Content($"Diagnostic failed: {ex.Message}\nInner: {ex.InnerException?.Message}");
            }
        }

        // POST: CRF/MarkBugsFixed
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "DEVELOPER")]
        public async Task<IActionResult> MarkBugsFixed(int id)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("DeveloperDashboard");
            }

            var empCode = User.Identity?.Name;
            var assignment = await _context.DeveloperAssignments.FirstOrDefaultAsync(d => d.CRFId == id && d.DeveloperEmpCode == empCode);
            if (assignment == null)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not assigned to this CRF.";
                return RedirectToAction("DeveloperDashboard");
            }

            try
            {
                crf.StatusId = GetStatusId("Bugs Fixed");
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Marked Bugs Fixed", empCode);
                _logger.LogInformation("CRF {CRFId} marked as Bugs Fixed by {EmpCode}", crf.CRFId, empCode);
                TempData["Success"] = "CRF marked as Bugs Fixed.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking bugs fixed for CRF {CRFId}", id);
                TempData["Error"] = "An error occurred. Please try again.";
            }
            return RedirectToAction("DeveloperDashboard");
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TESTER,TEAMLEAD")]
        public async Task<IActionResult> MarkUatPending(int id)
        {
            var empCode = User.Identity?.Name;

            // Get user role synchronously (not async)
            var userRole = _userManager.GetUserRole(empCode);

            // Check if user is assigned as tester for this CRF OR is the Team Lead for this CRF
            var isAssignedAsTester = await _context.TesterAssignments
                .AnyAsync(t => t.CRFId == id && t.TesterEmpCode == empCode);

            var isTeamLeadForCRF = await _context.CRFs
                .AnyAsync(c => c.CRFId == id && c.TeamLeadEmpCode == empCode);

            // Allow if user is either assigned as tester OR is the Team Lead for this CRF (dual role scenario)
            if (!isAssignedAsTester && !isTeamLeadForCRF)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not assigned to this CRF.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            try
            {
                crf.StatusId = GetStatusId("UAT Pending");
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Marked UAT Pending", empCode);

                _logger.LogInformation("CRF {CRFId} marked as UAT Pending by {EmpCode}", crf.CRFId, empCode);
                TempData["Success"] = "CRF marked as UAT Pending.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking UAT pending for CRF {CRFId}", id);
                TempData["Error"] = "An error occurred. Please try again.";
            }

            // Redirect based on user's primary role
            if (userRole == "TEAMLEAD")
                return RedirectToAction("TeamLeadDashboard");
            else
                return RedirectToAction("TesterDashboard");
        }

       


        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TESTER,TEAMLEAD")]
        public async Task<IActionResult> MarkUatCompleted(int id)
        {
            var empCode = User.Identity?.Name;
            var userRole = _userManager.GetUserRole(empCode);

            // Check if user is assigned as tester for this CRF OR is the Team Lead for this CRF
            var isAssignedAsTester = await _context.TesterAssignments
                .AnyAsync(t => t.CRFId == id && t.TesterEmpCode == empCode);

            var isTeamLeadForCRF = await _context.CRFs
                .AnyAsync(c => c.CRFId == id && c.TeamLeadEmpCode == empCode);

            // Allow if user is either assigned as tester OR is the Team Lead for this CRF (dual role scenario)
            if (!isAssignedAsTester && !isTeamLeadForCRF)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not assigned to this CRF.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            try
            {
                crf.StatusId = GetStatusId("UAT Completed");
                crf.UatCompletedDate = DateTime.Now;
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Marked UAT Completed", empCode);

                _logger.LogInformation("CRF {CRFId} marked as UAT Completed by {EmpCode}", crf.CRFId, empCode);
                TempData["Success"] = "CRF marked as UAT Completed.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking UAT completed for CRF {CRFId}", id);
                TempData["Error"] = "An error occurred. Please try again.";
            }

            // Redirect based on user's primary role
            if (userRole == "TEAMLEAD")
                return RedirectToAction("TeamLeadDashboard");
            else
                return RedirectToAction("TesterDashboard");
        }

      
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TESTER,TEAMLEAD")]
        public async Task<IActionResult> MarkReadyToRelease(int id)
        {
            var empCode = User.Identity?.Name;
            var userRole = _userManager.GetUserRole(empCode);

            // Check if user is assigned as tester for this CRF OR is the Team Lead for this CRF
            var isAssignedAsTester = await _context.TesterAssignments
                .AnyAsync(t => t.CRFId == id && t.TesterEmpCode == empCode);

            var isTeamLeadForCRF = await _context.CRFs
                .AnyAsync(c => c.CRFId == id && c.TeamLeadEmpCode == empCode);

            // Allow if user is either assigned as tester OR is the Team Lead for this CRF (dual role scenario)
            if (!isAssignedAsTester && !isTeamLeadForCRF)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not assigned to this CRF.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";

                if (userRole == "TEAMLEAD")
                    return RedirectToAction("TeamLeadDashboard");
                else
                    return RedirectToAction("TesterDashboard");
            }

            try
            {
                crf.StatusId = GetStatusId("Ready to Release");
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Marked Ready to Release", empCode);

                _logger.LogInformation("CRF {CRFId} marked as Ready to Release by {EmpCode}", crf.CRFId, empCode);
                TempData["Success"] = "CRF marked as Ready to Release.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking ready to release for CRF {CRFId}", id);
                TempData["Error"] = "An error occurred. Please try again.";
            }

            // Redirect based on user's primary role
            if (userRole == "TEAMLEAD")
                return RedirectToAction("TeamLeadDashboard");
            else
                return RedirectToAction("TesterDashboard");
        }

        // POST: CRF/CloseCrf
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TEAMLEAD")]
        public async Task<IActionResult> CloseCrf(int id)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {0} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("TeamLeadDashboard");
            }

            var empCode = User.Identity?.Name;
            if (empCode != crf.TeamLeadEmpCode)
            {
                _logger.LogError("Unauthorized access to CRF {0} by {1}", id, empCode);
                TempData["Error"] = "You are not authorized to perform this action.";
                return RedirectToAction("TeamLeadDashboard");
            }

            try
            {
                crf.StatusId = GetStatusId("Live and Closed");
                crf.CompletionDate = DateTime.Now;
                crf.LiveAndClosedDate = DateTime.Now;
                await _context.SaveChangesAsync();
                await LogAudit(crf.CRFId, "Closed CRF", empCode);
                _logger.LogInformation("CRF {0} closed by Team Lead {1}", crf.CRFId, empCode);
                TempData["Success"] = "CRF closed successfully.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error closing CRF {0}", id);
                TempData["Error"] = "An error occurred. Please try again.";
            }
            return RedirectToAction("TeamLeadDashboard");
        }



        // Save attachments
        private async Task SaveAttachments(List<IFormFile> files, int crfId)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in SaveAttachments.");
                throw new InvalidOperationException("User not authenticated.");
            }
            foreach (var file in files)
            {
                if (file.Length > 0 && file.Length <= 10 * 1024 * 1024) // 10MB limit
                {
                    using var memoryStream = new MemoryStream();
                    await file.CopyToAsync(memoryStream);
                    var attachment = new Attachment
                    {
                        CrfId = crfId,
                        FileName = file.FileName,
                        FileType = file.ContentType,
                        FilePath = Convert.ToBase64String(memoryStream.ToArray()),
                        UploadedByEmpCode = empCode,
                        FileSize = file.Length,
                        UploadedAt = DateTime.Now
                    };
                    _context.Attachments.Add(attachment);
                }
            }
            await _context.SaveChangesAsync();
        }


        // GET: CRF/MyDrafts
        public IActionResult MyDrafts()
        {
            var empCode = User.Identity?.Name;
            _logger.LogInformation("MyDrafts for EmpCode: {EmpCode}", empCode ?? "null");
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in MyDrafts.");
                TempData["Error"] = "User not authenticated. Please log in again.";
                return RedirectToAction("Login", "Account");
            }
            var crfs = (from c in _context.CRFs.Include(c => c.Status)
                        join s in _context.Statuses on c.StatusId equals s.Id
                        join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                        from e in emp.DefaultIfEmpty()
                        join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                        from d in deptEmp.DefaultIfEmpty()
                        join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                        from t in teamEmp.DefaultIfEmpty()
                        where c.CreatedByEmpCode == empCode && (s.Name == "Draft" || s.Name == "Returned")
                        select new
                        {
                            CRF = c,
                            CreatedByEmpCode = c.CreatedByEmpCode,
                            CreatedByName = e != null ? e.EmpName : null,
                            DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                            DeptHeadName = d != null ? d.EmpName : null,
                            TeamLeadEmpCode = c.TeamLeadEmpCode,
                            TeamLeadName = t != null ? t.EmpName : null
                        }).ToList();

            var crfViewModels = crfs.Select(c => new CRFViewModel
            {
                CRF = c.CRF,
                CreatedByName = c.CreatedByName ?? c.CreatedByEmpCode,
                DeptHeadName = c.DeptHeadName ?? c.DeptHeadEmpCode,
                TeamLeadName = c.TeamLeadName ?? c.TeamLeadEmpCode
            }).ToList();

            _logger.LogInformation("MyDrafts fetched {Count} CRFs for {EmpCode}", crfViewModels.Count, empCode);
            return View(crfViewModels);
        }


        // Helper method to calculate delayed status
        private (bool IsDevDelayed, bool IsOverallDelayed, int? DevDelayedDays, int? OverallDelayedDays)
            CalculateDelayedStatus(CRF crf)
        {
            bool isDevDelayed = false;
            bool isOverallDelayed = false;
            int? devDelayedDays = null;
            int? overallDelayedDays = null;

            var currentDate = DateTime.Now;

            // Development delay calculation
            if (crf.TargetDevelopmentEndDate.HasValue)
            {
                // CRF is considered development delayed if:
                // 1. Current date is past target development end date
                // 2. AND development is not completed OR still in development phase
                bool isPastTarget = currentDate > crf.TargetDevelopmentEndDate.Value;
                bool isInDevelopmentPhase = crf.Status?.Name == "Development Started" ||
                                            crf.Status?.Name == "Bugs Found" ||
                                            crf.Status?.Name == "Bugs Fixed";
                bool developmentNotCompleted = !crf.DevelopmentCompletedDate.HasValue;

                if (isPastTarget && (isInDevelopmentPhase || developmentNotCompleted))
                {
                    isDevDelayed = true;
                    devDelayedDays = (int)(currentDate - crf.TargetDevelopmentEndDate.Value).TotalDays;

                    // If development is completed but was completed after target date, still show delay
                    if (crf.DevelopmentCompletedDate.HasValue &&
                        crf.DevelopmentCompletedDate.Value > crf.TargetDevelopmentEndDate.Value)
                    {
                        isDevDelayed = true;
                        devDelayedDays = (int)(crf.DevelopmentCompletedDate.Value - crf.TargetDevelopmentEndDate.Value).TotalDays;
                    }
                }
            }

            // Overall delay calculation
            if (crf.TargetLiveAndClosedDate.HasValue)
            {
                // CRF is considered overall delayed if:
                // 1. Current date is past target live date
                // 2. AND CRF is not yet live and closed
                if (currentDate > crf.TargetLiveAndClosedDate.Value && crf.LiveAndClosedDate == null)
                {
                    isOverallDelayed = true;
                    overallDelayedDays = (int)(currentDate - crf.TargetLiveAndClosedDate.Value).TotalDays;

                    // If live date exists but was after target, still show delay
                    if (crf.LiveAndClosedDate.HasValue &&
                        crf.LiveAndClosedDate.Value > crf.TargetLiveAndClosedDate.Value)
                    {
                        isOverallDelayed = true;
                        overallDelayedDays = (int)(crf.LiveAndClosedDate.Value - crf.TargetLiveAndClosedDate.Value).TotalDays;
                    }
                }
            }

            return (isDevDelayed, isOverallDelayed, devDelayedDays, overallDelayedDays);
        }








        // GET: CRF/Details
        public async Task<IActionResult> Details(int id)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in Details.");
                TempData["Error"] = "User not authenticated. Please log in again.";
                return RedirectToAction("Login", "Account");
            }

            // Enhanced authorization check - CTO can view ALL CRFs
            var userRole = _userManager.GetUserRole(empCode);

            // Get user's department if they are a department head
            var userDept = "";
            if (userRole == "DEPARTMENTHEAD")
            {
                var cred = await _context.Credentials
                    .FirstOrDefaultAsync(c => c.EmpCode == empCode && c.Role == "DEPARTMENTHEAD");
                userDept = cred?.Department ?? "";
            }

            // Fetch CRF with includes
            var crf = await _context.CRFs
                .Include(c => c.Status)
                .Include(c => c.ReviewRemarks)
                .Include(c => c.Attachments)
                .FirstOrDefaultAsync(c => c.CRFId == id);

            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("MyDrafts");
            }

            // Check authorization - SAME LOGIC AS DetailsPartial
            bool isAuthorized = false;

            if (userRole == "CTO" || userRole == "ADMIN")
            {
                // CTO and ADMIN can view all CRFs
                isAuthorized = true;
            }
            else if (userRole == "DEPARTMENTHEAD")
            {
                // Department Head can view CRFs from their department
                isAuthorized = (crf.Department == userDept) ||
                              (crf.DepartmentHeadEmpCode == empCode) ||
                              (crf.CreatedByEmpCode == empCode);
            }
            else
            {
                // Regular users can view CRFs they created or are assigned to
                isAuthorized = await _context.CRFs.AnyAsync(c => c.CRFId == id && c.CreatedByEmpCode == empCode) ||
                               await _context.CRFs.AnyAsync(c => c.CRFId == id && c.DepartmentHeadEmpCode == empCode) ||
                               await _context.CRFs.AnyAsync(c => c.CRFId == id && c.TeamLeadEmpCode == empCode) ||
                               await _context.DeveloperAssignments.AnyAsync(da => da.CRFId == id && da.DeveloperEmpCode == empCode) ||
                               await _context.TesterAssignments.AnyAsync(ta => ta.CRFId == id && ta.TesterEmpCode == empCode);
            }

            if (!isAuthorized)
            {
                _logger.LogError("CRF {CRFId} not found or user {EmpCode} not authorized. Role: {UserRole}", id, empCode, userRole);
                TempData["Error"] = "CRF not found or you are not authorized.";
                return RedirectToAction("MyDrafts");
            }

            // **FIX: Get the ORIGINAL Department Head - Use DeptHeadActionBy if available**
            // This preserves the original department head even when CRF is returned
            string? originalDeptHeadEmpCode = null;

            if (!string.IsNullOrEmpty(crf.DeptHeadActionBy))
            {
                // Use the department head who previously acted on this CRF
                originalDeptHeadEmpCode = crf.DeptHeadActionBy;
            }
            else if (!string.IsNullOrEmpty(crf.DepartmentHeadEmpCode))
            {
                // Use current assigned department head
                originalDeptHeadEmpCode = crf.DepartmentHeadEmpCode;
            }

            // Fetch employee names
            var createdByEmp = await _context.EmpMaster
                .FirstOrDefaultAsync(e => e.EmpCode == crf.CreatedByEmpCode);

            var deptHeadEmp = await _context.EmpMaster
                .FirstOrDefaultAsync(e => e.EmpCode == originalDeptHeadEmpCode);

            var teamLeadEmp = await _context.EmpMaster
                .FirstOrDefaultAsync(e => e.EmpCode == crf.TeamLeadEmpCode);

            // Get dept head action by name WITH EMPLOYEE NAME
            var deptHeadActionByName = "";
            if (!string.IsNullOrEmpty(crf.DeptHeadActionBy))
            {
                var deptHeadActionByEmp = await _context.EmpMaster
                    .FirstOrDefaultAsync(e => e.EmpCode == crf.DeptHeadActionBy);
                deptHeadActionByName = deptHeadActionByEmp != null
                    ? $"{deptHeadActionByEmp.EmpName} ({crf.DeptHeadActionBy})"
                    : crf.DeptHeadActionBy;
            }

            // Get CTO action by name WITH EMPLOYEE NAME
            var ctoActionByName = "";
            if (!string.IsNullOrEmpty(crf.CtoActionBy))
            {
                var ctoActionByEmp = await _context.EmpMaster
                    .FirstOrDefaultAsync(e => e.EmpCode == crf.CtoActionBy);
                ctoActionByName = ctoActionByEmp != null
                    ? $"{ctoActionByEmp.EmpName} ({crf.CtoActionBy})"
                    : crf.CtoActionBy;
            }

            // Fetch CTO name
            var ctoCred = await _context.Credentials.FirstOrDefaultAsync(c => c.Role == "CTO");
            string ctoName = "CTO";
            string ctoEmpCode = "";
            if (ctoCred != null)
            {
                var ctoEmp = await _context.EmpMaster.FirstOrDefaultAsync(e => e.EmpCode == ctoCred.EmpCode);
                ctoName = ctoEmp?.EmpName ?? "CTO";
                ctoEmpCode = ctoCred.EmpCode;
            }

            ViewBag.CtoName = ctoName;
            ViewBag.CtoEmpCode = ctoEmpCode;
            ViewBag.DeptHeadActionByName = deptHeadActionByName;
            ViewBag.CtoActionByName = ctoActionByName;

            // Calculate delayed status
            var delayedStatus = CalculateDelayedStatus(crf);

            // Check if user can view delayed status
            var canViewDelayedStatus = new[] { "CTO", "TEAMLEAD", "DEVELOPER", "TESTER" }.Contains(userRole);

            // Create ViewModel
            var crfViewModel = new CRFViewModel
            {
                CRF = crf,
                CreatedByName = createdByEmp != null ? $"{createdByEmp.EmpName} ({crf.CreatedByEmpCode})" : crf.CreatedByEmpCode,
                CreatedByEmpCode = crf.CreatedByEmpCode,
                DeptHeadName = deptHeadEmp != null ? $"{deptHeadEmp.EmpName} ({originalDeptHeadEmpCode})" : originalDeptHeadEmpCode,
                TeamLeadName = teamLeadEmp != null ? $"{teamLeadEmp.EmpName} ({crf.TeamLeadEmpCode})" : crf.TeamLeadEmpCode,
                // Set delayed status properties
                IsDevelopmentDelayed = delayedStatus.IsDevDelayed && canViewDelayedStatus,
                IsOverallDelayed = delayedStatus.IsOverallDelayed && canViewDelayedStatus,
                DevelopmentDelayedDays = delayedStatus.DevDelayedDays,
                OverallDelayedDays = delayedStatus.OverallDelayedDays
            };

            // Fetch assignments
            var developerAssignments = await _context.DeveloperAssignments
                .Where(da => da.CRFId == id)
                .ToListAsync();

            var testerAssignments = await _context.TesterAssignments
                .Where(ta => ta.CRFId == id)
                .ToListAsync();

            // Get all EmpCodes needed for name resolution
            var allEmpCodes = new List<string>();
            allEmpCodes.AddRange(developerAssignments.Select(da => da.DeveloperEmpCode));
            allEmpCodes.AddRange(testerAssignments.Select(ta => ta.TesterEmpCode));
            allEmpCodes.AddRange(crf.ReviewRemarks.Select(r => r.EmpCode));
            allEmpCodes.AddRange(crf.Attachments.Select(a => a.UploadedByEmpCode));
            allEmpCodes = allEmpCodes.Distinct().Where(ec => !string.IsNullOrEmpty(ec)).ToList();

            // Fetch all employee names in one query
            var empMasterDict = await _context.EmpMaster
                .Where(e => allEmpCodes.Contains(e.EmpCode))
                .ToDictionaryAsync(e => e.EmpCode, e => $"{e.EmpName} ({e.EmpCode})");

            // Set ViewBag data
            ViewBag.Developers = developerAssignments
                .Select(da => empMasterDict.TryGetValue(da.DeveloperEmpCode, out var name) ? name : da.DeveloperEmpCode)
                .ToList();

            ViewBag.Testers = testerAssignments
                .Select(ta => empMasterDict.TryGetValue(ta.TesterEmpCode, out var name) ? name : ta.TesterEmpCode)
                .ToList();

            ViewBag.RemarkAuthors = crf.ReviewRemarks
                .ToDictionary(
                    r => r.Id,
                    r => empMasterDict.TryGetValue(r.EmpCode, out var name) ? name : r.EmpCode
                );

            ViewBag.AttachmentUploaders = crf.Attachments
                .ToDictionary(
                    a => a.AttachmentId,
                    a => empMasterDict.TryGetValue(a.UploadedByEmpCode, out var name) ? name : a.UploadedByEmpCode
                );

            ViewBag.UserRole = userRole;
            ViewBag.IsPane = false;
            ViewBag.CanViewDelayedStatus = canViewDelayedStatus;

            // **FIX: Check if this is a direct approval case for IT/IS departments**
            bool isDirectApprovalCase = (crf.Department == "INFORMATION TECHNOLOGY" || crf.Department == "IS")
                && crf.Status?.Name == "Pending"
                && crf.DepartmentHeadEmpCode == ctoEmpCode;

            ViewBag.IsDirectApprovalCase = isDirectApprovalCase;

            // Get Team Leads with name and code
            ViewBag.TeamLeads = await _context.Credentials
                .Where(c => c.Role == "TEAMLEAD")
                .Join(_context.EmpMaster,
                    c => c.EmpCode,
                    e => e.EmpCode,
                    (c, e) => new { EmpCode = c.EmpCode, EmpName = $"{e.EmpName} ({c.EmpCode})" })
                .ToListAsync();

            _logger.LogInformation("Details fetched for CRF {CRFId} by {EmpCode} with role {UserRole}", id, empCode, userRole);
            return View(crfViewModel);
        }






        // GET: CRF/DetailsPartial
        [Authorize]
        [HttpGet]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> DetailsPartial(int id, bool pane = false)
        {
            try
            {
                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    _logger.LogError("User.Identity.Name is null in DetailsPartial.");
                    return Json(new { success = false, message = "User not authenticated. Please log in again." });
                }

                // Enhanced authorization check - DEPARTMENTHEAD can view ALL CRFs from their department
                var userRole = _userManager.GetUserRole(empCode);

                // Get user's department if they are a department head
                var userDept = "";
                if (userRole == "DEPARTMENTHEAD")
                {
                    var cred = await _context.Credentials
                        .FirstOrDefaultAsync(c => c.EmpCode == empCode && c.Role == "DEPARTMENTHEAD");
                    userDept = cred?.Department ?? "";
                }

                var crf = await _context.CRFs
                    .Include(c => c.Status)
                    .Include(c => c.ReviewRemarks)
                    .Include(c => c.Attachments)
                    .FirstOrDefaultAsync(c => c.CRFId == id);

                if (crf == null)
                {
                    _logger.LogError("CRF {CRFId} not found.", id);
                    return Json(new { success = false, message = "CRF not found." });
                }

                // Check authorization
                bool isAuthorized = false;

                if (userRole == "CTO" || userRole == "ADMIN")
                {
                    // CTO and ADMIN can view all CRFs
                    isAuthorized = true;
                }
                else if (userRole == "DEPARTMENTHEAD")
                {
                    // Department Head can view CRFs from their department
                    isAuthorized = (crf.Department == userDept) ||
                                  (crf.DepartmentHeadEmpCode == empCode) ||
                                  (crf.CreatedByEmpCode == empCode);
                }
                else
                {
                    // Regular users can view CRFs they created or are assigned to
                    isAuthorized = await _context.CRFs.AnyAsync(c => c.CRFId == id && c.CreatedByEmpCode == empCode) ||
                                   await _context.CRFs.AnyAsync(c => c.CRFId == id && c.DepartmentHeadEmpCode == empCode) ||
                                   await _context.CRFs.AnyAsync(c => c.CRFId == id && c.TeamLeadEmpCode == empCode) ||
                                   await _context.DeveloperAssignments.AnyAsync(da => da.CRFId == id && da.DeveloperEmpCode == empCode) ||
                                   await _context.TesterAssignments.AnyAsync(ta => ta.CRFId == id && ta.TesterEmpCode == empCode);
                }

                if (!isAuthorized)
                {
                    _logger.LogError("User {EmpCode} with role {UserRole} is not authorized to view CRF {CRFId}.", empCode, userRole, id);
                    return Json(new { success = false, message = "You are not authorized to view this CRF." });
                }

                // **FIX: Get the ORIGINAL Department Head - Use DeptHeadActionBy if available**
                string? originalDeptHeadEmpCode = null;

                if (!string.IsNullOrEmpty(crf.DeptHeadActionBy))
                {
                    // Use the department head who previously acted on this CRF
                    originalDeptHeadEmpCode = crf.DeptHeadActionBy;
                }
                else if (!string.IsNullOrEmpty(crf.DepartmentHeadEmpCode))
                {
                    // Use current assigned department head
                    originalDeptHeadEmpCode = crf.DepartmentHeadEmpCode;
                }

                // Fetch employee names
                var createdByEmp = await _context.EmpMaster
                    .FirstOrDefaultAsync(e => e.EmpCode == crf.CreatedByEmpCode);

                var deptHeadEmp = await _context.EmpMaster
                    .FirstOrDefaultAsync(e => e.EmpCode == originalDeptHeadEmpCode);

                var teamLeadEmp = await _context.EmpMaster
                    .FirstOrDefaultAsync(e => e.EmpCode == crf.TeamLeadEmpCode);

                // Get dept head action by name WITH EMPLOYEE NAME
                var deptHeadActionByName = "";
                if (!string.IsNullOrEmpty(crf.DeptHeadActionBy))
                {
                    var deptHeadActionByEmp = await _context.EmpMaster
                        .FirstOrDefaultAsync(e => e.EmpCode == crf.DeptHeadActionBy);
                    deptHeadActionByName = deptHeadActionByEmp != null
                        ? $"{deptHeadActionByEmp.EmpName} ({crf.DeptHeadActionBy})"
                        : crf.DeptHeadActionBy;
                }

                // Get CTO action by name WITH EMPLOYEE NAME
                var ctoActionByName = "";
                if (!string.IsNullOrEmpty(crf.CtoActionBy))
                {
                    var ctoActionByEmp = await _context.EmpMaster
                        .FirstOrDefaultAsync(e => e.EmpCode == crf.CtoActionBy);
                    ctoActionByName = ctoActionByEmp != null
                        ? $"{ctoActionByEmp.EmpName} ({crf.CtoActionBy})"
                        : crf.CtoActionBy;
                }

                // Fetch current CTO name and code
                var ctoCred = await _context.Credentials.FirstOrDefaultAsync(c => c.Role == "CTO");
                string ctoName = "CTO";
                string ctoEmpCode = "";
                if (ctoCred != null)
                {
                    var ctoEmp = await _context.EmpMaster.FirstOrDefaultAsync(e => e.EmpCode == ctoCred.EmpCode);
                    ctoName = ctoEmp?.EmpName ?? "CTO";
                    ctoEmpCode = ctoCred.EmpCode;
                }

                ViewBag.CtoName = $"{ctoName} ({ctoEmpCode})";
                ViewBag.CtoEmpCode = ctoEmpCode;
                ViewBag.DeptHeadActionByName = deptHeadActionByName;
                ViewBag.CtoActionByName = ctoActionByName;

                // Calculate delayed status
                var delayedStatus = CalculateDelayedStatus(crf);

                // Check if user can view delayed status
                var canViewDelayedStatus = new[] { "CTO", "TEAMLEAD", "DEVELOPER", "TESTER" }.Contains(userRole);

                // Create ViewModel
                var vm = new CRFViewModel
                {
                    CRF = crf,
                    CreatedByName = createdByEmp != null ? $"{createdByEmp.EmpName} ({crf.CreatedByEmpCode})" : crf.CreatedByEmpCode,
                    CreatedByEmpCode = crf.CreatedByEmpCode,
                    DeptHeadName = deptHeadEmp != null ? $"{deptHeadEmp.EmpName} ({originalDeptHeadEmpCode})" : originalDeptHeadEmpCode,
                    TeamLeadName = teamLeadEmp != null ? $"{teamLeadEmp.EmpName} ({crf.TeamLeadEmpCode})" : crf.TeamLeadEmpCode,
                    // Set delayed status properties
                    IsDevelopmentDelayed = delayedStatus.IsDevDelayed && canViewDelayedStatus,
                    IsOverallDelayed = delayedStatus.IsOverallDelayed && canViewDelayedStatus,
                    DevelopmentDelayedDays = delayedStatus.DevDelayedDays,
                    OverallDelayedDays = delayedStatus.OverallDelayedDays
                };

                // Fetch assignments
                var developerAssignments = await _context.DeveloperAssignments
                    .Where(da => da.CRFId == id)
                    .ToListAsync();

                var testerAssignments = await _context.TesterAssignments
                    .Where(ta => ta.CRFId == id)
                    .ToListAsync();

                // Get all EmpCodes needed for name resolution
                var allEmpCodes = new List<string>();
                allEmpCodes.AddRange(developerAssignments.Select(da => da.DeveloperEmpCode));
                allEmpCodes.AddRange(testerAssignments.Select(ta => ta.TesterEmpCode));
                allEmpCodes.AddRange(crf.ReviewRemarks.Select(r => r.EmpCode));
                allEmpCodes.AddRange(crf.Attachments.Select(a => a.UploadedByEmpCode));
                allEmpCodes = allEmpCodes.Distinct().Where(ec => !string.IsNullOrEmpty(ec)).ToList();

                // Fetch all employee names in one query
                var empMasterDict = await _context.EmpMaster
                    .Where(e => allEmpCodes.Contains(e.EmpCode))
                    .ToDictionaryAsync(e => e.EmpCode, e => $"{e.EmpName} ({e.EmpCode})");

                // Set ViewBag data
                ViewBag.Developers = developerAssignments
                    .Select(da => empMasterDict.TryGetValue(da.DeveloperEmpCode, out var name) ? name : da.DeveloperEmpCode)
                    .ToList();

                ViewBag.Testers = testerAssignments
                    .Select(ta => empMasterDict.TryGetValue(ta.TesterEmpCode, out var name) ? name : ta.TesterEmpCode)
                    .ToList();

                ViewBag.RemarkAuthors = crf.ReviewRemarks
                    .ToDictionary(
                        r => r.Id,
                        r => empMasterDict.TryGetValue(r.EmpCode, out var name) ? name : r.EmpCode
                    );

                ViewBag.AttachmentUploaders = crf.Attachments
                    .ToDictionary(
                        a => a.AttachmentId,
                        a => empMasterDict.TryGetValue(a.UploadedByEmpCode, out var name) ? name : a.UploadedByEmpCode
                    );

                ViewBag.UserRole = userRole;
                ViewBag.IsPane = pane; // This is the key - set it to true for side pane
                ViewBag.CanViewDelayedStatus = canViewDelayedStatus;

                // **FIX: Check if this is a direct approval case for IT/IS departments**
                bool isDirectApprovalCase = (crf.Department == "INFORMATION TECHNOLOGY" || crf.Department == "IS")
                    && crf.Status?.Name == "Pending"
                    && crf.DepartmentHeadEmpCode == ctoEmpCode;

                ViewBag.IsDirectApprovalCase = isDirectApprovalCase;

                // Get Team Leads with name and code
                ViewBag.TeamLeads = await _context.Credentials
                    .Where(c => c.Role == "TEAMLEAD")
                    .Join(_context.EmpMaster,
                        c => c.EmpCode,
                        e => e.EmpCode,
                        (c, e) => new { EmpCode = c.EmpCode, EmpName = $"{e.EmpName} ({c.EmpCode})" })
                    .ToListAsync();

                _logger.LogInformation("DetailsPartial fetched for CRF {CRFId} by {EmpCode} with role {UserRole}, pane: {Pane}", id, empCode, userRole, pane);

                // **CRITICAL FIX: Return PartialView instead of View**
                return PartialView("Details", vm);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in DetailsPartial for CRF {CRFId}. Request Path: {Path}, Query: {Query}",
                    id, HttpContext.Request.Path, HttpContext.Request.QueryString);
                return Json(new
                {
                    success = false,
                    message = "An error occurred while loading details.",
                    error = ex.Message
                });
            }
        }





        // User Dashboard: My CRFs (all statuses)
        [Authorize(Roles = "USER")]
        public IActionResult UserDashboard()
        {
            var empCode = User.Identity?.Name;
            _logger.LogInformation("UserDashboard for EmpCode: {EmpCode}", empCode ?? "null");
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in UserDashboard.");
                return RedirectToAction("Login", "Account");
            }
            var crfs = (from c in _context.CRFs.Include(c => c.Status)
                        join s in _context.Statuses on c.StatusId equals s.Id
                        join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                        from e in emp.DefaultIfEmpty()
                        join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                        from d in deptEmp.DefaultIfEmpty()
                        join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                        from t in teamEmp.DefaultIfEmpty()
                        where c.CreatedByEmpCode == empCode
                        select new
                        {
                            CRF = c,
                            CreatedByEmpCode = c.CreatedByEmpCode,
                            CreatedByName = e != null ? e.EmpName : null,
                            DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                            DeptHeadName = d != null ? d.EmpName : null,
                            TeamLeadEmpCode = c.TeamLeadEmpCode,
                            TeamLeadName = t != null ? t.EmpName : null
                        }).ToList();

            var crfViewModels = crfs.Select(c => new CRFViewModel
            {
                CRF = c.CRF,
                CreatedByName = c.CreatedByName ?? c.CreatedByEmpCode,
                DeptHeadName = c.DeptHeadName ?? c.DeptHeadEmpCode,
                TeamLeadName = c.TeamLeadName ?? c.TeamLeadEmpCode
            }).ToList();

            _logger.LogInformation("UserDashboard fetched {Count} CRFs for {EmpCode}", crfViewModels.Count, empCode);
            return View(crfViewModels);
        }





        // Updated DepartmentHeadDashboard action
        [Authorize(Roles = "DEPARTMENTHEAD")]
        public async Task<IActionResult> DeptHeadDashboard()
        {
            var empCode = User.Identity?.Name;
            _logger.LogInformation("DeptHeadDashboard for EmpCode: {EmpCode}", empCode ?? "null");
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in DeptHeadDashboard.");
                return RedirectToAction("Login", "Account");
            }

            var dept = _context.Credentials.FirstOrDefault(c => c.EmpCode == empCode)?.Department ?? "INFORMATION TECHNOLOGY";

            // **FIXED QUERY: Get CRFs where Department Head should take action**
            var crfs = await (from c in _context.CRFs.Include(c => c.Status)
                              join s in _context.Statuses on c.StatusId equals s.Id
                              join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                              from e in emp.DefaultIfEmpty()
                              join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                              from d in deptEmp.DefaultIfEmpty()
                              join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                              from t in teamEmp.DefaultIfEmpty()
                              where
                                // CRFs in Pending status assigned to this department head
                                (c.DepartmentHeadEmpCode == empCode && s.Name == "Pending") ||
                                // CRFs in Returned status that were previously acted on by this department head
                                (c.DeptHeadActionBy == empCode && s.Name == "Returned") ||
                                // CRFs from their department (except drafts and completed)
                                (c.Department == dept && s.Name != "Draft" && s.Name != "Live and Closed") ||
                                // CRFs they created (except drafts)
                                (c.CreatedByEmpCode == empCode && s.Name != "Draft")
                              select new
                              {
                                  CRF = c,
                                  CreatedByEmpCode = c.CreatedByEmpCode,
                                  CreatedByName = e != null ? e.EmpName : null,
                                  DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                  DeptHeadName = d != null ? d.EmpName : null,
                                  TeamLeadEmpCode = c.TeamLeadEmpCode,
                                  TeamLeadName = t != null ? t.EmpName : null,
                                  // Calculate if Department Head can take action
                                  CanTakeAction =
                                      (c.DepartmentHeadEmpCode == empCode && s.Name == "Pending") ||
                                      (c.DeptHeadActionBy == empCode && s.Name == "Returned")
                              }).ToListAsync();

            var crfViewModels = crfs.Select(c => new CRFViewModel
            {
                CRF = c.CRF,
                CreatedByName = c.CreatedByName ?? c.CreatedByEmpCode,
                DeptHeadName = c.DeptHeadName ?? c.DeptHeadEmpCode,
                TeamLeadName = c.TeamLeadName ?? c.TeamLeadEmpCode,
                // Add property to check if action button should be shown
                IsActionableByDeptHead = c.CanTakeAction
            }).ToList();

            _logger.LogInformation("DeptHeadDashboard fetched {Count} CRFs for {EmpCode}, Department: {Department}",
                crfViewModels.Count, empCode, dept);
            return View(crfViewModels);
        }



        [Authorize(Roles = "CTO")]
        public async Task<IActionResult> CtoDashboard()
        {
            var empCode = User.Identity?.Name;
            var role = _userManager.GetUserRole(empCode);
            _logger.LogInformation("CtoDashboard accessed. User.Identity.Name: {UserIdentityName}, Role: {Role}",
                empCode ?? "null", role);
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in CtoDashboard.");
                TempData["Error"] = "User not authenticated. Please log in again.";
                return RedirectToAction("Login", "Account");
            }

            var ctoCode = await GetCtoEmpCode();

            // **UPDATED QUERY: Get ALL CRFs that the CTO is involved in (including history)**
            var crfQuery = await (from c in _context.CRFs.Include(c => c.Status)
                                  join s in _context.Statuses on c.StatusId equals s.Id
                                  join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                                  from e in emp.DefaultIfEmpty()
                                  join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                                  from d in deptEmp.DefaultIfEmpty()
                                  join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                                  from t in teamEmp.DefaultIfEmpty()
                                  where
                                    // 1. CRFs that need CTO action right now
                                    ((s.Name.ToUpper() == "RECOMMENDED") ||
                                     (s.Name.ToUpper() == "PENDING" && c.DepartmentHeadEmpCode == ctoCode) ||
                                     (s.Name.ToUpper() == "RETURNED" && c.CtoAction == "Returned" && c.CtoActionBy == ctoCode)) ||
                                    // 2. CRFs that CTO has previously acted on (for history)
                                    (c.CtoActionBy == ctoCode) ||
                                    // 3. CRFs where CTO is/was the department head
                                    (c.DepartmentHeadEmpCode == ctoCode) ||
                                    // 4. CRFs created by CTO (except drafts)
                                    (c.CreatedByEmpCode == ctoCode && s.Name.ToUpper() != "DRAFT")
                                  select new
                                  {
                                      CRF = c,
                                      CreatedByEmpCode = c.CreatedByEmpCode,
                                      CreatedByName = e == null ? null : e.EmpName,
                                      DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                      DeptHeadName = d == null ? null : d.EmpName,
                                      TeamLeadEmpCode = c.TeamLeadEmpCode,
                                      TeamLeadName = t == null ? null : t.EmpName,
                                      // Determine if CTO can take action on this CRF RIGHT NOW
                                      CanTakeAction =
                                          (s.Name.ToUpper() == "RECOMMENDED") ||
                                          (s.Name.ToUpper() == "PENDING" && c.DepartmentHeadEmpCode == ctoCode) ||
                                          (s.Name.ToUpper() == "RETURNED" && c.CtoAction == "Returned" && c.CtoActionBy == ctoCode)
                                  }).ToListAsync();

            var crfViewModels = crfQuery.Select(c => new CRFViewModel
            {
                CRF = c.CRF,
                CreatedByName = c.CreatedByName ?? c.CreatedByEmpCode ?? "Unknown",
                DeptHeadName = c.DeptHeadName ?? c.DeptHeadEmpCode ?? "Not Assigned",
                TeamLeadName = c.TeamLeadName ?? c.TeamLeadEmpCode ?? "Not Assigned",
                // **FIX: Set IsDirectDepartmentHeadAction correctly**
                IsDirectDepartmentHeadAction = (c.CRF.Department == "INFORMATION TECHNOLOGY" || c.CRF.Department == "IS")
                                                && c.CRF.Status?.Name == "Pending"
                                                && c.CRF.DepartmentHeadEmpCode == ctoCode
                                                && c.CRF.DeptHeadAction == null,
                // Add property to check if action button should be shown
                IsActionableByCTO = c.CanTakeAction
            }).OrderByDescending(c => c.CRF.CreatedAt).ToList(); // Order by most recent first

            // Team Leads for assignment dropdown
            var teamLeads = await _context.Credentials
                .Where(c => c.Role.ToUpper() == "TEAMLEAD")
                .Join(_context.EmpMaster,
                    c => c.EmpCode.ToUpper(),
                    e => e.EmpCode.ToUpper(),
                    (c, e) => new EmployeeViewModel
                    {
                        EmpCode = c.EmpCode,
                        EmpName = e.EmpName,
                        Department = c.Department ?? "Not Set"
                    })
                .OrderBy(tl => tl.EmpName)
                .ToListAsync();

            ViewBag.TeamLeads = teamLeads.Count > 0 ? teamLeads : new List<EmployeeViewModel> {
        new EmployeeViewModel { EmpCode = "NONE", EmpName = "No Team Leads", Department = "N/A" }
    };

            // Set CTO departments for view logic
            var ctoDepartments = await _context.Credentials
                .Where(c => c.EmpCode == ctoCode && c.Role == "DEPARTMENTHEAD")
                .Select(c => c.Department)
                .ToListAsync();

            ViewBag.CtoDepartments = ctoDepartments;
            ViewBag.CtoEmpCode = ctoCode;

            _logger.LogInformation("CtoDashboard fetched {CRFCount} CRFs", crfViewModels.Count);
            foreach (var crf in crfViewModels)
            {
                _logger.LogInformation("CRF {CRFId}: Status={Status}, DeptHeadAction={DeptHeadAction}, CtoAction={CtoAction}, IsActionable={IsActionable}",
                    crf.CRF.CRFId, crf.CRF.Status?.Name, crf.CRF.DeptHeadAction, crf.CRF.CtoAction, crf.IsActionableByCTO);
            }

            return View(crfViewModels);
        }




        [Authorize(Roles = "TEAMLEAD")]
        public async Task<IActionResult> TeamLeadDashboard()
        {
            var empCode = User.Identity?.Name;
            var role = _userManager.GetUserRole(empCode);
            _logger.LogInformation("TeamLeadDashboard accessed. User.Identity.Name: {UserIdentityName}, Role: {Role}", empCode ?? "null", role);

            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in TeamLeadDashboard.");
                TempData["Error"] = "User not authenticated. Please log in again.";
                return RedirectToAction("Login", "Account");
            }

            var employee = await _context.Credentials
                .FirstOrDefaultAsync(c => c.EmpCode.ToUpper() == empCode.ToUpper());
            if (employee == null)
            {
                _logger.LogError("Employee record not found in Credentials for EmpCode: {EmpCode}", empCode);
                TempData["Error"] = "Employee record not found.";
                return RedirectToAction("MyDrafts");
            }

            _logger.LogInformation("Employee found: EmpCode={EmpCode}, Role={Role}, Department={Department}",
                employee.EmpCode, employee.Role, employee.Department ?? "null");

            // Check if current user has TESTER role
            var currentUserIsTester = await _context.Credentials
                .AnyAsync(c => c.EmpCode.ToUpper() == empCode.ToUpper() && c.Role.ToUpper() == "TESTER");

            // Check if current user has multiple roles
            var userRoles = await _context.Credentials
                .Where(c => c.EmpCode.ToUpper() == empCode.ToUpper())
                .Select(c => c.Role)
                .ToListAsync();

            var hasMultipleRoles = userRoles.Count > 1;
            var currentUserIsTeamLead = userRoles.Any(r => r.ToUpper() == "TEAMLEAD");

            // Get CRFs where user is assigned as tester (for dual role functionality)
            var testerAssignments = new List<TesterAssignment>();
            var testerCrfBugCounts = new Dictionary<int, int>();

            if (currentUserIsTester)
            {
                // Get CRFs where current user is assigned as tester
                testerAssignments = await _context.TesterAssignments
                    .Where(t => t.TesterEmpCode == empCode)
                    .Include(t => t.CRF)
                    .ThenInclude(c => c.Status)
                    .ToListAsync();

                // Get bug counts for these CRFs
                var testerCrfIds = testerAssignments.Select(t => t.CRFId).Distinct().ToList();
                if (testerCrfIds.Any())
                {
                    var bugCounts = await _context.BugReports
                        .Where(b => testerCrfIds.Contains(b.CRFId))
                        .GroupBy(b => b.CRFId)
                        .Select(g => new { CRFId = g.Key, Count = g.Count() })
                        .ToListAsync();
                    testerCrfBugCounts = bugCounts.ToDictionary(x => x.CRFId, x => x.Count);
                }
            }

            ViewBag.CurrentEmpCode = empCode;
            ViewBag.CurrentUserIsTester = currentUserIsTester;
            ViewBag.CurrentUserHasMultipleRoles = hasMultipleRoles;
            ViewBag.CurrentUserIsTeamLead = currentUserIsTeamLead;

            // Get developers
            var developers = await _context.Credentials
                .Where(c => c.Role.ToUpper() == "DEVELOPER")
                .Join(_context.EmpMaster,
                    c => c.EmpCode.ToUpper(),
                    e => e.EmpCode.ToUpper(),
                    (c, e) => new EmployeeViewModel
                    {
                        EmpCode = c.EmpCode,
                        EmpName = e.EmpName,
                        Department = c.Department ?? "Not Set"
                    })
                .OrderBy(x => x.EmpName)
                .ToListAsync();

            // Get testers
            var testers = await _context.Credentials
                .Where(c => c.Role.ToUpper() == "TESTER")
                .Join(_context.EmpMaster,
                    c => c.EmpCode.ToUpper(),
                    e => e.EmpCode.ToUpper(),
                    (c, e) => new EmployeeViewModel
                    {
                        EmpCode = c.EmpCode,
                        EmpName = e.EmpName,
                        Department = c.Department ?? "Not Set"
                    })
                .OrderBy(x => x.EmpName)
                .ToListAsync();

            // If current user is a tester, add them to the list if not already there
            if (currentUserIsTester && !testers.Any(t => t.EmpCode.ToUpper() == empCode.ToUpper()))
            {
                var currentUserAsTester = await _context.EmpMaster
                    .Where(e => e.EmpCode.ToUpper() == empCode.ToUpper())
                    .Select(e => new EmployeeViewModel
                    {
                        EmpCode = e.EmpCode,
                        EmpName = e.EmpName + " (You)",
                        Department = e.Department ?? "Not Set"
                    })
                    .FirstOrDefaultAsync();
                if (currentUserAsTester != null)
                {
                    testers.Insert(0, currentUserAsTester); // Add at the beginning
                }
            }

            ViewBag.Developers = developers.Count > 0 ? developers : new List<EmployeeViewModel> { new EmployeeViewModel { EmpCode = "NONE", EmpName = "No Developers", Department = "N/A" } };
            ViewBag.Testers = testers.Count > 0 ? testers : new List<EmployeeViewModel> { new EmployeeViewModel { EmpCode = "NONE", EmpName = "No Testers", Department = "N/A" } };

            _logger.LogInformation("TeamLeadDashboard fetched {DeveloperCount} Developers, {TesterCount} Testers for EmpCode: {EmpCode}. Current user is tester: {IsTester}",
                developers.Count, testers.Count, empCode, currentUserIsTester);

            if (testers.Count > 0)
            {
                _logger.LogInformation("Testers: {Testers}", string.Join(", ", testers.Select(t => $"{t.EmpName} ({t.EmpCode}, {t.Department})")));
            }

            if (developers.Count == 0 || testers.Count == 0)
            {
                TempData["Warning"] = "No developers or testers available. Please ensure the Credentials and EmpMaster tables are populated with DEVELOPER and TESTER roles.";
            }

            // Get TWO sets of CRFs:
            // 1. CRFs where user is team lead (in specific statuses)
            // 2. CRFs created by user (except drafts)
            var teamLeadCrfs = await (from c in _context.CRFs.Include(c => c.Status)
                                      join s in _context.Statuses on c.StatusId equals s.Id
                                      join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                                      from e in emp.DefaultIfEmpty()
                                      join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                                      from d in deptEmp.DefaultIfEmpty()
                                      join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                                      from t in teamEmp.DefaultIfEmpty()
                                      where c.TeamLeadEmpCode.ToUpper() == empCode.ToUpper() &&
                                            (s.Name.ToUpper() == "APPROVED" ||
                                             s.Name.ToUpper() == "DEVELOPMENT STARTED" ||
                                             s.Name.ToUpper() == "DEVELOPMENT COMPLETED" ||
                                             s.Name.ToUpper() == "BUGS FOUND" ||
                                             s.Name.ToUpper() == "BUGS FIXED" ||
                                             s.Name.ToUpper() == "UAT PENDING" ||
                                             s.Name.ToUpper() == "UAT COMPLETED" ||
                                             s.Name.ToUpper() == "READY TO RELEASE" ||
                                             s.Name.ToUpper() == "LIVE AND CLOSED")
                                      select new
                                      {
                                          CRF = c,
                                          CreatedByEmpCode = c.CreatedByEmpCode,
                                          CreatedByName = e == null ? null : e.EmpName,
                                          DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                          DeptHeadName = d == null ? null : d.EmpName,
                                          TeamLeadEmpCode = c.TeamLeadEmpCode,
                                          TeamLeadName = t == null ? null : t.EmpName,
                                          IsTeamLead = true
                                      }).ToListAsync();

            var createdCrfs = await (from c in _context.CRFs.Include(c => c.Status)
                                     join s in _context.Statuses on c.StatusId equals s.Id
                                     join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                                     from e in emp.DefaultIfEmpty()
                                     join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                                     from d in deptEmp.DefaultIfEmpty()
                                     join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                                     from t in teamEmp.DefaultIfEmpty()
                                     where c.CreatedByEmpCode == empCode && s.Name.ToUpper() != "DRAFT"
                                     select new
                                     {
                                         CRF = c,
                                         CreatedByEmpCode = c.CreatedByEmpCode,
                                         CreatedByName = e == null ? null : e.EmpName,
                                         DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                         DeptHeadName = d == null ? null : d.EmpName,
                                         TeamLeadEmpCode = c.TeamLeadEmpCode,
                                         TeamLeadName = t == null ? null : t.EmpName,
                                         IsTeamLead = false
                                     }).ToListAsync();

            // Combine both lists and remove duplicates
            var allCrfs = teamLeadCrfs.Concat(createdCrfs)
                .GroupBy(x => x.CRF.CRFId)
                .Select(g => g.First())
                .ToList();

            // Create the combined view model
            var combinedViewModels = new List<TeamLeadTesterCombinedViewModel>();

            foreach (var item in allCrfs)
            {
                var crf = item.CRF;

                // Check if user is also a tester for this CRF
                var isUserTesterForThisCRF = testerAssignments.Any(ta => ta.CRFId == crf.CRFId);

                // Get bug count for this CRF if user is tester
                var bugCount = testerCrfBugCounts.ContainsKey(crf.CRFId) ? testerCrfBugCounts[crf.CRFId] : 0;

                // Determine if user can report bugs for this CRF
                var canReportBugs = isUserTesterForThisCRF &&
                                   (crf.Status?.Name == "Development Completed" ||
                                    crf.Status?.Name == "Bugs Fixed" ||
                                    crf.Status?.Name == "UAT Pending");

                // Determine if this is a historical CRF
                var isHistorical = crf.Status?.Name == "Live and Closed";

                // Get tester assignment for this CRF if exists
                var testerAssignment = isUserTesterForThisCRF ?
                    testerAssignments.FirstOrDefault(ta => ta.CRFId == crf.CRFId) : null;

                combinedViewModels.Add(new TeamLeadTesterCombinedViewModel
                {
                    CRF = crf,
                    CreatedByName = item.CreatedByName ?? item.CreatedByEmpCode ?? "Unknown",
                    DeptHeadName = item.DeptHeadName ?? item.DeptHeadEmpCode ?? "Not Assigned",
                    TeamLeadName = item.TeamLeadName ?? item.TeamLeadEmpCode ?? "Not Assigned",
                    IsUserTesterForThisCRF = isUserTesterForThisCRF,
                    BugCount = bugCount,
                    CanReportBugs = canReportBugs,
                    IsHistorical = isHistorical,
                    TesterAssignment = testerAssignment,
                    IsCreatedByCurrentUser = item.CreatedByEmpCode == empCode,
                    IsTeamLeadForCRF = item.IsTeamLead
                });
            }

            _logger.LogInformation("TeamLeadDashboard created {CombinedCount} combined view models (TeamLead: {TeamLeadCount}, Created: {CreatedCount})",
                combinedViewModels.Count, teamLeadCrfs.Count, createdCrfs.Count);

            // ==================== SIMPLE SORTING LOGIC ====================
            // Priority 1: Most recent CRFs first (by CreatedAt)
            // Priority 2: Action-required CRFs (non-historical) will naturally be on top if they're recent

            // Simple sort: Most recent first, regardless of status
            var sortedViewModels = combinedViewModels
                .OrderByDescending(v => v.CRF.CreatedAt) // Most recent first
                .ToList();

            // If you want to prioritize action-required statuses, we can use a simple approach:
            // 1. Separate action-required and historical
            // 2. Sort action-required by most recent
            // 3. Sort historical by most recent
            // 4. Combine with action-required first

            // Alternative simple approach:
            // var actionRequired = combinedViewModels.Where(v => !v.IsHistorical).ToList();
            // var historical = combinedViewModels.Where(v => v.IsHistorical).ToList();

            // var sortedActionRequired = actionRequired.OrderByDescending(v => v.CRF.CreatedAt).ToList();
            // var sortedHistorical = historical.OrderByDescending(v => v.CRF.CreatedAt).ToList();

            // var sortedViewModels = sortedActionRequired.Concat(sortedHistorical).ToList();

            _logger.LogInformation("Sorted CRFs by CreatedAt descending. Total={Total}", sortedViewModels.Count);

            // Log the sorted order for debugging
            _logger.LogInformation("Top 10 CRFs after sorting (most recent first):");
            for (int i = 0; i < Math.Min(10, sortedViewModels.Count); i++)
            {
                var crf = sortedViewModels[i];
                _logger.LogInformation("  #{Index}: CRF-{CrfId} - {Name} - Status: {Status} - Created: {CreatedAt} - Historical: {IsHistorical}",
                    i + 1, crf.CRF.CRFId, crf.CRF.Name, crf.CRF.Status?.Name, crf.CRF.CreatedAt, crf.IsHistorical);
            }
            // ==================== END SORTING LOGIC ====================

            return View(sortedViewModels);
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GenerateExcelReport(int crfId)
        {
            _logger.LogInformation("Generating Excel report for CRF {CRFId}", crfId);

            try
            {
                #region 1. Data loading (identical to your original)
                var crf = await _context.CRFs
                    .Include(c => c.Status)
                    .Include(c => c.ReviewRemarks)
                    .Include(c => c.Attachments)
                    .Include(c => c.DeveloperAssignments)
                    .Include(c => c.TesterAssignments)
                    .FirstOrDefaultAsync(c => c.CRFId == crfId);

                if (crf == null)
                {
                    _logger.LogError("CRF {CRFId} not found", crfId);
                    TempData["Error"] = "CRF not found.";
                    return RedirectToAction("Details", new { id = crfId });
                }

                var empCode = User.Identity?.Name;
                bool isAuth = await _context.CRFs.AnyAsync(c => c.CRFId == crfId && c.CreatedByEmpCode == empCode) ||
                              await _context.CRFs.AnyAsync(c => c.CRFId == crfId && c.DepartmentHeadEmpCode == empCode) ||
                              await _context.CRFs.AnyAsync(c => c.CRFId == crfId && c.TeamLeadEmpCode == empCode) ||
                              await _context.DeveloperAssignments.AnyAsync(d => d.CRFId == crfId && d.DeveloperEmpCode == empCode) ||
                              await _context.TesterAssignments.AnyAsync(t => t.CRFId == crfId && t.TesterEmpCode == empCode) ||
                              User.IsInRole("CTO") || User.IsInRole("ADMIN");

                if (!isAuth)
                {
                    _logger.LogError("User {EmpCode} not authorised for CRF {CRFId}", empCode, crfId);
                    TempData["Error"] = "You are not authorised to generate reports for this CRF.";
                    return RedirectToAction("Details", new { id = crfId });
                }

                var createdByEmp = await _context.EmpMaster.FirstOrDefaultAsync(e => e.EmpCode == crf.CreatedByEmpCode);
                var deptHeadEmp = await _context.EmpMaster.FirstOrDefaultAsync(e => e.EmpCode == crf.DepartmentHeadEmpCode);
                var teamLeadEmp = await _context.EmpMaster.FirstOrDefaultAsync(e => e.EmpCode == crf.TeamLeadEmpCode);

                var devAssignments = await _context.DeveloperAssignments
                    .Where(d => d.CRFId == crfId)
                    .Join(_context.EmpMaster, d => d.DeveloperEmpCode, e => e.EmpCode, (d, e) => new { d, e.EmpName })
                    .ToListAsync();

                var testAssignments = await _context.TesterAssignments
                    .Where(t => t.CRFId == crfId)
                    .Join(_context.EmpMaster, t => t.TesterEmpCode, e => e.EmpCode, (t, e) => new { t, e.EmpName })
                    .ToListAsync();

                var auditLogs = await _context.AuditLogs
                    .Where(a => a.CrfId == crfId)
                    .OrderBy(a => a.ActionDate)
                    .ToListAsync();
                #endregion

                #region 2. Workbook & theme
                using var wb = new XLWorkbook();
                var ws = wb.Worksheets.Add("CRF Report");
                ws.Style.Font.SetFontName("Segoe UI").Font.SetFontSize(10); // modern body font

                // ------ colour palette ------
                var navy = XLColor.FromHtml("#0B1F3B");      // section bar
                var ice = XLColor.FromHtml("#E3EFFB");      // header back
                var graphite = XLColor.FromHtml("#F3F5F7");      // zebra 1
                var white = XLColor.White;                    // zebra 2
                var accent = XLColor.FromHtml("#2E75B6");      // key links
                var border = XLColor.FromHtml("#CFD8E5");      // grid lines
                #endregion

                #region 3. Title block  (A1:L3 merged)
                ws.Range("A1:L3").Merge().Value = $"CRF-{crf.CRFId}  –  {crf.Name}";
                ws.Range("A1:L3").Style
                  .Font.SetFontSize(18).Font.SetBold().Font.SetFontColor(white)
                  .Fill.SetBackgroundColor(navy)
                  .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                  .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                ws.Row(1).Height = 50;
                #endregion

                int row = 5; // leave blank row after title

                #region 4. Executive Summary  (2-column creative layout)
                row = AddSectionBar(ws, row, "Executive Summary", navy, white);

                var kv = new (string Label, string Value)[]
                {
            ("CRF ID",$"CRF-{crf.CRFId}"),
            ("Status",crf.Status?.Name),
            ("Priority",crf.Priority),
            ("Progress",CalcProgress(crf.Status?.Name))
                };

                for (int i = 0; i < kv.Length; i += 2)
                {
                    // left pair
                    ws.Cell(row, 1).Value = kv[i].Label + ":";
                    ws.Range(row, 2, row, 5).Merge().Value = kv[i].Value;
                    // right pair
                    if (i + 1 < kv.Length)
                    {
                        ws.Cell(row, 7).Value = kv[i + 1].Label + ":";
                        ws.Range(row, 8, row, 12).Merge().Value = kv[i + 1].Value;
                    }
                    // styling
                    StyleKeyValueCreative(ws, row, 1, 5, i % 4 == 0 ? graphite : white, border);
                    StyleKeyValueCreative(ws, row, 7, 12, i % 4 == 0 ? graphite : white, border);
                    row++;
                }
                row++;
                #endregion

                #region 5. Basic Information
                row = AddSectionBar(ws, row, "Basic Information", navy, white);

                var basic = new (string Label, string Value)[]
                {
            ("Name", crf.Name),
            ("Type", crf.Type),
            ("Department", crf.Department),
            ("Created By", createdByEmp?.EmpName ?? crf.CreatedByEmpCode),
            ("Description", crf.Description)
                };

                foreach (var b in basic)
                {
                    ws.Cell(row, 1).Value = b.Label + ":";
                    ws.Range(row, 2, row, 12).Merge().Value = b.Value;
                    if (b.Label == "Description") ws.Row(row).Height = 80;
                    StyleKeyValueCreative(ws, row, 1, 12, row % 2 == 0 ? graphite : white, border);
                    row++;
                }
                row++;
                #endregion

                #region 6. Timeline & Milestones  (table)
                row = AddSectionBar(ws, row, "Timeline & Milestones", navy, white);
                AddTableHeaders(ws, row, new[] { "Milestone", "Planned", "Actual", "Status", "Responsible", "Duration" }, ice, border);
                row++;

                var milestones = BuildMilestones(crf, createdByEmp, deptHeadEmp, teamLeadEmp);
                for (int i = 0; i < milestones.Count; i++)
                {
                    var m = milestones[i];
                    ws.Cell(row, 1).Value = m.Milestone;
                    ws.Cell(row, 2).Value = m.Planned;
                    ws.Cell(row, 3).Value = m.Actual;
                    ws.Cell(row, 4).Value = m.Status;
                    ws.Cell(row, 5).Value = m.Responsible;
                    ws.Cell(row, 6).Value = m.Duration;

                    for (int c = 1; c <= 6; c++)
                    {
                        var cell = ws.Cell(row, c);
                        cell.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(border);
                        if (c == 4) cell.Style.Font.SetFontColor(StatusColour(m.Status));
                    }
                    // blank right side
                    ws.Range(row, 7, row, 12).Merge().Style.Border.SetOutsideBorder(XLBorderStyleValues.None);
                    row++;
                }
                row++;
                #endregion

                #region 7. Team Assignments
                row = AddSectionBar(ws, row, "Team Assignments", navy, white);

                var kp = new (string Role, string Name, string Action, DateTime? Date)[]
                {
            ("Department Head", deptHeadEmp?.EmpName ?? crf.DepartmentHeadEmpCode, crf.DeptHeadAction, crf.DeptHeadActionAt),
            ("CTO", "CTO", crf.CtoAction, crf.CtoActionAt),
            ("Team Lead", teamLeadEmp?.EmpName ?? crf.TeamLeadEmpCode, null, null)
                };
                foreach (var p in kp)
                {
                    ws.Cell(row, 1).Value = p.Role + ":";
                    ws.Range(row, 2, row, 12).Merge().Value = $"{p.Name}{(p.Date.HasValue ? $"  –  {p.Action} on {p.Date:dd-MMM-yyyy}" : "")}";
                    StyleKeyValueCreative(ws, row, 1, 12, row % 2 == 0 ? graphite : white, border);
                    row++;
                }
                if (devAssignments.Any())
                {
                    ws.Cell(row, 1).Value = "Developers:";
                    ws.Range(row, 2, row, 12).Merge().Value = string.Join(", ", devAssignments.Select(d => d.EmpName));
                    StyleKeyValueCreative(ws, row, 1, 12, row % 2 == 0 ? graphite : white, border);
                    row++;
                }
                if (testAssignments.Any())
                {
                    ws.Cell(row, 1).Value = "Testers:";
                    ws.Range(row, 2, row, 12).Merge().Value = string.Join(", ", testAssignments.Select(t => t.EmpName));
                    StyleKeyValueCreative(ws, row, 1, 12, row % 2 == 0 ? graphite : white, border);
                    row++;
                }
                row++;
                #endregion

                #region 8. Optional blocks (Attachments, Remarks, Audit)
                if (crf.Attachments?.Any() == true)
                {
                    row = AddSectionBar(ws, row, "Attachments", navy, white);
                    AddTableHeaders(ws, row, new[] { "File Name", "Type", "Size", "Uploaded By", "Upload Date" }, ice, border);
                    row++;
                    foreach (var a in crf.Attachments.OrderBy(x => x.UploadedAt))
                    {
                        var uploader = await _context.EmpMaster.FirstOrDefaultAsync(e => e.EmpCode == a.UploadedByEmpCode);
                        ws.Cell(row, 1).Value = a.FileName;
                        ws.Cell(row, 2).Value = a.FileType;
                        ws.Cell(row, 3).Value = FormatFileSize(a.FileSize);
                        ws.Cell(row, 4).Value = uploader?.EmpName ?? a.UploadedByEmpCode;
                        ws.Cell(row, 5).Value = a.UploadedAt.ToString("dd-MMM-yyyy HH:mm");
                        for (int c = 1; c <= 5; c++)
                            ws.Cell(row, c).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(border);
                        ws.Range(row, 6, row, 12).Merge().Style.Border.SetOutsideBorder(XLBorderStyleValues.None);
                        row++;
                    }
                    row++;
                }

                if (!string.IsNullOrWhiteSpace(crf.Remarks) || (crf.ReviewRemarks?.Any() == true))
                {
                    row = AddSectionBar(ws, row, "Remarks & Comments", navy, white);
                    if (!string.IsNullOrWhiteSpace(crf.Remarks))
                    {
                        ws.Cell(row, 1).Value = "Initial:";
                        ws.Range(row, 2, row, 12).Merge().Value = crf.Remarks;
                        ws.Row(row).Height = 60;
                        StyleKeyValueCreative(ws, row, 1, 12, graphite, border);
                        row++;
                    }
                    if (crf.ReviewRemarks?.Any() == true)
                    {
                        foreach (var r in crf.ReviewRemarks.OrderBy(x => x.CreatedAt))
                        {
                            var author = await _context.EmpMaster.FirstOrDefaultAsync(e => e.EmpCode == r.EmpCode);
                            ws.Cell(row, 1).Value = (author?.EmpName ?? r.EmpCode) + $"  ({r.CreatedAt:dd-MMM-yyyy HH:mm})";
                            ws.Range(row, 1, row, 12).Merge();
                            ws.Cell(row, 1).Style.Font.SetBold().Font.SetFontSize(9);
                            row++;
                            ws.Cell(row, 2).Value = r.RemarkText;
                            ws.Range(row, 2, row, 12).Merge();
                            ws.Row(row).Height = 50;
                            StyleKeyValueCreative(ws, row, 2, 12, white, border);
                            row++;
                        }
                    }
                    row++;
                }

                if (auditLogs.Any())
                {
                    row = AddSectionBar(ws, row, "Audit Trail", navy, white);
                    AddTableHeaders(ws, row, new[] { "Date & Time", "Action", "User" }, ice, border);
                    row++;
                    foreach (var a in auditLogs)
                    {
                        ws.Cell(row, 1).Value = a.ActionDate.ToString("dd-MMM-yyyy HH:mm");
                        ws.Cell(row, 2).Value = a.Action;
                        ws.Cell(row, 3).Value = a.EmpCode;
                        for (int c = 1; c <= 3; c++)
                            ws.Cell(row, c).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(border)
                                                 .Font.SetFontSize(9);
                        ws.Range(row, 4, row, 12).Merge().Style.Border.SetOutsideBorder(XLBorderStyleValues.None);
                        row++;
                    }
                    row++;
                }
                #endregion

                #region 9. Final polish
                // cap column width for print
                for (int c = 1; c <= 12; c++)
                {
                    ws.Column(c).AdjustToContents();
                    if (ws.Column(c).Width > 50) ws.Column(c).Width = 50;
                }
                // thin outer border
                var used = ws.Range(ws.FirstCellUsed(), ws.LastCellUsed());
                used.Style.Border.SetOutsideBorder(XLBorderStyleValues.Medium).Border.SetOutsideBorderColor(XLColor.FromHtml("#0B1F3B"));

                // footer
                row += 2;
                ws.Range($"A{row}:L{row}").Merge().Value = $"Generated {DateTime.Now:dd-MMM-yyyy HH:mm} by {User.Identity?.Name} – CRF Tracker";
                ws.Cell($"A{row}").Style.Font.SetItalic(true).Font.SetFontSize(9).Font.SetFontColor(XLColor.Gray)
                       .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

                wb.Properties.Title = $"CRF-{crf.CRFId} CRF Report";
                wb.Properties.Author = "CRF Tracker";
                wb.Properties.Company = "MAHOFIN";
                #endregion

                #region 10. Return file
                await LogAudit(crfId, "Generated Excel Report", User.Identity?.Name ?? "System");
                using var ms = new MemoryStream();
                wb.SaveAs(ms);
                return File(ms.ToArray(),
                            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                            $"CRF-{crf.CRFId}_CRF_Report_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
                #endregion
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Excel report failed for CRF {CRFId}", crfId);
                TempData["Error"] = "Report generation failed.";
                return RedirectToAction("Details", new { id = crfId });
            }
        }

        /* --------------------  NEW STYLING HELPERS  -------------------- */
        private int AddSectionBar(IXLWorksheet ws, int row, string title, XLColor back, XLColor fore)
        {
            ws.Range($"A{row}:L{row}").Merge().Value = title;
            ws.Range($"A{row}:L{row}").Style
              .Font.SetFontSize(16).Font.SetBold().Font.SetFontColor(fore)
              .Fill.SetBackgroundColor(back)
              .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
              .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            ws.Row(row).Height = 36;
            return row + 2; // blank row underneath
        }

        private void StyleKeyValueCreative(IXLWorksheet ws, int row, int startCol, int endCol, XLColor fill, XLColor borderColour)
        {
            var rng = ws.Range(ws.Cell(row, startCol), ws.Cell(row, endCol));
            rng.Style.Fill.SetBackgroundColor(fill);
            rng.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(borderColour);
            rng.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            rng.Style.Alignment.SetWrapText(true);
            ws.Row(row).Height = 30;
        }

        private void AddTableHeaders(IXLWorksheet ws, int row, string[] headers, XLColor back, XLColor borderColour)
        {
            for (int i = 0; i < headers.Length; i++)
            {
                ws.Cell(row, i + 1).Value = headers[i];
                ws.Cell(row, i + 1).Style
                  .Font.SetBold().Font.SetFontSize(12)
                  .Fill.SetBackgroundColor(back)
                  .Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(borderColour);
            }
        }

        /* --------------------  DATA HELPERS (unchanged logic)  -------------------- */
        private string CalcProgress(string status) => (status ?? "").ToLower() switch
        {
            "draft" => "10 %",
            "pending" or "returned" => "25 %",
            "recommended" => "40 %",
            "approved" => "50 %",
            "development started" => "60 %",
            "development completed" => "70 %",
            "bugs found" => "65 %",
            "bugs fixed" => "75 %",
            "uat pending" => "80 %",
            "uat completed" => "90 %",
            "ready to release" => "95 %",
            "live and closed" => "100 %",
            _ => ""
        };

        private XLColor StatusColour(string status) => (status ?? "").ToLower() switch
        {
            "completed" or "approved" or "live and closed" or "recommended" => XLColor.FromHtml("#2E7D32"),
            "rejected" => XLColor.FromHtml("#C62828"),
            "returned" or "pending" or "bugs found" => XLColor.FromHtml("#F9A825"),
            _ => XLColor.FromHtml("#222222")
        };

        private List<MilestoneRow> BuildMilestones(CRF crf, EmpMaster created, EmpMaster dept, EmpMaster lead)
        {
            return new List<MilestoneRow>
    {
        new("Request Created", crf.RequestedDate, crf.CreatedAt, "Completed", created?.EmpName ?? crf.CreatedByEmpCode, ""),
        new("Department Review", crf.RequestedDate.AddDays(2), crf.DeptHeadActionAt, ActionStatus(crf.DeptHeadAction), dept?.EmpName ?? crf.DepartmentHeadEmpCode, Duration(crf.CreatedAt, crf.DeptHeadActionAt)),
        new("CTO Approval", crf.RequestedDate.AddDays(3), crf.CtoActionAt, ActionStatus(crf.CtoAction), "CTO", Duration(crf.DeptHeadActionAt, crf.CtoActionAt)),
        new("Development Start", crf.TargetDevelopmentEndDate?.AddDays(-14), crf.DevelopmentStartDate, crf.DevelopmentStartDate.HasValue ? "Completed" : "Pending", lead?.EmpName ?? crf.TeamLeadEmpCode, ""),
        new("Development Completion", crf.TargetDevelopmentEndDate, crf.DevelopmentCompletedDate, crf.DevelopmentCompletedDate.HasValue ? "Completed" : DevStatus(crf.Status?.Name), "Dev Team", Duration(crf.DevelopmentStartDate, crf.DevelopmentCompletedDate)),
        new("UAT Completion", crf.TargetLiveAndClosedDate?.AddDays(-7), crf.UatCompletedDate, crf.UatCompletedDate.HasValue ? "Completed" : TestStatus(crf.Status?.Name), "QA Team", Duration(crf.DevelopmentCompletedDate, crf.UatCompletedDate)),
        new("Live Deployment", crf.TargetLiveAndClosedDate, crf.LiveAndClosedDate, crf.LiveAndClosedDate.HasValue ? "Completed" : "Pending", "Release Team", Duration(crf.UatCompletedDate, crf.LiveAndClosedDate))
    };
        }

        private record MilestoneRow(string Milestone, DateTime? Planned, DateTime? Actual, string Status, string Responsible, string Duration);

        private string ActionStatus(string a) => (a ?? "").ToLower() switch
        {
            "approved" or "recommended" => "Completed",
            "rejected" => "Rejected",
            "returned" => "Returned",
            _ => "Pending"
        };

        private string DevStatus(string s) => (s ?? "").ToLower() switch
        {
            "development started" => "In Progress",
            "bugs found" => "Bugs Found",
            "bugs fixed" => "Bugs Fixed",
            _ => "Pending"
        };

        private string TestStatus(string s) => (s ?? "").ToLower() switch
        {
            "uat pending" => "In Progress",
            "uat completed" => "Completed",
            "ready to release" => "Ready",
            _ => "Pending"
        };

        private string Duration(DateTime? s, DateTime? e)
        {
            if (!s.HasValue || !e.HasValue) return "";
            var d = e.Value - s.Value;
            return $"{d.Days} d";
        }

        private string FormatFileSize(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB" };
            int order = 0; double len = bytes;
            while (len >= 1024 && order < sizes.Length - 1) { order++; len /= 1024; }
            return $"{len:0.##} {sizes[order]}";
        }









        // Updated DeveloperDashboard action - Includes CRFs created by developer
        [Authorize(Roles = "DEVELOPER")]
        public async Task<IActionResult> DeveloperDashboard()
        {
            var empCode = User.Identity?.Name;
            _logger.LogInformation("DeveloperDashboard for EmpCode: {EmpCode}", empCode ?? "null");
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in DeveloperDashboard.");
                return RedirectToAction("Login", "Account");
            }

            // Get TWO sets of CRFs:
            // 1. CRFs assigned to this developer as a developer (any status)
            // 2. CRFs created by this developer (all statuses except Draft)
            var assignments = await (from da in _context.DeveloperAssignments
                                     join c in _context.CRFs.Include(c => c.Status) on da.CRFId equals c.CRFId
                                     join s in _context.Statuses on c.StatusId equals s.Id
                                     join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                                     from e in emp.DefaultIfEmpty()
                                     join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                                     from d in deptEmp.DefaultIfEmpty()
                                     join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                                     from t in teamEmp.DefaultIfEmpty()
                                     where da.DeveloperEmpCode == empCode
                                     select new
                                     {
                                         Assignment = da,
                                         CRF = c,
                                         CreatedByEmpCode = c.CreatedByEmpCode,
                                         CreatedByName = e != null ? e.EmpName : null,
                                         DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                         DeptHeadName = d != null ? d.EmpName : null,
                                         TeamLeadEmpCode = c.TeamLeadEmpCode,
                                         TeamLeadName = t != null ? t.EmpName : null,
                                         IsAssigned = true
                                     }).ToListAsync();

            // Get CRFs created by this developer (except drafts)
            var createdCrfs = await (from c in _context.CRFs.Include(c => c.Status)
                                     join s in _context.Statuses on c.StatusId equals s.Id
                                     join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                                     from e in emp.DefaultIfEmpty()
                                     join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                                     from d in deptEmp.DefaultIfEmpty()
                                     join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                                     from t in teamEmp.DefaultIfEmpty()
                                     where c.CreatedByEmpCode == empCode && s.Name != "Draft"
                                     select new
                                     {
                                         Assignment = (DeveloperAssignment)null,
                                         CRF = c,
                                         CreatedByEmpCode = c.CreatedByEmpCode,
                                         CreatedByName = e != null ? e.EmpName : null,
                                         DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                         DeptHeadName = d != null ? d.EmpName : null,
                                         TeamLeadEmpCode = c.TeamLeadEmpCode,
                                         TeamLeadName = t != null ? t.EmpName : null,
                                         IsAssigned = false
                                     }).ToListAsync();

            // Combine both lists and remove duplicates (if a CRF is both assigned and created by same user)
            var allCrfs = assignments.Concat(createdCrfs)
                .GroupBy(x => x.CRF.CRFId)
                .Select(g => g.First()) // Take first occurrence (assigned takes precedence)
                .ToList();

            // Get bug counts for each CRF
            var crfIds = allCrfs.Select(a => a.CRF.CRFId).ToList();
            var bugCounts = await _context.BugReports
                .Where(b => crfIds.Contains(b.CRFId))
                .GroupBy(b => b.CRFId)
                .Select(g => new { CRFId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CRFId, x => x.Count);

            var assignmentViewModels = allCrfs.Select(a => new AssignmentViewModel
            {
                Assignment = a.Assignment,
                CRF = a.CRF,
                CreatedByName = a.CreatedByName ?? a.CreatedByEmpCode,
                DeptHeadName = a.DeptHeadName ?? a.DeptHeadEmpCode,
                TeamLeadName = a.TeamLeadName ?? a.TeamLeadEmpCode,
                BugCount = bugCounts.ContainsKey(a.CRF.CRFId) ? bugCounts[a.CRF.CRFId] : 0,
                IsCreatedByCurrentUser = a.CreatedByEmpCode == empCode,
                IsAssigned = a.IsAssigned
            }).ToList();

            _logger.LogInformation("DeveloperDashboard fetched {Count} CRFs (Assigned: {AssignedCount}, Created: {CreatedCount}) for {EmpCode}",
                assignmentViewModels.Count, assignments.Count, createdCrfs.Count, empCode);
            return View(assignmentViewModels);
        }









       


        // Updated TesterDashboard action - Includes CRFs created by tester
        [Authorize(Roles = "TESTER")]
        public async Task<IActionResult> TesterDashboard()
        {
            var empCode = User.Identity?.Name;
            _logger.LogInformation("TesterDashboard for EmpCode: {EmpCode}", empCode ?? "null");
            if (string.IsNullOrEmpty(empCode))
            {
                _logger.LogError("User.Identity.Name is null in TesterDashboard.");
                return RedirectToAction("Login", "Account");
            }

            // Get TWO sets of CRFs:
            // 1. CRFs assigned to this tester (any status)
            // 2. CRFs created by this tester (all statuses except Draft)
            var assignments = await (from ta in _context.TesterAssignments
                                     join c in _context.CRFs.Include(c => c.Status) on ta.CRFId equals c.CRFId
                                     join s in _context.Statuses on c.StatusId equals s.Id
                                     join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                                     from e in emp.DefaultIfEmpty()
                                     join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                                     from d in deptEmp.DefaultIfEmpty()
                                     join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                                     from t in teamEmp.DefaultIfEmpty()
                                     where ta.TesterEmpCode == empCode
                                     select new
                                     {
                                         Assignment = ta,
                                         CRF = c,
                                         CreatedByEmpCode = c.CreatedByEmpCode,
                                         CreatedByName = e != null ? e.EmpName : null,
                                         DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                         DeptHeadName = d != null ? d.EmpName : null,
                                         TeamLeadEmpCode = c.TeamLeadEmpCode,
                                         TeamLeadName = t != null ? t.EmpName : null,
                                         IsAssigned = true
                                     }).ToListAsync();

            // Get CRFs created by this tester (except drafts)
            var createdCrfs = await (from c in _context.CRFs.Include(c => c.Status)
                                     join s in _context.Statuses on c.StatusId equals s.Id
                                     join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                                     from e in emp.DefaultIfEmpty()
                                     join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                                     from d in deptEmp.DefaultIfEmpty()
                                     join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                                     from t in teamEmp.DefaultIfEmpty()
                                     where c.CreatedByEmpCode == empCode && s.Name != "Draft"
                                     select new
                                     {
                                         Assignment = (TesterAssignment)null,
                                         CRF = c,
                                         CreatedByEmpCode = c.CreatedByEmpCode,
                                         CreatedByName = e != null ? e.EmpName : null,
                                         DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                                         DeptHeadName = d != null ? d.EmpName : null,
                                         TeamLeadEmpCode = c.TeamLeadEmpCode,
                                         TeamLeadName = t != null ? t.EmpName : null,
                                         IsAssigned = false
                                     }).ToListAsync();

            // Combine both lists and remove duplicates
            var allCrfs = assignments.Concat(createdCrfs)
                .GroupBy(x => x.CRF.CRFId)
                .Select(g => g.First()) // Take first occurrence (assigned takes precedence)
                .ToList();

            // Get bug counts for each CRF
            var crfIds = allCrfs.Select(a => a.CRF.CRFId).Distinct().ToList();
            var bugCounts = new Dictionary<int, int>();

            if (crfIds.Any())
            {
                var counts = await _context.BugReports
                    .Where(b => crfIds.Contains(b.CRFId))
                    .GroupBy(b => b.CRFId)
                    .Select(g => new { CRFId = g.Key, Count = g.Count() })
                    .ToListAsync();

                bugCounts = counts.ToDictionary(x => x.CRFId, x => x.Count);
            }

            var assignmentViewModels = allCrfs.Select(a => new AssignmentViewModel
            {
                Assignment = a.Assignment,
                CRF = a.CRF,
                CreatedByName = a.CreatedByName ?? a.CreatedByEmpCode,
                DeptHeadName = a.DeptHeadName ?? a.DeptHeadEmpCode,
                TeamLeadName = a.TeamLeadName ?? a.TeamLeadEmpCode,
                BugCount = bugCounts.ContainsKey(a.CRF.CRFId) ? bugCounts[a.CRF.CRFId] : 0,
                IsCreatedByCurrentUser = a.CreatedByEmpCode == empCode,
                IsAssigned = a.IsAssigned
            }).ToList();

            _logger.LogInformation("TesterDashboard fetched {Count} CRFs (Assigned: {AssignedCount}, Created: {CreatedCount}) for {EmpCode}",
                assignmentViewModels.Count, assignments.Count, createdCrfs.Count, empCode);
            return View(assignmentViewModels);
        }


       

        [Authorize(Roles = "ADMIN")]
        public IActionResult AdminDashboard()
        {
            var empCode = User.Identity?.Name;
            _logger.LogInformation("AdminDashboard for EmpCode: {EmpCode}", empCode ?? "null");

            var crfs = (from c in _context.CRFs.Include(c => c.Status)
                        join s in _context.Statuses on c.StatusId equals s.Id
                        join e in _context.EmpMaster on c.CreatedByEmpCode equals e.EmpCode into emp
                        from e in emp.DefaultIfEmpty()
                        join d in _context.EmpMaster on c.DepartmentHeadEmpCode equals d.EmpCode into deptEmp
                        from d in deptEmp.DefaultIfEmpty()
                        join t in _context.EmpMaster on c.TeamLeadEmpCode equals t.EmpCode into teamEmp
                        from t in teamEmp.DefaultIfEmpty()
                        select new
                        {
                            CRF = c,
                            CreatedByEmpCode = c.CreatedByEmpCode,
                            CreatedByName = e != null ? e.EmpName : null,
                            DeptHeadEmpCode = c.DepartmentHeadEmpCode,
                            DeptHeadName = d != null ? d.EmpName : null,
                            TeamLeadEmpCode = c.TeamLeadEmpCode,
                            TeamLeadName = t != null ? t.EmpName : null
                        }).ToList();

            var crfViewModels = crfs.Select(c => new CRFViewModel
            {
                CRF = c.CRF,
                CreatedByName = c.CreatedByName ?? c.CreatedByEmpCode,
                DeptHeadName = c.DeptHeadName ?? c.DeptHeadEmpCode,
                TeamLeadName = c.TeamLeadName ?? c.TeamLeadEmpCode
            }).ToList();

            _logger.LogInformation("AdminDashboard fetched {Count} CRFs", crfViewModels.Count);
            return View(crfViewModels);
        }







      

        [HttpGet]
        [Authorize(Roles = "TESTER,TEAMLEAD")] // Updated to allow TEAMLEAD too
        public IActionResult ReportBugs(int crfId)
        {
            ViewBag.CRFId = crfId;
            return PartialView("_ReportBugs");
        }

      


        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TESTER,TEAMLEAD")]
        public async Task<IActionResult> SubmitSingleBug([FromForm] int crfId, [FromForm] string bugTitle,
    [FromForm] string bugDescription, [FromForm] string severity, [FromForm] bool foundDuringUAT = false)
        {
            var empCode = User.Identity?.Name;
            var userRole = _userManager.GetUserRole(empCode);

            if (string.IsNullOrEmpty(empCode))
            {
                return Json(new { success = false, message = "User not authenticated." });
            }

            try
            {
                _logger.LogInformation("SubmitSingleBug called for CRF {CRFId} by {EmpCode}, UAT: {FoundDuringUAT}",
                    crfId, empCode, foundDuringUAT);

                // Verify CRF exists
                var crf = await _context.CRFs.FindAsync(crfId);
                if (crf == null)
                {
                    return Json(new { success = false, message = "CRF not found." });
                }

                // Check if user is assigned as tester OR is the Team Lead for this CRF
                var isAssignedAsTester = await _context.TesterAssignments
                    .AnyAsync(t => t.CRFId == crfId && t.TesterEmpCode == empCode);

                var isTeamLeadForCRF = await _context.CRFs
                    .AnyAsync(c => c.CRFId == crfId && c.TeamLeadEmpCode == empCode);

                // Allow if user is either assigned as tester OR is the Team Lead for this CRF (dual role scenario)
                if (!isAssignedAsTester && !isTeamLeadForCRF)
                {
                    return Json(new { success = false, message = "You are not assigned to this CRF." });
                }

                // Create bug report
                var bugReport = new BugReport
                {
                    CRFId = crfId,
                    BugTitle = bugTitle.Trim(),
                    BugDescription = bugDescription.Trim(),
                    Severity = severity,
                    Status = "Open",
                    ReportedByEmpCode = empCode,
                    ReportedAt = DateTime.Now,
                    FoundDuringUAT = foundDuringUAT
                };

                _context.BugReports.Add(bugReport);

                // Update CRF status to Bugs Found
                crf.StatusId = GetStatusId("Bugs Found");

                await _context.SaveChangesAsync();

                var auditAction = foundDuringUAT
                    ? "Reported UAT Bug"
                    : "Reported Bug";

                await LogAudit(crfId, auditAction, empCode);

                _logger.LogInformation("Successfully reported bug for CRF {CRFId} by {EmpCode} (UAT: {FoundDuringUAT})",
                    crfId, empCode, foundDuringUAT);

                return Json(new { success = true, message = "Bug reported successfully!" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reporting bug for CRF {CRFId}", crfId);
                return Json(new { success = false, message = $"An error occurred: {ex.Message}" });
            }
        }






        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "TESTER,TEAMLEAD")]
        [Route("CRF/SubmitMultipleBugs")] // Explicit route added
        public async Task<IActionResult> SubmitMultipleBugs(
    [FromForm] int crfId,
    [FromForm] List<string> bugTitles,
    [FromForm] List<string> bugDescriptions,
    [FromForm] List<string> severities,
    [FromForm] string remarks,
    [FromForm] bool foundDuringUAT = false,
    [FromForm] List<IFormFile> attachments_0 = null,
    [FromForm] List<IFormFile> attachments_1 = null,
    [FromForm] List<IFormFile> attachments_2 = null,
    [FromForm] List<IFormFile> attachments_3 = null,
    [FromForm] List<IFormFile> attachments_4 = null)
        {
            var empCode = User.Identity?.Name;
            var userRole = _userManager.GetUserRole(empCode);

            try
            {
                // Check if user is assigned as tester for this CRF OR is the Team Lead for this CRF
                var isAssignedAsTester = await _context.TesterAssignments
                    .AnyAsync(t => t.CRFId == crfId && t.TesterEmpCode == empCode);

                var isTeamLeadForCRF = await _context.CRFs
                    .AnyAsync(c => c.CRFId == crfId && c.TeamLeadEmpCode == empCode);

                // Allow if user is either assigned as tester OR is the Team Lead for this CRF (dual role scenario)
                if (!isAssignedAsTester && !isTeamLeadForCRF)
                {
                    _logger.LogError("Unauthorized bug submission for CRF {CRFId} by {EmpCode}", crfId, empCode);
                    return Json(new { success = false, message = "You are not assigned to this CRF." });
                }

                var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == crfId);
                if (crf == null)
                {
                    _logger.LogError("CRF {CRFId} not found for bug submission.", crfId);
                    return Json(new { success = false, message = "CRF not found." });
                }

                // Validate bug data
                if (bugTitles == null || bugDescriptions == null || severities == null ||
                    !bugTitles.Any() || !bugDescriptions.Any() || !severities.Any())
                {
                    return Json(new { success = false, message = "Please add at least one bug with all required fields." });
                }

                // Start transaction
                using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    // Create bug reports
                    for (int i = 0; i < bugTitles.Count; i++)
                    {
                        if (string.IsNullOrWhiteSpace(bugTitles[i]) || string.IsNullOrWhiteSpace(bugDescriptions[i]))
                            continue;

                        // Create bug report
                        var bugReport = new BugReport
                        {
                            CRFId = crfId,
                            BugTitle = bugTitles[i].Trim(),
                            BugDescription = bugDescriptions[i].Trim(),
                            Severity = severities[i],
                            Status = "Open",
                            ReportedByEmpCode = empCode,
                            ReportedAt = DateTime.Now,
                            FoundDuringUAT = foundDuringUAT
                        };

                        _context.BugReports.Add(bugReport);
                        await _context.SaveChangesAsync(); // Save to get Id

                        // Handle attachments for this bug
                        var attachmentsParamName = $"attachments_{i}";
                        var attachments = HttpContext.Request.Form.Files.Where(f => f.Name.Contains(attachmentsParamName)).ToList();

                        if (attachments.Any())
                        {
                            await SaveBugAttachments(attachments, bugReport.Id, empCode);
                        }
                    }

                    // Update CRF status to Bugs Found
                    crf.StatusId = GetStatusId("Bugs Found");

                    // Save remarks if provided
                    if (!string.IsNullOrWhiteSpace(remarks))
                    {
                        var remarkText = foundDuringUAT
                            ? $"UAT Bug Report Remarks: {remarks.Trim()}"
                            : $"Bug Report Remarks: {remarks.Trim()}";

                        var remark = new Remark
                        {
                            CRFId = crfId,
                            EmpCode = empCode,
                            RemarkText = remarkText,
                            CreatedAt = DateTime.Now
                        };
                        _context.Remarks.Add(remark);
                    }

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    var auditAction = foundDuringUAT
                        ? "Reported UAT Bugs"
                        : "Reported Multiple Bugs";

                    await LogAudit(crfId, auditAction, empCode);

                    _logger.LogInformation("{BugCount} bugs reported for CRF {CRFId} by {EmpCode} (UAT: {IsUAT})",
                        bugTitles.Count, crfId, empCode, foundDuringUAT);

                    return Json(new
                    {
                        success = true,
                        message = $"{bugTitles.Count} bug(s) reported successfully.",
                        foundDuringUAT = foundDuringUAT
                    });
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    _logger.LogError(ex, "Transaction failed for submitting bugs for CRF {CRFId}", crfId);
                    throw;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting multiple bugs for CRF {CRFId}", crfId);
                return Json(new
                {
                    success = false,
                    message = "An error occurred while submitting bugs. Please try again.",
                    details = ex.Message
                });
            }
        }

        private async Task SaveBugAttachments(List<IFormFile> files, int bugReportId, string empCode)
        {
            foreach (var file in files)
            {
                if (file != null && file.Length > 0 && file.Length <= 10 * 1024 * 1024) // 10MB limit
                {
                    // Validate file type
                    var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".xlsx", ".xls", ".docx", ".doc", ".pdf" };
                    var fileExtension = Path.GetExtension(file.FileName).ToLowerInvariant();
                    if (!allowedExtensions.Contains(fileExtension))
                    {
                        _logger.LogWarning("Invalid file type {FileType} for bug report {BugId}", fileExtension, bugReportId);
                        continue;
                    }

                    using var memoryStream = new MemoryStream();
                    await file.CopyToAsync(memoryStream);

                    var attachment = new BugAttachment
                    {
                        BugReportId = bugReportId,
                        FileName = file.FileName,
                        FileData = memoryStream.ToArray(),
                        FileType = file.ContentType,
                        FileSize = file.Length,
                        UploadedByEmpCode = empCode,
                        UploadedAt = DateTime.Now
                    };
                    _context.BugAttachments.Add(attachment);
                }
            }
            await _context.SaveChangesAsync();
        }



        // GET: CRF/ViewBugReports
        [Authorize(Roles = "DEVELOPER,TEAMLEAD,CTO")]
        public async Task<IActionResult> ViewBugReports(int crfId)
        {
            var bugReports = await _context.BugReports
                .Include(b => b.Attachments)
                .Include(b => b.CRF)
                .Where(b => b.CRFId == crfId)
                .OrderByDescending(b => b.ReportedAt)
                .ToListAsync();

            ViewBag.CRFId = crfId;
            return View(bugReports);
        }





        // POST: CRF/MarkAllBugsFixed - Mark all bugs as fixed (legacy option)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "DEVELOPER")]
        [Route("CRF/MarkAllBugsFixed")] // Explicit route added
        public async Task<IActionResult> MarkAllBugsFixed(int id)
        {
            var crf = await _context.CRFs.Include(c => c.Status).FirstOrDefaultAsync(c => c.CRFId == id);
            if (crf == null)
            {
                _logger.LogError("CRF {CRFId} not found.", id);
                TempData["Error"] = "CRF not found.";
                return RedirectToAction("DeveloperDashboard");
            }

            var empCode = User.Identity?.Name;
            var assignment = await _context.DeveloperAssignments.FirstOrDefaultAsync(d => d.CRFId == id && d.DeveloperEmpCode == empCode);
            if (assignment == null)
            {
                _logger.LogError("Unauthorized access to CRF {CRFId} by {EmpCode}", id, empCode);
                TempData["Error"] = "You are not assigned to this CRF.";
                return RedirectToAction("DeveloperDashboard");
            }

            try
            {
                // Get all open bugs for this CRF
                var openBugs = await _context.BugReports
                    .Where(b => b.CRFId == id && b.Status == "Open")
                    .ToListAsync();

                // Mark all bugs as fixed
                foreach (var bug in openBugs)
                {
                    bug.Status = "Fixed";
                    bug.FixedByEmpCode = empCode;
                    bug.FixedAt = DateTime.Now;
                }

                // Update CRF status
                crf.StatusId = GetStatusId("Bugs Fixed");

                await _context.SaveChangesAsync();

                await LogAudit(crf.CRFId, $"Marked All {openBugs.Count} Bugs as Fixed", empCode);
                _logger.LogInformation("CRF {CRFId} all bugs marked as fixed by {EmpCode}", crf.CRFId, empCode);

                TempData["Success"] = $"All {openBugs.Count} bugs have been marked as fixed.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking all bugs fixed for CRF {CRFId}", id);
                TempData["Error"] = "An error occurred while marking bugs as fixed. Please try again.";
            }

            return RedirectToAction("DeveloperDashboard");
        }




        [HttpGet]
        [Authorize(Roles = "DEVELOPER,TEAMLEAD,CTO,TESTER")]
        [Route("CRF/GetBugReports")] // Explicit route added
        public async Task<IActionResult> GetBugReports(int crfId)
        {
            try
            {
                var bugReports = await _context.BugReports
                    .Include(b => b.Attachments)
                    .Include(b => b.CRF)
                    .ThenInclude(c => c.Status)
                    .Where(b => b.CRFId == crfId)
                    .OrderByDescending(b => b.ReportedAt)
                    .ToListAsync();

                // Get reporter names
                var reporterEmpCodes = bugReports.Select(b => b.ReportedByEmpCode).Distinct().ToList();
                var reporters = await _context.EmpMaster
                    .Where(e => reporterEmpCodes.Contains(e.EmpCode))
                    .ToDictionaryAsync(e => e.EmpCode, e => e.EmpName);

                // Get fixer names
                var fixerEmpCodes = bugReports.Where(b => !string.IsNullOrEmpty(b.FixedByEmpCode))
                    .Select(b => b.FixedByEmpCode).Distinct().ToList();
                var fixers = await _context.EmpMaster
                    .Where(e => fixerEmpCodes.Contains(e.EmpCode))
                    .ToDictionaryAsync(e => e.EmpCode, e => e.EmpName);

                ViewBag.Reporters = reporters;
                ViewBag.Fixers = fixers;
                ViewBag.CRFId = crfId;
                ViewBag.CRFStatus = bugReports.FirstOrDefault()?.CRF?.Status?.Name ?? "";

                return PartialView("_BugReports", bugReports);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading bug reports for CRF {CRFId}", crfId);
                return Content("<div class='alert alert-danger'>Error loading bug reports: " + ex.Message + "</div>");
            }
        }
       

        [HttpGet]
        [Authorize]
        public IActionResult GetSessionStatus()
        {
            try
            {
                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    return Json(new
                    {
                        success = false,
                        message = "User not authenticated",
                        remainingSeconds = 0,
                        shouldShowTimer = false
                    });
                }

                var sessionTimeoutService = HttpContext.RequestServices.GetRequiredService<SessionTimeoutService>();
                var (remainingSeconds, shouldShowTimer) = sessionTimeoutService.GetSessionStatus(HttpContext);

                return Json(new
                {
                    success = true,
                    remainingSeconds = remainingSeconds,
                    shouldShowTimer = shouldShowTimer,
                    totalMinutes = 30
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session status");
                return Json(new
                {
                    success = false,
                    message = "Error getting session status",
                    remainingSeconds = 0,
                    shouldShowTimer = false
                });
            }
        }



        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ActivityHeartbeat()
        {
            try
            {
                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    return Json(new { success = false, message = "User not authenticated" });
                }

                var sessionTimeoutService = HttpContext.RequestServices.GetRequiredService<SessionTimeoutService>();
                await sessionTimeoutService.UpdateLastActivityAsync(HttpContext);

                // Get updated status to return
                var (remainingSeconds, shouldShowTimer) = sessionTimeoutService.GetSessionStatus(HttpContext);

                return Json(new
                {
                    success = true,
                    message = "Activity recorded",
                    remainingSeconds = remainingSeconds,
                    shouldShowTimer = shouldShowTimer,
                    timestamp = DateTime.Now.ToString("HH:mm:ss")
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error recording activity heartbeat");
                return Json(new { success = false, message = "Error recording activity" });
            }
        }

        

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public IActionResult ResetSessionTimer()
        {
            try
            {
                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    return Json(new { success = false, message = "User not authenticated" });
                }

                var sessionTimeoutService = HttpContext.RequestServices.GetRequiredService<SessionTimeoutService>();
                sessionTimeoutService.ResetSessionTimer(HttpContext);

                // Get updated status
                var (remainingSeconds, shouldShowTimer) = sessionTimeoutService.GetSessionStatus(HttpContext);

                return Json(new
                {
                    success = true,
                    message = "Session timer reset",
                    remainingSeconds = remainingSeconds,
                    shouldShowTimer = shouldShowTimer,
                    timestamp = DateTime.Now.ToString("HH:mm:ss")
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resetting session timer");
                return Json(new { success = false, message = "Error resetting timer" });
            }
        }






        // GET: CRF/CheckSessionStatus
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> CheckSessionStatus()
        {
            try
            {
                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    return Json(new { valid = false, message = "User not authenticated" });
                }

                var sessionTimeoutService = HttpContext.RequestServices.GetRequiredService<SessionTimeoutService>();
                var isValid = await sessionTimeoutService.ValidateSessionAsync(HttpContext);

                if (!isValid)
                {
                    return Json(new { valid = false, message = "Session expired" });
                }

                return Json(new { valid = true, message = "Session valid" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking session status for user: {User}", User.Identity?.Name);
                return Json(new { valid = false, message = "Session check failed" });
            }
        }

        // Add this class at the end of your CRFController.cs file (outside the CRFController class)
        public class ExtendSessionRequest
        {
            public int ExtendMinutes { get; set; }
        }
        private async Task<bool> IsUserAssignedAsTester(int crfId, string empCode)
        {
            // Check if user is assigned as tester
            var isAssignedAsTester = await _context.TesterAssignments
                .AnyAsync(t => t.CRFId == crfId && t.TesterEmpCode == empCode);

            // Also check if user is the Team Lead (for dual role scenario)
            var isTeamLeadForCRF = await _context.CRFs
                .AnyAsync(c => c.CRFId == crfId && c.TeamLeadEmpCode == empCode);

            return isAssignedAsTester || isTeamLeadForCRF;
        }
    }
} 