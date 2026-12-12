using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Controllers;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;
using Xunit;

namespace PgManagement.Api.Tests;

public class PropertySetupTests
{
    private sealed class TestTenantContext : ITenantContext
    {
        public bool IsAuthenticated { get; set; } = true;
        public int? CurrentUserId { get; set; }
        public UserRole? CurrentRole { get; set; } = UserRole.PgOwner;
        public int? EffectiveOwnerId { get; set; }
        public bool IsSuperAdmin => CurrentRole == UserRole.SuperAdmin;
        public bool RestrictToAssignedProperties { get; set; } = false;
        public List<int> AssignedPropertyIds { get; set; } = new();
    }

    private sealed class TestFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        public DbContextOptions<AppDbContext> DbOptions { get; }
        public TestTenantContext Tenant { get; } = new();
        public User OwnerA { get; private set; } = null!;
        public User OwnerB { get; private set; } = null!;

        public TestFixture()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();
            DbOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;
        }

        public async Task InitializeAsync()
        {
            Tenant.IsAuthenticated = false;
            await using var db = new AppDbContext(DbOptions, Tenant);
            await db.Database.EnsureCreatedAsync();

            OwnerA = new User
            {
                FullName = "Owner Alpha",
                Email = "owner.a@test.local",
                Phone = "+919000000011",
                PasswordHash = "hash",
                Role = UserRole.PgOwner,
                IsActive = true
            };
            OwnerB = new User
            {
                FullName = "Owner Beta",
                Email = "owner.b@test.local",
                Phone = "+919000000022",
                PasswordHash = "hash",
                Role = UserRole.PgOwner,
                IsActive = true
            };
            db.Users.AddRange(OwnerA, OwnerB);
            await db.SaveChangesAsync();

            Tenant.IsAuthenticated = true;
            ActAs(OwnerA);
        }

        public void ActAs(User owner)
        {
            Tenant.CurrentUserId = owner.Id;
            Tenant.EffectiveOwnerId = owner.Id;
            Tenant.CurrentRole = UserRole.PgOwner;
        }

        public AppDbContext CreateDb() => new(DbOptions, Tenant);
        public PropertySecretProtector CreateProtector() => new(new EphemeralDataProtectionProvider());

        public async ValueTask DisposeAsync() => await _connection.DisposeAsync();
    }

    [Fact]
    public async Task OccupiedBedRule_BlocksReducingBeds_DeletingUnit_AndDeletingFloor_WithBedLabel()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();

        await using var db = fx.CreateDb();
        var setup = new PropertySetupService(db, fx.Tenant);
        var propsCtrl = new PropertiesController(db, fx.Tenant, setup, fx.CreateProtector());

        var propRes = await propsCtrl.CreateProperty(
            new CreatePropertyRequest("Alpha Boys PG", "12 MG Road", "Bengaluru", "Boys", AmenityIds: [1, 7], CustomAmenities: ["Biometric Gate"]),
            CancellationToken.None);
        var prop = Assert.IsType<PropertySummaryDto>(Assert.IsType<CreatedAtActionResult>(propRes.Result).Value);

        var floor = (await setup.CreateFloorAsync(prop.Id, new CreateFloorRequest(1))).Data!;
        var unit = (await setup.CreateUnitAsync(floor.Id, new UpsertUnitRequest(
            UnitType.Room, "101", HasBeds: true, BedCount: 3, DefaultRent: 9000m, IsAc: true, HasAttachedBathroom: true, HasBalcony: true))).Data!;

        // Mark Bed C as Occupied
        var bedC = await db.Beds.FirstAsync(b => b.UnitId == unit.Id && b.BedLabel == "C");
        bedC.Status = BedStatus.Occupied;
        await db.SaveChangesAsync();

        // 1. Block reducing bed count from 3 to 2 (removes Bed C)
        var reduceResult = await setup.UpdateUnitAsync(unit.Id, new UpsertUnitRequest(
            UnitType.Room, "101", HasBeds: true, BedCount: 2, DefaultRent: 9000m));
        Assert.False(reduceResult.Success);
        Assert.Equal(StatusCodes.Status409Conflict, reduceResult.StatusCode);
        Assert.Contains("Bed C", reduceResult.ErrorMessage);
        Assert.Contains("OCCUPIED", reduceResult.ErrorMessage);

        // 2. Block disabling rentable beds when Bed C is Occupied
        var disableBedsResult = await setup.UpdateUnitAsync(unit.Id, new UpsertUnitRequest(
            UnitType.Room, "101", HasBeds: false, BedCount: 0));
        Assert.False(disableBedsResult.Success);
        Assert.Equal(StatusCodes.Status409Conflict, disableBedsResult.StatusCode);
        Assert.Contains("Bed C", disableBedsResult.ErrorMessage);

        // 3. Block deleting unit when Bed C is Occupied
        var delUnitResult = await setup.DeleteUnitAsync(unit.Id);
        Assert.False(delUnitResult.Success);
        Assert.Equal(StatusCodes.Status409Conflict, delUnitResult.StatusCode);
        Assert.Contains("Bed C", delUnitResult.ErrorMessage);

        // 4. Block deleting floor when Bed C is Occupied
        var delFloorResult = await setup.DeleteFloorAsync(floor.Id);
        Assert.False(delFloorResult.Success);
        Assert.Equal(StatusCodes.Status409Conflict, delFloorResult.StatusCode);
        Assert.Contains("101-C", delFloorResult.ErrorMessage);

        // 5. Once Bed C becomes Vacant, reducing and deleting succeed
        bedC.Status = BedStatus.Vacant;
        await db.SaveChangesAsync();

        var okReduce = await setup.UpdateUnitAsync(unit.Id, new UpsertUnitRequest(
            UnitType.Room, "101", HasBeds: true, BedCount: 2, DefaultRent: 9500m));
        Assert.True(okReduce.Success);
        Assert.Equal(2, okReduce.Data!.BedCount);
        Assert.Equal("Double", okReduce.Data.SharingLabel);

        var okDelFloor = await setup.DeleteFloorAsync(floor.Id);
        Assert.True(okDelFloor.Success);
    }

    [Fact]
    public async Task OwnerIsolation_PreventsReadingOrModifyingAnotherOwnersPropertyFloorsUnits()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();

        // Owner A creates property, custom amenity, floor, and unit
        fx.ActAs(fx.OwnerA);
        int propAId, floorAId, unitAId, bedAId, customAmenityId;
        await using (var dbA = fx.CreateDb())
        {
            var setupA = new PropertySetupService(dbA, fx.Tenant);
            var propsCtrlA = new PropertiesController(dbA, fx.Tenant, setupA, fx.CreateProtector());
            var created = await propsCtrlA.CreateProperty(
                new CreatePropertyRequest("Owner A PG", "Addr A", "Bengaluru", "Girls", AmenityIds: [1], CustomAmenities: ["Private Terrace"]),
                CancellationToken.None);
            var propA = Assert.IsType<PropertySummaryDto>(Assert.IsType<CreatedAtActionResult>(created.Result).Value);
            propAId = propA.Id;
            customAmenityId = propA.Amenities!.Single(a => !a.IsPredefined).Id;

            var floorA = (await setupA.CreateFloorAsync(propAId, new CreateFloorRequest(0))).Data!;
            floorAId = floorA.Id;
            var unitA = (await setupA.CreateUnitAsync(floorAId, new UpsertUnitRequest(
                UnitType.Room, "G01", HasBeds: true, BedCount: 2, DefaultRent: 8000m))).Data!;
            unitAId = unitA.Id;
            bedAId = unitA.Beds[0].Id;
        }

        // Switch to Owner B in a fresh DbContext
        fx.ActAs(fx.OwnerB);
        await using (var dbB = fx.CreateDb())
        {
            var setupB = new PropertySetupService(dbB, fx.Tenant);
            var propsCtrlB = new PropertiesController(dbB, fx.Tenant, setupB, fx.CreateProtector());
            var bedsCtrlB = new BedsController(dbB, fx.Tenant);

            // Cannot list or fetch Owner A's property
            var listRes = Assert.IsType<OkObjectResult>(await propsCtrlB.GetProperties().ContinueWith(t => t.Result.Result));
            Assert.Empty(Assert.IsAssignableFrom<List<PropertySummaryDto>>(listRes.Value));
            Assert.IsType<NotFoundObjectResult>((await propsCtrlB.GetProperty(propAId)).Result);
            Assert.IsType<NotFoundObjectResult>((await propsCtrlB.UpdateProperty(propAId, new UpdatePropertyRequest("Hacked", "X"), CancellationToken.None)).Result);

            // Cannot read or mutate Owner A's floors, units, or beds
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.GetPropertyLayoutAsync(propAId)).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.CreateFloorAsync(propAId, new CreateFloorRequest(1))).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.UpdateFloorAsync(floorAId, new UpdateFloorRequest(0, "Hacked"))).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.CopyFloorAsync(floorAId, new CopyFloorRequest(2))).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.DeleteFloorAsync(floorAId)).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.CreateUnitAsync(floorAId, new UpsertUnitRequest(UnitType.Room, "G02", true, 1, 5000m))).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.UpdateUnitAsync(unitAId, new UpsertUnitRequest(UnitType.Room, "Hacked", true, 1, 5000m))).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.DuplicateUnitAsync(unitAId, null)).StatusCode);
            Assert.Equal(StatusCodes.Status404NotFound, (await setupB.DeleteUnitAsync(unitAId)).StatusCode);
            Assert.IsType<NotFoundObjectResult>((await bedsCtrlB.UpdateBedStatus(bedAId, new UpdateBedStatusRequest(BedStatus.Maintenance))).Result);

            // Owner B cannot attach Owner A's private custom amenity by ID
            var propBRes = await propsCtrlB.CreateProperty(
                new CreatePropertyRequest("Owner B PG", "Addr B", "Pune", "Boys", AmenityIds: [1, customAmenityId]),
                CancellationToken.None);
            var propB = Assert.IsType<PropertySummaryDto>(Assert.IsType<CreatedAtActionResult>(propBRes.Result).Value);
            Assert.Single(propB.Amenities!);
            Assert.Equal(1, propB.Amenities![0].Id);
        }
    }

    [Fact]
    public async Task DuplicateRoomNames_BlockedWithinSameProperty_AllowedAcrossDifferentProperties()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();

        await using var db = fx.CreateDb();
        var setup = new PropertySetupService(db, fx.Tenant);
        var propsCtrl = new PropertiesController(db, fx.Tenant, setup, fx.CreateProtector());

        var prop1 = Assert.IsType<PropertySummaryDto>(Assert.IsType<CreatedAtActionResult>(
            (await propsCtrl.CreateProperty(new CreatePropertyRequest("PG One", "Addr 1", "City", "Co-living"), CancellationToken.None)).Result).Value);
        var prop2 = Assert.IsType<PropertySummaryDto>(Assert.IsType<CreatedAtActionResult>(
            (await propsCtrl.CreateProperty(new CreatePropertyRequest("PG Two", "Addr 2", "City", "Co-living"), CancellationToken.None)).Result).Value);

        var f1Floor0 = (await setup.CreateFloorAsync(prop1.Id, new CreateFloorRequest(0))).Data!;
        var f1Floor1 = (await setup.CreateFloorAsync(prop1.Id, new CreateFloorRequest(1))).Data!;
        var f2Floor0 = (await setup.CreateFloorAsync(prop2.Id, new CreateFloorRequest(0))).Data!;

        var room101 = await setup.CreateUnitAsync(f1Floor0.Id, new UpsertUnitRequest(UnitType.Room, "101", true, 2, 8000m));
        Assert.True(room101.Success);

        // Duplicate on different floor of same property (case-insensitive) -> 409 Conflict
        var dupOtherFloor = await setup.CreateUnitAsync(f1Floor1.Id, new UpsertUnitRequest(UnitType.Room, " 101 ", true, 2, 8000m));
        Assert.False(dupOtherFloor.Success);
        Assert.Equal(StatusCodes.Status409Conflict, dupOtherFloor.StatusCode);

        // Bulk add overlapping with "101" -> 409 Conflict and atomic rollback (102 shouldn't be created)
        var dupBulk = await setup.BulkCreateUnitsAsync(f1Floor1.Id, new BulkCreateUnitsRequest(UnitType.Room, null, 100, 103, true, 2, 8000m));
        Assert.False(dupBulk.Success);
        Assert.Equal(StatusCodes.Status409Conflict, dupBulk.StatusCode);
        Assert.False(await db.Units.AnyAsync(u => u.PropertyId == prop1.Id && u.Name == "102"));

        // Renaming another unit to "101" -> 409 Conflict
        var room102 = (await setup.CreateUnitAsync(f1Floor1.Id, new UpsertUnitRequest(UnitType.Room, "102", true, 2, 8000m))).Data!;
        var dupRename = await setup.UpdateUnitAsync(room102.Id, new UpsertUnitRequest(UnitType.Room, "101", true, 2, 8000m));
        Assert.False(dupRename.Success);
        Assert.Equal(StatusCodes.Status409Conflict, dupRename.StatusCode);

        // Same name "101" in a DIFFERENT property succeeds
        var prop2Room101 = await setup.CreateUnitAsync(f2Floor0.Id, new UpsertUnitRequest(UnitType.Room, "101", true, 2, 8000m));
        Assert.True(prop2Room101.Success);
    }

    [Fact]
    public async Task EndToEndSetup_FourFloors_MixedSharingRooms_HallWithBeds_AndCommonAreaHall()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();

        await using var db = fx.CreateDb();
        var setup = new PropertySetupService(db, fx.Tenant);
        var propsCtrl = new PropertiesController(db, fx.Tenant, setup, fx.CreateProtector());

        var propRes = await propsCtrl.CreateProperty(
            new CreatePropertyRequest(
                "Grand Co-Living",
                "100 Feet Road, Indiranagar",
                "Bengaluru",
                "Co-living",
                AmenityIds: [1, 2, 7, 15],
                CustomAmenities: ["Study Pod"]),
            CancellationToken.None);
        var prop = Assert.IsType<PropertySummaryDto>(Assert.IsType<CreatedAtActionResult>(propRes.Result).Value);
        Assert.Equal("Co-living", prop.PgType);
        Assert.Equal(5, prop.Amenities!.Count);

        // 4 floors: Ground (0), Floor 1 (1), Floor 2 (2), Floor 3 (3)
        var ground = (await setup.CreateFloorAsync(prop.Id, new CreateFloorRequest(0))).Data!;
        var f1 = (await setup.CreateFloorAsync(prop.Id, new CreateFloorRequest(1))).Data!;
        var f2 = (await setup.CreateFloorAsync(prop.Id, new CreateFloorRequest(2))).Data!;
        var f3 = (await setup.CreateFloorAsync(prop.Id, new CreateFloorRequest(3))).Data!;
        Assert.Equal("Ground", ground.Label);
        Assert.Equal("Floor 1", f1.Label);

        // Ground: Hall without beds (Common Area) + Hall with 5 beds (5-Sharing)
        var diningHall = (await setup.CreateUnitAsync(ground.Id, new UpsertUnitRequest(
            UnitType.Hall, "Dining Hall", HasBeds: false, BedCount: 0, IsAc: true))).Data!;
        Assert.False(diningHall.HasBeds);
        Assert.Equal(0, diningHall.BedCount);
        Assert.Equal("Common Area", diningHall.SharingLabel);

        var dormHall = (await setup.CreateUnitAsync(ground.Id, new UpsertUnitRequest(
            UnitType.Hall, "Dorm Hall", HasBeds: true, BedCount: 5, DefaultRent: 6500m,
            BedRentOverrides: new Dictionary<string, decimal> { ["A"] = 7000m }))).Data!;
        Assert.True(dormHall.HasBeds);
        Assert.Equal(5, dormHall.BedCount);
        Assert.Equal("5-Sharing", dormHall.SharingLabel);
        Assert.Equal(6500m, dormHall.MinRent);
        Assert.Equal(7000m, dormHall.MaxRent);

        // Mixed rooms of 2, 3, 4, 5 beds across Floors 1, 2, 3
        var r101 = (await setup.CreateUnitAsync(f1.Id, new UpsertUnitRequest(UnitType.Room, "101", true, 2, 9500m, IsAc: true, HasAttachedBathroom: true))).Data!;
        var r102 = (await setup.CreateUnitAsync(f1.Id, new UpsertUnitRequest(UnitType.Room, "102", true, 3, 8000m))).Data!;
        var r201 = (await setup.CreateUnitAsync(f2.Id, new UpsertUnitRequest(UnitType.Room, "201", true, 4, 7000m, HasBalcony: true))).Data!;
        var r301 = (await setup.CreateUnitAsync(f3.Id, new UpsertUnitRequest(UnitType.Room, "301", true, 5, 6000m))).Data!;

        Assert.Equal("Double", r101.SharingLabel);
        Assert.Equal("Triple", r102.SharingLabel);
        Assert.Equal("4-Sharing", r201.SharingLabel);
        Assert.Equal("5-Sharing", r301.SharingLabel);

        // Rent must be positive
        var invalidRent = await setup.CreateUnitAsync(f3.Id, new UpsertUnitRequest(UnitType.Room, "302", true, 2, 0m));
        Assert.False(invalidRent.Success);
        Assert.Equal(StatusCodes.Status400BadRequest, invalidRent.StatusCode);

        var layout = (await setup.GetPropertyLayoutAsync(prop.Id)).Data!;
        Assert.Equal(4, layout.FloorCount);
        Assert.Equal(6, layout.UnitCount);
        Assert.Equal(19, layout.TotalBeds); // 0 + 5 + 2 + 3 + 4 + 5 = 19
    }
}
