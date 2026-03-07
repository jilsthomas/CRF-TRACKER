using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace CRFTracker.Services
{
    public class SessionTimeoutService
    {
        private readonly ILogger<SessionTimeoutService> _logger;
        private const string LastActivityKey = "LastActivity";
        private const string SessionStartKey = "SessionStart";
        private const string TimerVisibleKey = "TimerVisible";
        private readonly TimeSpan _totalTimeout = TimeSpan.FromMinutes(30);
        private readonly TimeSpan _timerShowDelay = TimeSpan.FromMinutes(5);

        public SessionTimeoutService(ILogger<SessionTimeoutService> logger)
        {
            _logger = logger;
        }

        public async Task<bool> ValidateSessionAsync(HttpContext context)
        {
            try
            {
                if (!context.User.Identity?.IsAuthenticated == true)
                    return false;

                var lastActivityJson = context.Session.GetString(LastActivityKey);
                if (string.IsNullOrEmpty(lastActivityJson))
                {
                    // Initialize if not set
                    await UpdateLastActivityAsync(context);
                    return true;
                }

                var lastActivity = JsonSerializer.Deserialize<DateTime>(lastActivityJson);
                var timeSinceLastActivity = DateTime.UtcNow - lastActivity;

                if (timeSinceLastActivity > _totalTimeout)
                {
                    _logger.LogInformation("Session timeout reached for user: {User}",
                        context.User.Identity.Name);
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error validating session for user: {User}",
                    context.User.Identity?.Name);
                return false;
            }
        }

        public async Task UpdateLastActivityAsync(HttpContext context)
        {
            try
            {
                if (context.User.Identity?.IsAuthenticated == true)
                {
                    var now = DateTime.UtcNow;

                    // Set session start time if not set
                    var sessionStartJson = context.Session.GetString(SessionStartKey);
                    if (string.IsNullOrEmpty(sessionStartJson))
                    {
                        context.Session.SetString(SessionStartKey, JsonSerializer.Serialize(now));
                    }

                    // Update last activity time
                    context.Session.SetString(LastActivityKey, JsonSerializer.Serialize(now));

                    // Hide timer since user is active
                    context.Session.Remove(TimerVisibleKey);

                    _logger.LogDebug("Updated last activity for user: {User}", context.User.Identity.Name);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating last activity for user: {User}",
                    context.User.Identity?.Name);
            }
        }

        public (int RemainingSeconds, bool ShouldShowTimer) GetSessionStatus(HttpContext context)
        {
            try
            {
                var lastActivityJson = context.Session.GetString(LastActivityKey);
                var timerVisibleJson = context.Session.GetString(TimerVisibleKey);

                if (string.IsNullOrEmpty(lastActivityJson))
                    return (0, false);

                var lastActivity = JsonSerializer.Deserialize<DateTime>(lastActivityJson);
                var now = DateTime.UtcNow;

                // Calculate inactivity time
                var inactivityTime = now - lastActivity;
                var remainingSeconds = (int)(_totalTimeout - inactivityTime).TotalSeconds;

                // Ensure remaining seconds is not negative
                if (remainingSeconds < 0) remainingSeconds = 0;

                // Determine if timer should be shown
                bool shouldShowTimer = false;

                // Show timer only after 5 minutes of inactivity
                if (inactivityTime >= _timerShowDelay)
                {
                    // Mark timer as shown
                    if (string.IsNullOrEmpty(timerVisibleJson))
                    {
                        context.Session.SetString(TimerVisibleKey, "true");
                    }
                    shouldShowTimer = true;
                }
                else
                {
                    // Remove timer flag if user becomes active again
                    context.Session.Remove(TimerVisibleKey);
                }

                return (remainingSeconds, shouldShowTimer);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session status for user: {User}",
                    context.User.Identity?.Name);
                return (0, false);
            }
        }

        public void ResetSessionTimer(HttpContext context)
        {
            try
            {
                if (context.User.Identity?.IsAuthenticated == true)
                {
                    var now = DateTime.UtcNow;

                    // Reset session start time
                    context.Session.SetString(SessionStartKey, JsonSerializer.Serialize(now));

                    // Reset last activity time
                    context.Session.SetString(LastActivityKey, JsonSerializer.Serialize(now));

                    // Hide timer
                    context.Session.Remove(TimerVisibleKey);

                    _logger.LogDebug("Session timer reset for user: {User}", context.User.Identity.Name);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error resetting session timer for user: {User}",
                    context.User.Identity?.Name);
            }
        }
    }
}