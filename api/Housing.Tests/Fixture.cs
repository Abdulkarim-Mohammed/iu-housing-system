using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Housing.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Housing.Tests;

/// <summary>كل مجموعة اختبارات لها قاعدة بيانات مستقلة تُحذف بعدها.</summary>
public class App : WebApplicationFactory<Program>
{
    readonly string _db = "housing_test_" + Guid.NewGuid().ToString("N")[..10];
    static int _n = 100;

    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        var conn = Environment.GetEnvironmentVariable("ConnectionStrings__Housing") ?? throw new Exception("شغّل الاختبارات من test.ps1");
        b.UseEnvironment("Development");
        b.UseSetting("ConnectionStrings:Housing", conn.Replace("Database=housing", "Database=" + _db) + ";Maximum Pool Size=10");
        b.ConfigureServices(s => { });
    }

    public override async ValueTask DisposeAsync()
    {
        await Db(d => d.Database.EnsureDeletedAsync());
        await base.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    public async Task<T> Db<T>(Func<HousingDb, Task<T>> f)
    {
        using var s = Services.CreateScope();
        return await f(s.ServiceProvider.GetRequiredService<HousingDb>());
    }

    public async Task<HttpClient> As(string username)
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") });
        c.DefaultRequestHeaders.Add("X-Housing", "1");
        (await c.PostAsJsonAsync("/api/auth/demo-login", new { username })).EnsureSuccessStatusCode();
        return c;
    }

    /// <summary>طالب جديد بلا سكن.</summary>
    public async Task<(HttpClient Http, int Id, string No)> NewStudent(AcademicStatus status = AcademicStatus.Regular)
    {
        var n = Interlocked.Increment(ref _n);
        var no = "88" + n;
        var id = await Db(async d =>
        {
            d.MockAcademicRecords.Add(new MockAcademicRecord { StudentNo = no, FullName = "طالب اختبار " + n, Major = "الشريعة", Nationality = "غانا", Status = status });
            var u = new User { Username = "t" + n, FullName = "طالب اختبار " + n, Role = Role.Student, StudentNo = no, IsDemo = true };
            d.Users.Add(u);
            await d.SaveChangesAsync();
            return u.Id;
        });
        return (await As("t" + n), id, no);
    }

    /// <summary>مشرف على الوحدة 2، للتأكد أن كل مشرف معزول في وحدته. لا يوجد في البيانات التجريبية.</summary>
    public async Task<HttpClient> OtherSupervisor()
    {
        var name = "sup" + Interlocked.Increment(ref _n);
        await Db(async d =>
        {
            d.Users.Add(new User { Username = name, FullName = "مشرف اختبار", Role = Role.Supervisor, UnitId = await d.Units.Where(u => u.Name == "الوحدة 2").Select(u => u.Id).SingleAsync(), IsDemo = true });
            return await d.SaveChangesAsync();
        });
        return await As(name);
    }

    /// <summary>ساكن لم يجدد للترم المفتوح.</summary>
    public async Task<(HttpClient Http, int Id, int AssignmentId)> Unrenewed(int unit)
    {
        var r = await Resident(unit);
        await Db(d => d.Renewals.Where(x => x.StudentId == r.Id).ExecuteDeleteAsync());
        // فاتورته الأولى تصبح للترم السابق، لأن النظام يمنع فاتورتين في ترم واحد
        await Db(d => d.Invoices.Where(x => x.StudentId == r.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.TermId, d.Terms.Where(t => !t.IsOpen).Select(t => t.Id).First())));
        return r;
    }

    public Task<int> Academic(int studentId, AcademicStatus status, bool graduating = false) => Db(d => d.MockAcademicRecords
        .Where(m => d.Users.Any(u => u.Id == studentId && u.StudentNo == m.StudentNo))
        .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, status).SetProperty(m => m.GraduatingThisTerm, graduating)));

    public Task<int> VacantBed(int unit) => Db(d => d.Beds.Where(b => b.Room.Unit.Name == "الوحدة " + unit && !b.Room.OutOfService
        && !d.Assignments.Any(a => a.BedId == b.Id && Rules.Current.Contains(a.Status))).OrderBy(b => b.Id).Select(b => b.Id).FirstAsync());

    /// <summary>يمر بالمسار الكامل للطالب الجديد حتى يصبح ساكنا.</summary>
    public async Task<(HttpClient Http, int Id, int AssignmentId)> Resident(int unit)
    {
        var (http, id, no) = await NewStudent();
        var admin = await As("admin");
        await admin.Ok("/api/admin/grants", new { studentNo = no, bedId = await VacantBed(unit) });
        await PayAll(http, id);
        var a = await Db(d => d.Assignments.Where(x => x.StudentId == id).Select(x => x.Id).SingleAsync());
        await admin.Ok($"/api/staff/assignments/{a}/check-in", new { cardNumber = "T-" + id, condition = "سليمة" });
        return (http, id, a);
    }

    public async Task PayAll(HttpClient http, int studentId)
    {
        var inv = await Db(d => d.Invoices.Where(i => i.StudentId == studentId && i.Status == InvoiceStatus.Unpaid).Select(i => new { i.Id, Total = i.Rent + i.Deposit }).SingleAsync());
        await http.Ok($"/api/student/invoices/{inv.Id}/payment", new { bankReference = "REF" + inv.Id, amount = inv.Total, receipt = Samples.Png });
        var pay = await Db(d => d.Payments.Where(p => p.InvoiceId == inv.Id && p.Status == PaymentStatus.Submitted).Select(p => p.Id).SingleAsync());
        await (await As("finance")).Ok($"/api/finance/payments/{pay}/match", new { });
    }
}

public static class HttpX
{
    public static async Task Ok(this HttpClient c, string url, object body)
    {
        var r = await c.PostAsJsonAsync(url, body);
        Assert.True(r.IsSuccessStatusCode, $"{url} -> {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
    }
    public static async Task Fails(this HttpClient c, HttpStatusCode code, string url, object body)
    {
        var r = await c.PostAsJsonAsync(url, body);
        Assert.True(r.StatusCode == code, $"{url} -> {(int)r.StatusCode}, expected {(int)code}: {await r.Content.ReadAsStringAsync()}");
    }
    public static Task<JsonElement> Json(this HttpClient c, string url) => c.GetFromJsonAsync<JsonElement>(url);
}
