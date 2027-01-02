using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

/// <summary>إشعارات الجرس: أعمال تنتظر المستخدم الآن، تُحسب من السجلات مباشرة بلا جدول، فيختفي الإشعار عند إنجاز عمله.</summary>
public static class Notifications
{
    public record Notice(string Text, string To);

    public static void MapNotifications(this WebApplication app) =>
        app.MapGet("/api/notifications", async (HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var me = ctx.Me();
            var list = new List<Notice>();
            void Add(int count, string text, string to) { if (count > 0) list.Add(new($"{text}: {count}", to)); }
            var tickets = TicketApi.Visible(db, me);
            var admin = me.Role == Role.Admin;

            if (me.Role == Role.Student)
            {
                var stay = await rules.CurrentAssignment(me.Id);
                var term = await db.Terms.FirstOrDefaultAsync(t => t.IsOpen);
                if (await db.Invoices.AnyAsync(i => i.StudentId == me.Id && i.Status == InvoiceStatus.Unpaid)) list.Add(new("فاتورة السكن بانتظار السداد", "/"));
                else if (term is not null && stay?.Status == AssignmentStatus.Active && !await db.Renewals.AnyAsync(r => r.StudentId == me.Id && r.TermId == term.Id))
                    list.Add(new("لم تجدد سكنك لهذا الترم", "/"));
                if (stay?.Status == AssignmentStatus.MovingOut) list.Add(new("راجع المشرف لإكمال إخلاء الغرفة", "/"));
                Add(await tickets.CountAsync(t => t.Status == TicketStatus.Done), "بلاغات منجزة تنتظر تأكيدك", "/tickets");
            }
            if (me.Role is Role.Supervisor or Role.Admin)
            {
                var stays = db.Assignments.Where(a => admin || a.Bed.Room.UnitId == me.UnitId);
                Add(await tickets.CountAsync(t => t.Status == TicketStatus.New && t.Priority == Priority.Emergency), "بلاغات صيانة طارئة لم تُسند", "/tickets");
                Add(await tickets.CountAsync(t => t.Status == TicketStatus.New && t.Priority != Priority.Emergency), "بلاغات صيانة جديدة", "/tickets");
                Add(await stays.CountAsync(a => a.Status == AssignmentStatus.Active && db.Renewals.Any(r => r.StudentId == a.StudentId && r.Term.IsOpen && r.Status == RenewalStatus.NeedsReview)), "طلبات تجديد تحتاج مراجعة", "/renewals");
                // الشكوى السرية لا يُلمح للمشرف بوجودها
                Add(await db.Complaints.CountAsync(c => c.Status == ComplaintStatus.Open && (admin || (c.UnitId == me.UnitId && !c.AdminOnly))), "شكاوى لم يُرد عليها", "/complaints");
                Add(await stays.CountAsync(a => a.Status == AssignmentStatus.MovingOut), "طلاب بانتظار الإخلاء", "/");
            }
            if (me.Role is Role.Finance or Role.Admin)
            {
                var to = admin ? "/finance" : "/";
                Add(await db.Payments.CountAsync(p => p.Status == PaymentStatus.Submitted), "دفعات بانتظار المطابقة", to);
                Add(await db.Refunds.CountAsync(r => r.Status == RefundStatus.Due), "مبالغ تأمين مستحقة الصرف", to);
                if (admin) Add(await db.Refunds.CountAsync(r => r.Status == RefundStatus.OnHold), "مبالغ تأمين تنتظر قرارك", to);
            }
            if (me.Role == Role.Technician)
                Add(await tickets.CountAsync(t => t.Status == TicketStatus.Assigned), "بلاغات مسندة إليك لم تبدأ", "/");
            return list;
        }).RequireAuthorization();
}
