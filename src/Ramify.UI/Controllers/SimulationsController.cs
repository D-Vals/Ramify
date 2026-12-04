#nullable enable

using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Ramify.Application.Interfaces;
using Ramify.Application.Models.Execution;
using Ramify.UI.Models.Requests;
using Ramify.UI.Models.Responses;

namespace Ramify.UI.Controllers;

[ApiController]
[Route("api/simulations")]
public sealed partial class SimulationsController(
    ISimulationSessionManager sessions, IConfigurableSimulationSessionManager configurableSessions) : ControllerBase
{
    [HttpPost]
    public IActionResult CreateSimulation([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateSimulationRequest? request)
    {
        Guid? created;
        try
        {
            created = request?.Capacity is int capacity ? configurableSessions.Create(capacity) : sessions.Create();
        }
        catch (ArgumentOutOfRangeException exception) when (exception.ParamName == "capacity")
        {
            return BadRequest(SimulationApiError.InvalidRequest);
        }

        if (created is not Guid id)
        {
            return Conflict(SimulationApiError.SessionLimitReached);
        }

        return WithSimulation(id, simulation => CreatedAtAction(nameof(GetSimulation), new { id },
            new CreateSimulationResponse(id, simulation.GetSnapshot())));
    }

    [HttpGet("{id}")]
    public IActionResult GetSimulation(Guid id) =>
        WithSimulation(id, simulation => Ok(simulation.GetSnapshot()));

    [HttpPost("{id}/allocate")]
    public IActionResult Allocate(Guid id, AllocateMemoryRequest request)
    {
        if (request.RequestedSize <= 0)
        {
            return BadRequest(SimulationApiError.InvalidRequest);
        }

        return WithSimulation(id, simulation =>
        {
            var result = simulation.Allocate(request.RequestedSize);
            return result.Success ? Ok(result) : Conflict(result);
        });
    }

    [HttpPost("{id}/free")]
    public IActionResult Free(Guid id, FreeMemoryRequest request)
    {
        string? value = request.AllocationId;
        if (string.IsNullOrEmpty(value) || value.Any(character => character is < '0' or > '9') ||
            !ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong allocationId))
        {
            return BadRequest(SimulationApiError.InvalidRequest);
        }

        return WithSimulation(id, simulation =>
        {
            var result = simulation.Free(allocationId);
            if (result.ErrorCode == SimulationExecutionConflictException.ExecutionActive) return Conflict(result);
            return result.Success ? Ok(result) : NotFound(result);
        });
    }

    [HttpPost("{id}/reset")]
    public IActionResult Reset(Guid id) =>
        WithSimulation(id, simulation => Ok(simulation.Reset()));

    [HttpPut("{id}/strategy")]
    public IActionResult SetStrategy(Guid id, SetStrategyRequest request)
    {
        if (!Enum.IsDefined(request.Strategy))
        {
            return BadRequest(SimulationApiError.InvalidRequest);
        }

        return WithSimulation(id, simulation => Ok(simulation.SetStrategy(request.Strategy)));
    }

    [HttpDelete("{id}")]
    public IActionResult DeleteSimulation(Guid id) =>
        sessions.Delete(id) ? NoContent() : NotFound(SimulationApiError.SimulationNotFound);

    private IActionResult WithSimulation(Guid id, Func<IMemorySimulationService, IActionResult> execute)
    {
        try
        {
            return sessions.Get(id) is { } simulation ? execute(simulation) : NotFound(SimulationApiError.SimulationNotFound);
        }
        catch (SimulationExecutionConflictException conflict)
        {
            return Conflict(new SimulationApiError(conflict.Code));
        }
    }
}
