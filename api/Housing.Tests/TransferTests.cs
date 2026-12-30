using System.Net;
using Housing.Api;
using Microsoft.EntityFrameworkCore;

namespace Housing.Tests;

public class TransferTests(App app) : IClassFixture<App>
{
    record Stay(int Id, int StudentId, int BedId, int RoomId, string Card);

    /// <summary>ساكنان ببطاقتين فعالتين في غرفتين مختلفتين من الوحدة.</summary>
    async Task<(Stay A, Stay B)> Two(int unit = 1)
    {
        var all = await app.Db(d => d.Assignments.Where(x => x.Status == AssignmentStatus.Active && x.Bed.Room.Unit.Name == "الوحدة " + unit && x.Cards.Any(c => c.Status == CardStatus.Active))
            .OrderBy(x => x.Id).Select(x => new Stay(x.Id, x.StudentId, x.BedId, x.Bed.RoomId, x.Cards.First(c => c.Status == CardStatus.Active).Number)).ToListAsync());
        return (all[0], all.First(x => x.RoomId != all[0].RoomId));
    }
    Task<Stay> Now(int studentId) => app.Db(d => d.Assignments.Where(x => x.StudentId == studentId && x.Status == AssignmentStatus.Active)
        .Select(x => new Stay(x.Id, x.StudentId, x.BedId, x.Bed.RoomId, x.Cards.First(c => c.Status == CardStatus.Active).Number)).SingleAsync());
    static object Body(int bed, int? with = null, bool cards = true) => new { bedId = bed, withAssignmentId = with, cardsReprogrammed = cards, conditionHere = "هنا", conditionThere = "هناك" };

    [Fact]
    public async Task Moving_to_a_vacant_bed_keeps_the_card_and_the_old_rooms_history()
    {
        var sup = await app.As("supervisor1");
        var (a, _) = await Two();
        var bed = await app.Db(d => d.Beds.Where(b => b.Room.Unit.Name == "الوحدة 1" && !b.Room.OutOfService && b.RoomId != a.RoomId
            && !d.Assignments.Any(x => x.BedId == b.Id && Rules.Current.Contains(x.Status))).Select(b => b.Id).FirstAsync());
        var bills = await app.Db(d => d.Invoices.CountAsync(i => i.StudentId == a.StudentId));
        await sup.Ok($"/api/staff/assignments/{a.Id}/transfer", Body(bed));
        var now = await Now(a.StudentId);
        Assert.Equal((bed, a.Card), (now.BedId, now.Card));
        Assert.Equal(bills, await app.Db(d => d.Invoices.CountAsync(i => i.StudentId == a.StudentId)));
        var old = await app.Db(d => d.Assignments.SingleAsync(x => x.Id == a.Id));
        Assert.Equal((AssignmentStatus.Ended, "هنا"), (old.Status, old.ConditionOut));
    }

    [Fact]
    public async Task Swapping_exchanges_beds_and_each_student_keeps_his_card()
    {
        var sup = await app.As("supervisor1");
        var (a, b) = await Two();
        await sup.Ok($"/api/staff/assignments/{a.Id}/transfer", Body(b.BedId, b.Id));
        var (na, nb) = (await Now(a.StudentId), await Now(b.StudentId));
        Assert.Equal((b.BedId, a.Card), (na.BedId, na.Card));
        Assert.Equal((a.BedId, b.Card), (nb.BedId, nb.Card));
        Assert.Equal("هناك", await app.Db(d => d.Assignments.Where(x => x.Id == na.Id).Select(x => x.ConditionIn).SingleAsync()));
    }

    [Fact]
    public async Task Unsafe_transfers_are_refused_and_change_nothing()
    {
        var sup = await app.As("supervisor1");
        var (a, b) = await Two();
        var url = $"/api/staff/assignments/{a.Id}/transfer";
        await sup.Fails(HttpStatusCode.Conflict, url, Body(b.BedId)); // رآه شاغرا وهو مشغول
        await sup.Fails(HttpStatusCode.Conflict, url, Body(b.BedId, b.Id, cards: false));
        await sup.Fails(HttpStatusCode.Conflict, url, Body(a.BedId, a.Id));
        var (_, far) = await Two(2);
        await sup.Fails(HttpStatusCode.NotFound, url, Body(far.BedId, far.Id));
        await (await app.OtherSupervisor()).Fails(HttpStatusCode.NotFound, url, Body(b.BedId, b.Id));
        var broken = await app.Db(d => d.Beds.Where(x => x.Room.OutOfService && x.Room.Unit.Name == "الوحدة 1").Select(x => x.Id).FirstAsync());
        await sup.Fails(HttpStatusCode.Conflict, url, Body(broken));
        var leaving = await app.Db(d => d.Assignments.Where(x => x.Student.Username == "student.graduate").Select(x => new { x.Id, x.BedId }).SingleAsync());
        var (_, other) = await Two();
        await sup.Fails(HttpStatusCode.Conflict, $"/api/staff/assignments/{other.Id}/transfer", Body(leaving.BedId, leaving.Id));
        await app.Academic(b.StudentId, AcademicStatus.Deferred);
        await sup.Fails(HttpStatusCode.Conflict, url, Body(b.BedId, b.Id));
        await app.Academic(b.StudentId, AcademicStatus.Regular);
        await sup.Ok($"/api/staff/assignments/{b.Id}/card-lost", new { });
        await sup.Fails(HttpStatusCode.Conflict, url, Body(b.BedId, b.Id));
        Assert.Equal(a, await Now(a.StudentId));
        Assert.Equal(b.BedId, await app.Db(d => d.Assignments.Where(x => x.Id == b.Id && x.Status == AssignmentStatus.Active).Select(x => x.BedId).SingleAsync()));
    }
}
