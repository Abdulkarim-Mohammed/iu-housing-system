using Npgsql;

namespace Housing.Api;

public static class Connection
{
    /// <summary>محليا يأتي الاتصال من start.ps1. وفي Vercel تضيف قاعدة Neon رابطا، فيُحول إلى الصيغة التي تفهمها Npgsql.</summary>
    public static string From(IConfiguration c)
    {
        if (c.GetConnectionString("Housing") is { Length: > 0 } local) return local;
        // الاتصال المباشر أولا، لأن ترقية الجداول والأقفال لا تناسب الاتصال المجمع
        var url = new[] { c["DATABASE_URL_UNPOOLED"], c["DATABASE_URL"] }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
            ?? throw new InvalidOperationException("لا يوجد اتصال بقاعدة البيانات. شغّل start.ps1 محليا، أو اربط قاعدة Neon بالمشروع في Vercel ثم أعد النشر.");
        return FromUrl(url);
    }

    public static string FromUrl(string url)
    {
        var u = new Uri(url);
        var user = u.UserInfo.Split(':', 2);
        return new NpgsqlConnectionStringBuilder
        {
            Host = u.Host, Port = u.Port > 0 ? u.Port : 5432, Database = Uri.UnescapeDataString(u.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(user[0]), Password = user.Length > 1 ? Uri.UnescapeDataString(user[1]) : null,
            // القاعدة على الإنترنت، فيُتحقق من هويتها ولا يُقبل اتصال غير مشفر
            SslMode = SslMode.VerifyFull, MaxPoolSize = 10
        }.ConnectionString;
    }
}
