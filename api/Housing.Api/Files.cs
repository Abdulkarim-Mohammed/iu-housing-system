using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public enum FileKind { Report, Completion, Receipt }

/// <summary>مرفق تابع لبلاغ صيانة أو لدفعة، وليس لكليهما.</summary>
public class Attachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public FileKind Kind { get; set; }
    public int? TicketId { get; set; }
    public Ticket? Ticket { get; set; }
    public int? PaymentId { get; set; }
    public Payment? Payment { get; set; }
    [MaxLength(40)] public required string ContentType { get; set; }
    public required byte[] Data { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class Files
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const int MaxPhotos = 3;
    public const long MaxRequest = 22 * 1024 * 1024; // ثلاث صور بترميز base64

    /// <summary>النوع يُحدد من محتوى الملف نفسه، لا من اسمه ولا مما يدعيه المرسل.</summary>
    public static string? Detect(ReadOnlySpan<byte> d)
    {
        if (d.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return "image/jpeg";
        if (d.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "image/png";
        if (d.Length > 12 && d[..4].SequenceEqual("RIFF"u8) && d[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        if (d.StartsWith("%PDF-"u8)) return "application/pdf";
        return null;
    }

    public static Attachment Create(byte[]? data, FileKind kind)
    {
        if (data is null || data.Length == 0) throw new RuleException("الملف فارغ.");
        if (data.Length > MaxBytes) throw new RuleException("حجم الملف أكبر من 5 ميجابايت.");
        var type = Detect(data);
        if (type is null || (type == "application/pdf" && kind != FileKind.Receipt))
            throw new RuleException(kind == FileKind.Receipt ? "الإيصال يجب أن يكون صورة أو PDF." : "المسموح صور JPG أو PNG أو WebP فقط.");
        return new Attachment { Kind = kind, ContentType = type, Data = data };
    }

    public static IEnumerable<Attachment> Photos(byte[][]? photos, FileKind kind)
    {
        if (photos is null) return [];
        if (photos.Length > MaxPhotos) throw new RuleException($"الحد الأقصى {MaxPhotos} صور.");
        return photos.Select(p => Create(p, kind)).ToList();
    }

    public static void MapFiles(this WebApplication app) =>
        app.MapGet("/api/files/{id:guid}", async (Guid id, HttpContext ctx, HousingDb db) =>
        {
            var me = ctx.Me();
            // البلاغ: من يرى البلاغ. الإيصال: صاحبه والصندوق والإدارة، ولا يراه المشرف.
            var tickets = TicketApi.Visible(db, me).Select(t => (int?)t.Id);
            var receipts = me.Role is Role.Finance or Role.Admin;
            var f = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id
                && (a.TicketId != null ? tickets.Contains(a.TicketId) : receipts || a.Payment!.Invoice.StudentId == me.Id))
                ?? throw new RuleException("الملف غير موجود.", 404);
            // ملف PDF يُنزل ولا يُعرض داخل موقعنا
            return f.ContentType == "application/pdf" ? Results.File(f.Data, f.ContentType, "receipt.pdf") : Results.File(f.Data, f.ContentType);
        }).RequireAuthorization();
}
