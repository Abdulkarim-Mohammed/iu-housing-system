using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public static class Http
{
    public static User Me(this HttpContext c) => (User)c.Items["me"]!;

    public static RouteGroupBuilder Allow(this RouteGroupBuilder g, params Role[] roles) =>
        g.RequireAuthorization(p => p.RequireRole(roles.Select(r => r.ToString())));
    public static RouteHandlerBuilder Allow(this RouteHandlerBuilder g, params Role[] roles) =>
        g.RequireAuthorization(p => p.RequireRole(roles.Select(r => r.ToString())));

    public static string Text(string? s, string field, int max, int min = 1)
    {
        s = s?.Trim() ?? "";
        if (s.Length < min) throw new RuleException($"حقل «{field}» مطلوب.");
        if (s.Length > max) throw new RuleException($"حقل «{field}» أطول من {max} حرفا.");
        return s;
    }

    /// <summary>المشرف مقيد بوحدته. السجل خارجها يظهر كأنه غير موجود.</summary>
    public static void RequireUnit(this User u, int unitId)
    {
        if (u.Role == Role.Admin || (u.Role == Role.Supervisor && u.UnitId == unitId)) return;
        throw new RuleException("السجل غير موجود.", 404);
    }

    public static void MapAuth(this WebApplication app)
    {
        app.MapGet("/api/auth/demo-users", async (HousingDb db) => await db.Users.Where(u => u.IsDemo).OrderBy(u => u.Id)
            .Select(u => new { u.Username, u.FullName, u.Role, u.DemoHint }).ToListAsync());

        app.MapPost("/api/auth/demo-login", async (DemoLogin d, HttpContext ctx, HousingDb db) =>
        {
            var u = await db.Users.FirstOrDefaultAsync(x => x.Username == d.Username && x.IsDemo) ?? throw new RuleException("الحساب التجريبي غير موجود.", 404);
            var id = new ClaimsIdentity([new(ClaimTypes.NameIdentifier, u.Id.ToString()), new(ClaimTypes.Role, u.Role.ToString())], CookieAuthenticationDefaults.AuthenticationScheme);
            await ctx.SignInAsync(new ClaimsPrincipal(id));
            return Results.NoContent();
        });
        app.MapPost("/api/auth/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.NoContent(); });
        app.MapGet("/api/me", async (HttpContext ctx, HousingDb db, Rules rules, IStudentDirectory dir) =>
        {
            var u = ctx.Me();
            var student = u.Role == Role.Student;
            var room = student ? (await rules.CurrentAssignment(u.Id))?.Bed.Room : null;
            return new { u.FullName, u.Role, u.StudentNo, u.UnitId, HasHousing = room is not null,
                Housing = room is null ? null : $"{room.Unit.Name}، غرفة {room.Number}",
                Academic = student ? (await dir.GetAsync([u.StudentNo!])).GetValueOrDefault(u.StudentNo!)?.Status : null,
                // وهميان حتى يأتي الدخول بالحساب الجامعي
                EmployeeNo = student ? null : (100000 + u.Id).ToString(), Email = $"{u.Username}@example.com",
                Unit = await db.Units.Where(x => x.Id == u.UnitId).Select(x => x.Name).FirstOrDefaultAsync() };
        }).RequireAuthorization();
    }
    public record DemoLogin(string Username);
}
