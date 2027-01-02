using Housing.Api;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Housing.Tests;

public class HostingTests(App app) : IClassFixture<App>
{
    static IConfiguration Config(params (string Key, string? Value)[] v) =>
        new ConfigurationBuilder().AddInMemoryCollection(v.ToDictionary(x => x.Key, x => x.Value)).Build();

    [Fact]
    public void Neon_url_becomes_an_encrypted_connection()
    {
        var c = new NpgsqlConnectionStringBuilder(Connection.From(Config(
            ("DATABASE_URL", "postgresql://u:p@pooled.example/db"),
            ("DATABASE_URL_UNPOOLED", "postgresql://own%40er:p%3Aw%2F%3Bd@direct.example/neondb?sslmode=require&channel_binding=require"))));
        Assert.Equal(("direct.example", 5432, "neondb", "own@er", "p:w/;d", SslMode.VerifyFull), (c.Host, c.Port, c.Database, c.Username, c.Password, c.SslMode));
    }

    [Fact]
    public void Local_connection_wins_and_a_missing_one_is_explained()
    {
        Assert.Equal("Host=local", Connection.From(Config(("ConnectionStrings:Housing", "Host=local"), ("DATABASE_URL", "postgresql://u:p@h/db"))));
        Assert.Contains("Neon", Assert.Throws<InvalidOperationException>(() => Connection.From(Config())).Message);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/stats")]
    public async Task Returning_visitor_always_gets_the_latest_page(string page)
    {
        var http = app.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, page);
        req.Headers.TryAddWithoutValidation("If-None-Match", "*");
        req.Headers.IfModifiedSince = DateTimeOffset.UtcNow.AddDays(1);
        var res = await http.SendAsync(req);
        Assert.Equal(System.Net.HttpStatusCode.OK, res.StatusCode);
        Assert.True(res.Headers.CacheControl!.NoStore);
        Assert.Null(res.Headers.ETag);
        Assert.Null(res.Content.Headers.LastModified);
    }

    [Fact]
    public async Task Session_keys_are_stored_in_the_database()
    {
        app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("x");
        Assert.True(await app.Db(d => d.DataProtectionKeys.AnyAsync()));
    }

    [Fact]
    public async Task Servers_starting_together_on_an_empty_database_seed_it_once()
    {
        var name = "housing_test_" + Guid.NewGuid().ToString("N")[..10];
        var conn = Environment.GetEnvironmentVariable("ConnectionStrings__Housing")!.Replace("Database=housing", "Database=" + name) + ";Maximum Pool Size=5";
        HousingDb Open() => new(new DbContextOptionsBuilder<HousingDb>().UseNpgsql(conn).Options);
        await using var db = Open();
        try
        {
            await Upgrade.Run(db);
            await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ => { await using var d = Open(); await Seeder.Run(d); }));
            Assert.Equal((3, 2, 495), (await db.Units.CountAsync(), await db.Terms.CountAsync(), await db.Rooms.CountAsync()));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Student_without_housing_is_added_to_a_database_seeded_before_it()
    {
        await using var old = new App();
        await old.Db(d => d.Users.Where(u => u.Username == "student.none").ExecuteDeleteAsync());
        await old.Db(d => d.MockAcademicRecords.Where(r => r.StudentNo == "441000001").ExecuteDeleteAsync());
        var before = await old.Db(d => d.Users.CountAsync());
        for (var i = 0; i < 2; i++) await old.Db(async d => { await Seeder.Run(d); return 0; });
        Assert.Equal(before + 1, await old.Db(d => d.Users.CountAsync()));
        var http = await old.As("student.none");
        Assert.False((await http.Json("/api/me")).GetProperty("hasHousing").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await http.Json("/api/student/home")).GetProperty("housing").ValueKind);
    }
}
