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
    public DbSet<Amenity> Amenities => Set<Amenity>();
    public DbSet<PropertyAmenity> PropertyAmenities => Set<PropertyAmenity>();
    public DbSet<PropertyImage> PropertyImages => Set<PropertyImage>();
    public DbSet<Floor> Floors => Set<Floor>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<ManagerAssignment> ManagerAssignments => Set<ManagerAssignment>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<AdvanceBooking> AdvanceBookings => Set<AdvanceBooking>();
    public DbSet<GuestStay> GuestStays => Set<GuestStay>();
    public DbSet<RentInvoice> RentInvoices => Set<RentInvoice>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<CommunicationLog> CommunicationLogs => Set<CommunicationLog>();
    public DbSet<Staff> StaffMembers => Set<Staff>();
    public DbSet<OnboardingPayment> OnboardingPayments => Set<OnboardingPayment>();
    public DbSet<PropertyExpense> PropertyExpenses => Set<PropertyExpense>();
    public DbSet<StaffSalaryPayment> StaffSalaryPayments => Set<StaffSalaryPayment>();
    public DbSet<ElectricityReading> ElectricityReadings => Set<ElectricityReading>();
    public DbSet<AcMeterReading> AcMeterReadings => Set<AcMeterReading>();
    public DbSet<MaintenanceComplaint> MaintenanceComplaints => Set<MaintenanceComplaint>();
    public DbSet<FoodMenu> FoodMenus => Set<FoodMenu>();
    public DbSet<PropertyNotice> PropertyNotices => Set<PropertyNotice>();
    public DbSet<GuestOnboardingInvite> GuestOnboardingInvites => Set<GuestOnboardingInvite>();
    public DbSet<BillingRule> BillingRules => Set<BillingRule>();
    public DbSet<PropertyPaymentSettings> PropertyPaymentSettings => Set<PropertyPaymentSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureUser(modelBuilder);
        ConfigurePgProperty(modelBuilder);
        ConfigureAmenity(modelBuilder);
        ConfigurePropertyAmenity(modelBuilder);
        ConfigurePropertyImage(modelBuilder);
        ConfigureFloor(modelBuilder);
        ConfigureUnit(modelBuilder);
        ConfigureManagerAssignment(modelBuilder);
        ConfigureBed(modelBuilder);
        ConfigureAdvanceBooking(modelBuilder);
        ConfigureGuestStay(modelBuilder);
        ConfigureRentInvoice(modelBuilder);
        ConfigurePaymentTransaction(modelBuilder);
        ConfigureCommunicationLog(modelBuilder);
        ConfigureStaff(modelBuilder);
        ConfigureOnboardingPayment(modelBuilder);
        ConfigurePropertyExpense(modelBuilder);
        ConfigureStaffSalaryPayment(modelBuilder);
        ConfigureElectricityReading(modelBuilder);
        ConfigureAcMeterReading(modelBuilder);
        ConfigureMaintenanceComplaint(modelBuilder);
        ConfigureFoodMenu(modelBuilder);
        ConfigurePropertyNotice(modelBuilder);
        ConfigureGuestOnboardingInvite(modelBuilder);
        ConfigureBillingRule(modelBuilder);
        ConfigurePropertyPaymentSettings(modelBuilder);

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
        ConfigureTenantFilter<PropertyAmenity>(modelBuilder);
        ConfigureTenantFilter<PropertyImage>(modelBuilder);
        ConfigureTenantFilter<Floor>(modelBuilder);
        ConfigureTenantFilter<Unit>(modelBuilder);
        ConfigureTenantFilter<Bed>(modelBuilder);
        ConfigureTenantFilter<AdvanceBooking>(modelBuilder);
        ConfigureTenantFilter<GuestStay>(modelBuilder);
        ConfigureTenantFilter<RentInvoice>(modelBuilder);
        ConfigureTenantFilter<PaymentTransaction>(modelBuilder);
        modelBuilder.Entity<CommunicationLog>().HasQueryFilter(e =>
            IsAuthenticated &&
            (IsSuperAdminUnscoped ||
             (e.PgOwnerId == EffectiveOwnerIdValue &&
              (!RestrictByProperties || !e.PropertyId.HasValue || AllowedPropertyIdsList.Contains(e.PropertyId.Value)))));
        ConfigureTenantFilter<OnboardingPayment>(modelBuilder);
        ConfigureTenantFilter<PropertyExpense>(modelBuilder);
        ConfigureTenantFilter<StaffSalaryPayment>(modelBuilder);
        ConfigureTenantFilter<ElectricityReading>(modelBuilder);
        ConfigureTenantFilter<AcMeterReading>(modelBuilder);
        ConfigureTenantFilter<MaintenanceComplaint>(modelBuilder);
        ConfigureTenantFilter<FoodMenu>(modelBuilder);
        ConfigureTenantFilter<PropertyNotice>(modelBuilder);
        ConfigureTenantFilter<GuestOnboardingInvite>(modelBuilder);
        ConfigureTenantFilter<BillingRule>(modelBuilder);
        ConfigureTenantFilter<PropertyPaymentSettings>(modelBuilder);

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
            entity.Property(u => u.Email).HasMaxLength(200);
            entity.Property(u => u.Phone).HasMaxLength(20).IsRequired();
            entity.Property(u => u.PasswordHash).HasMaxLength(256).IsRequired();
            entity.Property(u => u.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(u => u.TokenVersion).HasDefaultValue(1).IsRequired();
            entity.Property(u => u.OtpCodeHash).HasMaxLength(64);

            entity.HasIndex(u => u.Email).IsUnique().HasFilter("\"Email\" IS NOT NULL");
            entity.HasIndex(u => u.Phone);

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
            entity.Property(p => p.PropertyCode).HasMaxLength(32).IsRequired();
            entity.Property(p => p.Name).HasMaxLength(150).IsRequired();
            entity.Property(p => p.PgType).HasMaxLength(20).HasDefaultValue("Co-living").IsRequired();
            entity.Property(p => p.Address).HasMaxLength(300).IsRequired();
            entity.Property(p => p.City).HasMaxLength(100).IsRequired();
            entity.Property(p => p.Gstin).HasMaxLength(20);
            entity.Property(p => p.RazorpayKeyId).HasMaxLength(100);
            entity.Property(p => p.RazorpayKeySecret).HasMaxLength(1024);
            entity.Property(p => p.RazorpayWebhookSecret).HasMaxLength(1024);
            entity.Property(p => p.CashfreeAppId).HasMaxLength(100);
            entity.Property(p => p.CashfreeSecretKey).HasMaxLength(1024);
            entity.Property(p => p.CashfreeWebhookSecret).HasMaxLength(1024);
            entity.Property(p => p.HouseRules).HasMaxLength(4000);

            entity.HasIndex(p => p.PropertyCode).IsUnique();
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

    private static void ConfigureAmenity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Amenity>(entity =>
        {
            entity.ToTable("Amenities");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Key).HasMaxLength(64);
            entity.Property(a => a.Name).HasMaxLength(100).IsRequired();
            entity.Property(a => a.Category).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(a => a.Key).IsUnique();
            entity.HasIndex(a => new { a.OwnerId, a.Name });

            entity.HasOne(a => a.Owner)
                .WithMany()
                .HasForeignKey(a => a.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasData(
                new Amenity { Id = 1, Key = "wifi", Name = "Wi-Fi", Category = Domain.Enums.AmenityCategory.Utilities, IsPredefined = true, SortOrder = 1 },
                new Amenity { Id = 2, Key = "ro_drinking_water", Name = "RO drinking water", Category = Domain.Enums.AmenityCategory.Utilities, IsPredefined = true, SortOrder = 2 },
                new Amenity { Id = 3, Key = "hot_water", Name = "Hot water", Category = Domain.Enums.AmenityCategory.Utilities, IsPredefined = true, SortOrder = 3 },
                new Amenity { Id = 4, Key = "water_24x7", Name = "24x7 water supply", Category = Domain.Enums.AmenityCategory.Utilities, IsPredefined = true, SortOrder = 4 },
                new Amenity { Id = 5, Key = "power_backup", Name = "Power backup", Category = Domain.Enums.AmenityCategory.Utilities, IsPredefined = true, SortOrder = 5 },
                new Amenity { Id = 6, Key = "electricity_included", Name = "Electricity included", Category = Domain.Enums.AmenityCategory.Utilities, IsPredefined = true, SortOrder = 6 },
                new Amenity { Id = 7, Key = "food_included", Name = "Food included", Category = Domain.Enums.AmenityCategory.Services, IsPredefined = true, SortOrder = 7 },
                new Amenity { Id = 8, Key = "housekeeping", Name = "Housekeeping", Category = Domain.Enums.AmenityCategory.Services, IsPredefined = true, SortOrder = 8 },
                new Amenity { Id = 9, Key = "laundry", Name = "Laundry", Category = Domain.Enums.AmenityCategory.Services, IsPredefined = true, SortOrder = 9 },
                new Amenity { Id = 10, Key = "washing_machine", Name = "Washing machine", Category = Domain.Enums.AmenityCategory.Services, IsPredefined = true, SortOrder = 10 },
                new Amenity { Id = 11, Key = "refrigerator", Name = "Refrigerator", Category = Domain.Enums.AmenityCategory.Services, IsPredefined = true, SortOrder = 11 },
                new Amenity { Id = 12, Key = "common_kitchen", Name = "Common kitchen", Category = Domain.Enums.AmenityCategory.Services, IsPredefined = true, SortOrder = 12 },
                new Amenity { Id = 13, Key = "two_wheeler_parking", Name = "Two-wheeler parking", Category = Domain.Enums.AmenityCategory.ParkingAndSafety, IsPredefined = true, SortOrder = 13 },
                new Amenity { Id = 14, Key = "car_parking", Name = "Car parking", Category = Domain.Enums.AmenityCategory.ParkingAndSafety, IsPredefined = true, SortOrder = 14 },
                new Amenity { Id = 15, Key = "cctv", Name = "CCTV", Category = Domain.Enums.AmenityCategory.ParkingAndSafety, IsPredefined = true, SortOrder = 15 },
                new Amenity { Id = 16, Key = "security_guard", Name = "Security guard", Category = Domain.Enums.AmenityCategory.ParkingAndSafety, IsPredefined = true, SortOrder = 16 },
                new Amenity { Id = 17, Key = "lift", Name = "Lift", Category = Domain.Enums.AmenityCategory.ParkingAndSafety, IsPredefined = true, SortOrder = 17 }
            );
        });
    }

    private static void ConfigurePropertyAmenity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PropertyAmenity>(entity =>
        {
            entity.ToTable("PropertyAmenities");
            entity.HasKey(pa => pa.Id);
            entity.HasIndex(pa => new { pa.PropertyId, pa.AmenityId }).IsUnique();
            entity.HasIndex(pa => new { pa.PgOwnerId, pa.PropertyId });

            entity.HasOne(pa => pa.PgOwner)
                .WithMany()
                .HasForeignKey(pa => pa.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pa => pa.Property)
                .WithMany(p => p.PropertyAmenities)
                .HasForeignKey(pa => pa.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pa => pa.Amenity)
                .WithMany(a => a.PropertyAmenities)
                .HasForeignKey(pa => pa.AmenityId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigurePropertyImage(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PropertyImage>(entity =>
        {
            entity.ToTable("PropertyImages");
            entity.HasKey(pi => pi.Id);
            entity.Property(pi => pi.ImageData).IsRequired();
            entity.Property(pi => pi.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(pi => pi.FileName).HasMaxLength(200);
            entity.HasIndex(pi => new { pi.PropertyId, pi.SortOrder });
            entity.HasIndex(pi => new { pi.PgOwnerId, pi.PropertyId });

            entity.HasOne(pi => pi.PgOwner)
                .WithMany()
                .HasForeignKey(pi => pi.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pi => pi.Property)
                .WithMany(p => p.Images)
                .HasForeignKey(pi => pi.PropertyId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureFloor(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Floor>(entity =>
        {
            entity.ToTable("Floors");
            entity.HasKey(f => f.Id);
            entity.Property(f => f.Label).HasMaxLength(60).IsRequired();

            entity.HasIndex(f => new { f.PropertyId, f.Level }).IsUnique();
            entity.HasIndex(f => new { f.PgOwnerId, f.PropertyId });

            entity.HasOne(f => f.PgOwner)
                .WithMany()
                .HasForeignKey(f => f.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(f => f.Property)
                .WithMany(p => p.Floors)
                .HasForeignKey(f => f.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureUnit(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Unit>(entity =>
        {
            entity.ToTable("Units");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Type).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(u => u.Name).HasMaxLength(30).IsRequired();
            entity.Property(u => u.SecurityDeposit).HasPrecision(12, 2);
            entity.Property(u => u.LastAcMeterReading).HasPrecision(12, 2);

            entity.HasIndex(u => new { u.PropertyId, u.Name }).IsUnique();
            entity.HasIndex(u => new { u.PgOwnerId, u.PropertyId, u.FloorId });

            entity.HasOne(u => u.PgOwner)
                .WithMany()
                .HasForeignKey(u => u.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(u => u.Property)
                .WithMany(p => p.Units)
                .HasForeignKey(u => u.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(u => u.Floor)
                .WithMany(f => f.Units)
                .HasForeignKey(u => u.FloorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureBed(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Bed>(entity =>
        {
            entity.HasKey(b => b.Id);
            entity.Property(b => b.BedLabel).HasMaxLength(30).IsRequired();
            entity.Property(b => b.MonthlyRent).HasPrecision(12, 2).IsRequired();
            entity.Property(b => b.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(b => new { b.UnitId, b.BedLabel }).IsUnique();
            entity.HasIndex(b => new { b.PgOwnerId, b.PropertyId });

            entity.HasOne(b => b.PgOwner)
                .WithMany()
                .HasForeignKey(b => b.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(b => b.Property)
                .WithMany(p => p.Beds)
                .HasForeignKey(b => b.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(b => b.Unit)
                .WithMany(u => u.Beds)
                .HasForeignKey(b => b.UnitId)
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
            entity.Property(a => a.PaymentMethod).HasMaxLength(32).IsRequired();
            entity.Property(a => a.VerificationStatus).HasMaxLength(32).IsRequired();
            entity.Property(a => a.Notes).HasMaxLength(500);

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
            entity.Property(g => g.IdProofType).HasMaxLength(50);
            entity.Property(g => g.IdProofNumber).HasMaxLength(100);
            entity.Property(g => g.IdProofLast4).HasMaxLength(4);
            entity.Property(g => g.IdProofFileKey).HasMaxLength(260);
            entity.Property(g => g.IdProofUrl).HasMaxLength(500);
            entity.Property(g => g.Gender).HasMaxLength(30);
            entity.Property(g => g.PermanentAddress).HasMaxLength(500);
            entity.Property(g => g.OccupationOrCollege).HasMaxLength(150);
            entity.Property(g => g.EmergencyContactName).HasMaxLength(150);
            entity.Property(g => g.EmergencyContactPhone).HasMaxLength(20);
            entity.Property(g => g.InitialPaymentOption).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(g => g.BillingCycleType).HasMaxLength(30).IsRequired().HasDefaultValue("Anniversary");
            entity.Property(g => g.InitialProrataAmount).HasPrecision(12, 2);
            entity.Property(g => g.StayStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(g => g.DepositRefundedAmount).HasPrecision(12, 2);
            entity.Property(g => g.DamageDeductionAmount).HasPrecision(12, 2);
            entity.Property(g => g.CheckoutNotes).HasMaxLength(1000);

            entity.HasIndex(g => new { g.PgOwnerId, g.PropertyId });
            entity.HasIndex(g => g.StayStatus);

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
            entity.Property(i => i.PaymentMethod).HasMaxLength(32);
            entity.Property(i => i.VerificationStatus).HasMaxLength(32);
            entity.Property(i => i.GatewayOrderId).HasMaxLength(150);
            entity.Property(i => i.CashfreePaymentSessionId).HasMaxLength(300);
            entity.Property(i => i.AcBillBreakdown).HasMaxLength(1000);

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
            entity.Property(pt => pt.PaymentMethod).HasMaxLength(32).IsRequired();
            entity.Property(pt => pt.VerificationStatus).HasMaxLength(32).IsRequired();
            entity.Property(pt => pt.ProofScreenshotUrl).HasMaxLength(1000);
            entity.Property(pt => pt.ScreenshotImageUrl).HasMaxLength(1000);
            entity.Property(pt => pt.ScreenshotContentType).HasMaxLength(64);
            entity.Property(pt => pt.UtrReference).HasMaxLength(120);
            entity.Property(pt => pt.GuestPhoneNormalized).HasMaxLength(15);
            entity.Property(pt => pt.ApprovalStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(pt => pt.RejectionReason).HasMaxLength(300);

            entity.HasIndex(pt => new { pt.PgOwnerId, pt.PropertyId });
            entity.HasIndex(pt => pt.ApprovalStatus);
            entity.HasIndex(pt => pt.VerificationStatus);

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

            entity.HasOne(pt => pt.ReviewedByUser)
                .WithMany()
                .HasForeignKey(pt => pt.ReviewedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureCommunicationLog(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CommunicationLog>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.GuestName).HasMaxLength(120);
            entity.Property(c => c.RecipientPhone).HasMaxLength(32);
            entity.Property(c => c.TemplateName).HasMaxLength(120);
            entity.Property(c => c.ExternalMessageId).HasMaxLength(120);
            entity.Property(c => c.ErrorMessage).HasMaxLength(500);
            entity.Property(c => c.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(c => c.Channel).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(c => c.MessageBody).HasMaxLength(2000).IsRequired();
            entity.Property(c => c.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

            entity.HasIndex(c => new { c.PgOwnerId, c.PropertyId });
            entity.HasIndex(c => c.ExternalMessageId);

            entity.HasOne(c => c.PgOwner)
                .WithMany()
                .HasForeignKey(c => c.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.Property)
                .WithMany(p => p.CommunicationLogs)
                .HasForeignKey(c => c.PropertyId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(c => c.Guest)
                .WithMany(u => u.CommunicationLogs)
                .HasForeignKey(c => c.GuestId)
                .IsRequired(false)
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
            entity.Property(op => op.PaymentMethod).HasMaxLength(32).IsRequired();
            entity.Property(op => op.VerificationStatus).HasMaxLength(32).IsRequired();
            entity.Property(op => op.ScreenshotImageUrl).HasMaxLength(1000);
            entity.Property(op => op.ScreenshotContentType).HasMaxLength(64);
            entity.Property(op => op.UtrReference).HasMaxLength(120);
            entity.Property(op => op.GuestPhoneNormalized).HasMaxLength(15);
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

    private static void ConfigurePropertyExpense(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PropertyExpense>(entity =>
        {
            entity.ToTable("PropertyExpenses");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Category).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(e => e.Amount).HasPrecision(12, 2);
            entity.Property(e => e.Notes).HasMaxLength(500);

            entity.HasIndex(e => new { e.PgOwnerId, e.PropertyId, e.ExpenseDate });

            entity.HasOne(e => e.PgOwner)
                .WithMany()
                .HasForeignKey(e => e.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.Property)
                .WithMany(p => p.PropertyExpenses)
                .HasForeignKey(e => e.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.RecordedByUser)
                .WithMany()
                .HasForeignKey(e => e.RecordedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureStaffSalaryPayment(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StaffSalaryPayment>(entity =>
        {
            entity.ToTable("StaffSalaryPayments");
            entity.HasKey(sp => sp.Id);
            entity.Property(sp => sp.Month).HasMaxLength(7).IsRequired();
            entity.Property(sp => sp.AmountPaid).HasPrecision(12, 2);
            entity.Property(sp => sp.PaymentMode).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(sp => sp.Notes).HasMaxLength(300);

            entity.HasIndex(sp => new { sp.PgOwnerId, sp.PropertyId, sp.Month });
            entity.HasIndex(sp => new { sp.StaffMemberId, sp.Month });

            entity.HasOne(sp => sp.PgOwner)
                .WithMany()
                .HasForeignKey(sp => sp.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(sp => sp.Property)
                .WithMany(p => p.StaffSalaryPayments)
                .HasForeignKey(sp => sp.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(sp => sp.StaffMember)
                .WithMany(s => s.SalaryPayments)
                .HasForeignKey(sp => sp.StaffMemberId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureElectricityReading(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ElectricityReading>(entity =>
        {
            entity.ToTable("ElectricityReadings");
            entity.HasKey(er => er.Id);
            entity.Property(er => er.BillingMonth).HasMaxLength(7).IsRequired();
            entity.Property(er => er.PreviousReading).HasPrecision(12, 2);
            entity.Property(er => er.CurrentReading).HasPrecision(12, 2);
            entity.Property(er => er.RatePerUnit).HasPrecision(12, 2);
            entity.Property(er => er.TotalBill).HasPrecision(12, 2);
            entity.Property(er => er.SplitPerTenant).HasPrecision(12, 2);

            entity.HasIndex(er => new { er.UnitId, er.BillingMonth }).IsUnique();
            entity.HasIndex(er => new { er.PgOwnerId, er.PropertyId, er.BillingMonth });

            entity.HasOne(er => er.PgOwner)
                .WithMany()
                .HasForeignKey(er => er.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(er => er.Property)
                .WithMany(p => p.ElectricityReadings)
                .HasForeignKey(er => er.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(er => er.Unit)
                .WithMany(u => u.ElectricityReadings)
                .HasForeignKey(er => er.UnitId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(er => er.RecordedByUser)
                .WithMany()
                .HasForeignKey(er => er.RecordedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureAcMeterReading(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AcMeterReading>(entity =>
        {
            entity.ToTable("AcMeterReadings");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.PreviousReading).HasPrecision(12, 2);
            entity.Property(r => r.CurrentReading).HasPrecision(12, 2);
            entity.Property(r => r.ConsumedUnits).HasPrecision(12, 2);
            entity.Property(r => r.RatePerUnit).HasPrecision(12, 2);
            entity.Property(r => r.TotalBillAmount).HasPrecision(12, 2);
            entity.Property(r => r.ReadingType).HasMaxLength(32).IsRequired();
            entity.Property(r => r.RecordedByUserName).HasMaxLength(150).IsRequired();

            entity.HasIndex(r => new { r.PgOwnerId, r.PropertyId, r.RoomId, r.ReadingDate });

            entity.HasOne(r => r.PgOwner)
                .WithMany()
                .HasForeignKey(r => r.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Property)
                .WithMany()
                .HasForeignKey(r => r.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Room)
                .WithMany(u => u.AcMeterReadings)
                .HasForeignKey(r => r.RoomId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureMaintenanceComplaint(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MaintenanceComplaint>(entity =>
        {
            entity.ToTable("MaintenanceComplaints");
            entity.HasKey(mc => mc.Id);
            entity.Property(mc => mc.Title).HasMaxLength(150).IsRequired();
            entity.Property(mc => mc.Description).HasMaxLength(2000).IsRequired();
            entity.Property(mc => mc.Category).HasMaxLength(50).IsRequired();
            entity.Property(mc => mc.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(mc => mc.ResolutionNotes).HasMaxLength(500);

            entity.HasIndex(mc => new { mc.PgOwnerId, mc.PropertyId, mc.Status });
            entity.HasIndex(mc => mc.GuestStayId);

            entity.HasOne(mc => mc.PgOwner)
                .WithMany()
                .HasForeignKey(mc => mc.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(mc => mc.Property)
                .WithMany(p => p.MaintenanceComplaints)
                .HasForeignKey(mc => mc.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(mc => mc.GuestStay)
                .WithMany(s => s.Complaints)
                .HasForeignKey(mc => mc.GuestStayId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureFoodMenu(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FoodMenu>(entity =>
        {
            entity.ToTable("FoodMenus");
            entity.HasKey(fm => fm.Id);
            entity.Property(fm => fm.DayOfWeek).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(fm => fm.Breakfast).HasMaxLength(300).IsRequired();
            entity.Property(fm => fm.Lunch).HasMaxLength(300).IsRequired();
            entity.Property(fm => fm.Dinner).HasMaxLength(300).IsRequired();

            entity.HasIndex(fm => new { fm.PropertyId, fm.DayOfWeek }).IsUnique();
            entity.HasIndex(fm => new { fm.PgOwnerId, fm.PropertyId });

            entity.HasOne(fm => fm.PgOwner)
                .WithMany()
                .HasForeignKey(fm => fm.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(fm => fm.Property)
                .WithMany(p => p.FoodMenus)
                .HasForeignKey(fm => fm.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigurePropertyNotice(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PropertyNotice>(entity =>
        {
            entity.ToTable("PropertyNotices");
            entity.HasKey(pn => pn.Id);
            entity.Property(pn => pn.Title).HasMaxLength(200).IsRequired();
            entity.Property(pn => pn.Content).HasMaxLength(2000).IsRequired();

            entity.HasIndex(pn => new { pn.PgOwnerId, pn.PropertyId, pn.CreatedAt });

            entity.HasOne(pn => pn.PgOwner)
                .WithMany()
                .HasForeignKey(pn => pn.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pn => pn.Property)
                .WithMany(p => p.PropertyNotices)
                .HasForeignKey(pn => pn.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(pn => pn.CreatedByUser)
                .WithMany()
                .HasForeignKey(pn => pn.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureGuestOnboardingInvite(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GuestOnboardingInvite>(entity =>
        {
            entity.ToTable("GuestOnboardingInvites");
            entity.HasKey(i => i.Id);
            entity.Property(i => i.GuestName).HasMaxLength(150).IsRequired();
            entity.Property(i => i.WhatsAppNumber).HasMaxLength(20).IsRequired();
            entity.Property(i => i.GuestEmail).HasMaxLength(200);
            entity.Property(i => i.AgreedMonthlyRent).HasPrecision(12, 2);
            entity.Property(i => i.SecurityDepositAmount).HasPrecision(12, 2);
            entity.Property(i => i.InitialPaymentOption).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(i => i.BillingCycleType).HasMaxLength(30).IsRequired().HasDefaultValue("Anniversary");
            entity.Property(i => i.InitialProrataAmount).HasPrecision(12, 2);
            entity.Property(i => i.OnboardingToken).HasMaxLength(128);
            entity.Property(i => i.TokenHash).HasMaxLength(64).IsRequired();
            entity.Property(i => i.OnboardingStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(i => i.OtpCodeHash).HasMaxLength(64);
            entity.Property(i => i.GatewayOrderId).HasMaxLength(150);
            entity.Property(i => i.CheckoutPaymentUrl).HasMaxLength(500);
            entity.Property(i => i.PaymentReceivedAmount).HasPrecision(12, 2);
            entity.Property(i => i.RefundReason).HasMaxLength(500);

            entity.HasIndex(i => i.TokenHash).IsUnique();
            entity.HasIndex(i => i.OnboardingToken);
            entity.HasIndex(i => i.GatewayOrderId);
            entity.HasIndex(i => new { i.PgOwnerId, i.PropertyId, i.OnboardingStatus });
            entity.HasIndex(i => i.BedId)
                .IsUnique()
                .HasFilter("\"OnboardingStatus\" IN ('LinkSent', 'Opened', 'DetailsSubmitted', 'Paid')");

            entity.HasOne(i => i.PgOwner)
                .WithMany()
                .HasForeignKey(i => i.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Property)
                .WithMany()
                .HasForeignKey(i => i.PropertyId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Unit)
                .WithMany()
                .HasForeignKey(i => i.UnitId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.Bed)
                .WithMany()
                .HasForeignKey(i => i.BedId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.GuestStay)
                .WithMany()
                .HasForeignKey(i => i.GuestStayId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(i => i.InitialInvoice)
                .WithMany()
                .HasForeignKey(i => i.InitialInvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureBillingRule(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BillingRule>(entity =>
        {
            entity.ToTable("BillingRules");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.RuleType).HasMaxLength(30).IsRequired();
            entity.Property(r => r.RentDeltaAmount).HasPrecision(12, 2);
            entity.Property(r => r.EffectiveMonth).HasMaxLength(7);
            entity.Property(r => r.LateFeeType).HasMaxLength(20);
            entity.Property(r => r.LateFeeAmount).HasPrecision(12, 2);
            entity.Property(r => r.MaxLateFeeCap).HasPrecision(12, 2);
            entity.Property(r => r.Note).HasMaxLength(500);

            entity.HasIndex(r => new { r.PropertyId, r.RoomId, r.RuleType, r.IsActive });

            entity.HasOne(r => r.PgOwner)
                .WithMany()
                .HasForeignKey(r => r.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Property)
                .WithMany()
                .HasForeignKey(r => r.PropertyId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.Room)
                .WithMany()
                .HasForeignKey(r => r.RoomId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigurePropertyPaymentSettings(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PropertyPaymentSettings>(entity =>
        {
            entity.ToTable("PropertyPaymentSettings");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.DepositRefundPolicy).HasMaxLength(32).IsRequired();
            entity.Property(s => s.DepositPolicyNote).HasMaxLength(500);
            entity.Property(s => s.UpiId).HasMaxLength(120);
            entity.Property(s => s.UpiMobileNumber).HasMaxLength(20);
            entity.Property(s => s.BankAccountHolderName).HasMaxLength(150);
            entity.Property(s => s.UpiQrImageUrl).HasMaxLength(1000);
            entity.Property(s => s.UpiQrContentType).HasMaxLength(64);
            entity.Property(s => s.AcElectricityRatePerUnit).HasPrecision(12, 2);

            entity.HasIndex(s => s.PropertyId).IsUnique();
            entity.HasIndex(s => new { s.PgOwnerId, s.PropertyId });

            entity.HasOne(s => s.PgOwner)
                .WithMany()
                .HasForeignKey(s => s.PgOwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Property)
                .WithOne(p => p.PaymentSettings)
                .HasForeignKey<PropertyPaymentSettings>(s => s.PropertyId)
                .OnDelete(DeleteBehavior.Cascade);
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
