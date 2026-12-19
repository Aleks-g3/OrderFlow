using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using OrderFlow.Api.Auth;
using OrderFlow.Api.Http;
using OrderFlow.Application.Abstractions;
using OrderFlow.Application.Orders;
using OrderFlow.Contracts.Orders;
using OrderFlow.Domain.Abstractions;

namespace OrderFlow.Api.Endpoints;

public static class OrdersEndpoints
{
    public static IEndpointRouteBuilder MapOrdersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders")
            .WithTags("Orders")
            .RequireRateLimiting(OrderRateLimiting.PolicyName);

        group.MapPost("/", async (
            [FromBody] CreateOrderRequest request,
            HttpContext httpContext,
            SubmitOrderHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!OrderAuth.CanAccess(httpContext.User, request.CustomerEmail))
                return Results.Forbid();

            try
            {
                var response = await handler.HandleAsync(request, cancellationToken);
                return Results.Accepted($"/api/orders/{response.OrderId}", response);
            }
            catch (ArgumentException ex)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [ex.Message] });
            }
            catch (DomainRuleViolationException ex)
            {
                return Results.UnprocessableEntity(new ProblemDetails
                {
                    Title = "Domain rule violation",
                    Detail = ex.Message,
                    Status = StatusCodes.Status422UnprocessableEntity
                });
            }
        }).RequireAuthorization(OrderAuth.WritePolicy);

        group.MapGet("/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            GetOrderByIdQueryHandler handler,
            CancellationToken cancellationToken) =>
        {
            var result = await handler.HandleAsync(id, cancellationToken);
            if (result is null)
                return Results.NotFound();

            if (!OrderAuth.CanAccess(httpContext.User, result.Order.CustomerEmail))
                return Results.Forbid();

            var etag = ETagHelper.Format(result.RowVersion);
            httpContext.Response.GetTypedHeaders().ETag = etag;

            if (httpContext.Request.Headers.TryGetValue(HeaderNames.IfNoneMatch, out var ifNoneMatch) &&
                ETagHelper.MatchesIfNoneMatch(ifNoneMatch.ToString(), etag))
            {
                return Results.StatusCode(StatusCodes.Status304NotModified);
            }

            return Results.Ok(result.Order);
        }).RequireAuthorization(OrderAuth.ReadPolicy);

        group.MapPost("/{id:guid}/cancel", async (
            Guid id,
            [FromBody] CancelOrderRequest? request,
            HttpContext httpContext,
            GetOrderByIdQueryHandler queryHandler,
            CancelOrderHandler handler,
            CancellationToken cancellationToken) =>
        {
            var existing = await queryHandler.HandleAsync(id, cancellationToken);
            if (existing is null)
                return Results.NotFound();

            if (!OrderAuth.CanAccess(httpContext.User, existing.Order.CustomerEmail))
                return Results.Forbid();

            if (!httpContext.Request.Headers.TryGetValue(HeaderNames.IfMatch, out var ifMatchValues))
            {
                return Results.Problem(
                    title: "Missing If-Match header",
                    detail: "Provide the current order ETag in the If-Match header.",
                    statusCode: StatusCodes.Status428PreconditionRequired);
            }

            if (!ETagHelper.TryMatchIfMatch(ifMatchValues.ToString(), existing.RowVersion, out var expectedRowVersion))
            {
                httpContext.Response.GetTypedHeaders().ETag = ETagHelper.Format(existing.RowVersion);
                return Results.Problem(
                    title: "Precondition failed",
                    detail: "If-Match must contain a valid strong ETag matching the current order ETag.",
                    statusCode: StatusCodes.Status412PreconditionFailed);
            }

            var outcome = await handler.HandleAsync(id, request?.Reason, expectedRowVersion, cancellationToken);

            return outcome switch
            {
                CancelOrderOutcome.NotFound => Results.NotFound(),
                CancelOrderOutcome.ValidationFailed(var message) =>
                    Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [message] }),
                CancelOrderOutcome.PreconditionFailed(var currentRowVersion) =>
                    ReturnWithETag(httpContext, currentRowVersion, StatusCodes.Status412PreconditionFailed),
                CancelOrderOutcome.InvalidTransition(var message) =>
                    Results.UnprocessableEntity(new ProblemDetails
                    {
                        Title = "Domain rule violation",
                        Detail = message,
                        Status = StatusCodes.Status422UnprocessableEntity
                    }),
                CancelOrderOutcome.Succeeded(var updatedRowVersion) =>
                    ReturnWithETag(httpContext, updatedRowVersion, StatusCodes.Status204NoContent),
                _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
            };
        }).RequireAuthorization(OrderAuth.WritePolicy);

        group.MapPost("/{id:guid}/reserve", async (
            Guid id,
            HttpContext httpContext,
            GetOrderByIdQueryHandler queryHandler,
            MarkOrderReservedHandler handler,
            CancellationToken cancellationToken) =>
        {
            try
            {
                await handler.HandleAsync(id, cancellationToken);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (DomainRuleViolationException ex)
            {
                return Results.UnprocessableEntity(new ProblemDetails
                {
                    Title = "Domain rule violation",
                    Detail = ex.Message,
                    Status = StatusCodes.Status422UnprocessableEntity
                });
            }
            catch (ConcurrencyConflictException)
            {
                var current = await queryHandler.HandleAsync(id, cancellationToken);
                if (current is null)
                    return Results.NotFound();

                return ReturnWithETag(httpContext, current.RowVersion, StatusCodes.Status412PreconditionFailed);
            }

            var updated = await queryHandler.HandleAsync(id, cancellationToken);
            if (updated is null)
                return Results.NotFound();

            return ReturnWithETag(httpContext, updated.RowVersion, StatusCodes.Status204NoContent);
        }).RequireAuthorization(OrderAuth.AdminPolicy);

        return app;
    }

    private static IResult ReturnWithETag(HttpContext httpContext, byte[] rowVersion, int statusCode)
    {
        httpContext.Response.GetTypedHeaders().ETag = ETagHelper.Format(rowVersion);
        return Results.StatusCode(statusCode);
    }
}