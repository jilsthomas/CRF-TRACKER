

using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using CRFTracker.Models;
using Microsoft.Extensions.Logging;
using System.ComponentModel.DataAnnotations;

namespace CRFTracker.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        private readonly ILogger<ApplicationDbContext> _logger;

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ILogger<ApplicationDbContext> logger)
            : base(options)
        {
            _logger = logger;
        }

        public DbSet<EmpMaster> EmpMaster { get; set; } = null!;
        public DbSet<DepartmentHeadMaster> DepartmentHeadMaster { get; set; } = null!;
        public DbSet<Statuses> Statuses { get; set; } = null!;
        public DbSet<Credential> Credentials { get; set; } = null!;
        public DbSet<CRF> CRFs { get; set; } = null!;
        public DbSet<Remark> Remarks { get; set; } = null!;
        public DbSet<Attachment> Attachments { get; set; } = null!;
        public DbSet<AuditLog> AuditLogs { get; set; } = null!;
        public DbSet<DeveloperAssignment> DeveloperAssignments { get; set; } = null!;
        public DbSet<TesterAssignment> TesterAssignments { get; set; } = null!;
        public DbSet<ToDoList> ToDoLists { get; set; } = null!;
        public DbSet<ToDoTask> ToDoTasks { get; set; } = null!;
        public DbSet<BugReport> BugReports { get; set; } = null!;
        public DbSet<BugAttachment> BugAttachments { get; set; } = null!;
        public DbSet<ProfilePicture> ProfilePictures { get; set; } = null!;

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
            optionsBuilder
                .LogTo(message => _logger.LogInformation("EF Query: {0}", message), LogLevel.Information)
                .EnableSensitiveDataLogging();
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // EmpMaster: View with no key
            builder.Entity<EmpMaster>()
                .ToView("emp_master")
                .HasNoKey();

            // DepartmentHeadMaster
            builder.Entity<DepartmentHeadMaster>()
                .ToTable("department_head_master")
                .HasKey(e => e.Department);

            builder.Entity<DepartmentHeadMaster>()
                .Property(e => e.Department).HasColumnName("DEPARTMENT");
            builder.Entity<DepartmentHeadMaster>()
                .Property(e => e.ReportingEmpCode).HasColumnName("REPORTING_EMP_CODE");

            // Statuses
            builder.Entity<Statuses>()
                .ToTable("Statuses")
                .HasKey(s => s.Id);

            builder.Entity<Statuses>().HasData(
                new Statuses { Id = 1, Name = "Draft" },
                new Statuses { Id = 2, Name = "Pending" },
                new Statuses { Id = 3, Name = "Recommended" },
                new Statuses { Id = 4, Name = "Rejected" },
                new Statuses { Id = 5, Name = "Returned" },
                new Statuses { Id = 6, Name = "Approved" },
                new Statuses { Id = 7, Name = "Development Started" },
                new Statuses { Id = 8, Name = "Development Completed" },
                new Statuses { Id = 9, Name = "Bugs Found" },
                new Statuses { Id = 10, Name = "Bugs Fixed" },
                new Statuses { Id = 11, Name = "UAT Pending" },
                new Statuses { Id = 12, Name = "UAT Completed" },
                new Statuses { Id = 13, Name = "Ready to Release" },
                new Statuses { Id = 14, Name = "Live and Closed" }
            );

            // Credential - COMPOSITE PRIMARY KEY
            builder.Entity<Credential>()
                .HasKey(c => new { c.EmpCode, c.Role, c.Department });

            builder.Entity<Credential>()
                .Property(c => c.EmpCode).HasColumnName("EmpCode");
            builder.Entity<Credential>()
                .Property(c => c.Role).HasColumnName("Role");
            builder.Entity<Credential>()
                .Property(c => c.Department)
                .HasColumnName("Department")
                .HasDefaultValue(""); // Default value for non-department head roles

            // Attachment
            builder.Entity<Attachment>()
                .HasKey(a => a.AttachmentId);

            builder.Entity<Attachment>()
                .Property(a => a.AttachmentId).HasColumnName("Id");
            builder.Entity<Attachment>()
                .Property(a => a.FileName).HasColumnName("FileName");
            builder.Entity<Attachment>()
                .Property(a => a.FilePath).HasColumnName("FileData");
            builder.Entity<Attachment>()
                .Property(a => a.UploadedByEmpCode).HasColumnName("EmpCode");
            builder.Entity<Attachment>()
                .Property(a => a.FileType).HasColumnName("FileType");
            builder.Entity<Attachment>()
                .Property(a => a.FileSize).HasColumnName("FileSize");
            builder.Entity<Attachment>()
                .Property(a => a.UploadedAt).HasColumnName("UploadedAt");
            builder.Entity<Attachment>()
                .HasOne(a => a.CRF)
                .WithMany(c => c.Attachments)
                .HasForeignKey(a => a.CrfId)
                .OnDelete(DeleteBehavior.Cascade);

            // AuditLog
            builder.Entity<AuditLog>()
                .HasKey(a => a.AuditLogId);

            builder.Entity<AuditLog>()
                .Property(a => a.AuditLogId).HasColumnName("Id");
            builder.Entity<AuditLog>()
                .Property(a => a.Action).HasColumnName("Action");
            builder.Entity<AuditLog>()
                .Property(a => a.EmpCode).HasColumnName("EmpCode");
            builder.Entity<AuditLog>()
                .Property(a => a.ActionDate).HasColumnName("CreatedAt");
            builder.Entity<AuditLog>()
                .HasOne(a => a.CRF)
                .WithMany(c => c.AuditLogs)
                .HasForeignKey(a => a.CrfId)
                .OnDelete(DeleteBehavior.Cascade);

            // CRF
            builder.Entity<CRF>()
                .HasKey(c => c.CRFId);

            builder.Entity<CRF>()
                .Property(c => c.CRFId).HasColumnName("Id");
            builder.Entity<CRF>()
                .Property(c => c.Type).HasColumnName("CrfType");
            builder.Entity<CRF>()
                .Property(c => c.Name).HasColumnName("CrfName");
            builder.Entity<CRF>()
                .Property(c => c.StatusId).HasColumnName("StatusId");
            builder.Entity<CRF>()
                .Property(c => c.CreatedByEmpCode).HasColumnName("CreatedByEmpCode");
            builder.Entity<CRF>()
                .Property(c => c.DepartmentHeadEmpCode).HasColumnName("DepartmentHeadEmpCode");
            builder.Entity<CRF>()
                .Property(c => c.TeamLeadEmpCode).HasColumnName("TeamLeadEmpCode");
            builder.Entity<CRF>()
                .Property(c => c.RequestedDate).HasColumnName("RequestedDate");
            builder.Entity<CRF>()
                .Property(c => c.CompletionDate).HasColumnName("CompletionDate");
            builder.Entity<CRF>()
                .Property(c => c.DevelopmentCompletedDate).HasColumnName("DevelopmentCompletedDate");
            builder.Entity<CRF>()
                .Property(c => c.UatCompletedDate).HasColumnName("UatCompletedDate");
            builder.Entity<CRF>()
                .Property(c => c.LiveAndClosedDate).HasColumnName("LiveAndClosedDate");
            builder.Entity<CRF>()
                .Property(c => c.CreatedAt).HasColumnName("CreatedAt");
            builder.Entity<CRF>()
                .Property(c => c.DeptHeadAction).HasColumnName("DeptHeadAction");
            builder.Entity<CRF>()
                .Property(c => c.DeptHeadActionBy).HasColumnName("DeptHeadActionBy");
            builder.Entity<CRF>()
                .Property(c => c.DeptHeadActionAt).HasColumnName("DeptHeadActionAt");
            builder.Entity<CRF>()
                .Property(c => c.CtoAction).HasColumnName("CtoAction");
            builder.Entity<CRF>()
                .Property(c => c.CtoActionBy).HasColumnName("CtoActionBy");
            builder.Entity<CRF>()
                .Property(c => c.CtoActionAt).HasColumnName("CtoActionAt");

            builder.Entity<CRF>()
                .HasOne(c => c.Status)
                .WithMany()
                .HasForeignKey(c => c.StatusId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configure CRF to have BugReports
            builder.Entity<CRF>()
                .HasMany(c => c.BugReports)
                .WithOne(br => br.CRF)
                .HasForeignKey(br => br.CRFId)
                .OnDelete(DeleteBehavior.Cascade);

            // Remark
            builder.Entity<Remark>()
                .HasKey(r => r.Id);

            builder.Entity<Remark>()
                .Property(r => r.Id).HasColumnName("Id");
            builder.Entity<Remark>()
                .Property(r => r.RemarkText).HasColumnName("Text");
            builder.Entity<Remark>()
                .Property(r => r.CreatedAt).HasColumnName("CreatedAt");
            builder.Entity<Remark>()
                .Property(r => r.EmpCode).HasColumnName("EmpCode");
            builder.Entity<Remark>()
                .HasOne(r => r.CRF)
                .WithMany(c => c.ReviewRemarks)
                .HasForeignKey(r => r.CRFId)
                .OnDelete(DeleteBehavior.Cascade);

            // DeveloperAssignment
            builder.Entity<DeveloperAssignment>()
                .HasKey(d => d.Id);

            builder.Entity<DeveloperAssignment>()
                .Property(d => d.Id).HasColumnName("Id");
            builder.Entity<DeveloperAssignment>()
                .Property(d => d.DeveloperEmpCode).HasColumnName("DeveloperEmpCode");
            builder.Entity<DeveloperAssignment>()
                .Property(d => d.AssignedByEmpCode).HasColumnName("AssignedByEmpCode");
            builder.Entity<DeveloperAssignment>()
                .Property(d => d.AssignedAt).HasColumnName("AssignedAt");
            builder.Entity<DeveloperAssignment>()
                .HasOne(d => d.CRF)
                .WithMany(c => c.DeveloperAssignments)
                .HasForeignKey(d => d.CRFId)
                .OnDelete(DeleteBehavior.Cascade);

            // TesterAssignment
            builder.Entity<TesterAssignment>()
                .HasKey(t => t.Id);

            builder.Entity<TesterAssignment>()
                .Property(t => t.Id).HasColumnName("Id");
            builder.Entity<TesterAssignment>()
                .Property(t => t.TesterEmpCode).HasColumnName("TesterEmpCode");
            builder.Entity<TesterAssignment>()
                .Property(t => t.AssignedByEmpCode).HasColumnName("AssignedByEmpCode");
            builder.Entity<TesterAssignment>()
                .Property(t => t.AssignedAt).HasColumnName("AssignedAt");
            builder.Entity<TesterAssignment>()
                .HasOne(t => t.CRF)
                .WithMany(c => c.TesterAssignments)
                .HasForeignKey(t => t.CRFId)
                .OnDelete(DeleteBehavior.Cascade);

            // ToDoList
            builder.Entity<ToDoList>()
                .HasKey(t => t.Id);

            builder.Entity<ToDoList>()
                .Property(t => t.Id).HasColumnName("Id");
            builder.Entity<ToDoList>()
                .Property(t => t.EmpCode).HasColumnName("EmpCode");
            builder.Entity<ToDoList>()
                .Property(t => t.Title).HasColumnName("Title");
            builder.Entity<ToDoList>()
                .Property(t => t.TargetDate).HasColumnName("TargetDate");
            builder.Entity<ToDoList>()
                .Property(t => t.IsHidden).HasColumnName("IsHidden");
            builder.Entity<ToDoList>()
                .Property(t => t.CreatedAt).HasColumnName("CreatedAt");
            builder.Entity<ToDoList>()
                .HasOne(t => t.CRF)
                .WithMany(c => c.ToDoLists)
                .HasForeignKey(t => t.CRFId)
                .OnDelete(DeleteBehavior.Cascade);

            // ToDoTask
            builder.Entity<ToDoTask>()
                .HasKey(t => t.Id);

            builder.Entity<ToDoTask>()
                .Property(t => t.Id).HasColumnName("Id");
            builder.Entity<ToDoTask>()
                .Property(t => t.Description).HasColumnName("Description");
            builder.Entity<ToDoTask>()
                .Property(t => t.Status).HasColumnName("Status");
            builder.Entity<ToDoTask>()
                .Property(t => t.TargetDate).HasColumnName("TargetDate");
            builder.Entity<ToDoTask>()
                .Property(t => t.CreatedAt).HasColumnName("CreatedAt");
            builder.Entity<ToDoTask>()
                .Property(t => t.CompletedAt).HasColumnName("CompletedAt");
            builder.Entity<ToDoTask>()
                .HasOne(t => t.ToDoList)
                .WithMany(t => t.ToDoTasks)
                .HasForeignKey(t => t.ToDoListId)
                .OnDelete(DeleteBehavior.Cascade);

            // BugReport Configuration
            builder.Entity<BugReport>()
                .ToTable("BugReports")
                .HasKey(br => br.Id);

            builder.Entity<BugReport>()
                .Property(br => br.Id).HasColumnName("Id");
            builder.Entity<BugReport>()
                .Property(br => br.CRFId).HasColumnName("CRFId");
            builder.Entity<BugReport>()
                .Property(br => br.BugTitle).HasColumnName("BugTitle")
                .HasMaxLength(200)
                .IsRequired();
            builder.Entity<BugReport>()
                .Property(br => br.BugDescription).HasColumnName("BugDescription")
                .IsRequired();
            builder.Entity<BugReport>()
                .Property(br => br.Severity).HasColumnName("Severity")
                .HasMaxLength(20)
                .IsRequired();
            builder.Entity<BugReport>()
                .Property(br => br.Status).HasColumnName("Status")
                .HasMaxLength(20)
                .HasDefaultValue("Open");
            builder.Entity<BugReport>()
                .Property(br => br.ReportedByEmpCode).HasColumnName("ReportedByEmpCode")
                .HasMaxLength(6)
                .IsRequired();
            builder.Entity<BugReport>()
                .Property(br => br.ReportedAt).HasColumnName("ReportedAt")
                .IsRequired();
            builder.Entity<BugReport>()
                .Property(br => br.FixedByEmpCode).HasColumnName("FixedByEmpCode")
                .HasMaxLength(6);
            builder.Entity<BugReport>()
                .Property(br => br.FixedAt).HasColumnName("FixedAt");

            // Configure relationships for BugReport
            builder.Entity<BugReport>()
                .HasOne(br => br.CRF)
                .WithMany(c => c.BugReports)
                .HasForeignKey(br => br.CRFId)
                .OnDelete(DeleteBehavior.Cascade);

            // BugAttachment Configuration
            builder.Entity<BugAttachment>()
                .ToTable("BugAttachments")
                .HasKey(ba => ba.Id);

            builder.Entity<BugAttachment>()
                .Property(ba => ba.Id).HasColumnName("Id");
            builder.Entity<BugAttachment>()
                .Property(ba => ba.BugReportId).HasColumnName("BugReportId")
                .IsRequired();
            builder.Entity<BugAttachment>()
                .Property(ba => ba.FileName).HasColumnName("FileName")
                .HasMaxLength(255)
                .IsRequired();
            builder.Entity<BugAttachment>()
                .Property(ba => ba.FileData).HasColumnName("FileData")
                .IsRequired();
            builder.Entity<BugAttachment>()
                .Property(ba => ba.FileType).HasColumnName("FileType")
                .HasMaxLength(100)
                .IsRequired();
            builder.Entity<BugAttachment>()
                .Property(ba => ba.FileSize).HasColumnName("FileSize")
                .IsRequired();
            builder.Entity<BugAttachment>()
                .Property(ba => ba.UploadedByEmpCode).HasColumnName("UploadedByEmpCode")
                .HasMaxLength(6)
                .IsRequired();
            builder.Entity<BugAttachment>()
                .Property(ba => ba.UploadedAt).HasColumnName("UploadedAt")
                .IsRequired();

            // Configure relationships for BugAttachment
            builder.Entity<BugAttachment>()
                .HasOne(ba => ba.BugReport)
                .WithMany(br => br.Attachments)
                .HasForeignKey(ba => ba.BugReportId)
                .OnDelete(DeleteBehavior.Cascade);

            // ProfilePicture Configuration
            builder.Entity<ProfilePicture>()
                .ToTable("ProfilePictures")
                .HasKey(pp => pp.EmpCode);

            builder.Entity<ProfilePicture>()
                .Property(pp => pp.EmpCode)
                .HasColumnName("EmpCode")
                .HasMaxLength(6)
                .IsRequired();

            builder.Entity<ProfilePicture>()
                .Property(pp => pp.PictureData)
                .HasColumnName("PictureData")
                .IsRequired();

            builder.Entity<ProfilePicture>()
                .Property(pp => pp.ContentType)
                .HasColumnName("ContentType")
                .HasMaxLength(100)
                .IsRequired();

            builder.Entity<ProfilePicture>()
                .Property(pp => pp.FileSize)
                .HasColumnName("FileSize")
                .IsRequired();

            builder.Entity<ProfilePicture>()
                .Property(pp => pp.UploadedAt)
                .HasColumnName("UploadedAt")
                .IsRequired();
        }
    }
}