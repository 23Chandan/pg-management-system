using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin,PgOwner")]
public class UnitsController : ControllerBase
{
    private readonly IPropertySetupService _setupService;

    public UnitsController(IPropertySetupService setupService)
    {
        _setupService = setupService;
    }

    [HttpPost("api/floors/{floorId:int}/units")]
    public async Task<ActionResult<UnitDto>> CreateUnit(int floorId, [FromBody] UpsertUnitRequest request, CancellationToken ct)
    {
        var result = await _setupService.CreateUnitAsync(floorId, request, ct);
        return result.Success
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpPost("api/floors/{floorId:int}/units/bulk")]
    public async Task<ActionResult<List<UnitDto>>> BulkCreateUnits(int floorId, [FromBody] BulkCreateUnitsRequest request, CancellationToken ct)
    {
        var result = await _setupService.BulkCreateUnitsAsync(floorId, request, ct);
        return result.Success
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpPut("api/units/{unitId:int}")]
    public async Task<ActionResult<UnitDto>> UpdateUnit(int unitId, [FromBody] UpsertUnitRequest request, CancellationToken ct)
    {
        var result = await _setupService.UpdateUnitAsync(unitId, request, ct);
        return result.Success
            ? Ok(result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpPost("api/units/{unitId:int}/duplicate")]
    public async Task<ActionResult<UnitDto>> DuplicateUnit(int unitId, [FromBody] DuplicateUnitRequest? request = null, CancellationToken ct = default)
    {
        var result = await _setupService.DuplicateUnitAsync(unitId, request, ct);
        return result.Success
            ? StatusCode(result.StatusCode, result.Data)
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }

    [HttpDelete("api/units/{unitId:int}")]
    public async Task<IActionResult> DeleteUnit(int unitId, CancellationToken ct)
    {
        var result = await _setupService.DeleteUnitAsync(unitId, ct);
        return result.Success
            ? NoContent()
            : StatusCode(result.StatusCode, new { message = result.ErrorMessage });
    }
}
