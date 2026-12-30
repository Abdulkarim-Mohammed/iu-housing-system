using System.Net;
using System.Text.Json;
using Housing.Api;
using Microsoft.EntityFrameworkCore;

namespace Housing.Tests;

public class GrantTests(App app) : IClassFixture<App>
{
    [Fact]
    public async Task Student_only_sees_whether_housing_is_registered_and_cannot_request_it()
    {
        var (http, _, no) = await app.NewStudent();
        Assert.False((await http.Json("/api/me")).GetProperty("hasHousing").GetBoolean());
        Assert.Equal(JsonValueKind.Null, (await http.Json("/api/student/home")).GetProperty("housing").ValueKind);
        await http.Fails(HttpStatusCode.NotFound, "/api/student/housing-request", new { });
        await http.Fails(HttpStatusCode.Conflict, "/api/student/renewal", new { acceptRules = true });
        var bed = await app.VacantBed(2);
        foreach (var user in new[] { "supervisor1", "finance", "tech1" })
            await (await app.As(user)).Fails(HttpStatusCode.Forbidden, "/api/admin/grants", new { studentNo = no, bedId = bed });
        await http.Fails(HttpStatusCode.Forbidden, "/api/admin/grants", new { studentNo = no, bedId = bed });

        await (await app.As("admin")).Ok("/api/admin/grants", new { studentNo = no, bedId = bed });
        Assert.True((await http.Json("/api/me")).GetProperty("hasHousing").GetBoolean());
        Assert.Equal("Reserved", (await http.Json("/api/student/home")).GetProperty("housing").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Housing_can_be_granted_before_the_student_ever_signs_in()
    {
        await app.Db(async d => { d.MockAcademicRecords.Add(new MockAcademicRecord { StudentNo = "770001", FullName = "لم يدخل بعد", Major = "الشريعة", Nationality = "غانا" }); return await d.SaveChangesAsync(); });
        var admin = await app.As("admin");
        Assert.Equal("لم يدخل بعد", (await admin.Json("/api/admin/students/770001")).GetProperty("fullName").GetString());
        await admin.Ok("/api/admin/grants", new { studentNo = "770001", bedId = await app.VacantBed(2) });
        Assert.Equal(1500, await app.Db(d => d.Invoices.Where(i => i.Student.StudentNo == "770001").Select(i => i.Rent + i.Deposit).SingleAsync()));
    }

    [Fact]
    public async Task Grant_is_refused_for_housed_irregular_or_unknown_students()
    {
        var admin = await app.As("admin");
        var (_, _, deferred) = await app.NewStudent(AcademicStatus.Deferred);
        await admin.Fails(HttpStatusCode.Conflict, "/api/admin/grants", new { studentNo = deferred, bedId = await app.VacantBed(2) });
        await admin.Fails(HttpStatusCode.NotFound, "/api/admin/grants", new { studentNo = "000", bedId = await app.VacantBed(2) });
        var (_, id, _) = await app.Resident(3);
        var housed = await app.Db(d => d.Users.Where(u => u.Id == id).Select(u => u.StudentNo).SingleAsync());
        await admin.Fails(HttpStatusCode.Conflict, "/api/admin/grants", new { studentNo = housed, bedId = await app.VacantBed(2) });
        Assert.Equal(1, await app.Db(d => d.Invoices.CountAsync(i => i.StudentId == id)));
    }
}
