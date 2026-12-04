#nullable enable

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Ramify.Application.Services;
using Ramify.UI.Controllers;
using Ramify.UI.Models.Requests;
using Ramify.UI.Models.Responses;

namespace Ramify.UI.Validation;

internal sealed class InvalidRequestFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.ModelState.IsValid ||
            (context.Controller is SavedProgramsController && !ValidateSavedProgram(context)))
        {
            context.Result = new BadRequestObjectResult(SimulationApiError.InvalidRequest);
        }
    }

    private static bool ValidateSavedProgram(ActionExecutingContext context)
    {
        if (context.RouteData.Values.TryGetValue("id", out var id) &&
            !Guid.TryParseExact(id as string, "D", out _)) return false;
        if (!HttpMethods.IsPost(context.HttpContext.Request.Method) &&
            !HttpMethods.IsPut(context.HttpContext.Request.Method)) return true;
        if (!context.ActionArguments.TryGetValue("request", out var value) || value is not SaveProgramRequest request ||
            SavedProgramService.Validate(request.Name, request.Source, request.Capacity, request.Strategy) is not { } content)
            return false;
        context.ActionArguments["request"] = request with { Name = content.Name };
        return true;
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
