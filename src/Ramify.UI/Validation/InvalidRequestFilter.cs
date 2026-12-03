#nullable enable

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Ramify.UI.Models.Responses;

namespace Ramify.UI.Validation;

internal sealed class InvalidRequestFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.ModelState.IsValid)
        {
            context.Result = new BadRequestObjectResult(SimulationApiError.InvalidRequest);
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}
