using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public static class StaffApi
{
    public record GrantBody(string StudentNo, int BedId);
    public record RejectBody(string Reason);
    public record CheckInBody(string CardNumber, string Condition);
    public record CheckOutBody(bool CardReturned, string Condition);
    public record TransferBody(int BedId, int? WithAssignmentId, bool CardsReprogrammed, string ConditionHere, string ConditionThere);
    public record CardBody(string CardNumber);
    public record DecisionBody(bool Approve, string? Reason);
    public record ServiceBody(bool OutOfService);
    public record ReplyBody(string Reply);
    public record RefundBody(string TransferReference);
    public record TermBody(string Name, decimal Fee, decimal Deposit, DateOnly Deadline);
    public record Share(string Name, int Percent);

    /// <summary>الفئات الأقل من 5 طلاب تُدمج في «أخرى» حتى لا يُعرف طالب بعينه.</summary>
    public static List<Share> Shares(IEnumerable<string> values)
    {
        var all = values.ToList();
        if (all.Count == 0) return [];
        var groups = all.GroupBy(v => v).Select(x => (x.Key, Count: x.Count())).ToList();
        var list = groups.Where(x => x.Count >= 5).OrderByDescending(x => x.Count).Select(x => (Name: x.Key, x.Count)).ToList();
        var other = groups.Where(x => x.Count < 5).Sum(x => x.Count);
        if (other > 0) list.Add(("أخرى", other));
        return list.Select(x => new Share(x.Name, (int)Math.Round(100.0 * x.Count / all.Count))).ToList();
    }

    public static void MapStaff(this WebApplication app)
    {
        var g = app.MapGroup("/api/staff").Allow(Role.Supervisor, Role.Admin);
        var admin = app.MapGroup("/api/admin").Allow(Role.Admin);
        var fin = app.MapGroup("/api/finance").Allow(Role.Finance, Role.Admin);

        g.MapGet("/overview", async (HttpContext ctx, HousingDb db, IStudentDirectory dir) =>
        {
            var me = ctx.Me();
            var units = await db.Units.Where(u => me.Role == Role.Admin || u.Id == me.UnitId).OrderBy(u => u.Id).ToListAsync();
            var ids = units.Select(u => u.Id).ToList();
            var term = await db.Terms.FirstOrDefaultAsync(t => t.IsOpen);
            var termId = term?.Id ?? 0;
            var beds = await db.Beds.Where(b => ids.Contains(b.Room.UnitId)).Select(b => new { b.Id, b.RoomId, b.Room.UnitId, b.Room.OutOfService }).ToListAsync();
            var stays = await db.Assignments.Where(a => Rules.Current.Contains(a.Status) && ids.Contains(a.Bed.Room.UnitId))
                .Select(a => new { a.BedId, a.StudentId, a.Student.StudentNo, a.Status, a.Bed.Room.UnitId }).ToListAsync();
            var approved = (await db.Renewals.Where(r => r.TermId == termId && r.Status == RenewalStatus.Approved).Select(r => r.StudentId).ToListAsync()).ToHashSet();
            var since = DateTime.UtcNow.AddDays(-90);
            var tickets = await db.Tickets.Where(t => ids.Contains(t.Room.UnitId) && (t.CreatedAt >= since || t.Status != TicketStatus.Closed))
                .Select(t => new { t.Room.UnitId, Place = t.SharedArea ?? t.Room.Number, t.Category, t.Priority, t.Status, t.CreatedAt }).ToListAsync();
            var infos = await dir.GetAsync(stays.Select(s => s.StudentNo!).ToList());
            var month = DateTime.UtcNow.AddDays(-30);

            return new
            {
                Term = term is null ? null : new { term.Name, term.Deadline },
                Units = units.Select(u =>
                {
                    var ub = beds.Where(b => b.UnitId == u.Id).ToList();
                    var us = stays.Where(s => s.UnitId == u.Id).ToList();
                    var taken = us.Select(s => s.BedId).ToHashSet();
                    var residents = us.Where(s => s.Status != AssignmentStatus.Reserved).ToList();
                    var due = us.Where(s => s.Status == AssignmentStatus.Active).ToList();
                    var ut = tickets.Where(t => t.UnitId == u.Id).ToList();
                    var open = ut.Where(t => t.Status is not (TicketStatus.Done or TicketStatus.Closed)).ToList();
                    var perRoom = ub.GroupBy(b => b.RoomId).Select(r => (Taken: r.Count(b => taken.Contains(b.Id)), Out: r.First().OutOfService)).ToList();
                    var academic = residents.Select(s => infos.GetValueOrDefault(s.StudentNo!)).OfType<AcademicInfo>().ToList();
                    return new
                    {
                        u.Id, u.Name,
                        Beds = ub.Count, Usable = ub.Count(b => !b.OutOfService),
                        Occupied = residents.Count, Reserved = us.Count - residents.Count, Vacant = ub.Count(b => !b.OutOfService && !taken.Contains(b.Id)),
                        MovingOut = us.Count(s => s.Status == AssignmentStatus.MovingOut),
                        // نفس تعريف حالات الغرف في صفحة الوحدة
                        RoomsOut = perRoom.Count(c => c.Out), RoomsEmpty = perRoom.Count(c => !c.Out && c.Taken == 0),
                        RoomsHalf = perRoom.Count(c => c.Taken == 1), RoomsFull = perRoom.Count(c => c.Taken == 2),
                        RenewalDue = due.Count, Renewed = due.Count(s => approved.Contains(s.StudentId)),
                        Graduating = academic.Count(i => i.GraduatingThisTerm && i.Status == AcademicStatus.Regular),
                        TicketsPer100 = residents.Count == 0 ? 0 : Math.Round(100.0 * ut.Count(t => t.CreatedAt >= month) / residents.Count, 1),
                        OpenEmergency = open.Count(t => t.Priority == Priority.Emergency), OpenHigh = open.Count(t => t.Priority == Priority.High), OpenNormal = open.Count(t => t.Priority == Priority.Normal),
                        Repeated = ut.Where(t => t.CreatedAt >= since).GroupBy(t => (t.Place, t.Category)).Count(x => x.Count() > 1),
                        TopCategory = ut.Where(t => t.CreatedAt >= month).GroupBy(t => t.Category).OrderByDescending(x => x.Count()).Select(x => (TicketCategory?)x.Key).FirstOrDefault(),
                        Majors = Shares(academic.Select(i => i.Major)), Nationalities = Shares(academic.Select(i => i.Nationality))
                    };
                }).ToList()
            };
        });

        g.MapGet("/units", async (HttpContext ctx, HousingDb db) =>
        {
            var me = ctx.Me();
            return await db.Units.Where(u => me.Role == Role.Admin || u.Id == me.UnitId).OrderBy(u => u.Id).Select(u => new { u.Id, u.Name }).ToListAsync();
        });

        g.MapGet("/units/{unitId:int}/rooms", async (int unitId, HttpContext ctx, HousingDb db, IStudentDirectory dir) =>
        {
            ctx.Me().RequireUnit(unitId);
            var term = await db.Terms.Where(t => t.IsOpen).Select(t => t.Id).FirstOrDefaultAsync();
            var stays = await db.Assignments.Where(a => a.Bed.Room.UnitId == unitId && Rules.Current.Contains(a.Status)).Select(a => new
            {
                a.Id, a.BedId, a.Status, Student = a.Student.FullName, a.Student.StudentNo, a.StartedAt, a.ConditionIn,
                Card = a.Cards.Where(c => c.Status != CardStatus.Revoked).Select(c => new { c.Number, c.Status }).FirstOrDefault(),
                // الساكن: رسوم الترم المفتوح. المحجوز: فاتورة حجزه، ولا يُسلم الغرفة قبلها. من سيخلي: لا فاتورة معلقة عليه
                Paid = a.Status == AssignmentStatus.Reserved ? db.Invoices.Where(i => i.StudentId == a.StudentId && i.Status != InvoiceStatus.Cancelled).OrderByDescending(i => i.Id).Select(i => i.Status == InvoiceStatus.Paid).FirstOrDefault()
                    : a.Status == AssignmentStatus.Active && term != 0 ? db.Invoices.Any(i => i.StudentId == a.StudentId && i.TermId == term && i.Status == InvoiceStatus.Paid)
                    : !db.Invoices.Any(i => i.StudentId == a.StudentId && (i.Status == InvoiceStatus.Unpaid || i.Status == InvoiceStatus.UnderReview))
            }).ToDictionaryAsync(a => a.BedId);
            var rooms = await db.Rooms.Where(r => r.UnitId == unitId).OrderBy(r => r.Number).Select(r => new { r.Id, r.Floor, r.Slot, r.Number, r.OutOfService, OpenTickets = db.Tickets.Count(t => t.RoomId == r.Id && t.SharedArea == null && t.Status != TicketStatus.Done && t.Status != TicketStatus.Closed), Beds = r.Beds.OrderBy(b => b.Label).Select(b => new { b.Id, b.Label }).ToList() }).ToListAsync();
            var infos = await dir.GetAsync(stays.Values.Select(s => s.StudentNo!).ToList());
            return rooms.Select(r => new { r.Id, r.Floor, r.Slot, r.Number, r.OutOfService, r.OpenTickets, Beds = r.Beds.Select(b =>
            {
                var s = stays.GetValueOrDefault(b.Id);
                var info = s is null ? null : infos.GetValueOrDefault(s.StudentNo!);
                return new { b.Id, b.Label, info?.Major, info?.Nationality, Stay = s };
            }) });
        });

        // المرافق وبلاغاتها المفتوحة
        g.MapGet("/units/{unitId:int}/areas", async (int unitId, HttpContext ctx, HousingDb db) =>
        {
            ctx.Me().RequireUnit(unitId);
            var open = (await db.Tickets.Where(t => t.Room.UnitId == unitId && t.SharedArea != null && t.Status != TicketStatus.Done && t.Status != TicketStatus.Closed)
                .OrderByDescending(t => t.CreatedAt).Select(t => new { t.SharedArea, t.Id, t.Category, t.Description, t.Priority, t.Status, t.CreatedAt, Technician = t.Technician!.FullName }).ToListAsync()).ToLookup(t => t.SharedArea);
            return Areas.All.Select(a => new { a.Key, a.Floor, a.Name, Tickets = open[a.Key] });
        });

        // مرجع الوحدة للطباعة. للإدارة والمشرفين فقط لأنه يبين تقسيم المبنى
        g.MapGet("/unit-plan", () => Results.Stream(typeof(StaffApi).Assembly.GetManifestResourceStream("unit-plan.pdf")!, "application/pdf", "مخطط-الوحدة.pdf"));

        g.MapGet("/rooms/{id:int}/history", async (int id, HttpContext ctx, HousingDb db) =>
        {
            var room = await db.Rooms.FindAsync(id) ?? throw new RuleException("الغرفة غير موجودة.", 404);
            ctx.Me().RequireUnit(room.UnitId);
            return new
            {
                Stays = await db.Assignments.Where(a => a.Bed.RoomId == id && a.Status == AssignmentStatus.Ended).OrderByDescending(a => a.EndedAt).Take(20)
                    .Select(a => new { Bed = a.Bed.Label, Student = a.Student.FullName, a.Student.StudentNo, a.StartedAt, a.EndedAt, a.ConditionIn, a.ConditionOut }).ToListAsync(),
                Tickets = await db.Tickets.Where(t => t.RoomId == id && t.SharedArea == null).OrderByDescending(t => t.CreatedAt).Take(20)
                    .Select(t => new { t.Id, t.Category, t.Status, t.CreatedAt }).ToListAsync()
            };
        });

        g.MapPost("/rooms/{id:int}/service", async (int id, ServiceBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var room = await db.Rooms.FindAsync(id) ?? throw new RuleException("الغرفة غير موجودة.", 404);
            ctx.Me().RequireUnit(room.UnitId);
            if (b.OutOfService && await db.Assignments.AnyAsync(a => a.Bed.RoomId == id && Rules.Current.Contains(a.Status))) throw new RuleException("الغرفة فيها ساكن أو حجز. أخلها أولا.", 409);
            room.OutOfService = b.OutOfService;
            rules.Log(ctx.Me(), $"{(b.OutOfService ? "إخراج الغرفة من الخدمة" : "إعادة الغرفة للخدمة")}: {room.Number}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        async Task<Assignment> Load(int id, HttpContext ctx, HousingDb db)
        {
            var a = await db.Assignments.Include(x => x.Student).Include(x => x.Cards).Include(x => x.Bed).ThenInclude(x => x.Room).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new RuleException("السجل غير موجود.", 404);
            ctx.Me().RequireUnit(a.Bed.Room.UnitId);
            return a;
        }
        g.MapPost("/assignments/{id:int}/check-in", async (int id, CheckInBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            await rules.CheckIn(ctx.Me(), await Load(id, ctx, db), Http.Text(b.CardNumber, "رقم البطاقة", 40), Http.Text(b.Condition, "حالة الغرفة", 500));
            return Results.NoContent();
        });
        g.MapPost("/assignments/{id:int}/check-out", async (int id, CheckOutBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            await rules.CheckOut(ctx.Me(), await Load(id, ctx, db), b.CardReturned, Http.Text(b.Condition, "حالة الغرفة", 500));
            return Results.NoContent();
        });
        g.MapPost("/assignments/{id:int}/transfer", async (int id, TransferBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            await rules.Transfer(ctx.Me(), await Load(id, ctx, db), b.BedId, b.WithAssignmentId, b.CardsReprogrammed, Http.Text(b.ConditionHere, "حالة الغرفة الحالية", 500), Http.Text(b.ConditionThere, "حالة الغرفة الجديدة", 500));
            return Results.NoContent();
        });
        g.MapPost("/assignments/{id:int}/card-lost", async (int id, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var a = await Load(id, ctx, db);
            var card = a.Cards.FirstOrDefault(c => c.Status == CardStatus.Active) ?? throw new RuleException("لا توجد بطاقة فعالة.", 409);
            card.Status = CardStatus.Lost;
            rules.Log(ctx.Me(), $"تسجيل فقدان البطاقة {card.Number}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        g.MapPost("/assignments/{id:int}/replace-card", async (int id, CardBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var a = await Load(id, ctx, db);
            if (a.Status is not (AssignmentStatus.Active or AssignmentStatus.MovingOut)) throw new RuleException("لا يوجد ساكن في هذا السرير.", 409);
            var number = Http.Text(b.CardNumber, "رقم البطاقة", 40);
            await using var tx = await db.Database.BeginTransactionAsync();
            foreach (var c in a.Cards.Where(c => c.Status != CardStatus.Revoked)) { c.Status = CardStatus.Revoked; c.RevokedAt = DateTime.UtcNow; }
            await db.SaveChangesAsync();
            a.Cards.Add(new AccessCard { Number = number });
            rules.Log(ctx.Me(), $"إصدار بطاقة بديلة {number}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        });
        g.MapPost("/assignments/{id:int}/cancel", async (int id, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var a = await Load(id, ctx, db);
            if (a.Status != AssignmentStatus.Reserved) throw new RuleException("يمكن إلغاء الحجز قبل الاستلام فقط.", 409);
            var inv = await db.Invoices.Where(i => i.StudentId == a.StudentId && i.Status != InvoiceStatus.Cancelled).OrderByDescending(i => i.Id).FirstOrDefaultAsync();
            if (inv?.Status is InvoiceStatus.Paid or InvoiceStatus.UnderReview) throw new RuleException("توجد دفعة على هذا الحجز. راجع الصندوق أولا.", 409);
            if (inv is not null) inv.Status = InvoiceStatus.Cancelled;
            a.Status = AssignmentStatus.Cancelled;
            rules.Log(ctx.Me(), $"إلغاء حجز الطالب {a.Student.StudentNo}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapGet("/renewals", async (HttpContext ctx, HousingDb db) =>
        {
            var me = ctx.Me();
            var term = await db.Terms.Where(t => t.IsOpen).Select(t => t.Id).FirstOrDefaultAsync();
            return await db.Assignments.Where(a => a.Status == AssignmentStatus.Active && (me.Role == Role.Admin || a.Bed.Room.UnitId == me.UnitId))
                .OrderBy(a => a.Bed.Room.UnitId).ThenBy(a => a.Bed.Room.Number).ThenBy(a => a.Bed.Label)
                .Select(a => new { a.StudentId, Student = a.Student.FullName, a.Student.StudentNo, Unit = a.Bed.Room.Unit.Name, Room = a.Bed.Room.Number,
                    Renewal = db.Renewals.Where(r => r.StudentId == a.StudentId && r.TermId == term).Select(r => new { r.Id, r.Status, r.Reason, r.Code, Invoice = (InvoiceStatus?)r.Invoice!.Status }).FirstOrDefault() }).ToListAsync();
        });
        g.MapPost("/renewals/{id:int}/decision", async (int id, DecisionBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var r = await db.Renewals.Include(x => x.Term).Include(x => x.Student).FirstOrDefaultAsync(x => x.Id == id) ?? throw new RuleException("السجل غير موجود.", 404);
            var a = await rules.CurrentAssignment(r.StudentId) ?? throw new RuleException("الطالب ليس ساكنا حاليا.", 409);
            ctx.Me().RequireUnit(a.Bed.Room.UnitId);
            if (r.Status != RenewalStatus.NeedsReview) throw new RuleException("هذا الطلب لا يحتاج مراجعة.", 409);
            if (b.Approve) await rules.RefuseDeferred(r.Student.StudentNo!);
            if (b.Approve) { r.Status = RenewalStatus.AwaitingPayment; r.Invoice = rules.NewInvoice(r.StudentId, r.Term, 0); }
            else { r.Reason = Http.Text(b.Reason, "سبب الرفض", 300); r.Status = RenewalStatus.Rejected; }
            rules.Log(ctx.Me(), $"{(b.Approve ? "قبول" : "رفض")} استثناء تجديد الطالب {r.Student.StudentNo}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapGet("/complaints", async (HttpContext ctx, HousingDb db) =>
        {
            var me = ctx.Me();
            return await db.Complaints.Where(c => me.Role == Role.Admin || (c.UnitId == me.UnitId && !c.AdminOnly)).OrderBy(c => c.Status == ComplaintStatus.Answered).ThenByDescending(c => c.Id)
                .Select(c => new { c.Id, Unit = c.Unit.Name, Student = c.Student.FullName, c.Type, c.Body, c.AdminOnly, c.Status, c.Reply, c.CreatedAt }).Take(200).ToListAsync();
        });
        g.MapPost("/complaints/{id:int}/reply", async (int id, ReplyBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var me = ctx.Me();
            var c = await db.Complaints.FirstOrDefaultAsync(x => x.Id == id && (me.Role == Role.Admin || (x.UnitId == me.UnitId && !x.AdminOnly))) ?? throw new RuleException("الشكوى غير موجودة.", 404);
            c.Reply = Http.Text(b.Reply, "الرد", 2000);
            c.Status = ComplaintStatus.Answered;
            rules.Log(me, $"الرد على الشكوى {id}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---- إدارة السكن ----
        // السكن يُمنح من الإدارة فقط، ولا يوجد مسار يطلبه منه الطالب
        admin.MapGet("/students/{no}", async (string no, HousingDb db, Rules rules, IStudentDirectory dir) =>
        {
            no = no.Trim();
            var info = (await dir.GetAsync([no])).GetValueOrDefault(no) ?? throw new RuleException("لا يوجد طالب بهذا الرقم في النظام الأكاديمي.", 404);
            var user = await db.Users.FirstOrDefaultAsync(u => u.StudentNo == no);
            var a = user is null ? null : await rules.CurrentAssignment(user.Id);
            return new
            {
                info.StudentNo, info.FullName, info.Major, info.Status,
                Housing = a is null ? null : new { a.Status, Unit = a.Bed.Room.Unit.Name, Room = a.Bed.Room.Number, Bed = a.Bed.Label },
                HasDeposit = user is not null && await rules.HeldDeposit(user.Id) > 0
            };
        });
        admin.MapPost("/grants", async (GrantBody b, HttpContext ctx, HousingDb db, Rules rules, IStudentDirectory dir) =>
        {
            var no = Http.Text(b.StudentNo, "الرقم الجامعي", 20);
            var info = (await dir.GetAsync([no])).GetValueOrDefault(no) ?? throw new RuleException("لا يوجد طالب بهذا الرقم في النظام الأكاديمي.", 404);
            if (info.Status != AcademicStatus.Regular) throw new RuleException("السكن يُمنح للطلاب المنتظمين فقط.", 409);
            var term = await rules.OpenTerm();
            var bed = await db.Beds.Include(x => x.Room).FirstOrDefaultAsync(x => x.Id == b.BedId) ?? throw new RuleException("السرير غير موجود.", 404);
            if (bed.Room.OutOfService) throw new RuleException("الغرفة خارج الخدمة.", 409);
            // قد يُمنح السكن لطالب لم يدخل النظام من قبل
            var student = await db.Users.FirstOrDefaultAsync(u => u.StudentNo == no);
            if (student is null) db.Users.Add(student = new User { Username = "s" + no, FullName = info.FullName, Role = Role.Student, StudentNo = no });
            db.Assignments.Add(new Assignment { Student = student, Bed = bed, Status = AssignmentStatus.Reserved });
            // من له تأمين محفوظ لا يدفعه مرة ثانية
            var hasDeposit = student.Id != 0 && await rules.HeldDeposit(student.Id) > 0;
            db.Invoices.Add(new Invoice { Student = student, TermId = term.Id, Rent = term.Fee, Deposit = hasDeposit ? 0 : term.Deposit });
            rules.Log(ctx.Me(), $"منح السكن {bed.Room.Number}-{bed.Label} للطالب {no}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        admin.MapGet("/vacant-beds", async (HousingDb db) => await db.Beds
            .Where(b => !b.Room.OutOfService && !db.Assignments.Any(a => a.BedId == b.Id && Rules.Current.Contains(a.Status)))
            .Select(b => new { b.Id, b.Label, Unit = b.Room.Unit.Name, Room = b.Room.Number, b.Room.UnitId, Half = db.Assignments.Any(a => a.Bed.RoomId == b.RoomId && Rules.Current.Contains(a.Status)) })
            // الغرف نصف المشغولة أولا
            .OrderByDescending(b => b.Half).ThenBy(b => b.UnitId).ThenBy(b => b.Room).ThenBy(b => b.Label).ToListAsync());
        admin.MapPost("/sync-academic", async (HttpContext ctx, Rules rules) => new { MovedOut = await rules.SyncAcademic(ctx.Me()) });
        admin.MapGet("/term", async (Rules rules) => await rules.OpenTerm());
        admin.MapPut("/term", async (TermBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            if (b.Fee is < 0 or > 100000 || b.Deposit is < 0 or > 100000) throw new RuleException("المبلغ غير صحيح.");
            var t = await rules.OpenTerm();
            (t.Name, t.Fee, t.Deposit, t.Deadline) = (Http.Text(b.Name, "اسم الترم", 80), b.Fee, b.Deposit, b.Deadline);
            rules.Log(ctx.Me(), $"تعديل الترم: رسوم {b.Fee:0.##}، تأمين {b.Deposit:0.##}، آخر موعد {b.Deadline:yyyy-MM-dd}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        // فتح ترم جديد يغلق السابق
        admin.MapPost("/term", async (TermBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            if (b.Fee is < 0 or > 100000 || b.Deposit is < 0 or > 100000) throw new RuleException("المبلغ غير صحيح.");
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Terms.Where(t => t.IsOpen).ExecuteUpdateAsync(s => s.SetProperty(t => t.IsOpen, false));
            db.Terms.Add(new Term { Name = Http.Text(b.Name, "اسم الترم", 80), Fee = b.Fee, Deposit = b.Deposit, Deadline = b.Deadline, IsOpen = true });
            rules.Log(ctx.Me(), $"فتح ترم جديد: {b.Name}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        });
        admin.MapGet("/audit", async (HousingDb db) => await db.Audit.OrderByDescending(a => a.Id).Take(100).Select(a => new { a.Id, User = a.User.FullName, a.Action, a.At }).ToListAsync());

        // ---- صندوق الطالب ----
        fin.MapGet("/summary", async (HousingDb db) =>
        {
            var term = await db.Terms.FirstOrDefaultAsync(t => t.IsOpen);
            var id = term?.Id ?? 0;
            var residents = await db.Assignments.CountAsync(a => a.Status == AssignmentStatus.Active);
            var paid = db.Invoices.Where(i => i.Status == InvoiceStatus.Paid);
            return new
            {
                Term = term?.Name,
                Expected = residents * (term?.Fee ?? 0),
                Collected = await paid.Where(i => i.TermId == id).SumAsync(i => i.Rent),
                DepositsHeld = await paid.SumAsync(i => i.Deposit) - await db.Refunds.Where(r => r.Status == RefundStatus.Paid).SumAsync(r => r.Amount),
                RefundsDue = await db.Refunds.Where(r => r.Status == RefundStatus.Due).SumAsync(r => r.Amount)
            };
        });
        fin.MapGet("/payments", async (HousingDb db) => await db.Payments.Where(p => p.Status == PaymentStatus.Submitted).OrderBy(p => p.Id)
            .Select(p => new { p.Id, Student = p.Invoice.Student.FullName, p.Invoice.Student.StudentNo, p.BankReference, p.Amount, p.Invoice.Rent, p.Invoice.Deposit, Total = p.Invoice.Rent + p.Invoice.Deposit, p.SubmittedAt,
                Files = p.Files.Select(f => new { f.Id, f.Kind, f.ContentType }).ToList() }).ToListAsync());
        fin.MapPost("/payments/{id:int}/match", async (int id, HttpContext ctx, Rules rules) => { await rules.MatchPayment(ctx.Me(), id); return Results.NoContent(); });
        fin.MapPost("/payments/{id:int}/reject", async (int id, RejectBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var p = await db.Payments.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == id) ?? throw new RuleException("الدفعة غير موجودة.", 404);
            if (p.Status != PaymentStatus.Submitted) throw new RuleException("تمت معالجة هذه الدفعة من قبل.", 409);
            p.Note = Http.Text(b.Reason, "سبب الرفض", 300);
            p.Status = PaymentStatus.Rejected;
            p.Invoice.Status = InvoiceStatus.Unpaid;
            rules.Log(ctx.Me(), $"رفض الدفعة {p.BankReference}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        fin.MapGet("/refunds", async (HousingDb db) => await db.Refunds.OrderBy(r => r.Status == RefundStatus.Paid).ThenBy(r => r.Id)
            .Select(r => new { r.Id, Student = r.Student.FullName, r.Student.StudentNo, r.Amount, r.Status, r.TransferReference, r.CreatedAt, Condition = r.Assignment.ConditionOut }).Take(200).ToListAsync());
        fin.MapPost("/refunds/{id:int}/paid", async (int id, RefundBody b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var r = await db.Refunds.FindAsync(id) ?? throw new RuleException("السجل غير موجود.", 404);
            if (r.Status != RefundStatus.Due) throw new RuleException("هذا المبلغ ليس مستحق الصرف.", 409);
            (r.TransferReference, r.Status, r.PaidAt) = (Http.Text(b.TransferReference, "مرجع التحويل", 40), RefundStatus.Paid, DateTime.UtcNow);
            rules.Log(ctx.Me(), $"تسجيل صرف التأمين {r.Amount:0.##}، مرجع {r.TransferReference}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
        admin.MapPost("/refunds/{id:int}/release", async (int id, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var r = await db.Refunds.FindAsync(id) ?? throw new RuleException("السجل غير موجود.", 404);
            if (r.Status != RefundStatus.OnHold) throw new RuleException("هذا المبلغ ليس معلقا.", 409);
            r.Status = RefundStatus.Due;
            rules.Log(ctx.Me(), $"اعتماد استرداد التأمين {id}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
