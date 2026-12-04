#nullable enable

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Ramify.UI.Controllers;
using Ramify.UI.Models.Requests;
using Ramify.UI.Models.Responses;

namespace Ramify.UI.Validation;

internal sealed class SimulationMutationFilter : IAsyncActionFilter
{
    private const string RequestIdHeader = "X-Ramify-Request-Id";
    private const int MaximumTrackedRequests = 1024;
    private static readonly SimulationApiError UncertainOutcome = new("MUTATION_OUTCOME_UNKNOWN");
    private static readonly SimulationApiError ConflictingTag = new("REQUEST_TAG_CONFLICT");
    private readonly object _sync = new();
    private readonly Dictionary<Guid, (string Fingerprint, TaskCompletionSource Completion)> _requests = [];
    private readonly Queue<Guid> _completed = [];

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (context.Controller is not (SimulationsController or SavedProgramsController) || HttpMethods.IsGet(request.Method) ||
            !request.Headers.TryGetValue(RequestIdHeader, out var values))
        {
            await next();
            return;
        }

        if (values.Count != 1 || !Guid.TryParseExact(values[0], "D", out Guid id) || id == Guid.Empty)
        {
            context.Result = new BadRequestObjectResult(SimulationApiError.InvalidRequest);
            return;
        }

        await ExecuteTaggedAsync(context, next, id);
    }

    private async Task ExecuteTaggedAsync(ActionExecutingContext context, ActionExecutionDelegate next, Guid id)
    {
        var (completion, isNew, conflict) = Claim(id, Fingerprint(context));
        if (conflict)
        {
            context.Result = new ConflictObjectResult(ConflictingTag);
            return;
        }
        if (!isNew)
        {
            if (completion is not null) await completion.Task.WaitAsync(context.HttpContext.RequestAborted);
            context.Result = new ConflictObjectResult(UncertainOutcome);
            return;
        }

        await ExecuteAsync(id, completion!, next);
    }

    private (TaskCompletionSource? Completion, bool IsNew, bool Conflict) Claim(Guid id, string fingerprint)
    {
        lock (_sync)
        {
            if (_requests.TryGetValue(id, out var prior)) return (prior.Completion, false, prior.Fingerprint != fingerprint);
            if (_requests.Count == MaximumTrackedRequests)
            {
                if (!_completed.TryDequeue(out Guid oldest)) return (null, false, false);
                _requests.Remove(oldest);
            }

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _requests.Add(id, (fingerprint, completion));
            return (completion, true, false);
        }
    }

    private static string Fingerprint(ActionExecutingContext context)
    {
        var descriptor = (ControllerActionDescriptor)context.ActionDescriptor;
        var arguments = descriptor.Parameters.Where(parameter => parameter.ParameterType != typeof(CancellationToken))
            .Select(parameter => CanonicalArgument(
                context.ActionArguments.TryGetValue(parameter.Name, out var value) ? value : null));
        byte[] command = JsonSerializer.SerializeToUtf8Bytes(new
        {
            context.HttpContext.Request.Method,
            descriptor.ControllerName,
            descriptor.ActionName,
            Arguments = arguments
        });
        return Convert.ToHexString(SHA256.HashData(command));
    }

    private static object? CanonicalArgument(object? value) => value switch
    {
        CreateSimulationRequest request => request.Capacity ?? 4096,
        null => 4096,
        FreeMemoryRequest request when ulong.TryParse(request.AllocationId, NumberStyles.None, CultureInfo.InvariantCulture,
            out ulong id) && request.AllocationId.All(char.IsAsciiDigit) => id,
        _ => value
    };

    private async Task ExecuteAsync(Guid id, TaskCompletionSource completion, ActionExecutionDelegate next)
    {
        try
        {
            await next();
        }
        finally
        {
            lock (_sync)
            {
                _completed.Enqueue(id);
                completion.SetResult();
            }
        }
    }
}
