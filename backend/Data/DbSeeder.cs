using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        var db = serviceProvider.GetRequiredService<AppDbContext>();
        var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");
        var env = serviceProvider.GetRequiredService<IHostEnvironment>();
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();

        await db.Database.MigrateAsync();

        // Backfill missing PropertyCode for any pre-existing properties
        var propsMissingCode = await db.PgProperties
            .IgnoreQueryFilters()
            .Where(p => p.PropertyCode == "")
            .ToListAsync();
        if (propsMissingCode.Count > 0)
        {
            foreach (var p in propsMissingCode)
            {
                p.PropertyCode = $"PG-{p.Id:D4}";
            }
            await db.SaveChangesAsync();
        }

        if (!env.IsDevelopment())
        {
            await SeedBootstrapSuperAdminIfConfiguredAsync(db, configuration, logger);
            await SeedDemoAccountsIfMissingAsync(db, logger);
            return;
        }

        if (await db.Users.IgnoreQueryFilters().AnyAsync())
        {
            await SeedDemoAccountsIfMissingAsync(db, logger);
            return;
        }

        logger.LogInformation("Seeding initial PG Management data...");

        await using var transaction = await db.Database.BeginTransactionAsync();

        var now = DateTime.UtcNow;

        // 1. SuperAdmin
        var superAdmin = new User
        {
            FullName = "Platform Super Admin",
            Email = "superadmin@pgms.local",
            Phone = "+919000000001",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
            Role = UserRole.SuperAdmin,
            ParentOwnerId = null,
            PropertyId = null,
            IsActive = true,
            CreatedAt = now
        };

        // 2. Demo PgOwner
        var demoOwner = new User
        {
            FullName = "Demo PG Owner",
            Email = "owner@demo.local",
            Phone = "+919000000002",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Owner@123"),
            Role = UserRole.PgOwner,
            ParentOwnerId = null,
            PropertyId = null,
            IsActive = true,
            CreatedAt = now
        };

        db.Users.AddRange(superAdmin, demoOwner);
        await db.SaveChangesAsync();

        // 3. Demo Property
        var demoProperty = new PgProperty
        {
            OwnerId = demoOwner.Id,
            PropertyCode = "SUNRISE-PG",
            Name = "Sunrise Co-Living PG",
            PgType = "Co-living",
            Address = "42, 4th Cross, Koramangala 6th Block",
            City = "Bengaluru",
            Gstin = "29ABCDE1234F1Z5",
            CreatedAt = now
        };

        db.PgProperties.Add(demoProperty);
        await db.SaveChangesAsync();

        // 4. Demo PgManager & Assignment
        var demoManager = new User
        {
            FullName = "Demo PG Manager",
            Email = "manager@demo.local",
            Phone = "+919000000003",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager@123"),
            Role = UserRole.PgManager,
            ParentOwnerId = demoOwner.Id,
            PropertyId = null,
            IsActive = true,
            CreatedAt = now
        };

        db.Users.Add(demoManager);
        await db.SaveChangesAsync();

        db.ManagerAssignments.Add(new ManagerAssignment
        {
            PgOwnerId = demoOwner.Id,
            ManagerId = demoManager.Id,
            PropertyId = demoProperty.Id,
            AssignedAt = now
        });

        // 5. Floors, Units, and 6 Beds (1 + 2 + 3 = 6 beds)
        var floor1 = new Floor { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, Level = 1, Label = "Floor 1" };
        var floor2 = new Floor { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, Level = 2, Label = "Floor 2" };
        db.Floors.AddRange(floor1, floor2);
        await db.SaveChangesAsync();

        var room101 = new Unit
        {
            PgOwnerId = demoOwner.Id,
            PropertyId = demoProperty.Id,
            FloorId = floor1.Id,
            Type = UnitType.Room,
            Name = "101",
            HasBeds = true,
            SecurityDeposit = 28000m
        };

        var room102 = new Unit
        {
            PgOwnerId = demoOwner.Id,
            PropertyId = demoProperty.Id,
            FloorId = floor1.Id,
            Type = UnitType.Room,
            Name = "102",
            HasBeds = true,
            SecurityDeposit = 19000m
        };

        var room201 = new Unit
        {
            PgOwnerId = demoOwner.Id,
            PropertyId = demoProperty.Id,
            FloorId = floor2.Id,
            Type = UnitType.Room,
            Name = "201",
            HasBeds = true,
            SecurityDeposit = 15000m
        };

        db.Units.AddRange(room101, room102, room201);
        await db.SaveChangesAsync();

        var beds = new List<Bed>
        {
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room101.Id, BedLabel = "A", MonthlyRent = 14000m, Status = BedStatus.Vacant },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room102.Id, BedLabel = "A", MonthlyRent = 9500m, Status = BedStatus.Vacant },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room102.Id, BedLabel = "B", MonthlyRent = 9500m, Status = BedStatus.Vacant },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room201.Id, BedLabel = "A", MonthlyRent = 7500m, Status = BedStatus.Vacant },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room201.Id, BedLabel = "B", MonthlyRent = 7500m, Status = BedStatus.Vacant },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room201.Id, BedLabel = "C", MonthlyRent = 7500m, Status = BedStatus.Vacant }
        };

        db.Beds.AddRange(beds);
        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        logger.LogInformation("Seeded 1 SuperAdmin, 1 PgOwner, 1 PgProperty, 1 PgManager, 2 Floors, 3 Units, and 6 Beds.");
    }

    private static async Task SeedBootstrapSuperAdminIfConfiguredAsync(
        AppDbContext db,
        IConfiguration configuration,
        ILogger logger)
    {
        var bootstrapEmail = configuration["BOOTSTRAP_SUPERADMIN_EMAIL"]?.Trim().ToLowerInvariant();
        var bootstrapPassword = configuration["BOOTSTRAP_SUPERADMIN_PASSWORD"];

        if (string.IsNullOrWhiteSpace(bootstrapEmail) || string.IsNullOrWhiteSpace(bootstrapPassword))
        {
            var hasSuperAdmin = await db.Users
                .IgnoreQueryFilters()
                .AnyAsync(u => u.Role == UserRole.SuperAdmin);
            if (!hasSuperAdmin)
            {
                logger.LogWarning(
                    "No SuperAdmin exists and BOOTSTRAP_SUPERADMIN_EMAIL / BOOTSTRAP_SUPERADMIN_PASSWORD are not set. Skipping demo seeding.");
            }
            return;
        }

        var existing = await db.Users
            .IgnoreQueryFilters()
            .AnyAsync(u => u.Role == UserRole.SuperAdmin ||
                           (u.Email != null && u.Email.ToLower() == bootstrapEmail));

        if (existing)
        {
            return;
        }

        var fullName = configuration["BOOTSTRAP_SUPERADMIN_NAME"]?.Trim();
        var phone = configuration["BOOTSTRAP_SUPERADMIN_PHONE"]?.Trim();

        db.Users.Add(new User
        {
            FullName = string.IsNullOrWhiteSpace(fullName) ? "Platform Super Admin" : fullName,
            Email = bootstrapEmail,
            Phone = string.IsNullOrWhiteSpace(phone) ? "+919000000001" : phone,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(bootstrapPassword),
            Role = UserRole.SuperAdmin,
            ParentOwnerId = null,
            PropertyId = null,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync();
        logger.LogInformation("Created bootstrap SuperAdmin account ({Email}).", bootstrapEmail);
    }

    private static async Task SeedDemoAccountsIfMissingAsync(AppDbContext db, ILogger logger)
    {
        var now = DateTime.UtcNow;

        var demoOwner = await db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == "owner@demo.local");

        if (demoOwner is null)
        {
            demoOwner = new User
            {
                FullName = "Demo PG Owner",
                Email = "owner@demo.local",
                Phone = "+919000000002",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Owner@123"),
                Role = UserRole.PgOwner,
                ParentOwnerId = null,
                PropertyId = null,
                IsActive = true,
                CreatedAt = now
            };
            db.Users.Add(demoOwner);
            await db.SaveChangesAsync();
            logger.LogInformation("Seeded Demo PG Owner account (owner@demo.local).");
        }

        var demoProperty = await db.PgProperties
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.OwnerId == demoOwner.Id);

        if (demoProperty is null)
        {
            demoProperty = new PgProperty
            {
                OwnerId = demoOwner.Id,
                PropertyCode = "SUNRISE-PG",
                Name = "Sunrise Co-Living PG",
                PgType = "Co-living",
                Address = "42, 4th Cross, Navrangpura, Ahmedabad, Gujarat - 380009",
                City = "Ahmedabad",
                Gstin = "29ABCDE1234F1Z5",
                CreatedAt = now
            };
            db.PgProperties.Add(demoProperty);
            await db.SaveChangesAsync();

            var floor1 = new Floor { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, Level = 1, Label = "Floor 1" };
            db.Floors.Add(floor1);
            await db.SaveChangesAsync();

            var room101 = new Unit
            {
                PgOwnerId = demoOwner.Id,
                PropertyId = demoProperty.Id,
                FloorId = floor1.Id,
                Type = UnitType.Room,
                Name = "Room 101",
                HasBeds = true,
                SecurityDeposit = 9500m
            };
            db.Units.Add(room101);
            await db.SaveChangesAsync();

            db.Beds.AddRange(
                new Bed { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room101.Id, BedLabel = "A", MonthlyRent = 9500m, Status = BedStatus.Vacant },
                new Bed { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, UnitId = room101.Id, BedLabel = "B", MonthlyRent = 9500m, Status = BedStatus.Vacant }
            );
            await db.SaveChangesAsync();
        }

        var demoManager = await db.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == "manager@demo.local");

        if (demoManager is null)
        {
            demoManager = new User
            {
                FullName = "Demo PG Manager",
                Email = "manager@demo.local",
                Phone = "+919000000003",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Manager@123"),
                Role = UserRole.PgManager,
                ParentOwnerId = demoOwner.Id,
                PropertyId = null,
                IsActive = true,
                CreatedAt = now
            };
            db.Users.Add(demoManager);
            await db.SaveChangesAsync();

            db.ManagerAssignments.Add(new ManagerAssignment
            {
                PgOwnerId = demoOwner.Id,
                ManagerId = demoManager.Id,
                PropertyId = demoProperty.Id,
                AssignedAt = now
            });
            await db.SaveChangesAsync();
            logger.LogInformation("Seeded Demo PG Manager account (manager@demo.local).");
        }
    }
}
