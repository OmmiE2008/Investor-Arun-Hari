using Microsoft.EntityFrameworkCore;

namespace Sureshot.Application.Common;

/// <summary>Admin-editable settings with code defaults. Nothing about programme rules is hard-coded elsewhere.</summary>
public class SettingsService(IAppDbContext db)
{
    public static readonly IReadOnlyDictionary<string, (string Default, string Description)> Known = new Dictionary<string, (string, string)>
    {
        ["auth.temp_password_days"] = ("7", "Days an admin-issued temporary password stays valid."),
        ["auth.lockout_threshold"] = ("5", "Failed sign-ins that lock an account."),
        ["auth.lockout_window_minutes"] = ("15", "Window in which failed sign-ins are counted."),
        ["auth.lockout_minutes"] = ("15", "How long a locked account stays locked."),
        ["auth.refresh_token_days"] = ("30", "Days a device stays signed in without use."),
        ["import.max_rows"] = ("2000", "Maximum rows in one bulk import file."),
        ["programme.default_length_days"] = ("365", "Default programme length for new cohorts."),
        ["daily.working_days_per_week"] = ("6", "Working days per week, used to turn weekly goals into daily targets."),
        ["daily.reminder_minutes_before_cutoff"] = ("120", "When to remind agents who have not reported today."),
        ["leave.max_days_per_year"] = ("24", "Leave days an agent can take in the programme year."),
        ["leave.max_days_per_request"] = ("14", "Longest single leave request."),
        ["files.max_mb"] = ("50", "Largest file an upload may be, in megabytes."),
        ["queries.first_response_hours.urgent"] = ("4", "Hours to first reply on an urgent query before it escalates."),
        ["queries.first_response_hours.high"] = ("8", "Hours to first reply on a high-priority query."),
        ["queries.first_response_hours.normal"] = ("24", "Hours to first reply on a normal query."),
        ["queries.first_response_hours.low"] = ("48", "Hours to first reply on a low-priority query."),
        ["queries.resolution_hours"] = ("72", "Hours to resolve a query before it escalates."),
        ["privacy.response_days"] = ("30", "Days to complete a data export, deletion or correction request."),
        ["retention.voice_days"] = ("90", "Days a voice report's transcript and audio are kept after the day it covers. The confirmed numbers stay in the daily report."),
        ["retention.notifications_days"] = ("180", "Days a read notification is kept."),
        ["retention.practice_days"] = ("365", "Days a role-play conversation is kept. Scores and feedback stay."),
        ["retention.sessions_days"] = ("30", "Days an ended sign-in is kept for security review."),
        ["privacy.export_days"] = ("7", "Days a completed data export stays downloadable."),
        ["queries.auto_close_days"] = ("7", "Days after resolution before a query closes by itself."),
        ["community.report_threshold"] = ("3", "Reports that hide a post or comment until a moderator reviews it."),
        ["webinars.join_open_minutes"] = ("15", "Minutes before the start when the join link appears."),
        ["leave.max_days_per_month"] = ("6", "Leave days an agent can take in one calendar month."),
        ["mdrt.target_premium"] = ("0", "First-year premium needed for MDRT in the programme year. 0 = not set yet (decision D-05)."),
        ["performance.green_from"] = ("80", "Performance score (0-100) from which an agent's app turns green."),
        ["performance.amber_from"] = ("50", "Performance score from which the app is orange; below this it is red."),
        ["community.max_post_length"] = ("1000", "Longest community post."),
        ["accountability.settlement_date"] = ("2028-01-01", "Date from which approved rewards and penalties take effect (the brief: review and settlement in January 2028)."),
    };

    public async Task<int> GetIntAsync(string key, CancellationToken ct = default)
    {
        var value = await GetAsync(key, ct);
        return int.Parse(value);
    }

    public async Task<string> GetAsync(string key, CancellationToken ct = default)
    {
        var row = await db.SystemSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is not null) return row.Value;
        return Known.TryGetValue(key, out var d) ? d.Default : throw new KeyNotFoundException(key);
    }
}
