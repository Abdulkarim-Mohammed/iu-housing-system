using System.Net;
using System.Net.Http.Json;
using Housing.Api;
using Microsoft.EntityFrameworkCore;

namespace Housing.Tests;

public class MoneyTests(App app) : IClassFixture<App>
{
    [Fact]
    public async Task New_student_pays_1500_then_1000_next_term_and_deposit_comes_back_after_graduation()
    {
        var (http, id, no) = await app.NewStudent();
        var admin = await app.As("admin");
        await admin.Ok("/api/admin/grants", new { studentNo = no, bedId = await app.VacantBed(3) });
        var a = await app.Db(d => d.Assignments.SingleAsync(x => x.StudentId == id));
        var inv = await app.Db(d => d.Invoices.SingleAsync(i => i.StudentId == id));
        Assert.Equal((1000m, 500m, 1500m), (inv.Rent, inv.Deposit, inv.Total));

        // لا تسليم قبل السداد
        await admin.Fails(HttpStatusCode.Conflict, $"/api/staff/assignments/{a.Id}/check-in", new { cardNumber = "M1", condition = "ok" });
        await app.PayAll(http, id);
        await admin.Ok($"/api/staff/assignments/{a.Id}/check-in", new { cardNumber = "M1", condition = "ok" });
        // الساكن الجديد لا يدفع مرتين لنفس الترم
        await http.Fails(HttpStatusCode.Conflict, "/api/student/renewal", new { acceptRules = true });

        await admin.Ok("/api/admin/term", new { name = "ترم لاحق", fee = 1000, deposit = 500, deadline = "2030-01-01" });
        await http.Ok("/api/student/renewal", new { acceptRules = true });
        var second = await app.Db(d => d.Invoices.Where(i => i.StudentId == id).OrderByDescending(i => i.Id).FirstAsync());
        Assert.Equal(1000m, second.Total);
        await app.PayAll(http, id);
        var home = await http.Json("/api/student/home");
        Assert.Equal("Approved", home.GetProperty("renewal").GetProperty("status").GetString());
        Assert.StartsWith("R-", home.GetProperty("renewal").GetProperty("code").GetString());
        Assert.Equal(500, home.GetProperty("heldDeposit").GetDecimal());

        await app.Db(d => d.MockAcademicRecords.Where(r => r.StudentNo == no).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, AcademicStatus.Graduated)));
        await admin.Ok("/api/admin/sync-academic", new { });
        // التخرج وحده لا يفرغ السرير
        Assert.DoesNotContain((await admin.Json("/api/admin/vacant-beds")).EnumerateArray(), b => b.GetProperty("id").GetInt32() == a.BedId);
        await admin.Fails(HttpStatusCode.Conflict, $"/api/staff/assignments/{a.Id}/check-out", new { cardReturned = false, condition = "ok" });
        await admin.Ok($"/api/staff/assignments/{a.Id}/check-out", new { cardReturned = true, condition = "ok" });
        Assert.Contains((await admin.Json("/api/admin/vacant-beds")).EnumerateArray(), b => b.GetProperty("id").GetInt32() == a.BedId);
        Assert.Equal(CardStatus.Revoked, await app.Db(d => d.Cards.Where(c => c.AssignmentId == a.Id).Select(c => c.Status).SingleAsync()));

        var refund = await app.Db(d => d.Refunds.SingleAsync(r => r.StudentId == id));
        Assert.Equal((500m, RefundStatus.Due), (refund.Amount, refund.Status));
        var fin = await app.As("finance");
        await fin.Ok($"/api/finance/refunds/{refund.Id}/paid", new { transferReference = "OUT1" });
        await fin.Fails(HttpStatusCode.Conflict, $"/api/finance/refunds/{refund.Id}/paid", new { transferReference = "OUT2" });
    }

    [Fact]
    public async Task Bank_reference_cannot_be_reused_and_wrong_amount_is_not_matched()
    {
        var (a, aId, _) = await app.Resident(3);
        var (b, bId, bNo) = await app.NewStudent();
        await (await app.As("admin")).Ok("/api/admin/grants", new { studentNo = bNo, bedId = await app.VacantBed(3) });
        var used = await app.Db(d => d.Payments.Where(p => p.Invoice.StudentId == aId).Select(p => p.BankReference).FirstAsync());
        var inv = await app.Db(d => d.Invoices.Where(i => i.StudentId == bId).Select(i => i.Id).SingleAsync());
        await b.Fails(HttpStatusCode.Conflict, $"/api/student/invoices/{inv}/payment", new { bankReference = " " + used.ToLower(), amount = 1500, receipt = Samples.Png });
        await b.Ok($"/api/student/invoices/{inv}/payment", new { bankReference = "SHORT1", amount = 1000, receipt = Samples.Png });
        var pay = await app.Db(d => d.Payments.Where(p => p.InvoiceId == inv).Select(p => p.Id).SingleAsync());
        var fin = await app.As("finance");
        await fin.Fails(HttpStatusCode.Conflict, $"/api/finance/payments/{pay}/match", new { });
        await fin.Ok($"/api/finance/payments/{pay}/reject", new { reason = "المبلغ ناقص" });
        // بعد الرفض يستطيع المحاولة من جديد
        await b.Ok($"/api/student/invoices/{inv}/payment", new { bankReference = "FULL1", amount = 1500, receipt = Samples.Png });
        // ولا يستطيع طالب السداد على فاتورة غيره
        await a.Fails(HttpStatusCode.NotFound, $"/api/student/invoices/{inv}/payment", new { bankReference = "HACK1", amount = 1500, receipt = Samples.Png });
    }

    [Fact]
    public async Task Leaving_without_graduating_puts_the_deposit_on_hold()
    {
        var (http, id, a) = await app.Resident(3);
        await http.Ok("/api/student/move-out", new { });
        var admin = await app.As("admin");
        await admin.Ok($"/api/staff/assignments/{a}/check-out", new { cardReturned = true, condition = "ok" });
        var refund = await app.Db(d => d.Refunds.SingleAsync(r => r.StudentId == id));
        Assert.Equal(RefundStatus.OnHold, refund.Status);
        var fin = await app.As("finance");
        await fin.Fails(HttpStatusCode.Conflict, $"/api/finance/refunds/{refund.Id}/paid", new { transferReference = "NOPE" });
        await fin.Fails(HttpStatusCode.Forbidden, $"/api/admin/refunds/{refund.Id}/release", new { });
        await admin.Ok($"/api/admin/refunds/{refund.Id}/release", new { });
        await fin.Ok($"/api/finance/refunds/{refund.Id}/paid", new { transferReference = "YES1" });
    }

    [Fact]
    public async Task Graduating_student_needs_review_before_an_invoice_is_issued()
    {
        var (s, id, _) = await app.Unrenewed(1);
        await app.Academic(id, AcademicStatus.Regular, graduating: true);
        await s.Ok("/api/student/renewal", new { acceptRules = true });
        var r = await app.Db(d => d.Renewals.SingleAsync(x => x.StudentId == id));
        Assert.Equal((RenewalStatus.NeedsReview, (int?)null), (r.Status, r.InvoiceId));
        await (await app.OtherSupervisor()).Fails(HttpStatusCode.NotFound, $"/api/staff/renewals/{r.Id}/decision", new { approve = true });
        await (await app.As("supervisor1")).Ok($"/api/staff/renewals/{r.Id}/decision", new { approve = true });
        await app.PayAll(s, id);
        Assert.Equal(RenewalStatus.Approved, await app.Db(d => d.Renewals.Where(x => x.Id == r.Id).Select(x => x.Status).SingleAsync()));
    }

    [Fact]
    public async Task Deferring_the_term_withdraws_housing_and_cancels_the_unpaid_renewal()
    {
        var (s, id, a) = await app.Unrenewed(1);
        await s.Ok("/api/student/renewal", new { acceptRules = true });
        await app.Academic(id, AcademicStatus.Deferred);
        await (await app.As("admin")).Ok("/api/admin/sync-academic", new { });
        Assert.Equal(AssignmentStatus.MovingOut, await app.Db(d => d.Assignments.Where(x => x.Id == a).Select(x => x.Status).SingleAsync()));
        var r = await app.Db(d => d.Renewals.Include(x => x.Invoice).SingleAsync(x => x.StudentId == id));
        Assert.Equal((RenewalStatus.Rejected, InvoiceStatus.Cancelled), (r.Status, r.Invoice!.Status));
    }

    [Fact]
    public async Task Deferred_student_cannot_renew_be_approved_or_receive_a_room()
    {
        // قبل المزامنة
        var (s, id, _) = await app.Unrenewed(1);
        await app.Academic(id, AcademicStatus.Deferred);
        await s.Fails(HttpStatusCode.Conflict, "/api/student/renewal", new { acceptRules = true });
        Assert.False(await app.Db(d => d.Renewals.AnyAsync(x => x.StudentId == id)));

        // أجل بعد إحالة طلبه للمشرف
        var (s2, id2, _) = await app.Unrenewed(1);
        await app.Academic(id2, AcademicStatus.Regular, graduating: true);
        await s2.Ok("/api/student/renewal", new { acceptRules = true });
        await app.Academic(id2, AcademicStatus.Deferred);
        var r = await app.Db(d => d.Renewals.Where(x => x.StudentId == id2).Select(x => x.Id).SingleAsync());
        await (await app.As("supervisor1")).Fails(HttpStatusCode.Conflict, $"/api/staff/renewals/{r}/decision", new { approve = true });

        // أجل بعد السداد وقبل استلام الغرفة
        var (s3, id3, no) = await app.NewStudent();
        var admin = await app.As("admin");
        await admin.Ok("/api/admin/grants", new { studentNo = no, bedId = await app.VacantBed(1) });
        await app.PayAll(s3, id3);
        await app.Academic(id3, AcademicStatus.Deferred);
        var a = await app.Db(d => d.Assignments.Where(x => x.StudentId == id3).Select(x => x.Id).SingleAsync());
        await admin.Fails(HttpStatusCode.Conflict, $"/api/staff/assignments/{a}/check-in", new { cardNumber = "D-1", condition = "سليمة" });
    }
}
