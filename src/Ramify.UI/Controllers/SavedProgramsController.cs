#nullable enable

using Microsoft.AspNetCore.Mvc;
using Ramify.Application.Models.Programs;
using Ramify.Application.Services;
using Ramify.UI.Models.Requests;
using Ramify.UI.Models.Responses;

namespace Ramify.UI.Controllers;

[ApiController]
[Route("api/saved-programs")]
public sealed class SavedProgramsController(SavedProgramService service) : ControllerBase
{
    private static readonly SimulationApiError Missing = new("SAVED_PROGRAM_NOT_FOUND");

    [HttpGet]
    public Task<IReadOnlyList<SavedProgramSummary>> List(CancellationToken token) => service.ListAsync(token);

    [HttpGet("{id}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken token) =>
        await service.GetAsync(id, token) is { } program ? Ok(program) : NotFound(Missing);

    [HttpPost]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Create(SaveProgramRequest request, CancellationToken token)
    {
        var program = await service.CreateAsync(Content(request), token);
        return program is null ? Conflict(new SimulationApiError("SAVED_PROGRAM_LIMIT_REACHED")) :
            CreatedAtAction(nameof(Get), new { id = program.Id }, program);
    }

    [HttpPut("{id}")]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Update(Guid id, SaveProgramRequest request, CancellationToken token) =>
        await service.UpdateAsync(id, Content(request), token) is { } program ? Ok(program) : NotFound(Missing);

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken token) =>
        await service.DeleteAsync(id, token) ? NoContent() : NotFound(Missing);

    private static SavedProgramContent Content(SaveProgramRequest request) =>
        SavedProgramService.Validate(request.Name, request.Source, request.Capacity, request.Strategy)
        ?? throw new InvalidOperationException("Saved program input was not validated.");
}
