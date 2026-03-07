

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using CRFTracker.Data;
using CRFTracker.Models;
using CRFTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Session;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews()
    .AddRazorRuntimeCompilation()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = null;
        options.JsonSerializerOptions.WriteIndented = true;
    });

// Add session with 30-minute timeout
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Name = ".CRFTracker.Session";
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
});

// Add distributed memory cache for session
builder.Services.AddDistributedMemoryCache();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequiredLength = 1;
    options.Password.RequiredUniqueChars = 0;

    // Lockout settings
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

// Configure application cookie with 30-minute timeout
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    options.SlidingExpiration = true;
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.LogoutPath = "/Account/Logout";
    options.Cookie.Name = ".CRFTracker.Auth";
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;

    // Important for session timeout
    options.Events = new CookieAuthenticationEvents
    {
        OnRedirectToLogin = context =>
        {
            // If it's an AJAX request, return 401 instead of redirecting
            if (context.Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                context.Response.StatusCode = 401;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        },
        OnValidatePrincipal = async context =>
        {
            // This can be used for custom session validation
            // But we're using middleware for session timeout
            await Task.CompletedTask;
        }
    };
});

builder.Services.AddScoped<CustomUserManager>();
builder.Services.AddScoped<DepartmentHeadSyncService>();
builder.Services.AddScoped<SessionTimeoutService>();

// Add logging
builder.Services.AddLogging(logging =>
{
    logging.ClearProviders();
    logging.AddConsole();
    logging.AddDebug();
    logging.SetMinimumLevel(LogLevel.Information);
});

// Add response caching
builder.Services.AddResponseCaching();

// Add anti-forgery with custom options
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.Name = "XSRF-TOKEN";
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();

// Serve static files with cache
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // Cache static files for 1 year
        ctx.Context.Response.Headers.Append("Cache-Control", "public, max-age=31536000, immutable");
    }
});

app.UseRouting();

// Use session before authentication
app.UseSession();

app.UseAuthentication();
app.UseAuthorization();

// ADD THIS: Middleware to handle base path for production
app.Use(async (context, next) =>
{
    // Store the base path for use in JavaScript
    var pathBase = context.Request.PathBase;
    if (!string.IsNullOrEmpty(pathBase) && pathBase != "/")
    {
        context.Items["AppBasePath"] = pathBase;
    }
    await next();
});

// Custom middleware for session timeout - ENHANCED VERSION
app.Use(async (context, next) =>
{
    var sessionTimeoutService = context.RequestServices.GetRequiredService<SessionTimeoutService>();
    var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();

    // Only process authenticated users
    if (context.User.Identity?.IsAuthenticated == true)
    {
        try
        {
            // Check if session is valid
            var isSessionValid = await sessionTimeoutService.ValidateSessionAsync(context);

            if (!isSessionValid)
            {
                logger.LogInformation("Session expired for user: {User}", context.User.Identity.Name);

                // Store the fact that we're logging out due to timeout
                context.Items["SessionTimeout"] = true;

                // Clear session completely
                context.Session.Clear();

                // Sign out using the SignInManager for proper cleanup
                var signInManager = context.RequestServices.GetRequiredService<SignInManager<ApplicationUser>>();
                await signInManager.SignOutAsync();

                // Clear ALL authentication cookies
                var cookieNames = new[] {
                    ".CRFTracker.Auth",
                    ".AspNetCore.Identity.Application",
                    ".AspNetCore.Auth"
                };

                foreach (var cookieName in cookieNames)
                {
                    context.Response.Cookies.Delete(cookieName, new CookieOptions
                    {
                        Path = "/",
                        HttpOnly = true,
                        Secure = context.Request.IsHttps,
                        SameSite = SameSiteMode.Strict
                    });
                }

                // Also clear any session cookie
                context.Response.Cookies.Delete(".CRFTracker.Session", new CookieOptions
                {
                    Path = "/",
                    HttpOnly = true,
                    Secure = context.Request.IsHttps
                });

                // Clear browser cache headers
                context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
                context.Response.Headers["Pragma"] = "no-cache";
                context.Response.Headers["Expires"] = "0";

                // If it's an AJAX request, return 401
                if (context.Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    context.Response.StatusCode = 401;
                    await context.Response.WriteAsync("Session expired");
                    return;
                }

                // Redirect to login with timeout parameter
                context.Response.Redirect("/Account/Login?timeout=true");
                return;
            }

            // Update last activity for non-excluded paths
            var path = context.Request.Path.Value?.ToLower();
            var excludedPaths = new[]
            {
                "/crf/getsessionstatus",
                "/crf/activityheartbeat",
                "/crf/resetsessiontimer",
                "/account/checksession",
                "/account/keepsessionalive",
                "/account/forcelogout",
                "/profile/getcurrentuserprofile",
                "/profile/getprofile",
                "/profile/uploadprofilepicture",
                "/profile/deleteprofilepicture",
                "/tester/checkforupdates",
                "/tester/reportbug",
                "/api/bugreport"
            };

            // Check if current path matches any excluded path (case-insensitive)
            bool isExcluded = false;
            foreach (var excludedPath in excludedPaths)
            {
                if (path?.Contains(excludedPath) == true)
                {
                    isExcluded = true;
                    break;
                }
            }

            if (!isExcluded)
            {
                await sessionTimeoutService.UpdateLastActivityAsync(context);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error in session timeout middleware for user: {User}",
                context.User.Identity?.Name);
            // Continue to next middleware even if there's an error
        }
    }

    await next();
});

// Security headers middleware
app.Use(async (context, next) =>
{
    // Add security headers
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["X-XSS-Protection"] = "1; mode=block";

    // For authenticated pages, prevent caching
    if (context.User.Identity?.IsAuthenticated == true)
    {
        context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Expires"] = "0";
    }

    await next();
});

// FIXED: Add explicit endpoint routing to handle both route patterns
app.UseEndpoints(endpoints =>
{
    // Route for main Details page (with id in route)
    endpoints.MapControllerRoute(
        name: "details",
        pattern: "CRF/Details/{id:int}",
        defaults: new { controller = "CRF", action = "Details" });

    // Route for DetailsPartial (using query parameter)
    endpoints.MapControllerRoute(
        name: "detailsPartial",
        pattern: "CRF/DetailsPartial",
        defaults: new { controller = "CRF", action = "DetailsPartial" });

    // Session-related endpoints
    endpoints.MapControllerRoute(
        name: "sessionStatus",
        pattern: "CRF/GetSessionStatus",
        defaults: new { controller = "CRF", action = "GetSessionStatus" });

    endpoints.MapControllerRoute(
        name: "activityHeartbeat",
        pattern: "CRF/ActivityHeartbeat",
        defaults: new { controller = "CRF", action = "ActivityHeartbeat" });

    endpoints.MapControllerRoute(
        name: "resetSession",
        pattern: "CRF/ResetSessionTimer",
        defaults: new { controller = "CRF", action = "ResetSessionTimer" });

    // Catch-all route for other actions
    endpoints.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");
});

// Seed roles and sync department heads
using (var scope = app.Services.CreateScope())
{
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    string[] roleNames = { "ADMIN", "DEPARTMENTHEAD", "USER", "CTO", "TEAMLEAD", "DEVELOPER", "TESTER" };

    foreach (var roleName in roleNames)
    {
        var roleExists = await roleManager.RoleExistsAsync(roleName);
        if (!roleExists)
        {
            logger.LogInformation("Creating role: {RoleName}", roleName);
            await roleManager.CreateAsync(new IdentityRole { Name = roleName, NormalizedName = roleName.ToUpper() });
        }
    }
}

using (var scope = app.Services.CreateScope())
{
    var syncService = scope.ServiceProvider.GetRequiredService<DepartmentHeadSyncService>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        logger.LogInformation("Running DepartmentHeadMaster → Credentials sync on startup...");
        await syncService.SyncDepartmentHeadsAsync();
        logger.LogInformation("Department head sync completed successfully.");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Failed to sync department heads on startup.");
    }
}

// CREATE STANDALONE HARDCODED ADMIN USER (NO EMP_MASTER REQUIRED)
using (var scope = app.Services.CreateScope())
{
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        string adminEmpCode = "190000";  // Changed to 190000 as per your update
        string adminPassword = "Mahofin@1";

        // Check if admin user already exists in Identity
        var existingUser = await userManager.FindByNameAsync(adminEmpCode);

        if (existingUser == null)
        {
            // Create new ApplicationUser - STANDALONE, NO EMP_MASTER REQUIRED
            var adminUser = new ApplicationUser
            {
                UserName = adminEmpCode,
                EmpName = "System Administrator",  // Hardcoded name
                Department = "SYSTEM ADMINISTRATION",  // Hardcoded department
                EmpRole = "SYSTEM ADMIN",  // Hardcoded employee role
                FullEmpCode = adminEmpCode,
                CustomRole = "ADMIN",
                Email = $"admin{adminEmpCode}@system.local",
                NormalizedEmail = $"admin{adminEmpCode}@system.local".ToUpper(),
                NormalizedUserName = adminEmpCode.ToUpper(),
                EmailConfirmed = true,
                PhoneNumberConfirmed = true,
                TwoFactorEnabled = false,
                LockoutEnabled = false,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };

            // Create user with password
            var result = await userManager.CreateAsync(adminUser, adminPassword);

            if (result.Succeeded)
            {
                // Ensure ADMIN role exists
                if (!await roleManager.RoleExistsAsync("ADMIN"))
                {
                    await roleManager.CreateAsync(new IdentityRole("ADMIN"));
                }

                // Add to ADMIN role in Identity
                await userManager.AddToRoleAsync(adminUser, "ADMIN");

                // Add to Credentials table (your custom role system)
                var credential = new Credential
                {
                    EmpCode = adminEmpCode,
                    Role = "ADMIN",
                    Department = ""
                };

                // Remove any existing credentials for this user
                var existingCreds = context.Credentials
                    .Where(c => c.EmpCode == adminEmpCode)
                    .ToList();

                if (existingCreds.Any())
                {
                    context.Credentials.RemoveRange(existingCreds);
                }

                context.Credentials.Add(credential);
                await context.SaveChangesAsync();

                logger.LogInformation("STANDALONE ADMIN USER CREATED SUCCESSFULLY!");
                logger.LogInformation("Username: {EmpCode}", adminEmpCode);
                logger.LogInformation("Password: {Password}", adminPassword);
                logger.LogInformation("Role: ADMIN (Full System Access)");
            }
            else
            {
                logger.LogError("Failed to create admin user: {Errors}",
                    string.Join(", ", result.Errors.Select(e => e.Description)));
            }
        }
        else
        {
            // Ensure user has ADMIN role
            var isInRole = await userManager.IsInRoleAsync(existingUser, "ADMIN");

            if (!isInRole)
            {
                await userManager.AddToRoleAsync(existingUser, "ADMIN");
            }

            // Update CustomRole field
            existingUser.CustomRole = "ADMIN";
            await userManager.UpdateAsync(existingUser);

            // Ensure Credentials table has ADMIN entry
            var existingCred = await context.Credentials
                .FirstOrDefaultAsync(c => c.EmpCode == adminEmpCode && c.Role == "ADMIN");

            if (existingCred == null)
            {
                // Remove any non-ADMIN credentials
                var userCreds = context.Credentials
                    .Where(c => c.EmpCode == adminEmpCode)
                    .ToList();

                if (userCreds.Any())
                {
                    context.Credentials.RemoveRange(userCreds);
                }

                // Add ADMIN credential
                context.Credentials.Add(new Credential
                {
                    EmpCode = adminEmpCode,
                    Role = "ADMIN",
                    Department = ""
                });

                await context.SaveChangesAsync();
            }

            // Always update password to ensure it's correct
            var token = await userManager.GeneratePasswordResetTokenAsync(existingUser);
            await userManager.ResetPasswordAsync(existingUser, token, adminPassword);

            logger.LogInformation("Standalone admin user updated and password reset: {EmpCode}", adminEmpCode);
        }
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error creating/updating standalone admin user");
    }
}

app.Run();