using PropSelect.Domain.Common;

namespace PropSelect.Domain.Crm;

public enum CrmDeliveryStatus { Waiting, Sent, Failed }

/// <summary>
/// The promise to send one inquiry to the workspace's CRM. Saved together with the inquiry,
/// so an inquiry is never stored without it. Afterwards it records where the lead is.
/// </summary>
public sealed class CrmDelivery : ITenantOwned
{
    public const int MaxRejections = 5;

    private static readonly TimeSpan[] Delays =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1)];

    private CrmDelivery() { }

    public CrmDelivery(Guid tenantId, Guid inquiryId, DateTime nowUtc) =>
        (TenantId, InquiryId, CreatedAt, NextAttemptAt) = (tenantId, inquiryId, nowUtc, nowUtc);

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid InquiryId { get; private set; }
    public CrmDeliveryStatus Status { get; private set; }
    public int Attempts { get; private set; }
    /// <summary>How often the CRM answered but refused the lead. Only these count towards giving up.</summary>
    public int Rejections { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? LastAttemptAt { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public string? Problem { get; private set; }
    /// <summary>The CRM's own explanation. Shown to administrators and never logged.</summary>
    public string? ProblemDetail { get; private set; }
    public DateTime? SentAt { get; private set; }
    public int? LeadId { get; private set; }
    /// <summary>Kept with the lead, so it still works after connecting to another database.</summary>
    public string? LeadUrl { get; private set; }

    public void Sent(int leadId, string leadUrl, DateTime nowUtc)
    {
        Attempted(null, null, nowUtc);
        (Status, LeadId, LeadUrl, SentAt) = (CrmDeliveryStatus.Sent, leadId, leadUrl, nowUtc);
    }

    /// <summary>Not this inquiry's fault, so it stays in the queue however long it takes.</summary>
    public void Postpone(string problem, DateTime nowUtc)
    {
        Attempted(problem, null, nowUtc);
        NextAttemptAt = nowUtc + Delays[0];
    }

    public void Reject(string problem, string? detail, DateTime nowUtc)
    {
        Attempted(problem, detail, nowUtc);
        if (++Rejections >= MaxRejections) Status = CrmDeliveryStatus.Failed;
        else NextAttemptAt = nowUtc + Delay(Rejections);
    }

    public void Retry(DateTime nowUtc)
    {
        if (Status == CrmDeliveryStatus.Sent) return;
        (Status, Rejections, NextAttemptAt) = (CrmDeliveryStatus.Waiting, 0, nowUtc);
    }

    public static TimeSpan Delay(int failures) => Delays[Math.Clamp(failures - 1, 0, Delays.Length - 1)];

    private void Attempted(string? problem, string? detail, DateTime nowUtc)
    {
        Attempts++;
        LastAttemptAt = nowUtc;
        Problem = problem;
        ProblemDetail = detail is { Length: > 500 } ? detail[..500] : detail;
    }
}
