using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public static class TicketApi
{
    public record NewTicket(TicketCategory Category, string Description, string? SharedArea, bool Force, byte[][]? Photos);
    public record TicketAction(string Action, string? Note, int? TechnicianId, Priority? Priority, byte[][]? Photos);

    public static void MapTickets(this WebApplication app)
    {
        var g = app.MapGroup("/api/tickets").Allow(Role.Student, Role.Supervisor, Role.Admin, Role.Technician);

        g.MapGet("", async (HttpContext ctx, HousingDb db) => await Visible(db, ctx.Me())
            .OrderBy(t => t.Status == TicketStatus.Closed).ThenBy(t => t.Priority == Priority.Emergency ? 0 : t.Priority == Priority.High ? 1 : 2).ThenBy(t => t.CreatedAt)
            .Take(300).Select(t => new { t.Id, Unit = t.Room.Unit.Name, Room = t.Room.Number, SharedArea = Areas.Name(t.SharedArea), t.Category, t.Description, t.Priority, t.Status, t.Note, t.CreatedAt, t.DoneAt, Technician = t.Technician!.FullName,
                Files = t.Files.OrderBy(f => f.CreatedAt).Select(f => new { f.Id, f.Kind, f.ContentType }).ToList() })
            .ToListAsync());

        // أماكن العطل التي يختار منها الطالب، ودوره أولا
        g.MapGet("/places", async (HttpContext ctx, Rules rules) =>
        {
            var floor = (await rules.CurrentAssignment(ctx.Me().Id))?.Bed.Room.Floor;
            return Areas.All.OrderBy(a => a.Floor != floor).Select(a => a.Key).Append(Areas.Other).Select(k => new { Key = k, Name = Areas.Name(k) });
        }).Allow(Role.Student);

        g.MapPost("", async (NewTicket b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var a = await rules.CurrentAssignment(ctx.Me().Id);
            if (a is null || a.Status == AssignmentStatus.Reserved) throw new RuleException("بلاغات الصيانة متاحة بعد استلام الغرفة.", 409);
            var area = string.IsNullOrWhiteSpace(b.SharedArea) ? null : b.SharedArea;
            if (area is not null && !Areas.Exists(area)) throw new RuleException("اختر مكان العطل من القائمة.");
            var unitId = a.Bed.Room.UnitId;
            if (!b.Force && await db.Tickets.AnyAsync(t => t.Category == b.Category && t.Status != TicketStatus.Done && t.Status != TicketStatus.Closed
                && (area == null ? t.RoomId == a.Bed.RoomId && t.SharedArea == null : t.Room.UnitId == unitId && t.SharedArea == area)))
                throw new RuleException("يوجد بلاغ مفتوح لنفس العطل في نفس المكان.", 409, "similar");
            var t = new Ticket { RoomId = a.Bed.RoomId, SharedArea = area, ReporterId = ctx.Me().Id, Category = b.Category, Description = Http.Text(b.Description, "الوصف", 1000, 3), Priority = Rules.SuggestPriority(b.Category) };
            t.Files.AddRange(Files.Photos(b.Photos, FileKind.Report));
            db.Tickets.Add(t);
            await db.SaveChangesAsync();
            return Results.Ok(new { t.Id });
        }).Allow(Role.Student).WithMetadata(new RequestSizeLimitAttribute(Files.MaxRequest));

        g.MapPost("/{id:int}/action", async (int id, TicketAction b, HttpContext ctx, HousingDb db, Rules rules) =>
        {
            var me = ctx.Me();
            var t = await Visible(db, me).FirstOrDefaultAsync(x => x.Id == id) ?? throw new RuleException("البلاغ غير موجود.", 404);
            var staff = me.Role is Role.Supervisor or Role.Admin;
            var tech = me.Role == Role.Technician;
            var open = t.Status is not (TicketStatus.Done or TicketStatus.Closed);
            switch (b.Action)
            {
                case "priority" when staff && open && b.Priority is not null: t.Priority = b.Priority.Value; break;
                case "assign" when staff && open:
                    if (!await db.Users.AnyAsync(u => u.Id == b.TechnicianId && u.Role == Role.Technician)) throw new RuleException("اختر الفني.");
                    t.TechnicianId = b.TechnicianId; t.Status = TicketStatus.Assigned; t.AssignedAt = DateTime.UtcNow; break;
                case "start" when tech && (t.Status is TicketStatus.Assigned or TicketStatus.WaitingPart): t.Status = TicketStatus.InProgress; break;
                case "wait" when tech && t.Status == TicketStatus.InProgress: t.Note = Http.Text(b.Note, "سبب الانتظار", 500); t.Status = TicketStatus.WaitingPart; break;
                case "done" when tech && t.Status == TicketStatus.InProgress: t.Note = Http.Text(b.Note, "ما تم إنجازه", 500); t.Status = TicketStatus.Done; t.DoneAt = DateTime.UtcNow;
                    db.Attachments.AddRange(Files.Photos(b.Photos, FileKind.Completion).Select(f => { f.TicketId = id; return f; })); break;
                case "close" when !tech && t.Status == TicketStatus.Done: t.Status = TicketStatus.Closed; t.ClosedAt = DateTime.UtcNow; break;
                case "reopen" when !tech && t.Status == TicketStatus.Done: t.Status = TicketStatus.Assigned; t.DoneAt = null; break;
                default: throw new RuleException("هذا الإجراء غير متاح في حالة البلاغ الحالية.", 409);
            }
            rules.Log(me, $"بلاغ صيانة {id}: {b.Action}");
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).WithMetadata(new RequestSizeLimitAttribute(Files.MaxRequest));

        app.MapGet("/api/technicians", async (HousingDb db) => await db.Users.Where(u => u.Role == Role.Technician).Select(u => new { u.Id, u.FullName }).ToListAsync())
            .Allow(Role.Supervisor, Role.Admin);
    }

    public static IQueryable<Ticket> Visible(HousingDb db, User me) => me.Role switch
    {
        Role.Admin => db.Tickets,
        Role.Supervisor => db.Tickets.Where(t => t.Room.UnitId == me.UnitId),
        Role.Technician => db.Tickets.Where(t => t.TechnicianId == me.Id),
        Role.Student => db.Tickets.Where(t => t.ReporterId == me.Id),
        _ => db.Tickets.Where(_ => false)
    };
}
