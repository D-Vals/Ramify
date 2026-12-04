#nullable enable

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Ramify.Application.Interfaces;
using Ramify.Application.Models.Execution;
using Ramify.UI.Models.Requests;

namespace Ramify.UI.Controllers;

public sealed partial class SimulationsController
{
    private static readonly JsonSerializerOptions ExecutionJson = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<ExecutionStatus>(),
            new JsonStringEnumConverter<ExecutionSeverity>(),
            new JsonStringEnumConverter<MemoryEventKind>()
        }
    };

    [HttpGet("{id}/execution")]
    public IActionResult GetExecution(Guid id) => WithExecution(id, service => service.GetExecution());

    [HttpPost("{id}/execution/load")]
    [RequestSizeLimit(64 * 1024)]
    public IActionResult Load(Guid id, LoadProgramRequest request) =>
        WithExecution(id, service => service.Load(request.Source));

    [HttpPost("{id}/execution/{executionId}/run")]
    public IActionResult RunBatch(Guid id, Guid executionId) =>
        WithExecution(id, service => service.RunBatch(executionId));

    [HttpPost("{id}/execution/{executionId}/step")]
    public IActionResult Step(Guid id, Guid executionId) =>
        WithExecution(id, service => service.Step(executionId));

    [HttpPost("{id}/execution/{executionId}/stop")]
    public IActionResult Stop(Guid id, Guid executionId) =>
        WithExecution(id, service => service.Stop(executionId));

    private IActionResult WithExecution(Guid id, Func<ISimulationExecutionService, object> execute) =>
        WithSimulation(id, service => new JsonResult(execute((ISimulationExecutionService)service), ExecutionJson));
}
