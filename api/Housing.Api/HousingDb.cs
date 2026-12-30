using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

public class HousingDb(DbContextOptions<HousingDb> o) : DbContext(o), IDataProtectionKeyContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<MockAcademicRecord> MockAcademicRecords => Set<MockAcademicRecord>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<AccessCard> Cards => Set<AccessCard>();
    public DbSet<Term> Terms => Set<Term>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Renewal> Renewals => Set<Renewal>();
    public DbSet<DepositRefund> Refunds => Set<DepositRefund>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<decimal>().HavePrecision(10, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        const string current = "\"Status\" IN ('Reserved','Active','MovingOut')";
        b.Entity<User>().HasIndex(x => x.Username).IsUnique();
        b.Entity<User>().HasIndex(x => x.StudentNo).IsUnique();
        b.Entity<Room>().HasIndex(x => new { x.UnitId, x.Number }).IsUnique();
        b.Entity<Room>().HasIndex(x => new { x.UnitId, x.Floor, x.Slot }).IsUnique();
        b.Entity<Bed>().HasIndex(x => new { x.RoomId, x.Label }).IsUnique();
        // غرفة بسريرين فقط
        b.Entity<Bed>().ToTable(t => t.HasCheckConstraint("two_beds", "\"Label\" IN ('A','B')"));
        // ساكن واحد لكل سرير، وسرير واحد لكل طالب، تضمنهما قاعدة البيانات نفسها
        b.Entity<Assignment>().HasIndex(x => x.BedId, "one_current_per_bed").IsUnique().HasFilter(current);
        b.Entity<Assignment>().HasIndex(x => x.StudentId, "one_current_per_student").IsUnique().HasFilter(current);
        b.Entity<AccessCard>().HasIndex(x => x.Number, "card_number_in_use").IsUnique().HasFilter("\"Status\" <> 'Revoked'");
        b.Entity<AccessCard>().HasIndex(x => x.AssignmentId, "one_live_card").IsUnique().HasFilter("\"Status\" <> 'Revoked'");
        b.Entity<Term>().HasIndex(x => x.IsOpen, "one_open_term").IsUnique().HasFilter("\"IsOpen\"");
        b.Entity<Renewal>().HasIndex(x => new { x.StudentId, x.TermId }).IsUnique();
        b.Entity<Invoice>().HasIndex(x => new { x.StudentId, x.TermId }, "one_invoice_per_term").IsUnique().HasFilter("\"Status\" <> 'Cancelled'");
        b.Entity<Payment>().HasIndex(x => x.BankReference, "bank_reference_once").IsUnique().HasFilter("\"Status\" <> 'Rejected'");
        b.Entity<Payment>().HasIndex(x => x.InvoiceId, "one_live_payment").IsUnique().HasFilter("\"Status\" <> 'Rejected'");
        b.Entity<DepositRefund>().HasIndex(x => x.AssignmentId).IsUnique();
        b.Entity<Attachment>().ToTable(t => t.HasCheckConstraint("one_owner", "(\"TicketId\" IS NULL) <> (\"PaymentId\" IS NULL)"));
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict; // السجل التاريخي لا يُحذف
    }
}
