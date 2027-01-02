using System.Security.Claims;
using System.Text.Json.Serialization;
using Housing.Api;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var demo = builder.Configuration["Auth:Mode"] == "Demo";
if (!demo) throw new InvalidOperationException("الدخول الموحد لم يُربط بعد. النسخة الحالية تعمل فقط مع Auth:Mode=Demo.");
if (builder.Environment.IsProduction()) throw new InvalidOperationException("الدخول التجريبي ممنوع في بيئة الإنتاج.");

builder.Services.AddDbContext<HousingDb>((sp, o) => o.UseNpgsql(Connection.From(sp.GetRequiredService<IConfiguration>())));
// مفاتيح الجلسات في قاعدة البيانات، حتى لا يخرج المستخدم من حسابه كلما أعادت الاستضافة تشغيل الخادم
builder.Services.AddDataProtection().SetApplicationName("housing").PersistKeysToDbContext<HousingDb>();
builder.Services.AddScoped<IStudentDirectory, MockStudentDirectory>();
builder.Services.AddScoped<Rules>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "housing";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    // الدور يُراجع من قاعدة البيانات في كل طلب، لا من الكوكي
    o.Events.OnValidatePrincipal = async c =>
    {
        var db = c.HttpContext.RequestServices.GetRequiredService<HousingDb>();
        _ = int.TryParse(c.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id);
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (u is null || !c.Principal!.IsInRole(u.Role.ToString())) c.RejectPrincipal();
        else c.HttpContext.Items["me"] = u;
    };
});
builder.Services.AddAuthorization();

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "DENY";
    ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'";
    // صفحة الموقع لا تُحفظ في المتصفح. تاريخ الملفات في Vercel ثابت، فكان المتصفح يظن أن الصفحة لم تتغير ويعرض النسخة القديمة بعد التحديث
    if (!Path.HasExtension(ctx.Request.Path))
    {
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Request.Headers.Remove("If-None-Match");
        ctx.Request.Headers.Remove("If-Modified-Since");
        // وبلا بصمة في الرد، لأن خوادم Vercel تقارنها بنفسها وترد 304
        ctx.Response.OnStarting(() => { ctx.Response.Headers.Remove("ETag"); ctx.Response.Headers.Remove("Last-Modified"); return Task.CompletedTask; });
    }
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        ctx.Response.Headers.CacheControl = "no-store";
        // حماية من الطلبات المزورة: المواقع الأخرى لا تستطيع إرسال هذا العنوان
        if (!HttpMethods.IsGet(ctx.Request.Method) && !ctx.Request.Headers.ContainsKey("X-Housing"))
        {
            await Write(ctx, 400, "طلب غير صالح.");
            return;
        }
    }
    try { await next(); }
    catch (RuleException e) { await Write(ctx, e.Status, e.Message, e.Code); }
    catch (BadHttpRequestException e) when (e.StatusCode == 413) { await Write(ctx, 413, "الملفات المرسلة أكبر من الحد المسموح."); }
    catch (BadHttpRequestException) { await Write(ctx, 400, "البيانات المرسلة غير صحيحة."); }
    catch (DbUpdateConcurrencyException) { await Write(ctx, 409, "عدّل مستخدم آخر هذا السجل للتو. حدّث الصفحة وحاول مجددا."); }
    catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
    {
        await Write(ctx, 409, pg.ConstraintName switch
        {
            "one_current_per_bed" => "هذا السرير حُجز للتو لطالب آخر.",
            "one_current_per_student" => "الطالب مخصص له سرير بالفعل.",
            "bank_reference_once" => "رقم العملية البنكية مستخدم من قبل.",
            "one_live_payment" => "توجد دفعة قيد المراجعة لهذه الفاتورة.",
            "card_number_in_use" => "رقم البطاقة مستخدم لساكن آخر.",
            "one_pending_request" => "لديك طلب سكن قيد المراجعة.",
            _ => "العملية مسجلة من قبل."
        });
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuth();
app.MapStudent();
app.MapStaff();
app.MapTickets();
app.MapNotifications();
app.MapFiles();
app.Map("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HousingDb>();
    await Upgrade.Run(db);
    await Seeder.Run(db);
}
app.Run();

static Task Write(HttpContext c, int status, string message, string? code = null)
{
    c.Response.StatusCode = status;
    return c.Response.WriteAsJsonAsync(new { message, code });
}

public partial class Program;
