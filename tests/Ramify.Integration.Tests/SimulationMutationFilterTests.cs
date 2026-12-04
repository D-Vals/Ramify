#nullable enable

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Ramify.Application.Services;
using Ramify.UI.Controllers;
using Ramify.UI.Validation;

namespace Ramify.Integration.Tests;

public sealed class SimulationMutationFilterTests
{
    [Fact]
    public async Task SaturationRejectsNewCommandsAndKeepsInFlightDuplicatesWaiting()
    {
        var filter = new SimulationMutationFilter();
        var sessions = new SimulationSessionManager();
        var controller = new SimulationsController(sessions, sessions);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executions = new List<Task>();
        Guid first = Guid.NewGuid();
        try
        {
            for (int index = 0; index < 1024; index++)
            {
                var context = Request(controller, index == 0 ? first : Guid.NewGuid());
                executions.Add(filter.OnActionExecutionAsync(context, async () =>
                {
                    await release.Task;
                    return new ActionExecutedContext(context, [], controller);
                }));
            }
            var refused = Request(controller, Guid.NewGuid());
            await filter.OnActionExecutionAsync(refused, Unreachable);
            Assert.IsType<ConflictObjectResult>(refused.Result);

            var duplicate = Request(controller, first);
            Task waiting = filter.OnActionExecutionAsync(duplicate, Unreachable);
            Assert.False(waiting.IsCompleted);
            executions.Add(waiting);
        }
        finally
        {
            release.SetResult();
            await Task.WhenAll(executions);
        }
    }

    private static ActionExecutingContext Request(SimulationsController controller, Guid tag)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Headers["X-Ramify-Request-Id"] = tag.ToString("D");
        var action = new ActionContext(http, new RouteData(), new ControllerActionDescriptor { ActionName = "Reset" },
            new ModelStateDictionary());
        return new ActionExecutingContext(action, [], new Dictionary<string, object?>(), controller);
    }

    private static Task<ActionExecutedContext> Unreachable() =>
        throw new InvalidOperationException("Rejected requests must never invoke the action.");
}
