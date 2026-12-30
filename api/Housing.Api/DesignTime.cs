using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Housing.Api;

/// <summary>تستخدمه أداة dotnet ef لإنشاء ملفات الترقية دون تشغيل النظام.</summary>
public class DesignTime : IDesignTimeDbContextFactory<HousingDb>
{
    public HousingDb CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<HousingDb>().UseNpgsql("Host=design-time-only").Options);
}
