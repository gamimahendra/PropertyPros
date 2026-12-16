namespace PropertyPro.Infrastructure.Persistence;

public sealed class PropertyEmail : QueuedEmail
{
    public int PropertyId { get; set; }
    public int CreatorId { get; set; }
    public Guid RequestId { get; set; }
    public string RequestHash { get; set; } = "";
}

public sealed class LeadEmail : QueuedEmail
{
    public int LeadId { get; set; }
    public int CreatorId { get; set; }
    public Guid RequestId { get; set; }
    public string Audience { get; set; } = "";
    public string Subject { get; set; } = "";
}

public abstract class QueuedEmail
{
    public int Id { get; set; }
    public string Recipient { get; set; } = "";
    public string Body { get; set; } = "";
    public string Status { get; set; } = "Pending";
    public int Attempts { get; set; }
    public DateTime AvailableAt { get; set; }
    public Guid? Lease { get; set; }
    public DateTime? SentAt { get; set; }
    public string Error { get; set; } = "";
}

// Read-only views also work in installations which never deployed partner intake.
public sealed class LegacyListingApproval
{
    public int PropertyId { get; set; }
    public bool Approved { get; set; }
}

public sealed class LegacyMediaReviewer
{
    public int UserId { get; set; }
}
