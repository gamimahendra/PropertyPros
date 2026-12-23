using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// KYC, agreement and receipt files of a customer. Files live in a private storage folder that no public route serves;
/// they are only streamed through the authorized documents endpoint. Identity numbers are stored masked.
/// </summary>
public partial class CustomerDocumentService(IAppDbContext db, ICurrentUser user, IAuditService audit, IFileStorage storage, CustomerService customers)
{
    public const string Folder = "customer-documents";

    public static bool CanView(ICurrentUser u) => u.IsAdmin || u.IsSales;
    public static bool CanUpload(ICurrentUser u) => u.IsAdmin || u.IsSales;
    public static bool CanDelete(ICurrentUser u) => u.IsAdmin;

    public async Task<IReadOnlyList<CustomerDocumentDto>> ListAsync(int customerId, CancellationToken ct)
    {
        if (!CanView(user)) return [];
        await customers.GetAsync(customerId, ct); // 404 for another organization's customer, or an agent's unassigned one
        return await db.CustomerDocuments.AsNoTracking().Where(d => d.CustomerId == customerId).OrderByDescending(d => d.CreatedDate)
            .Select(d => new CustomerDocumentDto(d.Id, d.DocumentType, d.Title, d.MaskedNumber, d.FileName, d.ContentType, d.SizeBytes, d.BookingId,
                d.Booking != null ? d.Booking.BookingNumber : null, d.UploadedBy != null ? d.UploadedBy.FullName : null, d.CreatedDate))
            .ToListAsync(ct);
    }

    public async Task<CustomerDocumentDto> UploadAsync(int customerId, string documentType, string? title, string? number, int? bookingId,
        Stream content, string fileName, long length, CancellationToken ct)
    {
        if (!CanUpload(user)) throw new ForbiddenException();
        await customers.GetAsync(customerId, ct);
        Guard.Against(!CustomerDocumentTypes.All.Contains(documentType), "documentType", "Choose a document type.");
        if (bookingId is { } bid)
            Guard.Against(!await db.Bookings.AnyAsync(b => b.Id == bid && b.CustomerId == customerId, ct), "bookingId", "Choose a booking of this customer.");
        var header = new byte[16];
        var read = await ReadHeaderAsync(content, header, ct);
        var contentType = FileRules.Validate(UploadKind.Document, fileName, length, header.AsSpan(0, read));
        var cleanTitle = InventoryService.Clean(title, "title", "Title", 150) ?? Label(documentType);
        var safeName = SafeFileName(fileName);
        var stored = await storage.SaveAsync(new PrefixedStream(header.AsMemory(0, read), content), safeName, contentType, Folder, ct);
        var doc = new CustomerDocument
        {
            CustomerId = customerId, BookingId = bookingId, DocumentType = documentType, Title = cleanTitle, MaskedNumber = Mask(number),
            FileName = safeName, StoredFileName = stored.StoredFileName, ContentType = contentType, SizeBytes = stored.SizeBytes, UploadedByUserId = user.UserId
        };
        db.CustomerDocuments.Add(doc);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("DocumentUploaded", nameof(Customer), customerId, $"{Label(documentType)} \"{cleanTitle}\" uploaded.", ct);
        return (await ListAsync(customerId, ct)).First(d => d.Id == doc.Id);
    }

    public async Task<(Stream Stream, string ContentType, string FileName)> OpenAsync(int customerId, int documentId, CancellationToken ct)
    {
        if (!CanView(user)) throw new ForbiddenException();
        await customers.GetAsync(customerId, ct);
        var d = await db.CustomerDocuments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == documentId && x.CustomerId == customerId, ct)
            ?? throw new NotFoundException("Document", documentId);
        var stream = await storage.OpenReadAsync(Folder, d.StoredFileName, ct) ?? throw new NotFoundException("Document file", documentId);
        await audit.LogAsync("DocumentViewed", nameof(Customer), customerId, $"Document \"{d.Title}\" opened.", ct);
        return (stream, d.ContentType, d.FileName);
    }

    public async Task DeleteAsync(int customerId, int documentId, CancellationToken ct)
    {
        if (!CanDelete(user)) throw new ForbiddenException();
        await customers.GetAsync(customerId, ct);
        var d = await db.CustomerDocuments.FirstOrDefaultAsync(x => x.Id == documentId && x.CustomerId == customerId, ct) ?? throw new NotFoundException("Document", documentId);
        d.IsDeleted = true; d.DeletedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("DocumentDeleted", nameof(Customer), customerId, $"Document \"{d.Title}\" deleted.", ct);
    }

    /// <summary>Keeps only the last 4 characters: "ABCDE1234F" → "XXXXXX234F".</summary>
    public static string? Mask(string? number)
    {
        var v = Regex.Replace(number ?? "", @"[\s-]", "").ToUpperInvariant();
        if (v.Length == 0) return null;
        Guard.Against(v.Length > 30 || !Regex.IsMatch(v, "^[A-Z0-9]+$"), "number", "The document number may only contain letters and digits.");
        return v.Length <= 4 ? new string('X', v.Length) : new string('X', v.Length - 4) + v[^4..];
    }

    public static string Label(string type) => type switch
    {
        CustomerDocumentTypes.IdentityProof => "Identity Proof", CustomerDocumentTypes.PanCard => "PAN Card", CustomerDocumentTypes.AddressProof => "Address Proof",
        CustomerDocumentTypes.BookingForm => "Booking Form", CustomerDocumentTypes.PaymentReceipt => "Payment Receipt",
        CustomerDocumentTypes.PossessionLetter => "Possession Letter", CustomerDocumentTypes.Agreement => "Agreement", _ => "Other Document"
    };

    private static string SafeFileName(string name)
    {
        var n = Path.GetFileName(name ?? "file");
        n = UnsafeChars().Replace(n, "_");
        return n.Length > 120 ? n[^120..] : n;
    }

    [GeneratedRegex(@"[^\w\.\- ]")] private static partial Regex UnsafeChars();

    private static async Task<int> ReadHeaderAsync(Stream s, byte[] buffer, CancellationToken ct)
    {
        var total = 0;
        while (total < buffer.Length) { var n = await s.ReadAsync(buffer.AsMemory(total), ct); if (n == 0) break; total += n; }
        return total;
    }

    /// <summary>Re-attaches the bytes already read for the signature check in front of the rest of the upload.</summary>
    private sealed class PrefixedStream(ReadOnlyMemory<byte> prefix, Stream rest) : Stream
    {
        private int _pos;
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos < prefix.Length) { var n = Math.Min(count, prefix.Length - _pos); prefix.Span.Slice(_pos, n).CopyTo(buffer.AsSpan(offset)); _pos += n; return n; }
            return rest.Read(buffer, offset, count);
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_pos < prefix.Length) { var n = Math.Min(buffer.Length, prefix.Length - _pos); prefix.Slice(_pos, n).CopyTo(buffer); _pos += n; return n; }
            return await rest.ReadAsync(buffer, ct);
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Customer 360°: the existing customer profile plus bookings, payments, installments, documents, QR visitor entries and one timeline.</summary>
public class Customer360Service(IAppDbContext db, ICurrentUser user, IClock clock, CustomerService customers, BookingService bookings, CustomerDocumentService documents)
{
    public static string Code(int id) => $"CUS-{id:00000}";

    public async Task<Customer360Dto> GetAsync(int id, CancellationToken ct)
    {
        var profile = await customers.GetProfileAsync(id, ct); // scoping (organization, agent) is enforced here
        var fin = InventoryAccess.CanSeeFinancials(user);
        var today = clock.Today;
        await bookings.ExpireReservationsAsync(ct);
        var bookingList = fin ? await bookings.ForCustomerAsync(id, ct) : [];
        var bookingCount = await db.Bookings.CountAsync(b => b.CustomerId == id && BookingStatuses.Active.Contains(b.Status), ct);
        var purchased = await db.Bookings.CountAsync(b => b.CustomerId == id && b.Status == BookingStatuses.Completed, ct);
        var payments = fin ? await bookings.PaymentsAsync(db.CustomerPayments.Where(p => p.CustomerId == id), ct) : [];
        var hiddenCash = fin && !InventoryAccess.CanSeeCash(user) && await db.CustomerPayments.AnyAsync(p => p.CustomerId == id && p.Method == PaymentMethods.Cash, ct);
        var openBookings = bookingList.Where(b => b.Status is BookingStatuses.Reserved or BookingStatuses.Booked or BookingStatuses.Completed).ToList();
        var installments = openBookings.SelectMany(b => b.Installments).ToList();
        var docs = await documents.ListAsync(id, ct);

        var entries = await db.VisitorVisits.AsNoTracking().Where(v => v.Visitor!.CustomerId == id).OrderByDescending(v => v.VisitedAt).Take(100)
            .Select(v => new VisitorEntryDto(v.Id, v.VisitedAt, v.Property!.Title, v.EntrySource, v.Status, v.AssignedAgent != null ? v.AssignedAgent.FullName : null,
                v.Remarks, v.FollowUps.Where(f => f.Status == "Pending").Select(f => (DateTime?)f.DueDate).Min()))
            .ToListAsync(ct);

        var lastInteraction = new DateTime?[]
        {
            profile.Customer.LastActivityDate, profile.Enquiries.Select(e => (DateTime?)e.CreatedDate).DefaultIfEmpty().Max(),
            profile.SiteVisits.Where(v => v.VisitDate <= clock.UtcNow).Select(v => (DateTime?)v.VisitDate).DefaultIfEmpty().Max(),
            entries.Select(e => (DateTime?)e.VisitedAt).DefaultIfEmpty().Max()
        }.Max();
        var nextFollowUp = profile.FollowUps.Where(f => f.Status == FollowUpStatus.Pending).Select(f => (DateTime?)f.DueDate).DefaultIfEmpty().Min();
        var status = purchased > 0 ? "Purchased" : openBookings.Count > 0 ? "Booked"
            : profile.Enquiries.Any(e => e.Status is not (LeadStatus.Lost or LeadStatus.Converted)) ? "Active Lead"
            : profile.Enquiries.Count > 0 ? "Past Lead" : "Contact";

        return new Customer360Dto
        {
            Profile = profile with { Activity = [] },
            CustomerCode = Code(id), CustomerSince = profile.Customer.CreatedDate, LastInteraction = lastInteraction, NextFollowUp = nextFollowUp, Status = status,
            Summary = new Customer360SummaryDto
            {
                Enquiries = profile.Enquiries.Count, SiteVisits = profile.SiteVisits.Count + entries.Count, Bookings = bookingCount, Purchased = purchased,
                BookingValue = fin ? openBookings.Sum(b => b.FinalPrice ?? 0) : null,
                Paid = fin ? payments.Where(p => p.Status == CustomerPaymentStatuses.Received).Sum(p => p.Amount) : null,
                Outstanding = fin ? openBookings.Sum(b => b.Outstanding ?? 0) : null,
                UpcomingInstallments = installments.Count(i => i.State is "Upcoming" or "PartlyPaid"),
                OverdueInstallments = installments.Count(i => i.State == "Overdue"),
                PendingFollowUps = profile.FollowUps.Count(f => f.Status == FollowUpStatus.Pending),
                Documents = docs.Count
            },
            Bookings = bookingList, Payments = payments,
            UpcomingInstallments = installments.Where(i => i.State is "Upcoming" or "PartlyPaid" or "Overdue").OrderBy(i => i.DueDate).Take(50).ToList(),
            Documents = docs, VisitorEntries = entries,
            CanSeeFinancials = fin, CanBook = InventoryAccess.CanBook(user), CanRecordPayment = InventoryAccess.CanBook(user),
            CanManageDocuments = CustomerDocumentService.CanUpload(user), CanDeleteDocuments = CustomerDocumentService.CanDelete(user), HiddenCashPayments = hiddenCash
        };
    }

    /// <summary>One chronological timeline, newest first, loaded a page at a time.</summary>
    public async Task<TimelinePageDto> TimelineAsync(int id, int page, int pageSize, CancellationToken ct)
    {
        var profile = await customers.GetProfileAsync(id, ct);
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 5, 100);
        var fin = InventoryAccess.CanSeeFinancials(user);
        var items = new List<CustomerActivityDto>(profile.Activity)
        {
            new(profile.Customer.CreatedDate, "Registration", "Customer registered", $"{Code(id)} · source {profile.Customer.Source}", null)
        };
        items.AddRange(profile.FollowUps.Where(f => f.Status == FollowUpStatus.Pending)
            .Select(f => new CustomerActivityDto(f.DueDate, "FollowUp", $"{f.FollowUpType} follow-up due", f.Notes, f.AssignedAgentName)));
        items.AddRange(await db.VisitorVisits.AsNoTracking().Where(v => v.Visitor!.CustomerId == id)
            .Select(v => new CustomerActivityDto(v.VisitedAt, "QrVisit", (v.EntrySource == "QR" ? "QR visitor entry" : "Walk-in visit") + " · " + v.Property!.Title, v.Remarks,
                v.AssignedAgent != null ? v.AssignedAgent.FullName : null)).ToListAsync(ct));
        var bookingRows = await db.Bookings.AsNoTracking().Where(b => b.CustomerId == id)
            .Select(b => new { b.BookingNumber, b.Status, b.CreatedDate, b.CancelledAt, b.CancelReason, Unit = b.Property!.UnitNumber, Title = b.Property.Title,
                By = b.CreatedBy != null ? b.CreatedBy.FullName : null, b.FinalPrice }).ToListAsync(ct);
        foreach (var b in bookingRows)
        {
            items.Add(new(b.CreatedDate, "Booking", $"{(b.Status == BookingStatuses.Reserved || (b.Status is BookingStatuses.Expired) ? "Flat reserved" : "Flat booked")} · {b.BookingNumber}",
                $"{b.Title}{(b.Unit is null ? "" : $" (flat {b.Unit})")}{(fin ? $" · {PriceFormatter.Format(b.FinalPrice)}" : "")}", b.By));
            if (b.CancelledAt is { } c) items.Add(new(c, "BookingCancelled", $"Booking cancelled · {b.BookingNumber}", b.CancelReason, null));
        }
        if (fin)
        {
            var q = db.CustomerPayments.AsNoTracking().Where(p => p.CustomerId == id);
            if (!InventoryAccess.CanSeeCash(user)) q = q.Where(p => p.Method != PaymentMethods.Cash);
            items.AddRange(await q.Select(p => new CustomerActivityDto(p.CreatedDate, "Payment", "Payment received · " + p.ReceiptNumber,
                p.Method + (p.Status == CustomerPaymentStatuses.Reversed ? " (reversed)" : ""), p.CreatedBy != null ? p.CreatedBy.FullName : null)).ToListAsync(ct));
            var amounts = await q.Select(p => new { p.ReceiptNumber, p.Amount }).ToDictionaryAsync(p => p.ReceiptNumber, p => p.Amount, ct);
            items = items.Select(i => i.Type == "Payment" && amounts.TryGetValue(i.Title[(i.Title.LastIndexOf(' ') + 1)..], out var a)
                ? i with { Description = $"{PriceFormatter.Format(a)} · {i.Description}" } : i).ToList();
        }
        if (CustomerDocumentService.CanView(user))
            items.AddRange(await db.CustomerDocuments.AsNoTracking().Where(d => d.CustomerId == id)
                .Select(d => new CustomerActivityDto(d.CreatedDate, "Document", "Document uploaded · " + d.Title, d.DocumentType, d.UploadedBy != null ? d.UploadedBy.FullName : null)).ToListAsync(ct));

        var ordered = items.OrderByDescending(i => i.Date).ToList();
        var slice = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new TimelinePageDto(slice, page, pageSize, ordered.Count > page * pageSize);
    }
}
