#nullable enable

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Ramify.UI.Controllers;
using Ramify.UI.Models.Responses;

namespace Ramify.UI.Validation;

internal sealed class SimulationMutationFilter : IAsyncActionFilter
{
    private const string RequestIdHeader = "X-Ramify-Request-Id";
    private const int MaximumTrackedRequests = 1024;
    private static readonly SimulationApiError UncertainOutcome = new("MUTATION_OUTCOME_UNKNOWN");
    private readonly object _sync = new();
    private readonly Dictionary<Guid, TaskCompletionSource> _requests = [];
    private readonly Queue<Guid> _completed = [];

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (context.Controller is not SimulationsController || HttpMethods.IsGet(request.Method) ||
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

        var (completion, isNew) = Claim(id);
        if (!isNew)
        {
            if (completion is not null) await completion.Task.WaitAsync(context.HttpContext.RequestAborted);
            context.Result = new ConflictObjectResult(UncertainOutcome);
            return;
        }

        await ExecuteAsync(id, completion!, next);
    }

    private (TaskCompletionSource? Completion, bool IsNew) Claim(Guid id)
    {
        lock (_sync)
        {
            if (_requests.TryGetValue(id, out var prior)) return (prior, false);
            if (_requests.Count == MaximumTrackedRequests)
            {
                if (!_completed.TryDequeue(out Guid oldest)) return (null, false);
                _requests.Remove(oldest);
            }

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _requests.Add(id, completion);
            return (completion, true);
        }
    }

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
