using System.Net;
using System.Net.Http.Json;
using Housing.Api;
using Microsoft.EntityFrameworkCore;

namespace Housing.Tests;

public class RoomTests(App app) : IClassFixture<App>
{
    [Fact]
    public async Task Two_students_racing_for_one_bed_only_one_wins()
    {
        var bed = await app.VacantBed(1);
        var nos = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            var (_, _, no) = await app.NewStudent();
            nos.Add(no);
        }
        var admin = await app.As("admin");
        var results = await Task.WhenAll(nos.Select(no => admin.PostAsJsonAsync("/api/admin/grants", new { studentNo = no, bedId = bed })));
        Assert.Equal(1, results.Count(r => r.IsSuccessStatusCode));
        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        // الخاسرون لا تصدر لهم فاتورة
        Assert.Equal(1, await app.Db(d => d.Invoices.CountAsync(i => nos.Contains(i.Student.StudentNo!))));
        Assert.Equal(1, await app.Db(d => d.Invoices.CountAsync(i => i.Status == InvoiceStatus.Unpaid && d.Assignments.Any(a => a.StudentId == i.StudentId && a.BedId == bed))));
    }

    [Fact]
    public async Task Lost_card_is_replaced_and_old_one_revoked()
    {
        var (http, _, a) = await app.Resident(1);
        await http.Ok("/api/student/card-lost", new { });
        await http.Fails(HttpStatusCode.Conflict, "/api/student/card-lost", new { });
        var sup = await app.As("supervisor1");
        await sup.Ok($"/api/staff/assignments/{a}/replace-card", new { cardNumber = "NEW-" + a });
        var cards = await app.Db(d => d.Cards.Where(c => c.AssignmentId == a).OrderBy(c => c.Id).Select(c => c.Status).ToListAsync());
        Assert.Equal([CardStatus.Revoked, CardStatus.Active], cards);
        // رقم بطاقة مستخدمة لا يُسند لساكن آخر
        var (_, _, other) = await app.Resident(1);
        await sup.Fails(HttpStatusCode.Conflict, $"/api/staff/assignments/{other}/replace-card", new { cardNumber = "NEW-" + a });
        Assert.Equal(1, await app.Db(d => d.Cards.CountAsync(c => c.AssignmentId == other && c.Status == CardStatus.Active)));
    }

    [Fact]
    public async Task Overview_numbers_add_up()
    {
        var units = (await (await app.As("admin")).Json("/api/staff/overview")).GetProperty("units").EnumerateArray().ToList();
        Assert.Equal(3, units.Count);
        foreach (var u in units)
        {
            int N(string p) => u.GetProperty(p).GetInt32();
            Assert.Equal(330, N("beds"));
            Assert.Equal(N("usable"), N("occupied") + N("reserved") + N("vacant"));
            Assert.Equal(165, N("roomsOut") + N("roomsEmpty") + N("roomsHalf") + N("roomsFull"));
            Assert.True(N("renewed") <= N("renewalDue"));
        }
    }

    [Fact]
    public void Small_groups_are_hidden_inside_other()
    {
        var shares = StaffApi.Shares(Enumerable.Repeat("كبيرة", 6).Concat(Enumerable.Repeat("صغيرة", 3)).Append("وحيد"));
        Assert.Equal(["كبيرة", "أخرى"], shares.Select(s => s.Name));
        Assert.Equal([60, 40], shares.Select(s => s.Percent));
    }

    [Fact]
    public async Task Unit_plan_has_every_room_in_its_place_and_is_for_staff_only()
    {
        var sup = await app.As("supervisor1");
        var unit = await app.Db(d => d.Units.Where(u => u.Name == "الوحدة 1").Select(u => u.Id).SingleAsync());
        var rooms = (await sup.Json($"/api/staff/units/{unit}/rooms")).EnumerateArray().Select(r => (Floor: r.GetProperty("floor").GetInt32(), Slot: r.GetProperty("slot").GetInt32())).ToList();
        for (var f = 0; f < 3; f++)
            Assert.Equal(Enumerable.Range(1, new[] { 49, 58, 58 }[f]), rooms.Where(r => r.Floor == f).Select(r => r.Slot).Order());

        var pdf = await sup.GetAsync("/api/staff/unit-plan");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF"u8.ToArray(), (await pdf.Content.ReadAsByteArrayAsync())[..4]);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await (await app.As("student.current")).GetAsync("/api/staff/unit-plan")).StatusCode);
    }

    [Fact]
    public async Task Facility_ticket_shows_on_the_facility_and_not_on_the_reporters_room()
    {
        var (http, id, a) = await app.Resident(1);
        var sup = await app.As("supervisor1");
        var room = await app.Db(d => d.Assignments.Where(x => x.Id == a).Select(x => new { x.Bed.RoomId, x.Bed.Room.UnitId }).SingleAsync());
        async Task<int> OnRoom() => (await sup.Json($"/api/staff/units/{room.UnitId}/rooms")).EnumerateArray().Single(r => r.GetProperty("id").GetInt32() == room.RoomId).GetProperty("openTickets").GetInt32();
        async Task<int> OnArea() => (await sup.Json($"/api/staff/units/{room.UnitId}/areas")).EnumerateArray().Single(r => r.GetProperty("key").GetString() == "2-majlis-l").GetProperty("tickets").GetArrayLength();
        var before = await OnRoom();
        await http.Fails(System.Net.HttpStatusCode.BadRequest, "/api/tickets", new { category = "Lighting", description = "اختبار", sharedArea = "9-nowhere" });
        await http.Ok("/api/tickets", new { category = "Lighting", description = "اختبار", sharedArea = "2-majlis-l" });
        Assert.Equal((before, 1), (await OnRoom(), await OnArea()));
        Assert.Contains((await http.Json("/api/tickets")).EnumerateArray(), t => t.GetProperty("sharedArea").GetString() == "المجلس الأيسر، الدور الثاني");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await (await app.OtherSupervisor()).GetAsync($"/api/staff/units/{room.UnitId}/areas")).StatusCode);
    }

    [Fact]
    public async Task Fees_are_unpaid_until_the_open_term_is_paid()
    {
        var (http, id, a) = await app.Unrenewed(1);
        var unit = await app.Db(d => d.Assignments.Where(x => x.Id == a).Select(x => x.Bed.Room.UnitId).SingleAsync());
        var sup = await app.As("supervisor1");
        async Task<bool> Paid() => (await sup.Json($"/api/staff/units/{unit}/rooms")).EnumerateArray().SelectMany(r => r.GetProperty("beds").EnumerateArray())
            .Select(b => b.GetProperty("stay")).Single(s => s.ValueKind == System.Text.Json.JsonValueKind.Object && s.GetProperty("id").GetInt32() == a).GetProperty("paid").GetBoolean();
        Assert.False(await Paid());
        await http.Ok("/api/student/renewal", new { acceptRules = true });
        Assert.False(await Paid());
        await app.PayAll(http, id);
        Assert.True(await Paid());
    }

    [Fact]
    public async Task Only_an_empty_room_goes_out_of_service_and_then_nobody_can_be_housed_in_it()
    {
        var sup = await app.As("supervisor1");
        var (_, _, no) = await app.NewStudent();
        var (_, _, a) = await app.Resident(1);
        var occupied = await app.Db(d => d.Assignments.Where(x => x.Id == a).Select(x => x.Bed.RoomId).SingleAsync());
        await sup.Fails(System.Net.HttpStatusCode.Conflict, $"/api/staff/rooms/{occupied}/service", new { outOfService = true });

        var empty = await app.Db(d => d.Rooms.Where(r => r.Unit.Name == "الوحدة 1" && !r.OutOfService && !d.Assignments.Any(x => x.Bed.RoomId == r.Id && Rules.Current.Contains(x.Status))).Select(r => new { r.Id, Bed = r.Beds.First().Id }).FirstAsync());
        await sup.Ok($"/api/staff/rooms/{empty.Id}/service", new { outOfService = true });
        var admin = await app.As("admin");
        await admin.Fails(System.Net.HttpStatusCode.Conflict, "/api/admin/grants", new { studentNo = no, bedId = empty.Bed });
        Assert.DoesNotContain((await admin.Json("/api/admin/vacant-beds")).EnumerateArray(), b => b.GetProperty("id").GetInt32() == empty.Bed);
        await (await app.OtherSupervisor()).Fails(System.Net.HttpStatusCode.NotFound, $"/api/staff/rooms/{empty.Id}/service", new { outOfService = false });
        await sup.Ok($"/api/staff/rooms/{empty.Id}/service", new { outOfService = false });
        await admin.Ok("/api/admin/grants", new { studentNo = no, bedId = empty.Bed });
    }
}
