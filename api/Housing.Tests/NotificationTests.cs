using System.Net.Http.Json;
using System.Text.Json;
using Housing.Api;

namespace Housing.Tests;

public class NotificationTests(App app) : IClassFixture<App>
{
    static async Task<int> Count(HttpClient c, string text)
    {
        var n = (await c.Json("/api/notifications")).EnumerateArray().Select(x => x.GetProperty("text").GetString()!).FirstOrDefault(x => x.StartsWith(text));
        return n is null ? 0 : n.Contains(':') ? int.Parse(n.Split(": ")[1]) : 1;
    }

    [Fact]
    public async Task Confidential_complaint_notifies_the_admin_only()
    {
        const string text = "شكاوى لم يُرد عليها";
        var (student, _, _) = await app.Resident(1);
        HttpClient admin = await app.As("admin"), sup = await app.As("supervisor1"), other = await app.OtherSupervisor();
        int a = await Count(admin, text), s = await Count(sup, text), o = await Count(other, text);
        await student.Ok("/api/student/complaints", new { type = "أخرى", body = "تفاصيل سرية", confidential = true, againstSupervisor = false });
        Assert.Equal((a + 1, s, o), (await Count(admin, text), await Count(sup, text), await Count(other, text)));
        await student.Ok("/api/student/complaints", new { type = "أخرى", body = "تفاصيل عادية", confidential = false, againstSupervisor = false });
        Assert.Equal((a + 2, s + 1, o), (await Count(admin, text), await Count(sup, text), await Count(other, text)));
    }

    [Fact]
    public async Task Student_notice_follows_renewal_then_payment_then_disappears()
    {
        var (http, id, _) = await app.Unrenewed(1);
        var finance = await app.As("finance");
        Assert.Equal(1, await Count(http, "لم تجدد سكنك"));
        await http.Ok("/api/student/renewal", new { acceptRules = true });
        Assert.Equal(0, await Count(http, "لم تجدد سكنك"));
        Assert.Equal(1, await Count(http, "فاتورة السكن"));
        Assert.Equal(0, await Count(finance, "فاتورة السكن"));
        await app.PayAll(http, id);
        Assert.Empty((await http.Json("/api/notifications")).EnumerateArray());
    }

    [Fact]
    public async Task Account_details_match_the_signed_in_user()
    {
        var (http, _, _) = await app.Resident(1);
        var me = await http.Json("/api/me");
        Assert.StartsWith("88", me.GetProperty("studentNo").GetString());
        Assert.StartsWith("الوحدة 1، غرفة ", me.GetProperty("housing").GetString());
        Assert.Equal("Regular", me.GetProperty("academic").GetString());
        var sup = await (await app.As("supervisor1")).Json("/api/me");
        Assert.Equal("الوحدة 1", sup.GetProperty("unit").GetString());
        Assert.Equal(JsonValueKind.Null, sup.GetProperty("housing").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, sup.GetProperty("employeeNo").ValueKind);
    }
}
