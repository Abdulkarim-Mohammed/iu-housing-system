namespace Housing.Api;

/// <summary>المرافق المشتركة في الوحدة. البلاغ يحفظ المفتاح، فتغيير الاسم أو الرقم لاحقا لا يقطع صلته بمكانه.
/// المفاتيح نفسها في web/src/unitPlan.ts. الأمام جهة المدخل، واليمين يمين الداخل منه.</summary>
public static class Areas
{
    public record Area(string Key, int Floor, string Name);
    public const string Other = "other";

    static readonly string[] Floors = ["الدور الأرضي", "الدور الأول", "الدور الثاني"];
    static readonly (string Key, string Name)[] Kinds =
    [
        ("bath-fr", "الحمام الأمامي الأيمن"), ("bath-fl", "الحمام الأمامي الأيسر"), ("bath-br", "الحمام الخلفي الأيمن"), ("bath-bl", "الحمام الخلفي الأيسر"),
        ("laundry-fr", "المغسلة الأمامية اليمنى"), ("laundry-fl", "المغسلة الأمامية اليسرى"), ("laundry-br", "المغسلة الخلفية اليمنى"), ("laundry-bl", "المغسلة الخلفية اليسرى"),
        ("kitchen-r", "المطبخ الأيمن"), ("kitchen-l", "المطبخ الأيسر"), ("majlis-r", "المجلس الأيمن"), ("majlis-l", "المجلس الأيسر"),
        ("stairs-m", "الدرج الرئيسي"), ("stairs-r", "الدرج الأيمن"), ("stairs-l", "الدرج الأيسر"),
    ];

    public static readonly Area[] All = [.. Floors.SelectMany((_, f) => Kinds.Select(k => new Area($"{f}-{k.Key}", f, k.Name)))];
    static readonly Dictionary<string, string> Names = All.Select(a => (a.Key, Name: $"{a.Name}، {Floors[a.Floor]}")).Append((Other, "مكان آخر في الوحدة")).ToDictionary(x => x.Item1, x => x.Item2);

    public static bool Exists(string key) => Names.ContainsKey(key);
    public static string? Name(string? key) => key is null ? null : Names.GetValueOrDefault(key, key);
}
