using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CRFTracker.Data;
using CRFTracker.Models;
using System.Linq;
using ClosedXML.Excel;
using Microsoft.Extensions.Logging;
using System.IO;

namespace CRFTracker.Controllers
{
    public partial class CRFController
    {
        // GET: CRF/Report
        [Authorize]
        public async Task<IActionResult> Report()
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                TempData["Error"] = "User not authenticated.";
                return RedirectToAction("Login", "Account");
            }

            var model = new ReportFilterViewModel
            {
                UserRole = _userManager.GetUserRole(empCode)
            };

            await PopulateFilterDropdowns(model);
            return View(model);
        }

        // POST: CRF/Report
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Report(ReportFilterViewModel model)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                TempData["Error"] = "User not authenticated.";
                return RedirectToAction("Login", "Account");
            }

            model.UserRole = _userManager.GetUserRole(empCode);
            await PopulateFilterDropdowns(model);

            try
            {
                var reportData = await GetFilteredReportData(model, empCode);
                model.ReportData = reportData;

                if (!model.ReportData.Any())
                {
                    TempData["Info"] = "No CRFs found matching the specified criteria.";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating report for user {EmpCode}", empCode);
                TempData["Error"] = "An error occurred while generating the report.";
            }

            return View(model);
        }

        // GET: CRF/DownloadReport
        [Authorize]
        public async Task<IActionResult> DownloadReport(
            DateTime? StartDate,
            DateTime? EndDate,
            string Department,
            string Status,
            string Priority,
            string Type,
            string EmployeeCode)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                return Unauthorized();
            }

            try
            {
                // Recreate the filter model from parameters
                var model = new ReportFilterViewModel
                {
                    StartDate = StartDate,
                    EndDate = EndDate,
                    Department = Department,
                    Status = Status,
                    Priority = Priority,
                    Type = Type,
                    EmployeeCode = EmployeeCode,
                    UserRole = _userManager.GetUserRole(empCode)
                };

                var reportData = await GetFilteredReportData(model, empCode);

                if (!reportData.Any())
                {
                    TempData["Error"] = "No data available to download.";
                    return RedirectToAction("Report");
                }

                return await GenerateBulkExcelReport(reportData, model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error downloading report for user {EmpCode}", empCode);
                TempData["Error"] = "An error occurred while generating the Excel report.";
                return RedirectToAction("Report");
            }
        }

        private async Task PopulateFilterDropdowns(ReportFilterViewModel model)
        {
            var userRole = model.UserRole;

            // Statuses - Get distinct statuses
            model.Statuses = await _context.Statuses
                .Select(s => s.Name)
                .Distinct()
                .OrderBy(s => s)
                .ToListAsync();

            // Departments - Only populate for non-DepartmentHead and non-User roles
            if (userRole != "DEPARTMENTHEAD" && userRole != "USER")
            {
                model.Departments = await _context.DepartmentHeadMaster
                    .Select(d => d.Department)
                    .Distinct()
                    .OrderBy(d => d)
                    .ToListAsync();
            }
            else
            {
                model.Departments = new List<string>();
            }

            // Priorities
            model.Priorities = new List<string> { "Low", "Medium", "High", "Critical" };

            // Types
            model.Types = new List<string> { "New Module", "Existing Module" };

            // Employees - Only populate for non-User roles
            if (userRole != "USER")
            {
                if (userRole == "CTO" || userRole == "ADMIN")
                {
                    // CTO and ADMIN can see all employees
                    model.Employees = await _context.EmpMaster
                        .Select(e => new EmployeeViewModel
                        {
                            EmpCode = e.EmpCode,
                            EmpName = e.EmpName,
                            Department = e.Department ?? "Not Set"
                        })
                        .OrderBy(e => e.EmpName)
                        .ToListAsync();
                }
                else if (userRole == "DEPARTMENTHEAD")
                {
                    var deptHead = await _context.Credentials
                        .FirstOrDefaultAsync(c => c.EmpCode == User.Identity.Name);

                    if (deptHead != null && !string.IsNullOrEmpty(deptHead.Department))
                    {
                        // Department Head can only see employees in their department
                        model.Employees = await _context.EmpMaster
                            .Where(e => e.Department == deptHead.Department)
                            .Select(e => new EmployeeViewModel
                            {
                                EmpCode = e.EmpCode,
                                EmpName = e.EmpName,
                                Department = e.Department ?? "Not Set"
                            })
                            .OrderBy(e => e.EmpName)
                            .ToListAsync();
                    }
                }
                else
                {
                    // For TEAMLEAD, DEVELOPER, TESTER - show all employees
                    model.Employees = await _context.EmpMaster
                        .Select(e => new EmployeeViewModel
                        {
                            EmpCode = e.EmpCode,
                            EmpName = e.EmpName,
                            Department = e.Department ?? "Not Set"
                        })
                        .OrderBy(e => e.EmpName)
                        .ToListAsync();
                }
            }
            else
            {
                model.Employees = new List<EmployeeViewModel>();
            }
        }

        private async Task<List<CRFReportViewModel>> GetFilteredReportData(ReportFilterViewModel model, string empCode)
        {
            var userRole = _userManager.GetUserRole(empCode);

            // Start with base query
            IQueryable<CRF> baseQuery = _context.CRFs;

            // Apply role-based filtering first
            baseQuery = userRole.ToUpper() switch
            {
                "USER" => baseQuery.Where(c => c.CreatedByEmpCode == empCode),
                "DEPARTMENTHEAD" => await ApplyDepartmentHeadReportFilter(baseQuery, empCode),
                "TEAMLEAD" => baseQuery.Where(c => c.TeamLeadEmpCode == empCode),
                "DEVELOPER" => baseQuery.Where(c => _context.DeveloperAssignments.Any(da => da.CRFId == c.CRFId && da.DeveloperEmpCode == empCode)),
                "TESTER" => baseQuery.Where(c => _context.TesterAssignments.Any(ta => ta.CRFId == c.CRFId && ta.TesterEmpCode == empCode)),
                _ => baseQuery // CTO and ADMIN see all
            };

            // Now join with other tables after applying role filter
            var query = from c in baseQuery
                        join s in _context.Statuses on c.StatusId equals s.Id
                        join creator in _context.EmpMaster on c.CreatedByEmpCode equals creator.EmpCode into creatorGroup
                        from creator in creatorGroup.DefaultIfEmpty()
                        join deptHead in _context.EmpMaster on c.DepartmentHeadEmpCode equals deptHead.EmpCode into deptHeadGroup
                        from deptHead in deptHeadGroup.DefaultIfEmpty()
                        join teamLead in _context.EmpMaster on c.TeamLeadEmpCode equals teamLead.EmpCode into teamLeadGroup
                        from teamLead in teamLeadGroup.DefaultIfEmpty()
                        select new { c, s, creator, deptHead, teamLead };

            // Apply user filters
            if (model.StartDate.HasValue)
                query = query.Where(x => x.c.CreatedAt >= model.StartDate.Value);

            if (model.EndDate.HasValue)
                query = query.Where(x => x.c.CreatedAt <= model.EndDate.Value.AddDays(1).AddTicks(-1));

            // Department filter - skip for DEPARTMENTHEAD and USER roles
            if (!string.IsNullOrEmpty(model.Department) && userRole != "DEPARTMENTHEAD" && userRole != "USER")
                query = query.Where(x => x.c.Department == model.Department);

            if (!string.IsNullOrEmpty(model.Status))
                query = query.Where(x => x.s.Name == model.Status);

            if (!string.IsNullOrEmpty(model.Priority))
                query = query.Where(x => x.c.Priority == model.Priority);

            if (!string.IsNullOrEmpty(model.Type))
                query = query.Where(x => x.c.Type == model.Type);

            // Employee search filter - skip for USER role
            if (!string.IsNullOrEmpty(model.EmployeeCode) && userRole != "USER")
            {
                query = query.Where(x =>
                    x.c.CreatedByEmpCode.Contains(model.EmployeeCode) ||
                    (x.creator != null && x.creator.EmpName.Contains(model.EmployeeCode)));
            }

            var results = await query
                .OrderByDescending(x => x.c.CreatedAt)
                .ToListAsync();

            // Transform to view model and get additional data
            var reportData = new List<CRFReportViewModel>();

            foreach (var item in results)
            {
                var developers = await _context.DeveloperAssignments
                    .Where(da => da.CRFId == item.c.CRFId)
                    .Join(_context.EmpMaster, da => da.DeveloperEmpCode, e => e.EmpCode, (da, e) => e.EmpName)
                    .ToListAsync();

                var testers = await _context.TesterAssignments
                    .Where(ta => ta.CRFId == item.c.CRFId)
                    .Join(_context.EmpMaster, ta => ta.TesterEmpCode, e => e.EmpCode, (ta, e) => e.EmpName)
                    .ToListAsync();

                reportData.Add(new CRFReportViewModel
                {
                    CRFId = item.c.CRFId,
                    Name = item.c.Name,
                    Type = item.c.Type,
                    Department = item.c.Department,
                    Priority = item.c.Priority,
                    Status = item.s.Name,
                    CreatedBy = item.c.CreatedByEmpCode,
                    CreatedByName = item.creator != null ? item.creator.EmpName : item.c.CreatedByEmpCode,
                    CreatedAt = item.c.CreatedAt,
                    RequestedDate = item.c.RequestedDate,
                    DepartmentHead = item.deptHead != null ? item.deptHead.EmpName : item.c.DepartmentHeadEmpCode,
                    TeamLead = item.teamLead != null ? item.teamLead.EmpName : item.c.TeamLeadEmpCode,
                    Developers = developers.Any() ? string.Join(", ", developers) : "Not Assigned",
                    Testers = testers.Any() ? string.Join(", ", testers) : "Not Assigned",
                    DevelopmentStartDate = item.c.DevelopmentStartDate,
                    DevelopmentCompletedDate = item.c.DevelopmentCompletedDate,
                    UatCompletedDate = item.c.UatCompletedDate,
                    LiveAndClosedDate = item.c.LiveAndClosedDate,
                    DeptHeadAction = item.c.DeptHeadAction,
                    DeptHeadActionAt = item.c.DeptHeadActionAt,
                    CtoAction = item.c.CtoAction,
                    CtoActionAt = item.c.CtoActionAt
                });
            }

            return reportData;
        }

        private async Task<IQueryable<CRF>> ApplyDepartmentHeadReportFilter(IQueryable<CRF> query, string empCode)
        {
            var deptHead = await _context.Credentials.FirstOrDefaultAsync(c => c.EmpCode == empCode);
            if (deptHead != null && !string.IsNullOrEmpty(deptHead.Department))
            {
                return query.Where(c => c.Department == deptHead.Department || c.CreatedByEmpCode == empCode);
            }
            return query;
        }

        private async Task<IActionResult> GenerateBulkExcelReport(List<CRFReportViewModel> reportData, ReportFilterViewModel filters)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("CRF Report");

            // Color scheme
            var navy = XLColor.FromHtml("#0B1F3B");
            var ice = XLColor.FromHtml("#E3EFFB");
            var graphite = XLColor.FromHtml("#F3F5F7");
            var white = XLColor.White;
            var border = XLColor.FromHtml("#CFD8E5");

            // Title
            ws.Range("A1:Q1").Merge().Value = "CRF Management System - Comprehensive Report";
            ws.Range("A1:Q1").Style
                .Font.SetFontSize(16).Font.SetBold().Font.SetFontColor(white)
                .Fill.SetBackgroundColor(navy)
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center)
                .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            ws.Row(1).Height = 30;

            // Filters applied
            int row = 3;
            ws.Cell(row, 1).Value = "Report Filters:";
            ws.Cell(row, 1).Style.Font.SetBold();
            row++;

            var filterText = BuildReportFilterText(filters);
            ws.Cell(row, 1).Value = filterText;
            ws.Range(row, 1, row, 10).Merge();
            ws.Row(row).Height = 20;
            row += 2;

            // Headers
            var headers = new[]
            {
                "CRF ID", "Name", "Type", "Department", "Priority", "Status",
                "Created By", "Created Date", "Department Head", "Team Lead",
                "Developers", "Testers", "Dev Start", "Dev Complete", "UAT Complete",
                "Live Date", "Current Stage"
            };

            for (int i = 0; i < headers.Length; i++)
            {
                ws.Cell(row, i + 1).Value = headers[i];
                ws.Cell(row, i + 1).Style
                    .Font.SetBold()
                    .Fill.SetBackgroundColor(ice)
                    .Border.SetOutsideBorder(XLBorderStyleValues.Thin)
                    .Border.SetOutsideBorderColor(border)
                    .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            }
            row++;

            // Data rows
            foreach (var item in reportData)
            {
                ws.Cell(row, 1).Value = $"CRF-{item.CRFId}";
                ws.Cell(row, 2).Value = item.Name;
                ws.Cell(row, 3).Value = item.Type;
                ws.Cell(row, 4).Value = item.Department;
                ws.Cell(row, 5).Value = item.Priority;
                ws.Cell(row, 6).Value = item.Status;
                ws.Cell(row, 7).Value = item.CreatedByName;
                ws.Cell(row, 8).Value = item.CreatedAt.ToString("dd-MMM-yyyy");
                ws.Cell(row, 9).Value = item.DepartmentHead ?? "Not Assigned";
                ws.Cell(row, 10).Value = item.TeamLead ?? "Not Assigned";
                ws.Cell(row, 11).Value = item.Developers;
                ws.Cell(row, 12).Value = item.Testers;
                ws.Cell(row, 13).Value = item.DevelopmentStartDate?.ToString("dd-MMM-yyyy") ?? "Not Started";
                ws.Cell(row, 14).Value = item.DevelopmentCompletedDate?.ToString("dd-MMM-yyyy") ?? "Not Completed";
                ws.Cell(row, 15).Value = item.UatCompletedDate?.ToString("dd-MMM-yyyy") ?? "Not Completed";
                ws.Cell(row, 16).Value = item.LiveAndClosedDate?.ToString("dd-MMM-yyyy") ?? "Not Live";
                ws.Cell(row, 17).Value = GetReportCurrentStage(item);

                // Style data row
                for (int col = 1; col <= headers.Length; col++)
                {
                    ws.Cell(row, col).Style
                        .Border.SetOutsideBorder(XLBorderStyleValues.Thin)
                        .Border.SetOutsideBorderColor(border)
                        .Alignment.SetVertical(XLAlignmentVerticalValues.Center);
                }

                // Alternate row coloring
                if (row % 2 == 0)
                    ws.Range(row, 1, row, headers.Length).Style.Fill.SetBackgroundColor(graphite);

                row++;
            }

            // Auto-fit columns
            for (int col = 1; col <= headers.Length; col++)
            {
                ws.Column(col).AdjustToContents();
                if (ws.Column(col).Width > 50)
                    ws.Column(col).Width = 50;
            }

            // Summary
            row += 2;
            ws.Cell(row, 1).Value = $"Total CRFs: {reportData.Count}";
            ws.Cell(row, 1).Style.Font.SetBold();
            row++;
            ws.Cell(row, 1).Value = $"Generated: {DateTime.Now:dd-MMM-yyyy HH:mm} by {User.Identity?.Name}";
            ws.Cell(row, 1).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray);

            // Return file
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"CRF_Comprehensive_Report_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        }

        private string BuildReportFilterText(ReportFilterViewModel filters)
        {
            var filterParts = new List<string>();

            if (filters.StartDate.HasValue)
                filterParts.Add($"From: {filters.StartDate.Value:dd-MMM-yyyy}");

            if (filters.EndDate.HasValue)
                filterParts.Add($"To: {filters.EndDate.Value:dd-MMM-yyyy}");

            if (!string.IsNullOrEmpty(filters.Department))
                filterParts.Add($"Department: {filters.Department}");

            if (!string.IsNullOrEmpty(filters.Status))
                filterParts.Add($"Status: {filters.Status}");

            if (!string.IsNullOrEmpty(filters.Priority))
                filterParts.Add($"Priority: {filters.Priority}");

            if (!string.IsNullOrEmpty(filters.Type))
                filterParts.Add($"Type: {filters.Type}");

            if (!string.IsNullOrEmpty(filters.EmployeeCode))
            {
                var employee = _context.EmpMaster.FirstOrDefault(e => e.EmpCode == filters.EmployeeCode);
                filterParts.Add($"Employee: {(employee != null ? employee.EmpName : filters.EmployeeCode)}");
            }

            return filterParts.Any() ? string.Join(" | ", filterParts) : "All CRFs";
        }

        private string GetReportCurrentStage(CRFReportViewModel item)
        {
            if (item.LiveAndClosedDate.HasValue) return "Live & Closed";
            if (item.UatCompletedDate.HasValue) return "UAT Completed";
            if (item.DevelopmentCompletedDate.HasValue) return "Development Completed";
            if (item.DevelopmentStartDate.HasValue) return "Development Started";
            if (item.CtoAction == "Approved") return "CTO Approved";
            if (item.DeptHeadAction == "Recommended") return "Dept Head Recommended";
            return "Submitted";
        }

       

        // Add these missing action methods that are referenced in JavaScript
        [HttpGet]
        [Authorize(Roles = "DEVELOPER,TEAMLEAD,CTO,TESTER")]
        [Route("CRF/DownloadBugAttachment")] // Explicit route added
        public async Task<IActionResult> DownloadBugAttachment(int attachmentId)
        {
            try
            {
                var attachment = await _context.BugAttachments.FindAsync(attachmentId);
                if (attachment == null)
                {
                    return NotFound();
                }

                // Check if user has access to this bug
                var bugReport = await _context.BugReports.FindAsync(attachment.BugReportId);
                if (bugReport == null)
                {
                    return NotFound();
                }

                var empCode = User.Identity?.Name;
                // Add your authorization logic here based on user role and CRF assignment

                return File(attachment.FileData, attachment.FileType, attachment.FileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error downloading attachment {AttachmentId}", attachmentId);
                return StatusCode(500, "Error downloading attachment");
            }
        }

        // GET: CRF/PreviewBugAttachment - NEW PREVIEW ACTION
        [HttpGet]
        [Authorize(Roles = "DEVELOPER,TESTER,TEAMLEAD,CTO,ADMIN")]
        public IActionResult PreviewBugAttachment(int attachmentId)
        {
            try
            {
                var attachment = _context.BugAttachments.FirstOrDefault(a => a.Id == attachmentId);
                if (attachment == null)
                {
                    return NotFound();
                }

                // Verify user has access (same logic as download)
                var bugReport = _context.BugReports
                    .Include(b => b.CRF)
                    .FirstOrDefault(b => b.Id == attachment.BugReportId);

                if (bugReport == null)
                {
                    return NotFound();
                }

                var empCode = User.Identity?.Name;
                if (string.IsNullOrEmpty(empCode))
                {
                    return Unauthorized();
                }

                var userRole = _userManager.GetUserRole(empCode);
                bool isAuthorized = CheckBugAttachmentAccess(empCode, userRole, bugReport.CRFId);

                if (!isAuthorized)
                {
                    return Forbid();
                }

                // Check if file type is previewable - CALLING METHOD FROM MAIN CONTROLLER
                var contentType = attachment.FileType ?? "application/octet-stream";
                var isPreviewable = IsPreviewableFileTypeReporting(contentType, attachment.FileName);

                if (!isPreviewable)
                {
                    // If not previewable, just download it
                    return File(attachment.FileData, contentType, attachment.FileName);
                }

                // For previewable files, set inline content disposition
                var contentDisposition = new System.Net.Mime.ContentDisposition
                {
                    FileName = attachment.FileName,
                    Inline = true // This makes browser preview instead of download
                };
                Response.Headers.Add("Content-Disposition", contentDisposition.ToString());

                // Log the preview
                _logger.LogInformation("Bug attachment {FileName} previewed by {EmpCode}", attachment.FileName, empCode);

                return File(attachment.FileData, contentType);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error previewing bug attachment {AttachmentId}", attachmentId);
                return StatusCode(500, "An error occurred while previewing the attachment.");
            }
        }

        // Helper method to check bug attachment access - REPORTING SPECIFIC VERSION
        private bool CheckBugAttachmentAccess(string empCode, string userRole, int crfId)
        {
            // CTO and ADMIN can access all
            if (userRole == "CTO" || userRole == "ADMIN")
                return true;

            // Department Head can access if CRF is from their department
            if (userRole == "DEPARTMENTHEAD")
            {
                var deptHead = _context.Credentials.FirstOrDefault(c => c.EmpCode == empCode);
                if (deptHead != null)
                {
                    var crf = _context.CRFs.FirstOrDefault(c => c.CRFId == crfId);
                    return crf != null && crf.Department == deptHead.Department;
                }
            }

            // Team Lead can access if assigned to CRF
            if (userRole == "TEAMLEAD")
            {
                var crf = _context.CRFs.FirstOrDefault(c => c.CRFId == crfId);
                return crf != null && crf.TeamLeadEmpCode == empCode;
            }

            // Developer can access if assigned to CRF
            if (userRole == "DEVELOPER")
            {
                return _context.DeveloperAssignments
                    .Any(da => da.CRFId == crfId && da.DeveloperEmpCode == empCode);
            }

            // Tester can access if assigned to CRF
            if (userRole == "TESTER")
            {
                return _context.TesterAssignments
                    .Any(ta => ta.CRFId == crfId && ta.TesterEmpCode == empCode);
            }

            return false;
        }

        // Helper method to check if file type is previewable - REPORTING SPECIFIC VERSION
        // Using different name to avoid conflict with main controller
        private bool IsPreviewableFileTypeReporting(string contentType, string fileName)
        {
            var extension = Path.GetExtension(fileName)?.ToLower();
            var previewableExtensions = new[]
            {
                ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", // Images
                ".pdf", // PDFs
                ".txt", ".csv", ".json", ".xml", ".log", // Text files
                ".mp4", ".webm", ".ogg" // Videos (limited browser support)
            };

            var previewableContentTypes = new[]
            {
                "image/", "application/pdf", "text/",
                "video/mp4", "video/webm", "video/ogg"
            };

            // Check by extension
            if (!string.IsNullOrEmpty(extension) && previewableExtensions.Contains(extension))
                return true;

            // Check by content type
            if (previewableContentTypes.Any(ct => contentType.StartsWith(ct)))
                return true;

            return false;
        }

       



        [HttpGet]
        [Authorize(Roles = "DEVELOPER,TEAMLEAD,CTO,TESTER")]
        [Route("CRF/GetAttachmentInfo")] // Explicit route added
        public async Task<IActionResult> GetAttachmentInfo(int attachmentId)
        {
            try
            {
                var attachment = await _context.BugAttachments.FindAsync(attachmentId);
                if (attachment == null)
                {
                    return Json(new { success = false, message = "Attachment not found." });
                }

                return Json(new
                {
                    success = true,
                    fileName = attachment.FileName,
                    fileType = attachment.FileType,
                    fileSize = attachment.FileSize
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting attachment info {AttachmentId}", attachmentId);
                return Json(new { success = false, message = "Error getting attachment info." });
            }
        }



        // POST: CRF/MarkSingleBugFixed - FIXED VERSION
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "DEVELOPER")]
        [Route("CRF/MarkSingleBugFixed")] // Explicit route added
        public async Task<IActionResult> MarkSingleBugFixed(int bugId)
        {
            var empCode = User.Identity?.Name;
            if (string.IsNullOrEmpty(empCode))
            {
                return Json(new { success = false, message = "User not authenticated." });
            }

            try
            {
                _logger.LogInformation("MarkSingleBugFixed called for bug {BugId} by {EmpCode}", bugId, empCode);

                // Get the bug report
                var bugReport = await _context.BugReports
                    .Include(b => b.CRF)
                    .FirstOrDefaultAsync(b => b.Id == bugId);

                if (bugReport == null)
                {
                    return Json(new { success = false, message = "Bug report not found." });
                }

                // Verify developer is assigned to this CRF
                var assignment = await _context.DeveloperAssignments
                    .FirstOrDefaultAsync(d => d.CRFId == bugReport.CRFId && d.DeveloperEmpCode == empCode);

                if (assignment == null)
                {
                    return Json(new { success = false, message = "You are not assigned to this CRF." });
                }

                // Update bug report status
                bugReport.Status = "Fixed";
                bugReport.FixedByEmpCode = empCode;
                bugReport.FixedAt = DateTime.Now;

                await _context.SaveChangesAsync();

                await LogAudit(bugReport.CRFId, $"Marked Bug #{bugId} as Fixed", empCode);
                _logger.LogInformation("Bug {BugId} marked as fixed by {EmpCode}", bugId, empCode);

                return Json(new { success = true, message = "Bug marked as fixed successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error marking bug {BugId} as fixed", bugId);
                return Json(new { success = false, message = $"An error occurred: {ex.Message}" });
            }
        }



        // GET: CRF/CheckAllBugsFixed - Check if all bugs are fixed for a CRF
        [HttpGet]
        [Authorize(Roles = "DEVELOPER")]
        [Route("CRF/CheckAllBugsFixed")] // Explicit route added
        public async Task<IActionResult> CheckAllBugsFixed(int crfId)
        {
            try
            {
                var openBugsCount = await _context.BugReports
                    .CountAsync(b => b.CRFId == crfId && b.Status == "Open");

                if (openBugsCount == 0)
                {
                    // Update CRF status to Bugs Fixed
                    var crf = await _context.CRFs.FindAsync(crfId);
                    if (crf != null && crf.Status?.Name != "Bugs Fixed")
                    {
                        crf.StatusId = GetStatusId("Bugs Fixed");
                        await _context.SaveChangesAsync();

                        var empCode = User.Identity?.Name;
                        await LogAudit(crfId, "All Bugs Fixed - Status Updated", empCode);
                        _logger.LogInformation("CRF {CRFId} status updated to Bugs Fixed", crfId);
                    }

                    return Json(new { allFixed = true, message = "All bugs have been fixed!" });
                }

                return Json(new { allFixed = false, remaining = openBugsCount });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking if all bugs are fixed for CRF {CRFId}", crfId);
                return Json(new { allFixed = false, message = "Error checking bug status." });
            }
        }



    }
}