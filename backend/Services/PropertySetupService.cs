using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;

namespace PgManagement.Api.Services;

public record ServiceResult<T>(bool Success, int StatusCode, string? ErrorMessage, T? Data)
{
    public static ServiceResult<T> Ok(T data, int statusCode = StatusCodes.Status200OK) =>
        new(true, statusCode, null, data);

    public static ServiceResult<T> Fail(int statusCode, string message) =>
        new(false, statusCode, message, default);
}

public interface IPropertySetupService
{
    Task<List<AmenityDto>> GetAmenityCatalogAsync(int? ownerId = null, CancellationToken ct = default);
    Task SyncPropertyAmenitiesAsync(PgProperty property, List<int>? amenityIds, List<string>? customAmenities, CancellationToken ct = default);
    Task<ServiceResult<bool>> SyncPropertyImagesAsync(PgProperty property, List<int>? keepImageIds, List<PropertyPhotoUploadDto>? newPhotos, bool isCreate, CancellationToken ct = default);
    Task<ServiceResult<PropertyLayoutDto>> GetPropertyLayoutAsync(int propertyId, CancellationToken ct = default);
    Task<ServiceResult<FloorDto>> CreateFloorAsync(int propertyId, CreateFloorRequest request, CancellationToken ct = default);
    Task<ServiceResult<FloorDto>> UpdateFloorAsync(int floorId, UpdateFloorRequest request, CancellationToken ct = default);
    Task<ServiceResult<FloorDto>> CopyFloorAsync(int sourceFloorId, CopyFloorRequest request, CancellationToken ct = default);
    Task<ServiceResult<bool>> DeleteFloorAsync(int floorId, CancellationToken ct = default);
    Task<ServiceResult<UnitDto>> CreateUnitAsync(int floorId, UpsertUnitRequest request, CancellationToken ct = default);
    Task<ServiceResult<List<UnitDto>>> BulkCreateUnitsAsync(int floorId, BulkCreateUnitsRequest request, CancellationToken ct = default);
    Task<ServiceResult<UnitDto>> UpdateUnitAsync(int unitId, UpsertUnitRequest request, CancellationToken ct = default);
    Task<ServiceResult<UnitDto>> DuplicateUnitAsync(int unitId, DuplicateUnitRequest? request, CancellationToken ct = default);
    Task<ServiceResult<bool>> DeleteUnitAsync(int unitId, CancellationToken ct = default);
}

public class PropertySetupService : IPropertySetupService
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;

    public PropertySetupService(AppDbContext db, ITenantContext tenantContext)
    {
        _db = db;
        _tenantContext = tenantContext;
    }

    public async Task<List<AmenityDto>> GetAmenityCatalogAsync(int? ownerId = null, CancellationToken ct = default)
    {
        var effectiveOwnerId = ownerId ?? _tenantContext.EffectiveOwnerId;
        var amenities = await _db.Amenities
            .AsNoTracking()
            .Where(a => a.IsPredefined || (effectiveOwnerId.HasValue && a.OwnerId == effectiveOwnerId.Value))
            .OrderBy(a => a.SortOrder)
            .ThenBy(a => a.Name)
            .ToListAsync(ct);

        return amenities.Select(ToAmenityDto).ToList();
    }

    public async Task SyncPropertyAmenitiesAsync(
        PgProperty property,
        List<int>? amenityIds,
        List<string>? customAmenities,
        CancellationToken ct = default)
    {
        var targetAmenityIds = new HashSet<int>();

        if (amenityIds is { Count: > 0 })
        {
            var validAmenities = await _db.Amenities
                .Where(a => amenityIds.Contains(a.Id) && (a.IsPredefined || a.OwnerId == property.OwnerId))
                .Select(a => a.Id)
                .ToListAsync(ct);

            foreach (var id in validAmenities)
            {
                targetAmenityIds.Add(id);
            }
        }

        if (customAmenities is { Count: > 0 })
        {
            var cleanedCustom = customAmenities
                .Select(c => (c ?? string.Empty).Trim())
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(30)
                .ToList();

            if (cleanedCustom.Count > 0)
            {
                var existingOwnerOrPredefined = await _db.Amenities
                    .Where(a => a.IsPredefined || a.OwnerId == property.OwnerId)
                    .ToListAsync(ct);

                foreach (var customName in cleanedCustom)
                {
                    var match = existingOwnerOrPredefined.FirstOrDefault(a =>
                        string.Equals(a.Name, customName, StringComparison.OrdinalIgnoreCase));

                    if (match is not null)
                    {
                        targetAmenityIds.Add(match.Id);
                        continue;
                    }

                    var newAmenity = new Amenity
                    {
                        Key = null,
                        Name = customName.Length > 100 ? customName[..100] : customName,
                        Category = AmenityCategory.Other,
                        IsPredefined = false,
                        OwnerId = property.OwnerId,
                        SortOrder = 1000
                    };
                    _db.Amenities.Add(newAmenity);
                    await _db.SaveChangesAsync(ct);
                    existingOwnerOrPredefined.Add(newAmenity);
                    targetAmenityIds.Add(newAmenity.Id);
                }
            }
        }

        var existingLinks = await _db.PropertyAmenities
            .IgnoreQueryFilters()
            .Where(pa => pa.PropertyId == property.Id)
            .ToListAsync(ct);

        var toRemove = existingLinks.Where(pa => !targetAmenityIds.Contains(pa.AmenityId)).ToList();
        if (toRemove.Count > 0)
        {
            _db.PropertyAmenities.RemoveRange(toRemove);
        }

        var existingIds = existingLinks.Select(pa => pa.AmenityId).ToHashSet();
        var toAdd = targetAmenityIds
            .Where(id => !existingIds.Contains(id))
            .Select(id => new PropertyAmenity
            {
                PgOwnerId = property.OwnerId,
                PropertyId = property.Id,
                AmenityId = id,
                CreatedAt = DateTime.UtcNow
            })
            .ToList();

        if (toAdd.Count > 0)
        {
            _db.PropertyAmenities.AddRange(toAdd);
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<ServiceResult<bool>> SyncPropertyImagesAsync(
        PgProperty property,
        List<int>? keepImageIds,
        List<PropertyPhotoUploadDto>? newPhotos,
        bool isCreate,
        CancellationToken ct = default)
    {
        const int maxImages = 10;
        const int maxBytesPerImage = 5 * 1024 * 1024;
        var allowedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "image/jpeg",
            "image/jpg",
            "image/png",
            "image/webp"
        };

        var existingImages = isCreate
            ? new List<PropertyImage>()
            : await _db.PropertyImages
                .IgnoreQueryFilters()
                .Where(pi => pi.PropertyId == property.Id)
                .OrderBy(pi => pi.SortOrder)
                .ThenBy(pi => pi.Id)
                .ToListAsync(ct);

        List<PropertyImage> keptImages;
        if (!isCreate && keepImageIds is not null)
        {
            var keepSet = keepImageIds.ToHashSet();
            var toRemove = existingImages.Where(pi => !keepSet.Contains(pi.Id)).ToList();
            if (toRemove.Count > 0)
            {
                _db.PropertyImages.RemoveRange(toRemove);
            }
            keptImages = existingImages.Where(pi => keepSet.Contains(pi.Id)).ToList();
        }
        else
        {
            keptImages = existingImages;
        }

        var uploads = newPhotos?.Where(p => !string.IsNullOrWhiteSpace(p.Base64DataUrl)).ToList()
            ?? new List<PropertyPhotoUploadDto>();

        if (keptImages.Count + uploads.Count > maxImages)
        {
            return ServiceResult<bool>.Fail(
                StatusCodes.Status400BadRequest,
                $"You can upload a maximum of {maxImages} photos per property.");
        }

        var addedImages = new List<PropertyImage>();
        foreach (var upload in uploads)
        {
            var raw = upload.Base64DataUrl.Trim();
            string contentType = "image/jpeg";
            string base64Part = raw;

            if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                var commaIdx = raw.IndexOf(',');
                if (commaIdx <= 5)
                {
                    return ServiceResult<bool>.Fail(StatusCodes.Status400BadRequest, "Invalid image data format.");
                }
                var header = raw[5..commaIdx];
                var semiIdx = header.IndexOf(';');
                contentType = semiIdx > 0 ? header[..semiIdx].Trim() : header.Trim();
                base64Part = raw[(commaIdx + 1)..].Trim();
            }

            if (string.Equals(contentType, "image/jpg", StringComparison.OrdinalIgnoreCase))
            {
                contentType = "image/jpeg";
            }

            if (!allowedTypes.Contains(contentType))
            {
                return ServiceResult<bool>.Fail(
                    StatusCodes.Status400BadRequest,
                    "Only PNG, JPEG, and WebP property images are allowed.");
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(base64Part);
            }
            catch (FormatException)
            {
                return ServiceResult<bool>.Fail(StatusCodes.Status400BadRequest, "Uploaded image contains invalid base64 data.");
            }

            if (bytes.Length == 0 || bytes.Length > maxBytesPerImage)
            {
                return ServiceResult<bool>.Fail(StatusCodes.Status400BadRequest, "Each property image must be 5 MB or smaller.");
            }

            var safeFileName = string.IsNullOrWhiteSpace(upload.FileName)
                ? null
                : Path.GetFileName(upload.FileName.Trim());
            if (safeFileName is { Length: > 200 })
            {
                safeFileName = safeFileName[^200..];
            }

            addedImages.Add(new PropertyImage
            {
                PgOwnerId = property.OwnerId,
                PropertyId = property.Id,
                ImageData = bytes,
                ContentType = contentType,
                FileName = safeFileName,
                CreatedAt = DateTime.UtcNow
            });
        }

        if (addedImages.Count > 0)
        {
            _db.PropertyImages.AddRange(addedImages);
        }

        var orderedAll = keptImages.Concat(addedImages).ToList();
        for (var i = 0; i < orderedAll.Count; i++)
        {
            orderedAll[i].SortOrder = i;
            orderedAll[i].IsCover = i == 0;
        }

        await _db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Ok(true);
    }

    public async Task<ServiceResult<PropertyLayoutDto>> GetPropertyLayoutAsync(int propertyId, CancellationToken ct = default)
    {
        var property = await _db.PgProperties
            .AsNoTracking()
            .Include(p => p.Owner)
            .Include(p => p.PropertyAmenities)
                .ThenInclude(pa => pa.Amenity)
            .Include(p => p.Images)
            .Include(p => p.Floors.OrderBy(f => f.Level))
                .ThenInclude(f => f.Units)
                    .ThenInclude(u => u.Beds)
                        .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                            .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(p => p.Id == propertyId, ct);

        if (property is null)
        {
            return ServiceResult<PropertyLayoutDto>.Fail(StatusCodes.Status404NotFound, "Property not found in your scope.");
        }

        var floorDtos = property.Floors
            .OrderBy(f => f.Level)
            .Select(ToFloorDto)
            .ToList();

        var summary = ToPropertySummaryDto(property);
        var layout = new PropertyLayoutDto(
            summary,
            floorDtos,
            floorDtos.Count,
            floorDtos.Sum(f => f.UnitCount),
            floorDtos.Sum(f => f.TotalBeds));

        return ServiceResult<PropertyLayoutDto>.Ok(layout);
    }

    public async Task<ServiceResult<FloorDto>> CreateFloorAsync(int propertyId, CreateFloorRequest request, CancellationToken ct = default)
    {
        var property = await _db.PgProperties
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == propertyId, ct);

        if (property is null)
        {
            return ServiceResult<FloorDto>.Fail(StatusCodes.Status404NotFound, "Property not found in your scope.");
        }

        var exists = await _db.Floors.AnyAsync(f => f.PropertyId == propertyId && f.Level == request.Level, ct);
        if (exists)
        {
            return ServiceResult<FloorDto>.Fail(StatusCodes.Status409Conflict,
                $"Floor level {request.Level} already exists for this property.");
        }

        var label = string.IsNullOrWhiteSpace(request.Label)
            ? PropertyLayoutHelper.GetDefaultFloorLabel(request.Level)
            : request.Label.Trim();

        var floor = new Floor
        {
            PgOwnerId = property.OwnerId,
            PropertyId = property.Id,
            Level = request.Level,
            Label = label
        };

        _db.Floors.Add(floor);
        await _db.SaveChangesAsync(ct);

        return ServiceResult<FloorDto>.Ok(ToFloorDto(floor), StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<FloorDto>> UpdateFloorAsync(int floorId, UpdateFloorRequest request, CancellationToken ct = default)
    {
        var floor = await _db.Floors
            .Include(f => f.Units)
                .ThenInclude(u => u.Beds)
                    .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                        .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(f => f.Id == floorId, ct);

        if (floor is null)
        {
            return ServiceResult<FloorDto>.Fail(StatusCodes.Status404NotFound, "Floor not found in your scope.");
        }

        var duplicateLevel = await _db.Floors
            .AnyAsync(f => f.Id != floorId && f.PropertyId == floor.PropertyId && f.Level == request.Level, ct);

        if (duplicateLevel)
        {
            return ServiceResult<FloorDto>.Fail(StatusCodes.Status409Conflict,
                $"Floor level {request.Level} already exists for this property.");
        }

        floor.Level = request.Level;
        floor.Label = request.Label.Trim();
        await _db.SaveChangesAsync(ct);

        return ServiceResult<FloorDto>.Ok(ToFloorDto(floor));
    }

    public async Task<ServiceResult<FloorDto>> CopyFloorAsync(int sourceFloorId, CopyFloorRequest request, CancellationToken ct = default)
    {
        var sourceFloor = await _db.Floors
            .AsNoTracking()
            .Include(f => f.Units)
                .ThenInclude(u => u.Beds)
            .FirstOrDefaultAsync(f => f.Id == sourceFloorId, ct);

        if (sourceFloor is null)
        {
            return ServiceResult<FloorDto>.Fail(StatusCodes.Status404NotFound, "Source floor not found in your scope.");
        }

        if (sourceFloor.Level == request.TargetLevel)
        {
            return ServiceResult<FloorDto>.Fail(StatusCodes.Status400BadRequest, "Target floor level must be different from the source floor.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var targetFloor = await _db.Floors
            .Include(f => f.Units)
                .ThenInclude(u => u.Beds)
            .FirstOrDefaultAsync(f => f.PropertyId == sourceFloor.PropertyId && f.Level == request.TargetLevel, ct);

        if (targetFloor is null)
        {
            targetFloor = new Floor
            {
                PgOwnerId = sourceFloor.PgOwnerId,
                PropertyId = sourceFloor.PropertyId,
                Level = request.TargetLevel,
                Label = string.IsNullOrWhiteSpace(request.TargetLabel)
                    ? PropertyLayoutHelper.GetDefaultFloorLabel(request.TargetLevel)
                    : request.TargetLabel.Trim()
            };
            _db.Floors.Add(targetFloor);
            await _db.SaveChangesAsync(ct);
        }
        else if (!string.IsNullOrWhiteSpace(request.TargetLabel))
        {
            targetFloor.Label = request.TargetLabel.Trim();
        }

        var existingNames = await _db.Units
            .Where(u => u.PropertyId == sourceFloor.PropertyId)
            .Select(u => u.Name)
            .ToListAsync(ct);

        var usedNamesLower = new HashSet<string>(existingNames.Select(n => n.Trim().ToLowerInvariant()));

        foreach (var srcUnit in sourceFloor.Units.OrderBy(u => u.Type).ThenBy(u => u.Name))
        {
            var newName = PropertyLayoutHelper.ResolveFloorCopyUnitName(
                srcUnit.Name, sourceFloor.Level, request.TargetLevel, usedNamesLower);

            var clonedUnit = new Unit
            {
                PgOwnerId = sourceFloor.PgOwnerId,
                PropertyId = sourceFloor.PropertyId,
                FloorId = targetFloor.Id,
                Type = srcUnit.Type,
                Name = newName,
                HasBeds = srcUnit.HasBeds,
                IsAc = srcUnit.IsAc,
                HasAttachedBathroom = srcUnit.HasAttachedBathroom,
                HasCommonBathroom = !srcUnit.HasAttachedBathroom && srcUnit.HasCommonBathroom,
                HasBalcony = srcUnit.HasBalcony,
                SecurityDeposit = srcUnit.SecurityDeposit
            };

            _db.Units.Add(clonedUnit);
            await _db.SaveChangesAsync(ct);

            if (srcUnit.HasBeds)
            {
                var orderedBeds = PropertyLayoutHelper.OrderBeds(srcUnit.Beds);
                var clonedBeds = orderedBeds.Select((b, idx) => new Bed
                {
                    PgOwnerId = sourceFloor.PgOwnerId,
                    PropertyId = sourceFloor.PropertyId,
                    UnitId = clonedUnit.Id,
                    BedLabel = PropertyLayoutHelper.GetDefaultBedLabel(idx),
                    MonthlyRent = b.MonthlyRent,
                    Status = BedStatus.Vacant
                }).ToList();

                if (clonedBeds.Count > 0)
                {
                    _db.Beds.AddRange(clonedBeds);
                    await _db.SaveChangesAsync(ct);
                    clonedUnit.Beds = clonedBeds;
                }
            }

            targetFloor.Units.Add(clonedUnit);
        }

        await tx.CommitAsync(ct);

        var reloaded = await _db.Floors
            .AsNoTracking()
            .Include(f => f.Units)
                .ThenInclude(u => u.Beds)
                    .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                        .ThenInclude(s => s.GuestUser)
            .FirstAsync(f => f.Id == targetFloor.Id, ct);

        return ServiceResult<FloorDto>.Ok(ToFloorDto(reloaded), StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<bool>> DeleteFloorAsync(int floorId, CancellationToken ct = default)
    {
        var floor = await _db.Floors
            .Include(f => f.Units)
                .ThenInclude(u => u.Beds)
            .FirstOrDefaultAsync(f => f.Id == floorId, ct);

        if (floor is null)
        {
            return ServiceResult<bool>.Fail(StatusCodes.Status404NotFound, "Floor not found in your scope.");
        }

        var allBeds = floor.Units.SelectMany(u => u.Beds.Select(b => new { Unit = u, Bed = b })).ToList();
        var occupiedBeds = allBeds.Where(x => x.Bed.Status == BedStatus.Occupied).ToList();
        if (occupiedBeds.Count > 0)
        {
            var labels = string.Join(", ", occupiedBeds.Select(x => $"{x.Unit.Name}-{x.Bed.BedLabel}"));
            return ServiceResult<bool>.Fail(StatusCodes.Status409Conflict,
                $"Cannot delete floor '{floor.Label}' because the following bed(s) are OCCUPIED: {labels}.");
        }

        var reservedBeds = allBeds.Where(x => x.Bed.Status == BedStatus.Reserved).ToList();
        if (reservedBeds.Count > 0)
        {
            var labels = string.Join(", ", reservedBeds.Select(x => $"{x.Unit.Name}-{x.Bed.BedLabel}"));
            return ServiceResult<bool>.Fail(StatusCodes.Status409Conflict,
                $"Cannot delete floor '{floor.Label}' because the following bed(s) are RESERVED: {labels}.");
        }

        var unitIds = floor.Units.Select(u => u.Id).ToList();
        var bedIds = allBeds.Select(x => x.Bed.Id).ToList();

        var hasHistory = (bedIds.Count > 0 && (
            await _db.GuestStays.IgnoreQueryFilters().AnyAsync(s => s.BedId.HasValue && bedIds.Contains(s.BedId.Value), ct) ||
            await _db.AdvanceBookings.IgnoreQueryFilters().AnyAsync(ab => bedIds.Contains(ab.BedId), ct) ||
            await _db.GuestOnboardingInvites.IgnoreQueryFilters().AnyAsync(i => bedIds.Contains(i.BedId), ct)))
            || (unitIds.Count > 0 && await _db.ElectricityReadings.IgnoreQueryFilters().AnyAsync(er => unitIds.Contains(er.UnitId), ct));

        if (hasHistory)
        {
            return ServiceResult<bool>.Fail(StatusCodes.Status409Conflict,
                $"Cannot delete floor '{floor.Label}' because one or more units have historical stays, bookings, invites, or electricity readings.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        if (bedIds.Count > 0)
        {
            _db.Beds.RemoveRange(allBeds.Select(x => x.Bed));
        }
        if (floor.Units.Count > 0)
        {
            _db.Units.RemoveRange(floor.Units);
        }
        _db.Floors.Remove(floor);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    public async Task<ServiceResult<UnitDto>> CreateUnitAsync(int floorId, UpsertUnitRequest request, CancellationToken ct = default)
    {
        var floor = await _db.Floors
            .FirstOrDefaultAsync(f => f.Id == floorId, ct);

        if (floor is null)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status404NotFound, "Floor not found in your scope.");
        }

        var normalizedName = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest, "Unit name is required.");
        }

        if (normalizedName.Length > 30)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest, "Unit name cannot exceed 30 characters.");
        }

        var validationError = ValidateUnitRequest(request);
        if (validationError is not null)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest, validationError);
        }

        var duplicateExists = await _db.Units
            .AnyAsync(u => u.PropertyId == floor.PropertyId && u.Name.ToLower() == normalizedName.ToLower(), ct);

        if (duplicateExists)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status409Conflict,
                $"Unit '{normalizedName}' already exists in this property.");
        }

        var effectiveBedCount = request.HasBeds ? request.BedCount : 0;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var unit = new Unit
        {
            PgOwnerId = floor.PgOwnerId,
            PropertyId = floor.PropertyId,
            FloorId = floor.Id,
            Type = request.Type,
            Name = normalizedName,
            HasBeds = request.HasBeds,
            IsAc = request.IsAc,
            HasAttachedBathroom = request.HasAttachedBathroom,
            HasCommonBathroom = !request.HasAttachedBathroom && request.HasCommonBathroom,
            HasBalcony = request.HasBalcony,
            SecurityDeposit = request.SecurityDeposit,
            HasAcMeter = request.HasAcMeter,
            LastAcMeterReading = Math.Max(0m, request.LastAcMeterReading ?? 0m)
        };

        _db.Units.Add(unit);
        await _db.SaveChangesAsync(ct);

        var beds = new List<Bed>();
        for (var i = 0; i < effectiveBedCount; i++)
        {
            var label = PropertyLayoutHelper.GetDefaultBedLabel(i);
            var rent = ResolveBedRent(label, request.DefaultRent, request.BedRentOverrides);
            if (rent <= 0m)
            {
                return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest,
                    $"Monthly rent for bed {label} must be greater than 0.");
            }

            beds.Add(new Bed
            {
                PgOwnerId = floor.PgOwnerId,
                PropertyId = floor.PropertyId,
                UnitId = unit.Id,
                BedLabel = label,
                MonthlyRent = decimal.Round(rent, 2, MidpointRounding.AwayFromZero),
                Status = BedStatus.Vacant
            });
        }

        if (beds.Count > 0)
        {
            _db.Beds.AddRange(beds);
            await _db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);

        unit.Floor = floor;
        unit.Beds = beds;
        return ServiceResult<UnitDto>.Ok(ToUnitDto(unit), StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<List<UnitDto>>> BulkCreateUnitsAsync(int floorId, BulkCreateUnitsRequest request, CancellationToken ct = default)
    {
        var floor = await _db.Floors
            .FirstOrDefaultAsync(f => f.Id == floorId, ct);

        if (floor is null)
        {
            return ServiceResult<List<UnitDto>>.Fail(StatusCodes.Status404NotFound, "Floor not found in your scope.");
        }

        if (request.EndNumber < request.StartNumber)
        {
            return ServiceResult<List<UnitDto>>.Fail(StatusCodes.Status400BadRequest, "End number must be greater than or equal to start number.");
        }

        var count = request.EndNumber - request.StartNumber + 1;
        if (count < 1 || count > 50)
        {
            return ServiceResult<List<UnitDto>>.Fail(StatusCodes.Status400BadRequest, "Bulk add supports between 1 and 50 units at a time.");
        }

        if (request.HasBeds)
        {
            if (request.BedCount < 1 || request.BedCount > 20)
            {
                return ServiceResult<List<UnitDto>>.Fail(StatusCodes.Status400BadRequest, "Bed count must be between 1 and 20 when beds are enabled.");
            }

            if (!request.DefaultRent.HasValue || request.DefaultRent.Value <= 0m)
            {
                return ServiceResult<List<UnitDto>>.Fail(StatusCodes.Status400BadRequest, "Monthly rent per bed must be greater than 0.");
            }
        }

        var prefix = (request.Prefix ?? string.Empty).Trim();
        var names = Enumerable.Range(request.StartNumber, count)
            .Select(n => $"{prefix}{n}")
            .ToList();

        if (names.Any(n => string.IsNullOrWhiteSpace(n) || n.Length > 30))
        {
            return ServiceResult<List<UnitDto>>.Fail(StatusCodes.Status400BadRequest, "Generated unit names must be 1 to 30 characters.");
        }

        var namesLower = names.Select(n => n.ToLowerInvariant()).ToList();
        var existingDuplicates = await _db.Units
            .Where(u => u.PropertyId == floor.PropertyId && namesLower.Contains(u.Name.ToLower()))
            .Select(u => u.Name)
            .ToListAsync(ct);

        if (existingDuplicates.Count > 0)
        {
            return ServiceResult<List<UnitDto>>.Fail(StatusCodes.Status409Conflict,
                $"Unit name(s) already exist in this property: {string.Join(", ", existingDuplicates)}.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var createdUnits = new List<Unit>();
        foreach (var name in names)
        {
            var unit = new Unit
            {
                PgOwnerId = floor.PgOwnerId,
                PropertyId = floor.PropertyId,
                FloorId = floor.Id,
                Type = request.Type,
                Name = name,
                HasBeds = request.HasBeds,
                IsAc = request.IsAc,
                HasAttachedBathroom = request.HasAttachedBathroom,
            HasCommonBathroom = !request.HasAttachedBathroom && request.HasCommonBathroom,
                HasBalcony = request.HasBalcony,
                SecurityDeposit = request.SecurityDeposit,
                HasAcMeter = request.HasAcMeter,
                LastAcMeterReading = 0m
            };
            _db.Units.Add(unit);
            createdUnits.Add(unit);
        }

        await _db.SaveChangesAsync(ct);

        if (request.HasBeds)
        {
            var rent = decimal.Round(request.DefaultRent!.Value, 2, MidpointRounding.AwayFromZero);
            var allBeds = new List<Bed>();
            foreach (var unit in createdUnits)
            {
                var unitBeds = new List<Bed>();
                for (var i = 0; i < request.BedCount; i++)
                {
                    var bed = new Bed
                    {
                        PgOwnerId = floor.PgOwnerId,
                        PropertyId = floor.PropertyId,
                        UnitId = unit.Id,
                        BedLabel = PropertyLayoutHelper.GetDefaultBedLabel(i),
                        MonthlyRent = rent,
                        Status = BedStatus.Vacant
                    };
                    unitBeds.Add(bed);
                    allBeds.Add(bed);
                }
                unit.Beds = unitBeds;
            }
            _db.Beds.AddRange(allBeds);
            await _db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);

        foreach (var unit in createdUnits)
        {
            unit.Floor = floor;
        }

        return ServiceResult<List<UnitDto>>.Ok(createdUnits.Select(ToUnitDto).ToList(), StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<UnitDto>> UpdateUnitAsync(int unitId, UpsertUnitRequest request, CancellationToken ct = default)
    {
        var unit = await _db.Units
            .Include(u => u.Floor)
            .Include(u => u.Beds)
                .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                    .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(u => u.Id == unitId, ct);

        if (unit is null)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status404NotFound, "Unit not found in your scope.");
        }

        var normalizedName = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedName) || normalizedName.Length > 30)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest, "Unit name must be between 1 and 30 characters.");
        }

        var validationError = ValidateUnitRequest(request, isUpdate: true);
        if (validationError is not null)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest, validationError);
        }

        var duplicateExists = await _db.Units
            .AnyAsync(u => u.Id != unitId && u.PropertyId == unit.PropertyId && u.Name.ToLower() == normalizedName.ToLower(), ct);

        if (duplicateExists)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status409Conflict,
                $"Unit '{normalizedName}' already exists in this property.");
        }

        var orderedExistingBeds = PropertyLayoutHelper.OrderBeds(unit.Beds);
        var targetCount = request.HasBeds ? request.BedCount : 0;

        if (targetCount < orderedExistingBeds.Count)
        {
            var bedsToRemove = orderedExistingBeds.Skip(targetCount).ToList();
            var occupiedBeds = bedsToRemove.Where(b => b.Status == BedStatus.Occupied).ToList();
            if (occupiedBeds.Count > 0)
            {
                var occupiedList = string.Join(", ", occupiedBeds.Select(b => $"Bed {b.BedLabel}"));
                return ServiceResult<UnitDto>.Fail(StatusCodes.Status409Conflict,
                    $"Cannot reduce beds in '{unit.Name}' because {occupiedList} is OCCUPIED.");
            }

            var reservedBeds = bedsToRemove.Where(b => b.Status == BedStatus.Reserved).ToList();
            if (reservedBeds.Count > 0)
            {
                var reservedList = string.Join(", ", reservedBeds.Select(b => $"Bed {b.BedLabel}"));
                return ServiceResult<UnitDto>.Fail(StatusCodes.Status409Conflict,
                    $"Cannot reduce beds in '{unit.Name}' because {reservedList} is RESERVED.");
            }

            var removeIds = bedsToRemove.Select(b => b.Id).ToList();
            var hasHistory = await _db.GuestStays.IgnoreQueryFilters().AnyAsync(s => s.BedId.HasValue && removeIds.Contains(s.BedId.Value), ct)
                || await _db.AdvanceBookings.IgnoreQueryFilters().AnyAsync(ab => removeIds.Contains(ab.BedId), ct)
                || await _db.GuestOnboardingInvites.IgnoreQueryFilters().AnyAsync(i => removeIds.Contains(i.BedId), ct);

            if (hasHistory)
            {
                return ServiceResult<UnitDto>.Fail(StatusCodes.Status409Conflict,
                    $"Cannot remove bed(s) {string.Join(", ", bedsToRemove.Select(b => b.BedLabel))} because they have historical stay or booking records. Mark them as Maintenance instead.");
            }
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        unit.Type = request.Type;
        unit.Name = normalizedName;
        unit.HasBeds = request.HasBeds;
        unit.IsAc = request.IsAc;
        unit.HasAttachedBathroom = request.HasAttachedBathroom;
        unit.HasCommonBathroom = !request.HasAttachedBathroom && request.HasCommonBathroom;
        unit.HasBalcony = request.HasBalcony;
        unit.HasAcMeter = request.HasAcMeter;
        if (request.LastAcMeterReading.HasValue && request.LastAcMeterReading.Value >= 0m)
        {
            unit.LastAcMeterReading = decimal.Round(request.LastAcMeterReading.Value, 2, MidpointRounding.AwayFromZero);
        }
        if (request.SecurityDeposit.HasValue)
        {
            unit.SecurityDeposit = request.SecurityDeposit;
        }

        if (targetCount < orderedExistingBeds.Count)
        {
            var bedsToRemove = orderedExistingBeds.Skip(targetCount).ToList();
            _db.Beds.RemoveRange(bedsToRemove);
        }

        var keptBeds = orderedExistingBeds.Take(targetCount).ToList();
        foreach (var bed in keptBeds)
        {
            var overrideRent = TryGetOverrideRent(bed.BedLabel, request.BedRentOverrides);
            if (overrideRent.HasValue)
            {
                if (overrideRent.Value <= 0m)
                {
                    return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest,
                        $"Monthly rent for bed {bed.BedLabel} must be greater than 0.");
                }
                bed.MonthlyRent = decimal.Round(overrideRent.Value, 2, MidpointRounding.AwayFromZero);
            }
            else if (request.DefaultRent.HasValue && request.DefaultRent.Value > 0m)
            {
                bed.MonthlyRent = decimal.Round(request.DefaultRent.Value, 2, MidpointRounding.AwayFromZero);
            }
            else if (bed.MonthlyRent <= 0m)
            {
                return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest,
                    $"Monthly rent for bed {bed.BedLabel} must be greater than 0.");
            }
        }

        if (targetCount > orderedExistingBeds.Count)
        {
            var existingLabelsLower = new HashSet<string>(
                keptBeds.Select(b => b.BedLabel.Trim().ToLowerInvariant()));

            var nextLabelIndex = 0;
            var newBeds = new List<Bed>();
            for (var i = orderedExistingBeds.Count; i < targetCount; i++)
            {
                string label;
                do
                {
                    label = PropertyLayoutHelper.GetDefaultBedLabel(nextLabelIndex++);
                }
                while (!existingLabelsLower.Add(label.ToLowerInvariant()));

                var rent = ResolveBedRent(label, request.DefaultRent, request.BedRentOverrides);
                if (rent <= 0m)
                {
                    return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest,
                        $"Monthly rent for bed {label} must be greater than 0.");
                }

                newBeds.Add(new Bed
                {
                    PgOwnerId = unit.PgOwnerId,
                    PropertyId = unit.PropertyId,
                    UnitId = unit.Id,
                    BedLabel = label,
                    MonthlyRent = decimal.Round(rent, 2, MidpointRounding.AwayFromZero),
                    Status = BedStatus.Vacant
                });
            }

            _db.Beds.AddRange(newBeds);
        }

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var updated = await _db.Units
            .AsNoTracking()
            .Include(u => u.Floor)
            .Include(u => u.Beds)
                .ThenInclude(b => b.GuestStays.Where(s => s.IsActive))
                    .ThenInclude(s => s.GuestUser)
            .FirstAsync(u => u.Id == unit.Id, ct);

        return ServiceResult<UnitDto>.Ok(ToUnitDto(updated));
    }

    public async Task<ServiceResult<UnitDto>> DuplicateUnitAsync(int unitId, DuplicateUnitRequest? request, CancellationToken ct = default)
    {
        var source = await _db.Units
            .AsNoTracking()
            .Include(u => u.Floor)
            .Include(u => u.Beds)
            .FirstOrDefaultAsync(u => u.Id == unitId, ct);

        if (source is null)
        {
            return ServiceResult<UnitDto>.Fail(StatusCodes.Status404NotFound, "Unit not found in your scope.");
        }

        var existingNames = await _db.Units
            .Where(u => u.PropertyId == source.PropertyId)
            .Select(u => u.Name)
            .ToListAsync(ct);

        var usedNamesLower = new HashSet<string>(existingNames.Select(n => n.Trim().ToLowerInvariant()));

        string newName;
        if (!string.IsNullOrWhiteSpace(request?.NewName))
        {
            newName = request.NewName.Trim();
            if (newName.Length > 30)
            {
                return ServiceResult<UnitDto>.Fail(StatusCodes.Status400BadRequest, "Unit name cannot exceed 30 characters.");
            }
            if (!usedNamesLower.Add(newName.ToLowerInvariant()))
            {
                return ServiceResult<UnitDto>.Fail(StatusCodes.Status409Conflict,
                    $"Unit '{newName}' already exists in this property.");
            }
        }
        else
        {
            newName = PropertyLayoutHelper.ResolveDuplicateUnitName(source.Name, usedNamesLower);
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        var copy = new Unit
        {
            PgOwnerId = source.PgOwnerId,
            PropertyId = source.PropertyId,
            FloorId = source.FloorId,
            Type = source.Type,
            Name = newName,
            HasBeds = source.HasBeds,
            IsAc = source.IsAc,
            HasAttachedBathroom = source.HasAttachedBathroom,
            HasCommonBathroom = !source.HasAttachedBathroom && source.HasCommonBathroom,
            HasBalcony = source.HasBalcony,
            SecurityDeposit = source.SecurityDeposit
        };

        _db.Units.Add(copy);
        await _db.SaveChangesAsync(ct);

        var beds = new List<Bed>();
        if (source.HasBeds)
        {
            beds = PropertyLayoutHelper.OrderBeds(source.Beds)
                .Select((b, idx) => new Bed
                {
                    PgOwnerId = source.PgOwnerId,
                    PropertyId = source.PropertyId,
                    UnitId = copy.Id,
                    BedLabel = PropertyLayoutHelper.GetDefaultBedLabel(idx),
                    MonthlyRent = b.MonthlyRent,
                    Status = BedStatus.Vacant
                })
                .ToList();

            if (beds.Count > 0)
            {
                _db.Beds.AddRange(beds);
                await _db.SaveChangesAsync(ct);
            }
        }

        await tx.CommitAsync(ct);

        copy.Floor = source.Floor;
        copy.Beds = beds;
        return ServiceResult<UnitDto>.Ok(ToUnitDto(copy), StatusCodes.Status201Created);
    }

    public async Task<ServiceResult<bool>> DeleteUnitAsync(int unitId, CancellationToken ct = default)
    {
        var unit = await _db.Units
            .Include(u => u.Beds)
            .FirstOrDefaultAsync(u => u.Id == unitId, ct);

        if (unit is null)
        {
            return ServiceResult<bool>.Fail(StatusCodes.Status404NotFound, "Unit not found in your scope.");
        }

        var occupiedBeds = PropertyLayoutHelper.OrderBeds(unit.Beds)
            .Where(b => b.Status == BedStatus.Occupied)
            .ToList();

        if (occupiedBeds.Count > 0)
        {
            var labels = string.Join(", ", occupiedBeds.Select(b => $"Bed {b.BedLabel}"));
            return ServiceResult<bool>.Fail(StatusCodes.Status409Conflict,
                $"Cannot delete '{unit.Name}' because {labels} is OCCUPIED.");
        }

        var reservedBeds = PropertyLayoutHelper.OrderBeds(unit.Beds)
            .Where(b => b.Status == BedStatus.Reserved)
            .ToList();

        if (reservedBeds.Count > 0)
        {
            var labels = string.Join(", ", reservedBeds.Select(b => $"Bed {b.BedLabel}"));
            return ServiceResult<bool>.Fail(StatusCodes.Status409Conflict,
                $"Cannot delete '{unit.Name}' because {labels} is RESERVED.");
        }

        var bedIds = unit.Beds.Select(b => b.Id).ToList();
        var hasHistory = (bedIds.Count > 0 && (
            await _db.GuestStays.IgnoreQueryFilters().AnyAsync(s => s.BedId.HasValue && bedIds.Contains(s.BedId.Value), ct) ||
            await _db.AdvanceBookings.IgnoreQueryFilters().AnyAsync(ab => bedIds.Contains(ab.BedId), ct) ||
            await _db.GuestOnboardingInvites.IgnoreQueryFilters().AnyAsync(i => bedIds.Contains(i.BedId), ct)))
            || await _db.ElectricityReadings.IgnoreQueryFilters().AnyAsync(er => er.UnitId == unit.Id, ct);

        if (hasHistory)
        {
            return ServiceResult<bool>.Fail(StatusCodes.Status409Conflict,
                $"Cannot delete '{unit.Name}' because it has historical guest stays, bookings, invites, or electricity readings.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        if (unit.Beds.Count > 0)
        {
            _db.Beds.RemoveRange(unit.Beds);
        }
        _db.Units.Remove(unit);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return ServiceResult<bool>.Ok(true);
    }

    private static string? ValidateUnitRequest(UpsertUnitRequest request, bool isUpdate = false)
    {
        if (request.HasBeds)
        {
            if (request.BedCount < 1 || request.BedCount > 20)
            {
                return "Bed count must be between 1 and 20 when rentable beds are enabled.";
            }

            if (!isUpdate && (!request.DefaultRent.HasValue || request.DefaultRent.Value <= 0m) &&
                (request.BedRentOverrides is null || request.BedRentOverrides.Count == 0))
            {
                return "Monthly rent per bed must be greater than 0.";
            }

            if (request.DefaultRent.HasValue && request.DefaultRent.Value <= 0m)
            {
                return "Default monthly rent must be greater than 0.";
            }
        }

        return null;
    }

    private static decimal ResolveBedRent(string label, decimal? defaultRent, Dictionary<string, decimal>? overrides)
    {
        var overrideRent = TryGetOverrideRent(label, overrides);
        if (overrideRent.HasValue)
        {
            return overrideRent.Value;
        }
        return defaultRent ?? 0m;
    }

    private static decimal? TryGetOverrideRent(string label, Dictionary<string, decimal>? overrides)
    {
        if (overrides is null || overrides.Count == 0) return null;

        if (overrides.TryGetValue(label, out var exact))
        {
            return exact;
        }

        foreach (var kv in overrides)
        {
            if (string.Equals(kv.Key.Trim(), label.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value;
            }
        }

        return null;
    }

    public static AmenityDto ToAmenityDto(Amenity amenity) =>
        new(amenity.Id, amenity.Key, amenity.Name, amenity.Category.ToString(), amenity.IsPredefined);

    public static PropertySummaryDto ToPropertySummaryDto(PgProperty p, IReadOnlyList<PropertyImageDto>? imagesOverride = null)
    {
        var beds = p.Beds.Count > 0 ? p.Beds : p.Units.SelectMany(u => u.Beds).ToList();
        var amenities = p.PropertyAmenities
            .Where(pa => pa.Amenity is not null)
            .Select(pa => ToAmenityDto(pa.Amenity))
            .OrderBy(a => a.IsPredefined ? 0 : 1)
            .ThenBy(a => a.Category)
            .ThenBy(a => a.Name)
            .ToList();

        var orderedImages = imagesOverride is not null
            ? imagesOverride.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).ToList()
            : p.Images
                .OrderBy(i => i.SortOrder)
                .ThenBy(i => i.Id)
                .Select(i => new PropertyImageDto(
                    i.Id,
                    $"/property-images/{i.Id}",
                    i.IsCover,
                    i.SortOrder,
                    i.FileName))
                .ToList();
        var coverUrl = orderedImages.FirstOrDefault(i => i.IsCover)?.Url ?? orderedImages.FirstOrDefault()?.Url;

        return new PropertySummaryDto(
            p.Id,
            p.OwnerId,
            p.Owner?.FullName ?? string.Empty,
            p.PropertyCode,
            p.Name,
            p.Address,
            p.City,
            p.Gstin,
            !string.IsNullOrWhiteSpace(p.RazorpayKeyId),
            p.Units.Count,
            beds.Count,
            beds.Count(b => b.Status == BedStatus.Vacant),
            beds.Count(b => b.Status == BedStatus.Reserved),
            beds.Count(b => b.Status == BedStatus.Occupied),
            beds.Count(b => b.Status == BedStatus.Maintenance),
            p.CreatedAt,
            p.PgType,
            p.Floors.Count,
            p.Units.Count(u => u.Type == UnitType.Room),
            p.Units.Count(u => u.Type == UnitType.Hall),
            amenities,
            !string.IsNullOrWhiteSpace(p.CashfreeAppId) && !string.IsNullOrWhiteSpace(p.CashfreeSecretKey),
            p.HouseRules,
            p.Latitude,
            p.Longitude,
            coverUrl,
            orderedImages.Count,
            orderedImages);
    }

    public static FloorDto ToFloorDto(Floor floor)
    {
        var units = floor.Units
            .OrderBy(u => u.Type)
            .ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .Select(ToUnitDto)
            .ToList();

        return new FloorDto(
            floor.Id,
            floor.PropertyId,
            floor.Level,
            floor.Label,
            units.Count,
            units.Sum(u => u.BedCount),
            units);
    }

    public static UnitDto ToUnitDto(Unit unit)
    {
        var orderedBeds = unit.HasBeds
            ? PropertyLayoutHelper.OrderBeds(unit.Beds)
            : new List<Bed>();

        var bedDtos = orderedBeds.Select(b =>
        {
            var occupantName = b.GuestStays.FirstOrDefault(s => s.IsActive)?.GuestUser?.FullName;
            return new BedSetupDto(b.Id, b.UnitId, b.BedLabel, b.MonthlyRent, b.Status, occupantName);
        }).ToList();

        decimal? minRent = bedDtos.Count > 0 ? bedDtos.Min(b => b.MonthlyRent) : null;
        decimal? maxRent = bedDtos.Count > 0 ? bedDtos.Max(b => b.MonthlyRent) : null;

        return new UnitDto(
            unit.Id,
            unit.PropertyId,
            unit.FloorId,
            unit.Floor?.Level ?? 0,
            unit.Floor?.Label ?? string.Empty,
            unit.Type,
            unit.Name,
            unit.HasBeds,
            bedDtos.Count,
            PropertyLayoutHelper.GetSharingLabel(unit.HasBeds, bedDtos.Count),
            minRent,
            maxRent,
            unit.SecurityDeposit,
            unit.IsAc,
            unit.HasAttachedBathroom,
            unit.HasBalcony,
            bedDtos,
            unit.HasCommonBathroom,
            unit.HasAcMeter,
            unit.LastAcMeterReading);
    }
}
