using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Services;

namespace PgManagement.Api.Data;

public class AppDbContext : DbContext
{
    private readonly ITenantContext _tenantContext;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
        : base(options)
    {
        _tenantContext = tenantContext;
    }

    // Properties evaluated dynamically per query by EF Core global query filters
    private bool IsAuthenticated => _tenantContext.IsAuthenticated;
    private bool IsSuperAdminUnscoped => _tenantContext.IsSuperAdmin && _tenantContext.EffectiveOwnerId == null;
    private int EffectiveOwnerIdValue => _tenantContext.EffectiveOwnerId ?? -1;
    private bool RestrictByProperties => _tenantContext.RestrictToAssignedProperties;
    private List<int> AllowedPropertyIdsList => _tenantContext.AssignedPropertyIds;

    public DbSet<User> Users => Set<User>();
    public DbSet<PgProperty> PgProperties => Set<PgProperty>();
    public DbSet<ManagerAssignment> ManagerAssignments => Set<ManagerAssignment>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<AdvanceBooking> AdvanceBookings => Set<AdvanceBooking>();
    public DbSet<GuestStay> GuestStays => Set<GuestStay>();
    public DbSet<RentInvoice> RentInvoices => Set<RentInvoice>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<CommunicationLog> CommunicationLogs => Set<CommunicationLog>();
    public DbSet<Staff> StaffMembers => Set<Staff>();
    public DbSet<OnboardingPayment> OnboardingPayments => Set<OnboardingPayment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureUser(modelBuilder);
        ConfigurePgProperty(modelBuilder);
        ConfigureManagerAssignment(modelBuilder);
        ConfigureRoom(modelBuilder);
        ConfigureBed(modelBuilder);
        ConfigureAdvanceBooking(modelBuilder);
        ConfigureGuestStay(modelBuilder);
        ConfigureRentInvoice(modelBuilder);
        ConfigurePaymentTransaction(modelBuilder);
        ConfigureCommunicationLog(modelBuilder);
        ConfigureStaff(modelBuilder);
        ConfigureOnboardingPayment(modelBuilder);

        ApplyTenantQueryFilters(modelBuilder);
    }

    private void ApplyTenantQueryFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PgProperty>().HasQueryFilter(e =>
            IsAuthenticated &&
            (IsSuperAdminUnscoped ||
             (e.OwnerId == EffectiveOwnerIdValue &&
              (!RestrictByProperties || AllowedPropertyIdsList.Contains(e.Id)))));

        ConfigureTenantFilter<ManagerAssignment>(modelBuilder);
        ConfigureTenantFilter<Room>(modelBuilder);
        ConfigureTenantFilter<Bed>(modelBuilder);
        ConfigureTenantFilter<AdvanceBooking>(modelBuilder);
        ConfigureTenantFilter<GuestStay>(modelBuilder);
        ConfigureTenantFilter<RentInvoice>(modelBuilder);
        ConfigureTenantFilter<PaymentTransaction>(modelBuilder);
        ConfigureTenantFilter<CommunicationLog>(modelBuilder);
        ConfigureTenantFilter<OnboardingPayment>(modelBuilder);

        modelBuilder.Entity<Staff>().HasQueryFilter(e =>
            !e.IsDeleted &&
            IsAuthenticated &&
            (IsSuperAdminUnscoped ||
             (e.PgOwnerId == EffectiveOwnerIdValue &&
              (!RestrictByProperties || AllowedPropertyIdsList.Contains(e.PropertyId)))));
    }

    private void ConfigureTenantFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, ITenantEntity
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(e =>
            IsAuthenticated &&
            (IsSuperAdminUnscoped ||
             (e.PgOwnerId == EffectiveOwnerIdValue &&
              (!RestrictByProperties || AllowedPropertyIdsList.Contains(e.PropertyId)))));
    }

    private static void ConfigureUser(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.Property(u => u.FullName).HasMaxLength(150).IsRequired();
            entity.Property(u => u.Email).HasMaxLength(200).IsRequired();
            entity.Property(u => u.Phone).HasMaxLength(20).IsRequired();
            entity.Property(u => u.PasswordHash).HasMaxLength(256).IsRequired();
            entity.Property(u => u.Role).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(u => u.Email).IsUnique();

            entity.HasOne(u => u.ParentOwner)
                .WithMany(o => o.ManagedUsers)
                .HasForeignKey(u => u.ParentOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(u => u.ScopedProperty)
                .WithMany()
                .HasForeignKey(u => u.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigurePgProperty(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PgProperty>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Name).HasMaxLength(150).IsRequired();
            entity.Property(p => p.Address).HasMaxLength(300).IsRequired();
            entity.Property(p => p.City).HasMaxLength(100).IsRequired();
            entity.Property(p => p.Gstin).HasMaxLength(20);
            entity.Property(p => p.RazorpayKeyId).HasMaxLength(100);
            entity.Property(p => p.RazorpayKeySecret).HasMaxLength(200);

            entity.HasIndex(p => p.OwnerId);

            entity.HasOne(p => p.Owner)
                .WithMany(u => u.OwnedProperties)
                .HasForeignKey(p => p.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureManagerAssignment(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ManagerAssignment>(entity =>
        {
            entity.HasKey(m => m.Id);
            entity.HasIndex(m => new { m.ManagerId, m.PropertyId }).IsUnique();
            entity.HasIndex(m => new { m.PgOwnerId, m.PropertyId });

            entity.HasOne(m => m.PgOwner)
                .WithMany()
                .HasForeignKey(m => m.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(m => m.Manager)
                .WithMany(u => u.ManagerAssignments)
                .HasForeignKey(m => m.ManagerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(m => m.Property)
                .WithMany(p => p.ManagerAssignments)
                .HasForeignKey(m => m.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureRoom(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Room>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.RoomNumber).HasMaxLength(30).IsRequired();
            entity.Property(r => r.SharingType).HasMaxLength(50).IsRequired();
            entity.Property(r => r.BaseRent).HasPrecision(12, 2);
            entity.Property(r => r.SecurityDeposit).HasPrecision(12, 2);

            entity.HasIndex(r => new { r.PropertyId, r.RoomNumber }).IsUnique();
            entity.HasIndex(r => new { r.PgOwnerId, r.PropertyId });

            entity.HasOne(r => r.PgOwner)
                .WithMany()
                .HasForeignKey(r => r.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Property)
                .WithMany(p => p.Rooms)
                .HasForeignKey(r => r.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureBed(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Bed>(entity =>
        {
            entity.HasKey(b => b.Id);
            entity.Property(b => b.BedLabel).HasMaxLength(30).IsRequired();
            entity.Property(b => b.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(b => new { b.RoomId, b.BedLabel }).IsUnique();
            entity.HasIndex(b => new { b.PgOwnerId, b.PropertyId });

            entity.HasOne(b => b.PgOwner)
                .WithMany()
                .HasForeignKey(b => b.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(b => b.Property)
                .WithMany(p => p.Beds)
                .HasForeignKey(b => b.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(b => b.Room)
                .WithMany(r => r.Beds)
                .HasForeignKey(b => b.RoomId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureAdvanceBooking(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AdvanceBooking>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.GuestName).HasMaxLength(150).IsRequired();
            entity.Property(a => a.GuestPhone).HasMaxLength(20).IsRequired();
            entity.Property(a => a.TokenAmount).HasPrecision(12, 2);
            entity.Property(a => a.PaymentMode).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(a => a.PaymentStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(a => a.BookingStatus).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(a => new { a.PgOwnerId, a.PropertyId });

            entity.HasOne(a => a.PgOwner)
                .WithMany()
                .HasForeignKey(a => a.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Property)
                .WithMany(p => p.AdvanceBookings)
                .HasForeignKey(a => a.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Bed)
                .WithMany(b => b.AdvanceBookings)
                .HasForeignKey(a => a.BedId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureGuestStay(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GuestStay>(entity =>
        {
            entity.HasKey(g => g.Id);
            entity.Property(g => g.AgreedMonthlyRent).HasPrecision(12, 2);
            entity.Property(g => g.DepositPaid).HasPrecision(12, 2);
            entity.Property(g => g.IdProofNumber).HasMaxLength(100);
            entity.Property(g => g.IdProofUrl).HasMaxLength(500);

            entity.HasIndex(g => new { g.PgOwnerId, g.PropertyId });

            entity.HasOne(g => g.PgOwner)
                .WithMany()
                .HasForeignKey(g => g.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(g => g.Property)
                .WithMany(p => p.GuestStays)
                .HasForeignKey(g => g.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(g => g.GuestUser)
                .WithMany(u => u.GuestStays)
                .HasForeignKey(g => g.GuestUserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(g => g.Bed)
                .WithMany(b => b.GuestStays)
                .HasForeignKey(g => g.BedId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureRentInvoice(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RentInvoice>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.BillingMonth).HasMaxLength(7).IsRequired();
            entity.Property(i => i.BaseRent).HasPrecision(12, 2);
            entity.Property(i => i.ElectricityCharges).HasPrecision(12, 2);
            entity.Property(i => i.OtherCharges).HasPrecision(12, 2);
            entity.Property(i => i.LateFee).HasPrecision(12, 2);
            entity.Property(i => i.Discount).HasPrecision(12, 2);
            entity.Property(i => i.TotalAmount).HasPrecision(12, 2);
            entity.Property(i => i.AmountPaid).HasPrecision(12, 2);
            entity.Property(i => i.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(i => i.GatewayOrderId).HasMaxLength(150);

            entity.HasIndex(i => new { i.StayId, i.BillingMonth }).IsUnique();
            entity.HasIndex(i => i.GatewayOrderId);
            entity.HasIndex(i => new { i.PgOwnerId, i.PropertyId });

            entity.HasOne(i => i.PgOwner)
                .WithMany()
                .HasForeignKey(i => i.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Property)
                .WithMany(p => p.RentInvoices)
                .HasForeignKey(i => i.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Stay)
                .WithMany(s => s.RentInvoices)
                .HasForeignKey(i => i.StayId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigurePaymentTransaction(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PaymentTransaction>(entity =>
        {
            entity.HasKey(pt => pt.Id);
            entity.Property(pt => pt.GatewayOrderId).HasMaxLength(150);
            entity.Property(pt => pt.GatewayPaymentId).HasMaxLength(150);
            entity.Property(pt => pt.Amount).HasPrecision(12, 2);
            entity.Property(pt => pt.PaymentMode).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(pt => new { pt.PgOwnerId, pt.PropertyId });

            entity.HasOne(pt => pt.PgOwner)
                .WithMany()
                .HasForeignKey(pt => pt.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pt => pt.Property)
                .WithMany(p => p.PaymentTransactions)
                .HasForeignKey(pt => pt.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pt => pt.Invoice)
                .WithMany(i => i.PaymentTransactions)
                .HasForeignKey(pt => pt.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureCommunicationLog(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CommunicationLog>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(c => c.Channel).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(c => c.MessageBody).HasMaxLength(2000).IsRequired();
            entity.Property(c => c.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(c => new { c.PgOwnerId, c.PropertyId });

            entity.HasOne(c => c.PgOwner)
                .WithMany()
                .HasForeignKey(c => c.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.Property)
                .WithMany(p => p.CommunicationLogs)
                .HasForeignKey(c => c.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.Guest)
                .WithMany(u => u.CommunicationLogs)
                .HasForeignKey(c => c.GuestId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureStaff(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Staff>(entity =>
        {
            entity.ToTable("Staff");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.FullName).HasMaxLength(150).IsRequired();
            entity.Property(s => s.Phone).HasMaxLength(20).IsRequired();
            entity.Property(s => s.Email).HasMaxLength(200);
            entity.Property(s => s.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(s => s.ShiftTimings).HasMaxLength(100);
            entity.Property(s => s.MonthlySalary).HasPrecision(12, 2);
            entity.Property(s => s.IdProofType).HasMaxLength(50);
            entity.Property(s => s.IdProofNumber).HasMaxLength(100);

            entity.HasIndex(s => new { s.PgOwnerId, s.PropertyId });
            entity.HasIndex(s => new { s.PgOwnerId, s.IsDeleted, s.IsActive });

            entity.HasOne(s => s.PgOwner)
                .WithMany()
                .HasForeignKey(s => s.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Property)
                .WithMany(p => p.StaffMembers)
                .HasForeignKey(s => s.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureOnboardingPayment(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OnboardingPayment>(entity =>
        {
            entity.ToTable("OnboardingPayments");
            entity.HasKey(op => op.Id);
            entity.Property(op => op.PaymentType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(op => op.GuestName).HasMaxLength(150).IsRequired();
            entity.Property(op => op.GuestPhone).HasMaxLength(20).IsRequired();
            entity.Property(op => op.GuestEmail).HasMaxLength(200);
            entity.Property(op => op.RoomNumber).HasMaxLength(30);
            entity.Property(op => op.BedLabel).HasMaxLength(30);
            entity.Property(op => op.Amount).HasPrecision(12, 2);
            entity.Property(op => op.PaymentMode).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(op => op.PaymentStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(op => op.CashfreeLinkId).HasMaxLength(100);
            entity.Property(op => op.CashfreeCfLinkId).HasMaxLength(100);
            entity.Property(op => op.PaymentLink).HasMaxLength(500);
            entity.Property(op => op.TransactionId).HasMaxLength(150);

            entity.HasIndex(op => new { op.PgOwnerId, op.PropertyId });
            entity.HasIndex(op => op.CashfreeLinkId);
            entity.HasIndex(op => op.GuestUserId);
            entity.HasIndex(op => op.AdvanceBookingId).IsUnique();
            entity.HasIndex(op => op.GuestStayId);

            entity.HasOne(op => op.PgOwner)
                .WithMany()
                .HasForeignKey(op => op.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(op => op.Property)
                .WithMany()
                .HasForeignKey(op => op.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(op => op.AdvanceBooking)
                .WithOne(ab => ab.OnboardingPayment)
                .HasForeignKey<OnboardingPayment>(op => op.AdvanceBookingId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(op => op.GuestStay)
                .WithMany()
                .HasForeignKey(op => op.GuestStayId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(op => op.GuestUser)
                .WithMany()
                .HasForeignKey(op => op.GuestUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (_tenantContext.IsAuthenticated && _tenantContext.EffectiveOwnerId.HasValue)
        {
            foreach (var entry in ChangeTracker.Entries<ITenantEntity>())
            {
                if (entry.State == EntityState.Added && entry.Entity.PgOwnerId == 0)
                {
                    entry.Entity.PgOwnerId = _tenantContext.EffectiveOwnerId.Value;
                }
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
