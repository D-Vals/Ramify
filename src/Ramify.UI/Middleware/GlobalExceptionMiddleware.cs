#nullable enable

using Ramify.UI.Models.Responses;
using Ramify.Infrastructure.Programs;

namespace Ramify.UI.Middleware;

internal sealed class GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BadHttpRequestException exception) when (
            exception.StatusCode == StatusCodes.Status413PayloadTooLarge && !context.Response.HasStarted)
        {
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            await context.Response.WriteAsJsonAsync(new SimulationApiError("REQUEST_TOO_LARGE"));
        }
        catch (Exception exception) when (!context.Response.HasStarted &&
            context.Request.Path.StartsWithSegments("/api/saved-programs") && SavedProgramStorage.IsBusy(exception))
        {
            logger.LogWarning("Saved-program store is busy. Trace identifier {TraceIdentifier}.", context.TraceIdentifier);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new SimulationApiError("SAVED_PROGRAM_STORE_UNAVAILABLE"));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unhandled request failure. Trace identifier {TraceIdentifier}.", context.TraceIdentifier);
            if (context.Response.HasStarted)
            {
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(SimulationApiError.InternalError);
        }
    }
}
