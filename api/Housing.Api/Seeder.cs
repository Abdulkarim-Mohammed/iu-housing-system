using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

/// <summary>بيانات وهمية بالكامل. الأسماء مركبة عشوائيا ولا تخص أشخاصا حقيقيين.</summary>
public static class Seeder
{
    static readonly string[] First = ["أحمد", "محمد", "عبدالله", "يوسف", "إبراهيم", "عمر", "علي", "حسن", "خالد", "سعيد", "إسماعيل", "بلال", "زكريا", "أنس", "طارق"];
    static readonly string[] Last = ["تجريبي", "نموذج", "افتراضي", "مثال", "اختباري", "وهمي"];
    static readonly string[] Majors = ["الشريعة", "الشريعة", "أصول الدين", "القرآن الكريم", "الحديث الشريف", "اللغة العربية", "الهندسة", "الحاسب الآلي"];
    static readonly string[] Nations = ["السعودية", "إندونيسيا", "إندونيسيا", "نيجيريا", "الهند", "باكستان", "السنغال", "تركيا", "ماليزيا", "غانا"];

    /// <summary>عدد الغرف في الأرضي والأول والثاني حسب المخطط المعتمد. مواقعها في web/src/unitPlan.ts.</summary>
    public static readonly int[] RoomsPerFloor = [49, 58, 58];

    const string NoHousing = "student.none";

    public static async Task Run(HousingDb db)
    {
        if (await db.Users.AnyAsync(u => u.Username == NoHousing)) return;
        // إذا بدأ خادمان معا ينتظر الثاني الأول. وإذا انقطعت التعبئة لا يبقى منها شيء
        db.Database.SetCommandTimeout(180);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(441)");
        if (!await db.Users.AnyAsync()) await Fill(db);
        // يُضاف أيضا إلى القواعد التي عُبئت قبل وجود هذا الحساب، دون المساس ببياناتها
        if (!await db.Users.AnyAsync(u => u.Username == NoHousing))
        {
            const string no = "441000001";
            db.MockAcademicRecords.Add(new MockAcademicRecord { StudentNo = no, FullName = "طالب بلا سكن", Major = Majors[0], Nationality = Nations[0] });
            db.Users.Add(new User { Username = NoHousing, FullName = "طالب بلا سكن", Role = Role.Student, StudentNo = no, IsDemo = true, DemoHint = "لا يوجد سكن مسجل في سجله" });
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
    }

    static async Task Fill(HousingDb db)
    {
        var rnd = new Random(42);
        var now = DateTime.UtcNow;

        var units = Enumerable.Range(1, 3).Select(i => new Unit { Name = $"الوحدة {i}" }).ToList();
        db.Units.AddRange(units);
        var old = new Term { Name = "الفصل الأول (تجريبي)", Fee = 1000, Deposit = 500, Deadline = DateOnly.FromDateTime(now.AddDays(-120)) };
        var term = new Term { Name = "الفصل الثاني (تجريبي)", Fee = 1000, Deposit = 500, Deadline = DateOnly.FromDateTime(now.AddDays(14)), IsOpen = true };
        db.Terms.AddRange(old, term);
        await db.SaveChangesAsync();

        User Staff(string u, string n, Role r, string hint, int? unit = null) =>
            db.Users.Add(new User { Username = u, FullName = n, Role = r, UnitId = unit, IsDemo = true, DemoHint = hint }).Entity;
        Staff("admin", "مدير السكن", Role.Admin, "كل الوحدات والإعدادات والتقارير");
        Staff("supervisor1", "مشرف الوحدة 1", Role.Supervisor, "يرى الوحدة 1 فقط", units[0].Id);
        Staff("finance", "موظف صندوق الطالب", Role.Finance, "مطابقة السداد وصرف التأمين");
        var tech = Staff("tech1", "فني الصيانة", Role.Technician, "البلاغات المسندة إليه فقط");

        // أرقام جامعية وهمية: 441 ثم 6 أرقام عشوائية
        const string newcomer = "441730582";
        var numbers = new Random(441);
        var used = new HashSet<string> { newcomer };
        string NextNo() { string n; do n = $"441{numbers.Next(1000000):000000}"; while (!used.Add(n)); return n; }
        var count = 0;
        User Student(string? username, string name, string? hint, AcademicStatus st = AcademicStatus.Regular, bool grad = false)
        {
            var n = NextNo();
            count++;
            db.MockAcademicRecords.Add(new MockAcademicRecord { StudentNo = n, FullName = name, Major = Majors[rnd.Next(Majors.Length)], Nationality = Nations[rnd.Next(Nations.Length)], Status = st, GraduatingThisTerm = grad });
            return db.Users.Add(new User { Username = username ?? $"s{n}", FullName = name, Role = Role.Student, StudentNo = n, IsDemo = hint != null, DemoHint = hint }).Entity;
        }
        var special = new Queue<User>([
            Student("student.current", "طالب ساكن", "ساكن لم يجدد بعد: جرب التجديد والسداد"),
            Student("student.graduate", "طالب خريج", "بانتظار الإخلاء واسترداد التأمين", AcademicStatus.Graduated)]);
        // طالب في سجلات الجامعة فقط، بلا حساب في نظام السكن، لتجربة منح السكن
        db.MockAcademicRecords.Add(new MockAcademicRecord { StudentNo = newcomer, FullName = "طالب مستجد", Major = Majors[0], Nationality = Nations[1] });

        var pay = 700000;
        var tickets = new List<Ticket>();
        foreach (var (unit, ui) in units.Select((u, i) => (u, i)))
        {
            for (var f = 0; f < RoomsPerFloor.Length; f++)
                for (var r = 1; r <= RoomsPerFloor[f]; r++)
                {
                    var room = new Room { UnitId = unit.Id, Floor = f, Slot = r, Number = $"{f}{r:00}", Beds = [new() { Label = "A" }, new() { Label = "B" }] };
                    db.Rooms.Add(room);
                    User? resident = null;
                    if (special.Count == 0 && rnd.NextDouble() < 0.07) { room.OutOfService = rnd.NextDouble() < 0.4; continue; } // خارج الخدمة أو فارغة
                    foreach (var bed in room.Beds)
                    {
                        var isSpecial = ui == 0 && special.Count > 0;
                        if (!isSpecial && rnd.NextDouble() < 0.12) continue;
                        var s = isSpecial ? special.Dequeue() : Student(null, $"{First[rnd.Next(First.Length)]} {Last[rnd.Next(Last.Length)]} {count + 1}", null, grad: rnd.NextDouble() < 0.08);
                        resident = s;
                        db.Assignments.Add(new Assignment { Student = s, Bed = bed, CreatedAt = now.AddDays(-150), StartedAt = now.AddDays(-150), ConditionIn = "سليمة",
                            Status = s.Username == "student.graduate" ? AssignmentStatus.MovingOut : AssignmentStatus.Active,
                            Cards = [new AccessCard { Number = $"C-{unit.Id}{room.Number}{bed.Label}", IssuedAt = now.AddDays(-150) }] });
                        db.Invoices.Add(Paid(s, old, 500, 150));
                        if (isSpecial || rnd.NextDouble() > 0.68) continue;
                        var inv = Paid(s, term, 0, rnd.Next(1, 7));
                        db.Renewals.Add(new Renewal { Student = s, Term = term, Invoice = inv, Status = RenewalStatus.Approved, Code = Rules.NewCode(), CreatedAt = inv.CreatedAt, ApprovedAt = inv.PaidAt });
                    }
                    // الوحدة 2 فيها أعطال أكثر عمدا، لتظهر المقارنة في الإحصائيات
                    if (resident is null || rnd.NextDouble() > (ui == 1 ? 0.55 : 0.18)) continue;
                    var cat = ui == 1 && rnd.NextDouble() < 0.6 ? TicketCategory.AirConditioning : (TicketCategory)rnd.Next(10);
                    var status = (TicketStatus)rnd.Next(6);
                    var at = now.AddDays(-rnd.Next(1, 28));
                    tickets.Add(new Ticket { Room = room, Reporter = resident, Category = cat, Description = "بلاغ تجريبي", Priority = Rules.SuggestPriority(cat), Status = status, CreatedAt = at,
                        Technician = status == TicketStatus.New ? null : tech, AssignedAt = status == TicketStatus.New ? null : at.AddHours(3),
                        DoneAt = status >= TicketStatus.Done ? at.AddHours(20) : null, ClosedAt = status == TicketStatus.Closed ? at.AddHours(24) : null });
                }
            var reporters = tickets.Where(t => t.Room.UnitId == unit.Id).ToList();
            foreach (var (key, cat, i) in new[] { ("0-bath-fr", TicketCategory.Plumbing, 0), ("1-laundry-bl", TicketCategory.WaterLeak, 1), ("1-stairs-m", TicketCategory.Lighting, 2), ("2-kitchen-r", TicketCategory.Electrical, 3) })
                tickets.Add(new Ticket { Room = reporters[i].Room, Reporter = reporters[i].Reporter, SharedArea = key, Category = cat, Description = "بلاغ تجريبي", Priority = Rules.SuggestPriority(cat), CreatedAt = now.AddDays(-i - 1),
                    Status = i % 2 == 0 ? TicketStatus.New : TicketStatus.InProgress, Technician = i % 2 == 0 ? null : tech, AssignedAt = i % 2 == 0 ? null : now.AddDays(-i) });
        }
        db.Tickets.AddRange(tickets);
        await db.SaveChangesAsync();

        Invoice Paid(User s, Term t, decimal deposit, int daysAgo) => new()
        {
            Student = s, Term = t, Rent = t.Fee, Deposit = deposit, Status = InvoiceStatus.Paid, CreatedAt = now.AddDays(-daysAgo), PaidAt = now.AddDays(-daysAgo),
            Payments = [new Payment { Amount = t.Fee + deposit, BankReference = $"DEMO{++pay}", Status = PaymentStatus.Matched, SubmittedAt = now.AddDays(-daysAgo) }]
        };
    }
}
