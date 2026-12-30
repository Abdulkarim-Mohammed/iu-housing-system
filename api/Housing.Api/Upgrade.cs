using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public static class Upgrade
{
    /// <summary>يطبق ترقيات قاعدة البيانات. القواعد القديمة المنشأة قبل نظام الترقيات تُسجل أولا على نسختها الأولى دون حذف بياناتها.</summary>
    public static async Task Run(HousingDb db)
    {
        if (await db.Database.CanConnectAsync())
            await db.Database.ExecuteSqlRawAsync("""
                DO $$ BEGIN
                  IF to_regclass('"Users"') IS NOT NULL AND to_regclass('"__EFMigrationsHistory"') IS NULL THEN
                    CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
                    INSERT INTO "__EFMigrationsHistory" VALUES ('20261229143408_Initial', '10.0');
                  END IF;
                END $$;
                """);
        await db.Database.MigrateAsync();
    }
}
