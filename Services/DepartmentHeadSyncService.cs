




using Microsoft.EntityFrameworkCore;
using CRFTracker.Models;
using Microsoft.Extensions.Logging;
using CRFTracker.Data;

namespace CRFTracker.Services
{
    public class DepartmentHeadSyncService
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<DepartmentHeadSyncService> _logger;
        private readonly IServiceProvider _serviceProvider;

        public DepartmentHeadSyncService(
            ApplicationDbContext context,
            ILogger<DepartmentHeadSyncService> logger,
            IServiceProvider serviceProvider)
        {
            _context = context;
            _logger = logger;
            _serviceProvider = serviceProvider;
        }

        public async Task SyncDepartmentHeadsAsync()
        {
            try
            {
                _logger.LogInformation("Starting department head sync...");

                // Get all current department heads from department_head_master
                var departmentHeads = await _context.DepartmentHeadMaster.ToListAsync();

                var processedCount = 0;

                foreach (var deptHead in departmentHeads)
                {
                    // Check if employee exists in emp_master
                    var employeeExists = await _context.EmpMaster
                        .AnyAsync(e => e.EmpCode == deptHead.ReportingEmpCode);

                    if (!employeeExists)
                    {
                        _logger.LogWarning("Employee {EmpCode} not found in emp_master, skipping department head assignment",
                            deptHead.ReportingEmpCode);
                        continue;
                    }

                    // Check if this department head assignment already exists
                    var existingCredential = await _context.Credentials
                        .AsNoTracking()
                        .FirstOrDefaultAsync(c => c.EmpCode == deptHead.ReportingEmpCode &&
                                               c.Role == "DEPARTMENTHEAD" &&
                                               c.Department == deptHead.Department);

                    if (existingCredential == null)
                    {
                        // Add new department head
                        var credential = new Credential
                        {
                            EmpCode = deptHead.ReportingEmpCode,
                            Role = "DEPARTMENTHEAD",
                            Department = deptHead.Department
                        };

                        // Use the existing context but with proper tracking management
                        _context.Credentials.Add(credential);

                        _logger.LogInformation("Added department head {EmpCode} for {Department}",
                            deptHead.ReportingEmpCode, deptHead.Department);
                        processedCount++;
                    }
                    else
                    {
                        _logger.LogDebug("Department head {EmpCode} for {Department} already exists",
                            deptHead.ReportingEmpCode, deptHead.Department);
                    }
                }

                await _context.SaveChangesAsync();
                _logger.LogInformation("Department head sync completed successfully. Processed {Count} department heads.", processedCount);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during department head sync");
                throw;
            }
        }
    }
}