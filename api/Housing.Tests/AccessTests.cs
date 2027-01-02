using System.Net;
using System.Net.Http.Json;
using Housing.Api;
using Microsoft.EntityFrameworkCore;

namespace Housing.Tests;

public class AccessTests(App app) : IClassFixture<App>
{
    [Theory]
    [InlineData("student.current", "/api/staff/overview")]
    [InlineData("student.current", "/api/finance/summary")]
    [InlineData("supervisor1", "/api/admin/vacant-beds")]
    [InlineData("supervisor1", "/api/finance/summary")]
    [InlineData("finance", "/api/staff/overview")]
    [InlineData("finance", "/api/tickets")]
    [InlineData("tech1", "/api/staff/renewals")]
    [InlineData("admin", "/api/student/home")]
    public async Task Roles_cannot_open_other_areas(string user, string url) =>
        Assert.Equal(HttpStatusCode.Forbidden, (await (await app.As(user)).GetAsync(url)).StatusCode);

    [Theory]
    [InlineData("/api/me")]
    [InlineData("/api/notifications")]
    [InlineData("/api/student/home")]
    [InlineData("/api/staff/overview")]
    [InlineData("/api/tickets")]
    [InlineData("/api/technicians")]
    public async Task Anonymous_gets_401(string url) => Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync(url)).StatusCode);

    [Fact]
    public async Task Supervisor_cannot_touch_another_unit()
    {
        var sup = await app.As("supervisor1");
        var unit2 = await app.Db(d => d.Units.Where(u => u.Name == "الوحدة 2").Select(u => u.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await sup.GetAsync($"/api/staff/units/{unit2}/rooms")).StatusCode);
        var stay = await app.Db(d => d.Assignments.Where(a => a.Bed.Room.UnitId == unit2).Select(a => a.Id).FirstAsync());
        await sup.Fails(HttpStatusCode.NotFound, $"/api/staff/assignments/{stay}/replace-card", new { cardNumber = "X" });
        var ticket = await app.Db(d => d.Tickets.Where(t => t.Room.UnitId == unit2).Select(t => t.Id).FirstAsync());
        await sup.Fails(HttpStatusCode.NotFound, $"/api/tickets/{ticket}/action", new { action = "priority", priority = "High" });
        Assert.Single((await sup.Json("/api/staff/overview")).GetProperty("units").EnumerateArray());
    }

    [Fact]
    public async Task Complaint_against_supervisor_is_hidden_from_the_supervisor()
    {
        var (http, _, _) = await app.Resident(1);
        await http.Ok("/api/student/complaints", new { type = "معاملة", body = "SECRET-1 تفاصيل", confidential = false, againstSupervisor = true });
        await http.Ok("/api/student/complaints", new { type = "إزعاج", body = "PUBLIC-1 تفاصيل", confidential = false, againstSupervisor = false });
        var sup = await app.As("supervisor1");
        var seen = await sup.GetStringAsync("/api/staff/complaints");
        Assert.Contains("PUBLIC-1", seen);
        Assert.DoesNotContain("SECRET-1", seen);
        var id = await app.Db(d => d.Complaints.Where(c => c.Body.StartsWith("SECRET-1")).Select(c => c.Id).SingleAsync());
        await sup.Fails(HttpStatusCode.NotFound, $"/api/staff/complaints/{id}/reply", new { reply = "x" });
        Assert.Contains("SECRET-1", await (await app.As("admin")).GetStringAsync("/api/staff/complaints"));
    }

    [Fact]
    public async Task Writes_without_the_custom_header_are_refused()
    {
        var c = await app.As("student.current");
        c.DefaultRequestHeaders.Remove("X-Housing");
        await c.Fails(HttpStatusCode.BadRequest, "/api/student/move-out", new { });
    }

    [Fact]
    public async Task Ticket_runs_from_report_to_close_with_the_right_people()
    {
        var (http, id, _) = await app.Resident(1);
        await http.Ok("/api/tickets", new { category = "WaterLeak", description = "تسرب في السقف" });
        await http.Fails(HttpStatusCode.Conflict, "/api/tickets", new { category = "WaterLeak", description = "تسرب مكرر" });
        var t = await app.Db(d => d.Tickets.SingleAsync(x => x.ReporterId == id));
        Assert.Equal(Priority.Emergency, t.Priority);
        var url = $"/api/tickets/{t.Id}/action";
        var tech = await app.As("tech1");
        var sup = await app.As("supervisor1");
        await http.Fails(HttpStatusCode.Conflict, url, new { action = "priority", priority = "Normal" });
        await tech.Fails(HttpStatusCode.NotFound, url, new { action = "start" });
        var techId = await app.Db(d => d.Users.Where(u => u.Username == "tech1").Select(u => u.Id).SingleAsync());
        await sup.Ok(url, new { action = "assign", technicianId = techId });
        await sup.Fails(HttpStatusCode.Conflict, url, new { action = "start" });
        await tech.Ok(url, new { action = "start" });
        await tech.Fails(HttpStatusCode.BadRequest, url, new { action = "done", note = "" });
        await tech.Ok(url, new { action = "done", note = "تم الإصلاح" });
        await http.Ok(url, new { action = "reopen" });
        await tech.Ok(url, new { action = "start" });
        await tech.Ok(url, new { action = "done", note = "تم مجددا" });
        await http.Ok(url, new { action = "close" });
        Assert.Equal(TicketStatus.Closed, await app.Db(d => d.Tickets.Where(x => x.Id == t.Id).Select(x => x.Status).SingleAsync()));
    }
}
