using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// Reservations, bookings and customer payments. Every write runs inside one per-organization SQL application lock and
/// transaction, so two users can never book the same flat or take the same receipt number; the filtered unique index
/// UX_Bookings_ActiveUnit refuses a second active booking even if the lock were bypassed. The booking (not a separate
/// status column) is the source of truth for the flat's availability; Property.Status is kept in step for the website.
/// </summary>
public class BookingService(IAppDbContext db, ICurrentUser user, IAuditService audit, IClock clock, IExclusiveLock exclusive, CustomerService customers)
{
    private const int MaxReservationDays = 30;

    private string LockKey => $"bookings:{user.OrganizationId ?? 0}";

    // ───────── Reservations that lapsed ─────────
    public async Task ExpireReservationsAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var lapsed = await db.Bookings.Where(b => b.Status == BookingStatuses.Reserved && b.ReservedUntil != null && b.ReservedUntil < today).ToListAsync(ct);
        if (lapsed.Count == 0) return;
        foreach (var b in lapsed)
        {
            b.Status = BookingStatuses.Expired;
            await SyncPropertyAsync(b.PropertyId, null, ct);
            db.UnitStatusHistory.Add(new UnitStatusChange { PropertyId = b.PropertyId, BookingId = b.Id, Action = "ReservationExpired",
                FromStatus = UnitStatuses.Reserved, ToStatus = UnitStatuses.Available, Reason = $"Reservation lapsed on {b.ReservedUntil:dd MMM yyyy}." });
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { /* another request expired them first */ }
    }

    // ───────── Create ─────────
    public Task<BookingDto> CreateAsync(BookingCreateDto dto, CancellationToken ct)
    {
        EnsureCanBook();
        return exclusive.RunAsync(LockKey, async () =>
        {
            await ExpireReservationsAsync(ct);
            var reserve = dto.Mode switch { "Reserve" => true, "Book" => false, _ => throw new ValidationException("mode", "Choose Reserve or Book.") };
            var p = await db.Properties.FirstOrDefaultAsync(x => x.Id == dto.PropertyId && x.ProjectId != null, ct)
                ?? throw new ValidationException("propertyId", "Choose a flat from your inventory.");
            Guard.Against(p.Purpose != PropertyPurpose.Sale, "propertyId", "Only flats for sale can be booked.");
            var active = await db.Bookings.Where(b => b.PropertyId == p.Id && BookingStatuses.Active.Contains(b.Status)).FirstOrDefaultAsync(ct);
            var status = InventoryRules.UnitStatus(p.Status, p.IsBlocked, active?.Status);
            if (status != UnitStatuses.Available)
                throw new ConflictException(status switch
                {
                    UnitStatuses.Sold => "This flat is already sold.",
                    UnitStatuses.Blocked => "This flat is blocked and cannot be booked.",
                    UnitStatuses.Reserved => $"This flat is reserved ({active!.BookingNumber}). Convert or release that reservation first.",
                    _ => $"This flat is already booked ({active!.BookingNumber})."
                });

            var customerId = await ResolveCustomerAsync(dto, ct);
            Lead? lead = null;
            if (dto.LeadId is { } lid)
            {
                lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == lid, ct) ?? throw new ValidationException("leadId", "Choose a valid lead.");
                Guard.Against(lead.CustomerId != customerId, "leadId", "The lead belongs to another customer.");
                Guard.Against(lead.Status is LeadStatus.Converted or LeadStatus.Lost, "leadId", "This lead is already closed.");
            }

            var today = clock.Today;
            Guard.Against(dto.BookingDate == default, "bookingDate", "Booking date is required.");
            Guard.Against(dto.BookingDate > today, "bookingDate", "Booking date cannot be in the future.");
            Guard.Against(dto.BookingDate < today.AddYears(-1), "bookingDate", "Booking date is too far in the past.");
            if (reserve)
            {
                Guard.Against(dto.ReservedUntil is null, "reservedUntil", "Choose how long to hold the flat.");
                Guard.Against(dto.ReservedUntil < today, "reservedUntil", "'Reserved until' cannot be in the past.");
                Guard.Against(dto.ReservedUntil > today.AddDays(MaxReservationDays), "reservedUntil", $"A flat can be reserved for at most {MaxReservationDays} days.");
            }

            var additional = Money(dto.AdditionalCharges ?? p.AdditionalCharges ?? 0, "additionalCharges", "Additional charges");
            var discount = Money(dto.DiscountAmount ?? p.DiscountAmount ?? 0, "discountAmount", "Discount");
            Guard.Against(discount > p.Price + additional, "discountAmount", "Discount cannot be more than the property price.");
            var final = p.Price + additional - discount;
            var bookingAmount = Money(dto.BookingAmount, "bookingAmount", "Booking amount");
            Guard.Against(bookingAmount > final, "bookingAmount", "Booking amount cannot be more than the final price.");
            Guard.Against(!reserve && bookingAmount <= 0, "bookingAmount", "Enter the booking amount.");

            var b = new Booking
            {
                BookingNumber = await NextNumberAsync("BK", ct), PropertyId = p.Id, CustomerId = customerId, LeadId = lead?.Id,
                AgentId = user.IsAgent ? user.AgentId : lead?.AssignedAgentId ?? p.AgentId,
                Status = reserve ? BookingStatuses.Reserved : BookingStatuses.Booked, BookingDate = dto.BookingDate,
                ReservedUntil = reserve ? dto.ReservedUntil : null, BasePrice = p.Price, AdditionalCharges = additional, DiscountAmount = discount,
                FinalPrice = final, BookingAmount = bookingAmount, Remarks = InventoryService.Clean(dto.Remarks, "remarks", "Remarks", 1000),
                CreatedByUserId = user.UserId
            };
            AddInstallments(b, dto.Installments, final, dto.BookingDate);
            db.Bookings.Add(b);
            await SyncPropertyAsync(p.Id, b.Status, ct);
            db.UnitStatusHistory.Add(new UnitStatusChange { PropertyId = p.Id, Action = reserve ? "Reserved" : "Booked",
                FromStatus = UnitStatuses.Available, ToStatus = reserve ? UnitStatuses.Reserved : UnitStatuses.BookingInProgress,
                Reason = $"{b.BookingNumber}{(reserve ? $" until {b.ReservedUntil:dd MMM yyyy}" : "")}", ChangedByUserId = user.UserId });
            await SaveUniqueAsync(ct);
            await LinkHistoryAsync(b, ct);
            if (!reserve) await ConvertLeadAsync(b, p, ct);
            if (dto.InitialPayment is { } pay) await AddPaymentCoreAsync(b, pay, ct);
            await TouchCustomerAsync(customerId, ct);
            await audit.LogAsync(reserve ? "Reserved" : "Booked", nameof(Booking), b.Id,
                $"{b.BookingNumber}: flat {p.UnitNumber} ({p.PropertyCode}) {(reserve ? "reserved" : "booked")} for customer #{customerId}.", ct);
            return await GetAsync(b.Id, ct);
        }, ct);
    }

    /// <summary>Turns a reservation into a booking for the same customer.</summary>
    public Task<BookingDto> ConvertAsync(int id, ConvertReservationDto dto, CancellationToken ct)
    {
        EnsureCanBook();
        return exclusive.RunAsync(LockKey, async () =>
        {
            await ExpireReservationsAsync(ct);
            var b = await db.Bookings.Include(x => x.Installments).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Booking", id);
            Guard.Against(b.Status != BookingStatuses.Reserved, "status", b.Status == BookingStatuses.Expired ? "This reservation has expired. Create a new booking." : "Only a reservation can be converted to a booking.");
            var amount = Money(dto.BookingAmount, "bookingAmount", "Booking amount");
            Guard.Against(amount <= 0, "bookingAmount", "Enter the booking amount.");
            Guard.Against(amount > b.FinalPrice, "bookingAmount", "Booking amount cannot be more than the final price.");
            b.Status = BookingStatuses.Booked; b.ReservedUntil = null; b.BookingAmount = amount;
            if (InventoryService.Clean(dto.Remarks, "remarks", "Remarks", 1000) is { } r) b.Remarks = r;
            if (dto.Installments is { Count: > 0 })
            {
                Guard.Against(b.Installments.Count > 0, "installments", "This booking already has a payment schedule.");
                AddInstallments(b, dto.Installments, b.FinalPrice, b.BookingDate);
            }
            await SyncPropertyAsync(b.PropertyId, b.Status, ct);
            db.UnitStatusHistory.Add(new UnitStatusChange { PropertyId = b.PropertyId, BookingId = b.Id, Action = "Booked", FromStatus = UnitStatuses.Reserved,
                ToStatus = UnitStatuses.BookingInProgress, Reason = b.BookingNumber, ChangedByUserId = user.UserId });
            await SaveUniqueAsync(ct);
            await ConvertLeadAsync(b, await db.Properties.FirstAsync(x => x.Id == b.PropertyId, ct), ct);
            if (dto.InitialPayment is { } pay) await AddPaymentCoreAsync(b, pay, ct);
            await audit.LogAsync("Booked", nameof(Booking), b.Id, $"{b.BookingNumber}: reservation converted to a booking.", ct);
            return await GetAsync(b.Id, ct);
        }, ct);
    }

    /// <summary>Cancels a booking or releases a reservation. Admins may cancel anything; Sales may only release their own reservation.</summary>
    public Task<BookingDto> CancelAsync(int id, CancelBookingDto dto, CancellationToken ct)
    {
        EnsureCanBook();
        return exclusive.RunAsync(LockKey, async () =>
        {
            var b = await db.Bookings.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Booking", id);
            Guard.Against(b.Status is not (BookingStatuses.Reserved or BookingStatuses.Booked), "status", "Only an open reservation or booking can be cancelled.");
            if (!CanRelease(b)) throw new ForbiddenException("Only an administrator can cancel this booking.");
            var reason = InventoryService.Clean(dto.Reason, "reason", "Reason", 500, required: true)!;
            var from = b.Status == BookingStatuses.Reserved ? UnitStatuses.Reserved : UnitStatuses.BookingInProgress;
            var release = b.Status == BookingStatuses.Reserved;
            b.Status = BookingStatuses.Cancelled; b.CancelledAt = clock.UtcNow; b.CancelReason = reason;
            await SyncPropertyAsync(b.PropertyId, null, ct);
            db.UnitStatusHistory.Add(new UnitStatusChange { PropertyId = b.PropertyId, BookingId = b.Id, Action = release ? "ReservationReleased" : "BookingCancelled",
                FromStatus = from, ToStatus = UnitStatuses.Available, Reason = reason, ChangedByUserId = user.UserId });
            await db.SaveChangesAsync(ct);
            if (!release) await ReopenLeadAsync(b, ct);
            await audit.LogAsync(release ? "Released" : "Cancelled", nameof(Booking), b.Id, $"{b.BookingNumber} {(release ? "released" : "cancelled")}: {reason}", ct);
            return await GetAsync(b.Id, ct);
        }, ct);
    }

    /// <summary>Marks a booking as a completed sale (flat turns red). Admin only.</summary>
    public Task<BookingDto> CompleteAsync(int id, CancellationToken ct)
    {
        if (!user.IsAdmin) throw new ForbiddenException();
        return exclusive.RunAsync(LockKey, async () =>
        {
            var b = await db.Bookings.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Booking", id);
            Guard.Against(b.Status != BookingStatuses.Booked, "status", "Only a booking in progress can be marked as sold.");
            b.Status = BookingStatuses.Completed;
            await SyncPropertyAsync(b.PropertyId, b.Status, ct);
            db.UnitStatusHistory.Add(new UnitStatusChange { PropertyId = b.PropertyId, BookingId = b.Id, Action = "Sold", FromStatus = UnitStatuses.BookingInProgress,
                ToStatus = UnitStatuses.Sold, Reason = b.BookingNumber, ChangedByUserId = user.UserId });
            // A sale that came from a lead also closes as a deal, so the sales report and agent performance include it.
            if (b.LeadId is { } leadId && !await db.Deals.AnyAsync(d => d.LeadId == leadId, ct))
                db.Deals.Add(new Deal { OrganizationId = b.OrganizationId, LeadId = leadId, PropertyId = b.PropertyId, CustomerId = b.CustomerId, AgentId = b.AgentId,
                    DealType = PropertyPurpose.Sale, DealValue = b.FinalPrice, ClosedDate = clock.UtcNow, Notes = $"Flat booking {b.BookingNumber}" });
            await db.SaveChangesAsync(ct);
            await audit.LogAsync("Sold", nameof(Booking), b.Id, $"{b.BookingNumber} marked as sold.", ct);
            return await GetAsync(b.Id, ct);
        }, ct);
    }

    // ───────── Payments ─────────
    public Task<CustomerPaymentDto> AddPaymentAsync(int bookingId, PaymentInputDto dto, CancellationToken ct)
    {
        EnsureCanBook();
        return exclusive.RunAsync(LockKey, async () =>
        {
            var b = await db.Bookings.FirstOrDefaultAsync(x => x.Id == bookingId, ct) ?? throw new NotFoundException("Booking", bookingId);
            var payment = await AddPaymentCoreAsync(b, dto, ct);
            return (await PaymentsAsync(db.CustomerPayments.Where(x => x.Id == payment.Id), ct)).Single();
        }, ct);
    }

    private async Task<CustomerPayment> AddPaymentCoreAsync(Booking b, PaymentInputDto dto, CancellationToken ct)
    {
        var key = string.IsNullOrWhiteSpace(dto.IdempotencyKey) ? null : dto.IdempotencyKey.Trim();
        Guard.Against(key is { Length: > 64 }, "idempotencyKey", "Invalid request key.");
        if (key is not null && await db.CustomerPayments.FirstOrDefaultAsync(x => x.IdempotencyKey == key, ct) is { } previous)
        {
            Guard.Against(previous.BookingId != b.Id || previous.Amount != dto.Amount, "idempotencyKey", "This request key was already used for another payment.");
            return previous; // a double-click or retry: return the first payment instead of recording it twice
        }
        Guard.Against(b.Status is not (BookingStatuses.Reserved or BookingStatuses.Booked or BookingStatuses.Completed), "status", "Payments cannot be recorded on a cancelled or expired booking.");
        Guard.Against(!PaymentMethods.All.Contains(dto.Method), "method", "Choose a payment method.");
        if (dto.Method == PaymentMethods.Cash && !user.IsAdmin) throw new ForbiddenException("Only an administrator can record cash payments.");
        var amount = Money(dto.Amount, "amount", "Amount");
        Guard.Against(amount <= 0, "amount", "Enter an amount greater than zero.");
        var paid = await db.CustomerPayments.Where(x => x.BookingId == b.Id && x.Status == CustomerPaymentStatuses.Received).SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        Guard.Against(amount > b.FinalPrice - paid, "amount", $"Amount is more than the outstanding balance of {PriceFormatter.Format(b.FinalPrice - paid)}.");
        var today = clock.Today;
        Guard.Against(dto.PaymentDate == default, "paymentDate", "Payment date is required.");
        Guard.Against(dto.PaymentDate > today, "paymentDate", "Payment date cannot be in the future.");
        Guard.Against(dto.PaymentDate < b.BookingDate, "paymentDate", "Payment date cannot be before the booking date.");
        var reference = InventoryService.Clean(dto.Reference, "reference", "Reference", 100);
        Guard.Against(dto.Method is not (PaymentMethods.Cash or PaymentMethods.Other) && reference is null, "reference", "Enter the transaction / cheque reference.");
        if (dto.InstallmentId is { } iid)
            Guard.Against(!await db.BookingInstallments.AnyAsync(i => i.Id == iid && i.BookingId == b.Id, ct), "installmentId", "Choose an installment of this booking.");

        var payment = new CustomerPayment
        {
            OrganizationId = b.OrganizationId, BookingId = b.Id, CustomerId = b.CustomerId, InstallmentId = dto.InstallmentId,
            ReceiptNumber = await NextNumberAsync("RC", ct), PaymentDate = dto.PaymentDate, Amount = amount, Method = dto.Method, Reference = reference,
            Notes = InventoryService.Clean(dto.Notes, "notes", "Notes", 500), IdempotencyKey = key, CreatedByUserId = user.UserId
        };
        db.CustomerPayments.Add(payment);
        await SaveUniqueAsync(ct);
        await TouchCustomerAsync(b.CustomerId, ct);
        await audit.LogAsync("PaymentReceived", nameof(Booking), b.Id, $"{payment.ReceiptNumber}: {PriceFormatter.Format(amount)} received against {b.BookingNumber}.", ct);
        return payment;
    }

    /// <summary>Reverses a wrongly recorded payment (it stays on record, struck out). Admin only.</summary>
    public Task<CustomerPaymentDto> ReversePaymentAsync(int paymentId, CancelBookingDto dto, CancellationToken ct)
    {
        if (!user.IsAdmin) throw new ForbiddenException();
        return exclusive.RunAsync(LockKey, async () =>
        {
            var p = await db.CustomerPayments.FirstOrDefaultAsync(x => x.Id == paymentId, ct) ?? throw new NotFoundException("Payment", paymentId);
            Guard.Against(p.Status != CustomerPaymentStatuses.Received, "status", "This payment is already reversed.");
            var reason = InventoryService.Clean(dto.Reason, "reason", "Reason", 500, required: true)!;
            p.Status = CustomerPaymentStatuses.Reversed;
            p.Notes = InventoryService.Clean($"{p.Notes} [Reversed: {reason}]".Trim(), "reason", "Reason", 500) ?? reason;
            await db.SaveChangesAsync(ct);
            await audit.LogAsync("PaymentReversed", nameof(CustomerPayment), p.Id, $"{p.ReceiptNumber} reversed: {reason}", ct);
            return (await PaymentsAsync(db.CustomerPayments.Where(x => x.Id == p.Id), ct)).Single();
        }, ct);
    }

    // ───────── Read ─────────
    public async Task<PagedResult<BookingDto>> ListAsync(BookingQuery q, CancellationToken ct)
    {
        if (!InventoryAccess.CanSeeFinancials(user)) throw new ForbiddenException();
        await ExpireReservationsAsync(ct);
        var query = db.Bookings.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Status)) query = query.Where(b => b.Status == q.Status);
        if (q.ProjectId is { } pid) query = query.Where(b => b.Property!.ProjectId == pid);
        if (q.CustomerId is { } cid) query = query.Where(b => b.CustomerId == cid);
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var t = $"%{q.Q.Trim()}%";
            query = query.Where(b => EF.Functions.Like(b.BookingNumber, t) || EF.Functions.Like(b.Customer!.FullName, t) || EF.Functions.Like(b.Customer!.Phone, t)
                || (b.Property!.UnitNumber != null && EF.Functions.Like(b.Property.UnitNumber, t)) || EF.Functions.Like(b.Property!.PropertyCode, t));
        }
        var total = await query.CountAsync(ct);
        var page = Math.Max(1, q.Page); var size = Math.Clamp(q.PageSize, 1, 100);
        var ids = await query.OrderByDescending(b => b.Id).Skip((page - 1) * size).Take(size).Select(b => b.Id).ToListAsync(ct);
        var items = await MapAsync(ids, includeLines: false, ct);
        return PagedResult<BookingDto>.Create(items, total, page, size);
    }

    public async Task<BookingDto> GetAsync(int id, CancellationToken ct)
    {
        if (!InventoryAccess.CanSeeFinancials(user)) throw new ForbiddenException();
        return (await MapAsync([id], includeLines: true, ct)).FirstOrDefault() ?? throw new NotFoundException("Booking", id);
    }

    public async Task<IReadOnlyList<BookingDto>> ForCustomerAsync(int customerId, CancellationToken ct)
    {
        var ids = await db.Bookings.AsNoTracking().Where(b => b.CustomerId == customerId).OrderByDescending(b => b.Id).Select(b => b.Id).Take(100).ToListAsync(ct);
        return await MapAsync(ids, includeLines: true, ct);
    }

    internal async Task<IReadOnlyList<BookingDto>> MapAsync(IReadOnlyList<int> ids, bool includeLines, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var fin = InventoryAccess.CanSeeFinancials(user);
        var rows = await db.Bookings.AsNoTracking().Where(b => ids.Contains(b.Id))
            .Select(b => new
            {
                b.Id, b.BookingNumber, b.Status, b.PropertyId, PropertyTitle = b.Property!.Title, ProjectName = b.Property.Project != null ? b.Property.Project.Name : null,
                BuildingName = b.Property.Building != null ? b.Property.Building.Name : null, b.Property.Wing, b.Property.Floor, b.Property.UnitNumber,
                b.CustomerId, CustomerName = b.Customer!.FullName, CustomerPhone = b.Customer.Phone, AgentName = b.Agent != null ? b.Agent.FullName : null,
                b.BookingDate, b.ReservedUntil, b.BasePrice, b.AdditionalCharges, b.DiscountAmount, b.FinalPrice, b.BookingAmount, b.Remarks, b.CancelledAt, b.CancelReason,
                b.CreatedByUserId, CreatedBy = b.CreatedBy != null ? b.CreatedBy.FullName : null, b.CreatedDate,
                Paid = b.Payments.Where(x => x.Status == CustomerPaymentStatuses.Received).Sum(x => (decimal?)x.Amount) ?? 0
            }).ToListAsync(ct);
        var installments = includeLines && fin ? await InstallmentsAsync(ids, ct) : [];
        var payments = includeLines && fin ? await PaymentsAsync(db.CustomerPayments.Where(x => ids.Contains(x.BookingId)), ct) : [];
        var hiddenCash = includeLines && fin && !InventoryAccess.CanSeeCash(user)
            ? (await db.CustomerPayments.Where(x => ids.Contains(x.BookingId) && x.Method == PaymentMethods.Cash).Select(x => x.BookingId).Distinct().ToListAsync(ct)).ToHashSet()
            : [];
        return rows.OrderBy(r => ids.ToList().IndexOf(r.Id)).Select(r => new BookingDto
        {
            Id = r.Id, BookingNumber = r.BookingNumber, Status = r.Status, PropertyId = r.PropertyId, PropertyTitle = r.PropertyTitle, ProjectName = r.ProjectName,
            BuildingName = r.BuildingName, Wing = r.Wing, Floor = r.Floor, UnitNumber = r.UnitNumber, CustomerId = r.CustomerId, CustomerName = r.CustomerName,
            CustomerPhone = r.CustomerPhone, AgentName = r.AgentName, BookingDate = r.BookingDate, ReservedUntil = r.ReservedUntil,
            BasePrice = fin ? r.BasePrice : null, AdditionalCharges = fin ? r.AdditionalCharges : null, DiscountAmount = fin ? r.DiscountAmount : null,
            FinalPrice = fin ? r.FinalPrice : null, BookingAmount = fin ? r.BookingAmount : null, Paid = fin ? r.Paid : null,
            Outstanding = fin ? (r.Status is BookingStatuses.Cancelled or BookingStatuses.Expired ? 0 : Math.Max(0, r.FinalPrice - r.Paid)) : null,
            Remarks = r.Remarks, CancelledAt = r.CancelledAt, CancelReason = r.CancelReason, CreatedBy = r.CreatedBy, CreatedAt = r.CreatedDate,
            Installments = installments.Where(i => i.BookingId == r.Id).Select(i => i.Dto).ToList(),
            Payments = payments.Where(p => p.BookingId == r.Id).ToList(),
            HiddenCashPayments = hiddenCash.Contains(r.Id),
            CanRelease = r.Status is BookingStatuses.Reserved or BookingStatuses.Booked && (user.IsAdmin || (r.Status == BookingStatuses.Reserved && user.IsSales && r.CreatedByUserId == user.UserId))
        }).ToList();
    }

    internal async Task<List<(int BookingId, InstallmentDto Dto)>> InstallmentsAsync(IReadOnlyList<int> bookingIds, CancellationToken ct)
    {
        var today = clock.Today;
        var rows = await db.BookingInstallments.AsNoTracking().Where(i => bookingIds.Contains(i.BookingId)).OrderBy(i => i.SequenceNo)
            .Select(i => new { i.Id, i.BookingId, i.SequenceNo, i.Title, i.DueDate, i.Amount, BookingStatus = i.Booking!.Status }).ToListAsync(ct);
        var received = await db.CustomerPayments.AsNoTracking().Where(p => bookingIds.Contains(p.BookingId) && p.Status == CustomerPaymentStatuses.Received)
            .Select(p => new { p.BookingId, p.InstallmentId, p.Amount }).ToListAsync(ct);
        // Payments marked against an installment go there first; any surplus and unmarked payments fill the earliest unpaid installments.
        var paidByInstallment = new Dictionary<int, decimal>();
        foreach (var group in rows.GroupBy(i => i.BookingId))
        {
            var schedule = group.OrderBy(i => i.DueDate).ThenBy(i => i.SequenceNo).ToList();
            var pool = 0m;
            foreach (var p in received.Where(p => p.BookingId == group.Key))
            {
                var target = p.InstallmentId is { } iid ? schedule.FirstOrDefault(i => i.Id == iid) : null;
                if (target is null) { pool += p.Amount; continue; }
                var room = target.Amount - paidByInstallment.GetValueOrDefault(target.Id);
                var used = Math.Min(room, p.Amount);
                paidByInstallment[target.Id] = paidByInstallment.GetValueOrDefault(target.Id) + used;
                pool += p.Amount - used;
            }
            foreach (var i in schedule)
            {
                if (pool <= 0) break;
                var room = i.Amount - paidByInstallment.GetValueOrDefault(i.Id);
                var used = Math.Min(room, pool);
                if (used <= 0) continue;
                paidByInstallment[i.Id] = paidByInstallment.GetValueOrDefault(i.Id) + used;
                pool -= used;
            }
        }
        return rows.Select(i =>
        {
            var paid = paidByInstallment.GetValueOrDefault(i.Id);
            var pending = Math.Max(0, i.Amount - paid);
            var state = i.BookingStatus is BookingStatuses.Cancelled or BookingStatuses.Expired ? "Cancelled"
                : pending == 0 ? "Paid" : i.DueDate < today ? "Overdue" : paid > 0 ? "PartlyPaid" : "Upcoming";
            return (i.BookingId, new InstallmentDto(i.Id, i.SequenceNo, i.Title, i.DueDate, i.Amount, paid, pending, state));
        }).ToList();
    }

    /// <summary>Payments a user may see: cash receipts are left out for non-admins.</summary>
    internal async Task<IReadOnlyList<CustomerPaymentDto>> PaymentsAsync(IQueryable<CustomerPayment> source, CancellationToken ct)
    {
        if (!InventoryAccess.CanSeeFinancials(user)) return [];
        var q = source.AsNoTracking();
        if (!InventoryAccess.CanSeeCash(user)) q = q.Where(p => p.Method != PaymentMethods.Cash);
        return await q.OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id)
            .Select(p => new CustomerPaymentDto(p.Id, p.BookingId, p.Booking!.BookingNumber, p.ReceiptNumber, p.PaymentDate, p.Amount, p.Method, p.Reference, p.Notes,
                p.Status, p.Installment != null ? p.Installment.Title : null, p.CreatedBy != null ? p.CreatedBy.FullName : null, p.CreatedDate))
            .ToListAsync(ct);
    }

    public async Task<ReceiptDto> ReceiptAsync(int paymentId, CancellationToken ct)
    {
        if (!InventoryAccess.CanSeeFinancials(user)) throw new ForbiddenException();
        var p = await db.CustomerPayments.AsNoTracking().Where(x => x.Id == paymentId)
            .Select(x => new
            {
                x.ReceiptNumber, x.PaymentDate, x.Amount, x.Method, x.Reference, x.Status, x.BookingId, x.Booking!.BookingNumber, x.Booking.FinalPrice,
                CustomerName = x.Customer!.FullName, CustomerPhone = x.Customer.Phone, PropertyTitle = x.Booking.Property!.Title,
                Building = x.Booking.Property.Building != null ? x.Booking.Property.Building.Name : null, x.Booking.Property.Wing, x.Booking.Property.UnitNumber,
                Installment = x.Installment != null ? x.Installment.Title : null, x.OrganizationId, x.CreatedDate
            }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Receipt", paymentId);
        if (p.Method == PaymentMethods.Cash && !InventoryAccess.CanSeeCash(user)) throw new ForbiddenException();
        var paidToDate = await db.CustomerPayments.Where(x => x.BookingId == p.BookingId && x.Status == CustomerPaymentStatuses.Received && x.CreatedDate <= p.CreatedDate)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var org = await db.Organizations.AsNoTracking().Where(o => o.Id == p.OrganizationId).Select(o => new { o.Name, o.Address, o.GstNumber }).FirstAsync(ct);
        var unit = p.UnitNumber is null ? null : $"{p.Building}{(p.Wing is null ? "" : $" · Wing {p.Wing}")} · Flat {p.UnitNumber}".Trim(' ', '·');
        return new ReceiptDto(p.ReceiptNumber, p.PaymentDate, p.Amount, AmountInWords.Rupees(p.Amount), p.Method, p.Reference, p.BookingNumber, p.CustomerName, p.CustomerPhone,
            p.PropertyTitle, unit, p.FinalPrice, paidToDate, Math.Max(0, p.FinalPrice - paidToDate), p.Installment, p.Status, org.Name, org.Address, org.GstNumber);
    }

    // ───────── Helpers ─────────
    private bool CanRelease(Booking b) => user.IsAdmin || (b.Status == BookingStatuses.Reserved && user.IsSales && b.CreatedByUserId == user.UserId);

    private void EnsureCanBook() { if (!InventoryAccess.CanBook(user)) throw new ForbiddenException(); }

    private async Task<int> ResolveCustomerAsync(BookingCreateDto dto, CancellationToken ct)
    {
        if (dto.CustomerId is { } id)
        {
            Guard.Against(dto.NewCustomer is not null, "customerId", "Choose an existing customer or add a new one, not both.");
            Guard.Against(!await db.Customers.AnyAsync(c => c.Id == id, ct), "customerId", "Choose a valid customer.");
            return id;
        }
        var n = dto.NewCustomer ?? throw new ValidationException("customerId", "Choose a customer or add a new one.");
        // Duplicate prevention: CustomerService refuses a second customer with the same (normalized) mobile in this organization.
        var input = new CustomerUpsertDto
        {
            FullName = n.FullName?.Trim() ?? "", Phone = n.Phone?.Trim() ?? "", Email = string.IsNullOrWhiteSpace(n.Email) ? null : n.Email.Trim(),
            City = string.IsNullOrWhiteSpace(n.City) ? null : n.City.Trim(), CustomerType = CustomerType.Buyer, Source = LeadSource.Direct
        };
        var errors = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(input, new System.ComponentModel.DataAnnotations.ValidationContext(input), errors, true))
        {
            var e = errors[0];
            var member = e.MemberNames.FirstOrDefault() ?? "fullName";
            throw new ValidationException("newCustomer." + char.ToLowerInvariant(member[0]) + member[1..], e.ErrorMessage ?? "Check the customer details.");
        }
        var created = await customers.CreateAsync(input, ct);
        return created.Id;
    }

    private static void AddInstallments(Booking b, IReadOnlyList<InstallmentInputDto>? list, decimal final, DateOnly bookingDate)
    {
        if (list is not { Count: > 0 }) return;
        Guard.Against(list.Count > 60, "installments", "Add at most 60 installments.");
        var seq = 0;
        foreach (var i in list)
        {
            seq++;
            var title = InventoryService.Clean(i.Title, $"installments[{seq - 1}].title", "Installment title", 100, required: true)!;
            Guard.Against(i.Amount <= 0 || decimal.Round(i.Amount, 2) != i.Amount, $"installments[{seq - 1}].amount", "Installment amount must be a positive amount in rupees and paise.");
            Guard.Against(i.DueDate == default || i.DueDate < bookingDate, $"installments[{seq - 1}].dueDate", "Installment due date cannot be before the booking date.");
            b.Installments.Add(new BookingInstallment { SequenceNo = seq, Title = title, DueDate = i.DueDate, Amount = i.Amount });
        }
        Guard.Against(list.Sum(x => x.Amount) > final, "installments", "The installments add up to more than the final price.");
    }

    private static decimal Money(decimal value, string field, string label)
    {
        Guard.Against(value < 0, field, $"{label} cannot be negative.");
        Guard.Against(decimal.Round(value, 2) != value, field, $"{label} can have at most 2 decimal places.");
        Guard.Against(value > 100_000_000_000m, field, $"{label} is too large.");
        return value;
    }

    /// <summary>A booking made from a lead closes that lead as converted (its pending follow-ups are no longer needed).</summary>
    private async Task ConvertLeadAsync(Booking b, Property p, CancellationToken ct)
    {
        if (b.LeadId is not { } id || await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lead) return;
        if (lead.Status is LeadStatus.Converted or LeadStatus.Lost) return;
        var now = clock.UtcNow;
        lead.Status = LeadStatus.Converted; lead.PropertyId = b.PropertyId; lead.ConvertedDate = now; lead.StatusChangedDate = now; lead.ModifiedDate = now;
        foreach (var f in await db.FollowUps.Where(f => f.LeadId == id && f.Status == FollowUpStatus.Pending).ToListAsync(ct))
        { f.Status = FollowUpStatus.Cancelled; f.Outcome = "Lead converted to a booking"; }
        db.LeadActivities.Add(new LeadActivity { LeadId = id, ActivityType = LeadActivityType.Converted, CreatedByUserId = user.UserId,
            Description = $"Booked flat {p.UnitNumber} ({b.BookingNumber}) at {PriceFormatter.Format(b.FinalPrice)}." });
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [id], ct);
    }

    /// <summary>Cancelling the booking puts its lead back into negotiation, so the conversion figures stay true.</summary>
    private async Task ReopenLeadAsync(Booking b, CancellationToken ct)
    {
        if (b.LeadId is not { } id || await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lead) return;
        if (lead.Status != LeadStatus.Converted || await db.Deals.AnyAsync(d => d.LeadId == id, ct)) return;
        var now = clock.UtcNow;
        lead.Status = LeadStatus.Negotiation; lead.ConvertedDate = null; lead.StatusChangedDate = now; lead.ModifiedDate = now;
        db.LeadActivities.Add(new LeadActivity { LeadId = id, ActivityType = LeadActivityType.StatusChanged, CreatedByUserId = user.UserId,
            Description = $"Booking {b.BookingNumber} cancelled. Lead is open again in Negotiation." });
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [id], ct);
    }

    /// <summary>Keeps Property.Status in step with the booking for the public website. Drafts stay unpublished until they are sold.</summary>
    private async Task SyncPropertyAsync(int propertyId, string? activeStatus, CancellationToken ct)
    {
        var p = await db.Properties.FirstAsync(x => x.Id == propertyId, ct);
        var target = activeStatus switch
        {
            BookingStatuses.Completed => PropertyStatus.Sold,
            BookingStatuses.Reserved or BookingStatuses.Booked => PropertyStatus.UnderOffer,
            _ => PropertyStatus.Available
        };
        if (p.Status is PropertyStatus.Inactive or PropertyStatus.Rented) return;
        if (p.Status == PropertyStatus.Draft && target != PropertyStatus.Sold) return;
        if (activeStatus is null && p.Status != PropertyStatus.UnderOffer) return; // a sale made outside the booking module stays as it is
        p.Status = target;
    }

    private async Task<string> NextNumberAsync(string prefix, CancellationToken ct)
    {
        var year = clock.Today.Year;
        var stem = $"{prefix}-{year}-";
        var last = prefix == "BK"
            ? await db.Bookings.Where(b => b.BookingNumber.StartsWith(stem)).OrderByDescending(b => b.BookingNumber).Select(b => b.BookingNumber).FirstOrDefaultAsync(ct)
            : await db.CustomerPayments.Where(b => b.ReceiptNumber.StartsWith(stem)).OrderByDescending(b => b.ReceiptNumber).Select(b => b.ReceiptNumber).FirstOrDefaultAsync(ct);
        var n = last is not null && int.TryParse(last[stem.Length..], out var x) ? x + 1 : 1;
        return $"{stem}{n:00000}";
    }

    private async Task SaveUniqueAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_Bookings_ActiveUnit") == true)
        { throw new ConflictException("Someone else has just reserved or booked this flat. Refresh the inventory."); }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_CustPayments_Idempotency") == true)
        { throw new ConflictException("This payment was already recorded."); }
    }

    private async Task LinkHistoryAsync(Booking b, CancellationToken ct)
    {
        foreach (var h in await db.UnitStatusHistory.Where(h => h.PropertyId == b.PropertyId && h.BookingId == null && h.Reason != null && h.Reason.StartsWith(b.BookingNumber)).ToListAsync(ct))
            h.BookingId = b.Id;
        await db.SaveChangesAsync(ct);
    }

    private async Task TouchCustomerAsync(int customerId, CancellationToken ct)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId, ct);
        if (c is null) return;
        c.LastActivityDate = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Indian-system amount in words for receipts: 1,25,000.50 → "Rupees One Lakh Twenty Five Thousand and Fifty Paise Only".</summary>
public static class AmountInWords
{
    private static readonly string[] Ones = ["", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve",
        "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"];
    private static readonly string[] Tens = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];

    public static string Rupees(decimal amount)
    {
        amount = Math.Round(Math.Abs(amount), 2);
        var rupees = (long)Math.Floor(amount);
        var paise = (int)Math.Round((amount - rupees) * 100);
        var words = rupees == 0 ? "Zero" : Words(rupees);
        return $"Rupees {words}{(paise > 0 ? $" and {Words(paise)} Paise" : "")} Only";
    }

    private static string Words(long n)
    {
        var parts = new List<string>();
        void Add(long value, string unit) { if (value > 0) parts.Add($"{Below100((int)value)}{(unit.Length > 0 ? " " + unit : "")}"); }
        var crore = n / 10_000_000; n %= 10_000_000;
        if (crore > 0) parts.Add(crore >= 100 ? $"{Words(crore)} Crore" : $"{Below100((int)crore)} Crore");
        Add(n / 100_000, "Lakh"); n %= 100_000;
        Add(n / 1_000, "Thousand"); n %= 1_000;
        if (n / 100 > 0) parts.Add($"{Ones[n / 100]} Hundred"); n %= 100;
        if (n > 0) parts.Add(Below100((int)n));
        return string.Join(" ", parts);
    }

    private static string Below100(int n) => n < 20 ? Ones[n] : $"{Tens[n / 10]}{(n % 10 > 0 ? " " + Ones[n % 10] : "")}";
}
