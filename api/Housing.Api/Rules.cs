using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

/// <summary>خطأ متوقع في قواعد العمل، تظهر رسالته للمستخدم.</summary>
public class RuleException(string message, int status = 400, string? code = null) : Exception(message)
{
    public int Status { get; } = status;
    public string? Code { get; } = code;
}

public class Rules(HousingDb db, IStudentDirectory directory)
{
    public static readonly AssignmentStatus[] Current = [AssignmentStatus.Reserved, AssignmentStatus.Active, AssignmentStatus.MovingOut];

    public static Priority SuggestPriority(TicketCategory c) => c switch
    {
        TicketCategory.Electrical or TicketCategory.WaterLeak or TicketCategory.DoorLock => Priority.Emergency,
        TicketCategory.AirConditioning or TicketCategory.WaterHeater or TicketCategory.Plumbing => Priority.High,
        _ => Priority.Normal
    };

    public static string NewCode() => "R-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5));

    public async Task<Term> OpenTerm() => await db.Terms.FirstOrDefaultAsync(t => t.IsOpen)
        ?? throw new RuleException("لا توجد فترة تجديد مفتوحة حاليا.", 409);

    public Task<Assignment?> CurrentAssignment(int studentId) => db.Assignments
        .Include(a => a.Bed).ThenInclude(b => b.Room).ThenInclude(r => r.Unit).Include(a => a.Cards)
        .FirstOrDefaultAsync(a => a.StudentId == studentId && Current.Contains(a.Status));

    /// <summary>التأمين المدفوع الذي لم يبدأ استرداده.</summary>
    public async Task<decimal> HeldDeposit(int studentId) =>
        await db.Invoices.Where(i => i.StudentId == studentId && i.Status == InvoiceStatus.Paid).SumAsync(i => i.Deposit)
        - await db.Refunds.Where(r => r.StudentId == studentId).SumAsync(r => r.Amount);

    /// <summary>سبب إحالة التجديد للمراجعة، أو null إذا كان الطالب مستوفيا.</summary>
    public async Task<string?> ReviewReason(User student, Term term)
    {
        var info = (await directory.GetAsync([student.StudentNo!])).GetValueOrDefault(student.StudentNo!);
        if (info is null) return "لا توجد بيانات أكاديمية للطالب";
        if (info.Status != AcademicStatus.Regular) return "الطالب غير منتظم";
        if (info.GraduatingThisTerm) return "متوقع تخرجه هذا الترم";
        if (await db.Invoices.AnyAsync(i => i.StudentId == student.Id && i.TermId != term.Id
                && (i.Status == InvoiceStatus.Unpaid || i.Status == InvoiceStatus.UnderReview)))
            return "عليه رسوم سابقة غير مسددة";
        return null;
    }

    /// <summary>من أجل الترم أو اعتذر عنه يُسحب سكنه، فلا يجدد ولا يستلم غرفة.</summary>
    public async Task RefuseDeferred(string studentNo)
    {
        if ((await directory.GetAsync([studentNo])).GetValueOrDefault(studentNo)?.Status == AcademicStatus.Deferred)
            throw new RuleException("لا يمكن إكمال العملية. يُسحب السكن عند تأجيل الترم أو الاعتذار عنه.", 409);
    }

    public Invoice NewInvoice(int studentId, Term term, decimal deposit)
    {
        var i = new Invoice { StudentId = studentId, TermId = term.Id, Rent = term.Fee, Deposit = deposit };
        db.Invoices.Add(i);
        return i;
    }

    public void Log(User by, string action) => db.Audit.Add(new AuditEntry { UserId = by.Id, Action = action });

    /// <summary>يحول الخريجين والمنسحبين ومن أجل الترم أو اعتذر عنه إلى «بانتظار الإخلاء». السرير لا يصبح شاغرا إلا بعد توثيق المشرف.</summary>
    public async Task<int> SyncAcademic(User by)
    {
        var active = await db.Assignments.Include(a => a.Student).Where(a => a.Status == AssignmentStatus.Active).ToListAsync();
        var infos = await directory.GetAsync(active.Select(a => a.Student.StudentNo!).ToList());
        var leaving = active.Where(a => infos.TryGetValue(a.Student.StudentNo!, out var i)
            && i.Status is AcademicStatus.Graduated or AcademicStatus.Withdrawn or AcademicStatus.Deferred).ToList();
        foreach (var a in leaving) a.Status = AssignmentStatus.MovingOut;
        // لا يُطالب من سُحب سكنه بفاتورة تجديد لم يسددها. ما دُفع يبقى للصندوق
        var ids = leaving.Select(a => a.StudentId).ToList();
        var pending = await db.Renewals.Include(r => r.Invoice).Where(r => ids.Contains(r.StudentId)
            && (r.Status == RenewalStatus.NeedsReview || (r.Status == RenewalStatus.AwaitingPayment && r.Invoice!.Status == InvoiceStatus.Unpaid))).ToListAsync();
        foreach (var r in pending)
        {
            r.Status = RenewalStatus.Rejected;
            r.Reason = "سُحب السكن لتغير الحالة الأكاديمية";
            if (r.Invoice is not null) r.Invoice.Status = InvoiceStatus.Cancelled;
        }
        Log(by, $"مزامنة الحالة الأكاديمية: {leaving.Count} بانتظار الإخلاء");
        await db.SaveChangesAsync();
        return leaving.Count;
    }

    public async Task MatchPayment(User by, int paymentId)
    {
        var p = await db.Payments.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == paymentId)
            ?? throw new RuleException("الدفعة غير موجودة.", 404);
        if (p.Status != PaymentStatus.Submitted) throw new RuleException("تمت معالجة هذه الدفعة من قبل.", 409);
        if (p.Amount != p.Invoice.Total)
            throw new RuleException($"المبلغ {p.Amount:0.##} لا يساوي الفاتورة {p.Invoice.Total:0.##}. ارفض الدفعة واذكر السبب.", 409);
        p.Status = PaymentStatus.Matched;
        p.Invoice.Status = InvoiceStatus.Paid;
        p.Invoice.PaidAt = DateTime.UtcNow;
        var renewal = await db.Renewals.FirstOrDefaultAsync(r => r.InvoiceId == p.InvoiceId && r.Status == RenewalStatus.AwaitingPayment);
        if (renewal is not null)
        {
            renewal.Status = RenewalStatus.Approved;
            renewal.ApprovedAt = DateTime.UtcNow;
            renewal.Code = NewCode();
        }
        Log(by, $"مطابقة الدفعة {p.BankReference} للفاتورة {p.InvoiceId}");
        await db.SaveChangesAsync();
    }

    public async Task CheckIn(User by, Assignment a, string cardNumber, string condition)
    {
        if (a.Status != AssignmentStatus.Reserved) throw new RuleException("هذا السرير ليس محجوزا بانتظار الاستلام.", 409);
        var invoice = await db.Invoices.Where(i => i.StudentId == a.StudentId && i.Status != InvoiceStatus.Cancelled)
            .OrderByDescending(i => i.Id).FirstOrDefaultAsync();
        if (invoice?.Status != InvoiceStatus.Paid) throw new RuleException("لا يمكن التسليم قبل مطابقة سداد الطالب.", 409);
        await RefuseDeferred(a.Student.StudentNo!);
        a.Status = AssignmentStatus.Active;
        a.StartedAt = DateTime.UtcNow;
        a.ConditionIn = condition;
        a.Cards.Add(new AccessCard { Number = cardNumber });
        if (!await db.Renewals.AnyAsync(r => r.StudentId == a.StudentId && r.TermId == invoice.TermId))
            db.Renewals.Add(new Renewal { StudentId = a.StudentId, TermId = invoice.TermId, InvoiceId = invoice.Id,
                Status = RenewalStatus.Approved, ApprovedAt = DateTime.UtcNow, Code = NewCode(), Reason = "ساكن جديد" });
        Log(by, $"تسليم الغرفة والبطاقة {cardNumber} للطالب {a.Student.StudentNo}");
        await db.SaveChangesAsync();
    }

    /// <summary>ينقل ساكنا إلى سرير شاغر، أو يبدله مع ساكن آخر في الوحدة نفسها.
    /// تُغلق فترة السكن القديمة وتبدأ فترة جديدة، فيبقى سجل كل غرفة وحالتها عند الخروج. الفواتير والتجديد تتبع الطالب فلا تتأثر.</summary>
    /// <param name="expectedOther">الساكن الذي رآه المشرف في السرير، أو null إذا رآه شاغرا.</param>
    public async Task Transfer(User by, Assignment a, int bedId, int? expectedOther, bool cardsReprogrammed, string conditionHere, string conditionThere)
    {
        var bed = await db.Beds.Include(b => b.Room).FirstOrDefaultAsync(b => b.Id == bedId) ?? throw new RuleException("السرير غير موجود.", 404);
        if (bed.Room.UnitId != a.Bed.Room.UnitId) throw new RuleException("السرير غير موجود.", 404);
        if (bed.RoomId == a.Bed.RoomId) throw new RuleException("اختر غرفة غير غرفته الحالية.", 409);
        if (bed.Room.OutOfService) throw new RuleException("الغرفة خارج الخدمة.", 409);
        var other = await db.Assignments.Include(x => x.Student).Include(x => x.Cards).FirstOrDefaultAsync(x => x.BedId == bedId && Current.Contains(x.Status));
        if (other?.Id != expectedOther) throw new RuleException("تغيرت حالة السرير قبل قليل. حدّث الصفحة وحاول مجددا.", 409);

        List<(Assignment Old, int BedId, string Out, string In)> moves = [(a, bedId, conditionHere, conditionThere)];
        if (other is not null) moves.Add((other, a.BedId, conditionThere, conditionHere));
        foreach (var (old, _, _, _) in moves)
        {
            if (old.Status != AssignmentStatus.Active) throw new RuleException("النقل والتبديل للساكنين فقط، وليس للمحجوز أو من ينتظر الإخلاء.", 409);
            if (old.Cards.All(c => c.Status != CardStatus.Active)) throw new RuleException($"بطاقة {old.Student.FullName} مفقودة. أصدر له بطاقة بديلة أولا.", 409);
            await RefuseDeferred(old.Student.StudentNo!);
        }
        if (!cardsReprogrammed) throw new RuleException("أعد برمجة بطاقة الباب على الغرفة الجديدة أولا.", 409);

        // تُغلق الفترات القديمة أولا، لأن قاعدة البيانات تمنع ساكنين في سرير واحد
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = DateTime.UtcNow;
        foreach (var (old, _, condition, _) in moves) { old.Status = AssignmentStatus.Ended; old.EndedAt = now; old.ConditionOut = condition; }
        await db.SaveChangesAsync();
        foreach (var (old, to, _, condition) in moves)
            db.Assignments.Add(new Assignment { StudentId = old.StudentId, BedId = to, Status = AssignmentStatus.Active, StartedAt = now, ConditionIn = condition, Cards = [.. old.Cards.Where(c => c.Status == CardStatus.Active)] });
        Log(by, other is null ? $"نقل الطالب {a.Student.StudentNo} من {a.Bed.Room.Number}-{a.Bed.Label} إلى {bed.Room.Number}-{bed.Label}"
            : $"تبديل الطالب {a.Student.StudentNo} ({a.Bed.Room.Number}-{a.Bed.Label}) مع الطالب {other.Student.StudentNo} ({bed.Room.Number}-{bed.Label})");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task CheckOut(User by, Assignment a, bool cardReturned, string condition)
    {
        if (a.Status != AssignmentStatus.MovingOut) throw new RuleException("الطالب ليس في حالة انتظار الإخلاء.", 409);
        var card = a.Cards.FirstOrDefault(c => c.Status != CardStatus.Revoked);
        if (card is { Status: CardStatus.Active } && !cardReturned) throw new RuleException("استلم البطاقة، أو سجلها مفقودة قبل إكمال الإخلاء.", 409);
        if (card is not null) { card.Status = CardStatus.Revoked; card.RevokedAt = DateTime.UtcNow; }
        a.Status = AssignmentStatus.Ended;
        a.EndedAt = DateTime.UtcNow;
        a.ConditionOut = condition;
        var held = await HeldDeposit(a.StudentId);
        if (held > 0)
        {
            var info = (await directory.GetAsync([a.Student.StudentNo!])).GetValueOrDefault(a.Student.StudentNo!);
            // الاسترداد مؤكد للخريج فقط. غيره ينتظر قرار الإدارة لأن السياسة لم تُحدد.
            db.Refunds.Add(new DepositRefund { StudentId = a.StudentId, AssignmentId = a.Id, Amount = held,
                Status = info?.Status == AcademicStatus.Graduated ? RefundStatus.Due : RefundStatus.OnHold });
        }
        Log(by, $"إخلاء الطالب {a.Student.StudentNo}");
        await db.SaveChangesAsync();
    }
}
