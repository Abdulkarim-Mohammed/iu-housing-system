using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public static class StudentApi
{
    public record RenewBody(bool AcceptRules);
    public record PayBody(string BankReference, decimal Amount, byte[]? Receipt);
    public record ComplaintBody(string Type, string Body, bool Confidential, bool AgainstSupervisor);

    public static void MapStudent(this WebApplication app)
    {
        var g = app.MapGroup("/api/student").Allow(Role.Student);

        g.MapGet("/home", async (HttpContext ctx, HousingDb db, Rules rules, IStudentDirectory dir) =>
        {
            var me = ctx.Me();
            var a = await rules.CurrentAssignment(me.Id);
            var term = await db.Terms.FirstOrDefaultAsync(t => t.IsOpen);
            var info = (await dir.GetAsync([me.StudentNo!])).GetValueOrDefault(me.StudentNo!);
            var renewal = term is null ? null : await db.Renewals.Where(r => r.StudentId == me.Id && r.TermId == term.Id)
                .Select(r => new { r.Status, r.Reason, r.Code, r.ApprovedAt }).FirstOrDefaultAsync();
            var invoices = await db.Invoices.Where(i => i.StudentId == me.Id && i.Status != InvoiceStatus.Cancelled).OrderByDescending(i => i.Id)
                .Select(i => new { i.Id, Term = i.Term.Name, i.Rent, i.Deposit, Total = i.Rent + i.Deposit, i.Status, i.PaidAt,
                    Rejection = i.Payments.Where(p => p.Status == PaymentStatus.Rejected).OrderByDescending(p => p.Id).Select(p => p.Note).FirstOrDefault() }).ToListAsync();
            var refund = await db.Refunds.Where(r => r.StudentId == me.Id).OrderByDescending(r => r.Id)
                .Select(r => new { r.Amount, r.Status, r.TransferReference, r.PaidAt }).FirstOrDefaultAsync();
            var card = a?.Cards.FirstOrDefault(c => c.Status != CardStatus.Revoked);
            return new
            {
                Academic = info,
                Housing = a is null ? null : new { a.Status, Unit = a.Bed.Room.Unit.Name, a.Bed.Room.Floor, Room = a.Bed.Room.Number, Bed = a.Bed.Label, a.StartedAt,
                    Card = card is null ? null : new { card.Number, card.Status } },
                Term = term is null ? null : new { term.Name, term.Fee, term.Deposit, term.Deadline },
                Renewal = renewal, Invoices = invoices, Refund = refund, HeldDeposit = await rules.HeldDeposit(me.Id)
            };
        });

        g.MapPost("/renewal", async (RenewBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var me = ctx.Me();
            if (!b.AcceptRules) throw new RuleException("يجب الموافقة على لائحة السكن.");
            var term = await rules.OpenTerm();
            var a = await rules.CurrentAssignment(me.Id);
            if (a?.Status != AssignmentStatus.Active) throw new RuleException("التجديد متاح للساكنين الحاليين فقط.", 409);
            if (await db.Renewals.AnyAsync(r => r.StudentId == me.Id && r.TermId == term.Id)) throw new RuleException("سبق أن قدمت التجديد لهذا الترم.", 409);
            await rules.RefuseDeferred(me.StudentNo!);
            var reason = await rules.ReviewReason(me, term);
            db.Renewals.Add(new Renewal { StudentId = me.Id, TermId = term.Id, Reason = reason,
                Status = reason is null ? RenewalStatus.AwaitingPayment : RenewalStatus.NeedsReview,
                Invoice = reason is null ? rules.NewInvoice(me.Id, term, 0) : null });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPost("/invoices/{id:int}/payment", async (int id, PayBody b, HttpContext ctx, HousingDb db) =>
        {
            var me = ctx.Me();
            var inv = await db.Invoices.FirstOrDefaultAsync(i => i.Id == id && i.StudentId == me.Id) ?? throw new RuleException("الفاتورة غير موجودة.", 404);
            if (inv.Status != InvoiceStatus.Unpaid) throw new RuleException("هذه الفاتورة لا تنتظر السداد.", 409);
            var reference = Http.Text(b.BankReference, "رقم العملية", 40, 4).ToUpperInvariant();
            if (b.Amount is <= 0 or > 100000) throw new RuleException("المبلغ غير صحيح.");
            if (b.Receipt is null) throw new RuleException("أرفق إيصال التحويل.");
            db.Payments.Add(new Payment { InvoiceId = id, Amount = b.Amount, BankReference = reference, Files = [Files.Create(b.Receipt, FileKind.Receipt)] });
            inv.Status = InvoiceStatus.UnderReview;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).WithMetadata(new RequestSizeLimitAttribute(Files.MaxRequest));

        g.MapPost("/card-lost", async (HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var a = await rules.CurrentAssignment(ctx.Me().Id);
            var card = a?.Cards.FirstOrDefault(c => c.Status == CardStatus.Active) ?? throw new RuleException("لا توجد بطاقة فعالة باسمك.", 409);
            card.Status = CardStatus.Lost;
            rules.Log(ctx.Me(), $"بلاغ فقدان البطاقة {card.Number}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPost("/move-out", async (HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var a = await rules.CurrentAssignment(ctx.Me().Id);
            if (a?.Status != AssignmentStatus.Active) throw new RuleException("لا يوجد سكن فعال لإخلائه.", 409);
            a.Status = AssignmentStatus.MovingOut;
            rules.Log(ctx.Me(), "طلب إخلاء من الطالب");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapGet("/complaints", async (HttpContext ctx, HousingDb db) =>
        {
            var id = ctx.Me().Id;
            return await db.Complaints.Where(c => c.StudentId == id).OrderByDescending(c => c.Id)
                .Select(c => new { c.Id, c.Type, c.Body, c.AdminOnly, c.Status, c.Reply, c.CreatedAt }).ToListAsync();
        });
        g.MapPost("/complaints", async (ComplaintBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var a = await rules.CurrentAssignment(ctx.Me().Id) ?? throw new RuleException("الشكاوى متاحة للساكنين فقط.", 409);
            db.Complaints.Add(new Complaint { StudentId = ctx.Me().Id, UnitId = a.Bed.Room.UnitId, Type = Http.Text(b.Type, "النوع", 80), Body = Http.Text(b.Body, "التفاصيل", 2000, 5), AdminOnly = b.Confidential || b.AgainstSupervisor });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
