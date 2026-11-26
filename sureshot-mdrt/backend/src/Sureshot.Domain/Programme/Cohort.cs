namespace Sureshot.Domain.Programme;

public class Cohort : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>IANA time zone the programme runs in. Programme dates are local to it.</summary>
    public string TimeZone { get; set; } = "Asia/Kolkata";
    /// <summary>Day 1 of the programme, set by an admin. Null until scheduled.</summary>
    public DateOnly? Day1Date { get; set; }
    public TimeOnly Day1Time { get; set; } = new(9, 0);
    public int ProgrammeLengthDays { get; set; } = 365;
    public TimeOnly DailyReportCutoff { get; set; } = new(23, 59);
    public int ReportGraceMinutes { get; set; } = 120;
    /// <summary>Code agents type when requesting access. Unique; can be rotated or cleared.</summary>
    public string? InviteCode { get; set; }
    public bool IsArchived { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Last programme day (inclusive): day 1 + length - 1.</summary>
    public DateOnly? EndDate => Day1Date?.AddDays(ProgrammeLengthDays - 1);
}

public enum EnrolmentStatus
{
    Active = 0,
    Withdrawn = 1,
    Completed = 2,
}

/// <summary>An agent in a cohort. Every programme record hangs off an enrolment.</summary>
public class Enrolment : Entity
{
    public Guid UserId { get; set; }
    public Guid CohortId { get; set; }
    public Cohort? Cohort { get; set; }
    public EnrolmentStatus Status { get; set; }
    public DateTimeOffset EnrolledAt { get; set; }
}
