using System.Net;
using System.Net.Http.Json;
using Housing.Api;
using Microsoft.EntityFrameworkCore;

namespace Housing.Tests;

public static class Samples
{
    public static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    public static readonly byte[] Pdf = "%PDF-1.4 sample"u8.ToArray();
    public static readonly byte[] Html = "<html><script>alert(1)</script></html>"u8.ToArray();
}

public class FileTests(App app) : IClassFixture<App>
{
    static async Task<HttpStatusCode> Get(HttpClient c, Guid id) => (await c.GetAsync($"/api/files/{id}")).StatusCode;

    [Fact]
    public async Task Ticket_photo_opens_only_for_people_who_can_see_the_ticket()
    {
        var (http, id, _) = await app.Resident(1);
        await http.Ok("/api/tickets", new { category = "Lighting", description = "لمبة محترقة", photos = new[] { Samples.Png, Samples.Png } });
        var t = await app.Db(d => d.Tickets.Include(x => x.Files).SingleAsync(x => x.ReporterId == id));
        Assert.Equal(2, t.Files.Count);
        var file = t.Files[0].Id;
        var r = await http.GetAsync($"/api/files/{file}");
        Assert.Equal("image/png", r.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Samples.Png, await r.Content.ReadAsByteArrayAsync());

        var (other, _, _) = await app.Resident(1);
        var tech = await app.As("tech1");
        var sup = await app.As("supervisor1");
        Assert.Equal(HttpStatusCode.NotFound, await Get(other, file));
        Assert.Equal(HttpStatusCode.NotFound, await Get(await app.OtherSupervisor(), file));
        Assert.Equal(HttpStatusCode.NotFound, await Get(await app.As("finance"), file));
        Assert.Equal(HttpStatusCode.NotFound, await Get(tech, file));
        Assert.Equal(HttpStatusCode.Unauthorized, await Get(app.CreateClient(), file));
        Assert.Equal(HttpStatusCode.OK, await Get(sup, file));

        // بعد الإسناد يراها الفني، ثم يرفق صورة الإنجاز فيراها الطالب
        var techId = await app.Db(d => d.Users.Where(u => u.Username == "tech1").Select(u => u.Id).SingleAsync());
        var url = $"/api/tickets/{t.Id}/action";
        await sup.Ok(url, new { action = "assign", technicianId = techId });
        Assert.Equal(HttpStatusCode.OK, await Get(tech, file));
        await tech.Ok(url, new { action = "start" });
        await tech.Ok(url, new { action = "done", note = "تم", photos = new[] { Samples.Png } });
        var done = await app.Db(d => d.Attachments.Where(a => a.TicketId == t.Id && a.Kind == FileKind.Completion).Select(a => a.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.OK, await Get(http, done));
    }

    [Fact]
    public async Task Receipt_is_required_and_hidden_from_supervisors_and_other_students()
    {
        var s = await app.As("student.current");
        await s.Ok("/api/student/renewal", new { acceptRules = true });
        var inv = await app.Db(d => d.Invoices.Where(i => i.Student.Username == "student.current" && i.Status == InvoiceStatus.Unpaid).Select(i => i.Id).SingleAsync());
        var url = $"/api/student/invoices/{inv}/payment";
        await s.Fails(HttpStatusCode.BadRequest, url, new { bankReference = "RCPT1", amount = 1000 });
        await s.Fails(HttpStatusCode.BadRequest, url, new { bankReference = "RCPT1", amount = 1000, receipt = Samples.Html });
        await s.Ok(url, new { bankReference = "RCPT1", amount = 1000, receipt = Samples.Pdf });
        var file = await app.Db(d => d.Attachments.Where(a => a.Payment!.InvoiceId == inv).Select(a => a.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.OK, await Get(s, file));
        var r = await (await app.As("finance")).GetAsync($"/api/files/{file}");
        Assert.Equal("attachment", r.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal(HttpStatusCode.NotFound, await Get(await app.As("supervisor1"), file));
        Assert.Equal(HttpStatusCode.NotFound, await Get(await app.As("student.graduate"), file));
        Assert.Equal(HttpStatusCode.NotFound, await Get(await app.As("tech1"), file));
    }

    [Fact]
    public async Task Bad_photos_are_refused_and_no_ticket_is_created()
    {
        var (http, id, _) = await app.Resident(3);
        object Ticket(params byte[][] photos) => new { category = "Other", description = "اختبار", photos };
        await http.Fails(HttpStatusCode.BadRequest, "/api/tickets", Ticket(Samples.Html));
        await http.Fails(HttpStatusCode.BadRequest, "/api/tickets", Ticket(Samples.Pdf));
        await http.Fails(HttpStatusCode.BadRequest, "/api/tickets", Ticket(Samples.Png, Samples.Png, Samples.Png, Samples.Png));
        await http.Fails(HttpStatusCode.BadRequest, "/api/tickets", Ticket([.. Samples.Png, .. new byte[Files.MaxBytes]]));
        Assert.Equal(0, await app.Db(d => d.Tickets.CountAsync(t => t.ReporterId == id)));
    }

    [Fact]
    public async Task Database_created_before_migrations_is_upgraded_without_losing_data()
    {
        // نعيد القاعدة إلى شكلها الأول قبل كل الترقيات
        await using var old = new App();
        var before = await old.Db(d => d.Users.CountAsync());
        await old.Db(d => d.Database.ExecuteSqlRawAsync("DROP TABLE \"Attachments\"; DROP TABLE \"DataProtectionKeys\"; DROP TABLE \"__EFMigrationsHistory\"; ALTER TABLE \"MockAcademicRecords\" DROP COLUMN \"FullName\"; ALTER TABLE \"Rooms\" DROP COLUMN \"Slot\", DROP COLUMN \"OutOfService\"; ALTER TABLE \"Beds\" ADD \"OutOfService\" boolean NOT NULL DEFAULT false; CREATE TABLE \"HousingRequests\" (\"Id\" int);"));
        await old.Db(async d => { await Upgrade.Run(d); return 0; });
        Assert.Equal(before, await old.Db(d => d.Users.CountAsync()));
        Assert.Equal(0, await old.Db(d => d.Attachments.CountAsync()));
        Assert.Equal(0, await old.Db(d => d.MockAcademicRecords.CountAsync(r => r.FullName == "" && d.Users.Any(u => u.StudentNo == r.StudentNo))));
    }
}
