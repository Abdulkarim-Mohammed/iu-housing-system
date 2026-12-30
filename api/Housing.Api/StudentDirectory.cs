using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public record AcademicInfo(string StudentNo, string FullName, string Major, string Nationality, AcademicStatus Status, bool GraduatingThisTerm);

/// <summary>نقطة الربط مع النظام الأكاديمي. عند موافقة الجامعة يُستبدل التنفيذ فقط.</summary>
public interface IStudentDirectory
{
    Task<Dictionary<string, AcademicInfo>> GetAsync(IReadOnlyCollection<string> studentNos);
}

public class MockStudentDirectory(HousingDb db) : IStudentDirectory
{
    public async Task<Dictionary<string, AcademicInfo>> GetAsync(IReadOnlyCollection<string> nos) =>
        await db.MockAcademicRecords.AsNoTracking().Where(r => nos.Contains(r.StudentNo))
            .ToDictionaryAsync(r => r.StudentNo, r => new AcademicInfo(r.StudentNo, r.FullName, r.Major, r.Nationality, r.Status, r.GraduatingThisTerm));
}
