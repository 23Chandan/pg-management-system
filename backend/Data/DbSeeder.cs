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

        if (await db.Users.IgnoreQueryFilters().AnyAsync())
        {
            return;
        }

        logger.LogInformation("Seeding initial PG Management data...");

        await using var transaction = await db.Database.BeginTransactionAsync();

        var now = DateTime.UtcNow;

        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var superAdminPassword = configuration["SUPERADMIN_INITIAL_PASSWORD"];
        var demoOwnerPassword = configuration["DEMO_OWNER_INITIAL_PASSWORD"];
        var demoManagerPassword = configuration["DEMO_MANAGER_INITIAL_PASSWORD"];
        if (string.IsNullOrWhiteSpace(superAdminPassword) ||
            string.IsNullOrWhiteSpace(demoOwnerPassword) ||
            string.IsNullOrWhiteSpace(demoManagerPassword))
        {
            throw new InvalidOperationException("Initial seed passwords are required. Configure SUPERADMIN_INITIAL_PASSWORD, DEMO_OWNER_INITIAL_PASSWORD, and DEMO_MANAGER_INITIAL_PASSWORD using User Secrets or a deployment secret manager before first startup.");
        }

        // 1. SuperAdmin
        var superAdmin = new User
        {
            FullName = "Platform Super Admin",
            Email = "superadmin@pgms.local",
            Phone = "+919000000001",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(superAdminPassword),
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
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(demoOwnerPassword),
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
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(demoManagerPassword),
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

        // 5. 3 Rooms with 6 Beds (1 + 2 + 3 = 6 beds)
        var room101 = new Room
        {
            PgOwnerId = demoOwner.Id,
            PropertyId = demoProperty.Id,
            RoomNumber = "101",
            Floor = 1,
            SharingType = "Single",
            BaseRent = 14000m,
            SecurityDeposit = 28000m
        };

        var room102 = new Room
        {
            PgOwnerId = demoOwner.Id,
            PropertyId = demoProperty.Id,
            RoomNumber = "102",
            Floor = 1,
            SharingType = "Double",
            BaseRent = 9500m,
            SecurityDeposit = 19000m
        };

        var room201 = new Room
        {
            PgOwnerId = demoOwner.Id,
            PropertyId = demoProperty.Id,
            RoomNumber = "201",
            Floor = 2,
            SharingType = "Triple",
            BaseRent = 7500m,
            SecurityDeposit = 15000m
        };

        db.Rooms.AddRange(room101, room102, room201);
        await db.SaveChangesAsync();

        var beds = new List<Bed>
        {
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, RoomId = room101.Id, BedLabel = "101-A", Status = BedStatus.Available },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, RoomId = room102.Id, BedLabel = "102-A", Status = BedStatus.Available },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, RoomId = room102.Id, BedLabel = "102-B", Status = BedStatus.Available },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, RoomId = room201.Id, BedLabel = "201-A", Status = BedStatus.Available },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, RoomId = room201.Id, BedLabel = "201-B", Status = BedStatus.Available },
            new() { PgOwnerId = demoOwner.Id, PropertyId = demoProperty.Id, RoomId = room201.Id, BedLabel = "201-C", Status = BedStatus.Available }
        };

        db.Beds.AddRange(beds);
        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        logger.LogInformation("Seeded 1 SuperAdmin, 1 PgOwner, 1 PgProperty, 1 PgManager, 3 Rooms, and 6 Beds.");
    }
}
