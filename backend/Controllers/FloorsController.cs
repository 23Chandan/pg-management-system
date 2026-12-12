using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
public class FloorsController : ControllerBase
{
    private readonly IPropertySetupService _setupService;

    public FloorsController(IPropertySetupService setupService)
    {
        _setupService = setupService;
    }

    [HttpGet("api/properties/{propertyId:int}/layout")]
    public async Task<ActionResult<PropertyLayoutDto>> GetPropertyLayout(int propertyId, CancellationToken ct)
    {
        var result = await _setupService.GetPropertyLayoutAsync(propertyId, ct);
        return result.Success
            ? Ok(result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpGet("api/properties/{propertyId:int}/floors")]
    public async Task<ActionResult<List<FloorDto>>> GetFloors(int propertyId, CancellationToken ct)
    {
        var result = await _setupService.GetPropertyLayoutAsync(propertyId, ct);
        return result.Success
            ? Ok(result.Data!.Floors)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpPost("api/properties/{propertyId:int}/floors")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<FloorDto>> CreateFloor(int propertyId, [FromBody] CreateFloorRequest request, CancellationToken ct)
    {
        var result = await _setupService.CreateFloorAsync(propertyId, request, ct);
        return result.Success
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpPut("api/floors/{floorId:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<FloorDto>> UpdateFloor(int floorId, [FromBody] UpdateFloorRequest request, CancellationToken ct)
    {
        var result = await _setupService.UpdateFloorAsync(floorId, request, ct);
        return result.Success
            ? Ok(result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpPost("api/floors/{floorId:int}/copy")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<ActionResult<FloorDto>> CopyFloor(int floorId, [FromBody] CopyFloorRequest request, CancellationToken ct)
    {
        var result = await _setupService.CopyFloorAsync(floorId, request, ct);
        return result.Success
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpDelete("api/floors/{floorId:int}")]
    [Authorize(Roles = "SuperAdmin,PgOwner")]
    public async Task<IActionResult> DeleteFloor(int floorId, CancellationToken ct)
    {
        var result = await _setupService.DeleteFloorAsync(floorId, ct);
        return result.Success
            ? NoContent()
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }
}
