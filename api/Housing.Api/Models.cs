using System.ComponentModel.DataAnnotations;

namespace Housing.Api;

public enum Role { Student, Supervisor, Admin, Technician, Finance }
public enum AcademicStatus { Regular, Deferred, Graduated, Withdrawn }
public enum AssignmentStatus { Reserved, Active, MovingOut, Ended, Cancelled }
public enum CardStatus { Active, Lost, Revoked }
public enum InvoiceStatus { Unpaid, UnderReview, Paid, Cancelled }
public enum PaymentStatus { Submitted, Matched, Rejected }
public enum RenewalStatus { NeedsReview, AwaitingPayment, Approved, Rejected }
public enum RefundStatus { OnHold, Due, Paid }
public enum Priority { Emergency, High, Normal }
public enum TicketStatus { New, Assigned, InProgress, WaitingPart, Done, Closed }
public enum TicketCategory { Electrical, WaterLeak, DoorLock, AirConditioning, WaterHeater, Plumbing, Lighting, Furniture, Painting, Other }
public enum ComplaintStatus { Open, Answered }

public abstract class Entity
{
    public int Id { get; set; }
    /// <summary>عمود xmin في PostgreSQL: يمنع عمليتين متزامنتين من تعديل نفس السجل.</summary>
    [Timestamp] public uint Version { get; set; }
}

public class User : Entity
{
    [MaxLength(60)] public required string Username { get; set; }
    [MaxLength(150)] public required string FullName { get; set; }
    public Role Role { get; set; }
    [MaxLength(20)] public string? StudentNo { get; set; }
    public int? UnitId { get; set; }
    public bool IsDemo { get; set; }
    [MaxLength(150)] public string? DemoHint { get; set; }
}

/// <summary>بديل مؤقت للنظام الأكاديمي. لا يُقرأ إلا من خلال IStudentDirectory.</summary>
public class MockAcademicRecord
{
    [Key, MaxLength(20)] public required string StudentNo { get; set; }
    [MaxLength(150)] public required string FullName { get; set; }
    [MaxLength(80)] public required string Major { get; set; }
    [MaxLength(80)] public required string Nationality { get; set; }
    public AcademicStatus Status { get; set; }
    public bool GraduatingThisTerm { get; set; }
}

public class Unit : Entity { [MaxLength(80)] public required string Name { get; set; } }

public class Room : Entity
{
    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;
    /// <summary>0 الأرضي، 1 الأول، 2 الثاني.</summary>
    public int Floor { get; set; }
    /// <summary>موقع الغرفة على مخطط الدور. مستقل عن رقمها، فتغيير الأرقام لا يحرك الغرف.</summary>
    public int? Slot { get; set; }
    [MaxLength(10)] public required string Number { get; set; }
    /// <summary>الغرفة كاملة لا تصلح للسكن، مثل وجود تسريب. لا يوجد سرير وحده خارج الخدمة.</summary>
    public bool OutOfService { get; set; }
    public List<Bed> Beds { get; set; } = [];
}

public class Bed : Entity
{
    public int RoomId { get; set; }
    public Room Room { get; set; } = null!;
    [MaxLength(5)] public required string Label { get; set; }
}

public class Assignment : Entity
{
    public int StudentId { get; set; }
    public User Student { get; set; } = null!;
    public int BedId { get; set; }
    public Bed Bed { get; set; } = null!;
    public AssignmentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    [MaxLength(500)] public string? ConditionIn { get; set; }
    [MaxLength(500)] public string? ConditionOut { get; set; }
    public List<AccessCard> Cards { get; set; } = [];
}

public class AccessCard : Entity
{
    [MaxLength(40)] public required string Number { get; set; }
    public int AssignmentId { get; set; }
    public Assignment Assignment { get; set; } = null!;
    public CardStatus Status { get; set; }
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
}

public class Term : Entity
{
    [MaxLength(80)] public required string Name { get; set; }
    public decimal Fee { get; set; }
    public decimal Deposit { get; set; }
    public DateOnly Deadline { get; set; }
    public bool IsOpen { get; set; }
}

public class Invoice : Entity
{
    public int StudentId { get; set; }
    public User Student { get; set; } = null!;
    public int TermId { get; set; }
    public Term Term { get; set; } = null!;
    public decimal Rent { get; set; }
    /// <summary>التأمين بند منفصل لأنه مستحق للطالب وليس إيرادا.</summary>
    public decimal Deposit { get; set; }
    public decimal Total => Rent + Deposit;
    public InvoiceStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
    public List<Payment> Payments { get; set; } = [];
}

public class Payment : Entity
{
    public int InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public decimal Amount { get; set; }
    [MaxLength(40)] public required string BankReference { get; set; }
    public PaymentStatus Status { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
    public List<Attachment> Files { get; set; } = [];
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
}

public class Renewal : Entity
{
    public int StudentId { get; set; }
    public User Student { get; set; } = null!;
    public int TermId { get; set; }
    public Term Term { get; set; } = null!;
    public int? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public RenewalStatus Status { get; set; }
    [MaxLength(300)] public string? Reason { get; set; }
    [MaxLength(20)] public string? Code { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ApprovedAt { get; set; }
}

public class DepositRefund : Entity
{
    public int StudentId { get; set; }
    public User Student { get; set; } = null!;
    public int AssignmentId { get; set; }
    public Assignment Assignment { get; set; } = null!;
    public decimal Amount { get; set; }
    public RefundStatus Status { get; set; }
    [MaxLength(40)] public string? TransferReference { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
}

public class Ticket : Entity
{
    public int RoomId { get; set; }
    public Room Room { get; set; } = null!;
    /// <summary>مفتاح المرفق المشترك من Areas، أو null إذا كان العطل في الغرفة.</summary>
    [MaxLength(100)] public string? SharedArea { get; set; }
    public int ReporterId { get; set; }
    public User Reporter { get; set; } = null!;
    public int? TechnicianId { get; set; }
    public User? Technician { get; set; }
    public TicketCategory Category { get; set; }
    [MaxLength(1000)] public required string Description { get; set; }
    public Priority Priority { get; set; }
    public TicketStatus Status { get; set; }
    [MaxLength(500)] public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Attachment> Files { get; set; } = [];
    public DateTime? AssignedAt { get; set; }
    public DateTime? DoneAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}

public class Complaint : Entity
{
    public int StudentId { get; set; }
    public User Student { get; set; } = null!;
    public int UnitId { get; set; }
    public Unit Unit { get; set; } = null!;
    [MaxLength(80)] public required string Type { get; set; }
    [MaxLength(2000)] public required string Body { get; set; }
    /// <summary>سرية أو ضد المشرف: تراها إدارة السكن فقط.</summary>
    public bool AdminOnly { get; set; }
    public ComplaintStatus Status { get; set; }
    [MaxLength(2000)] public string? Reply { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditEntry
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    [MaxLength(300)] public required string Action { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
