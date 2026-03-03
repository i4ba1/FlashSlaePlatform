using System.Net;
using FlashSale.Core.DTOs;
using FlashSale.Core.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Azure.WebJobs.Extensions.OpenApi.Core.Attributes;
using Microsoft.OpenApi.Models;

namespace FlashSale.Api.Functions;

public class OrderFunctions
{
    private readonly IUnitOfWork _unitOfWork;
    public OrderFunctions(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    [Function("GetOrder")]
    [OpenApiOperation(operationId: "GetOrder", tags: ["Orders"], Summary = "Get order by ID", Description = "Returns a single order by its unique identifier, including status and processing details.")]
    [OpenApiParameter(name: "id", In = ParameterLocation.Path, Required = true, Type = typeof(Guid), Description = "The order ID")]
    [OpenApiResponseWithBody(statusCode: HttpStatusCode.OK, contentType: "application/json", bodyType: typeof(OrderResponse), Description = "The order details")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.NotFound, Description = "Order not found")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.BadRequest, Description = "Invalid ID format")]
    public async Task<HttpResponseData> GetOrder(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "orders/{id}")] HttpRequestData req,
        string id)
    {
        if (!Guid.TryParse(id, out var orderId))
            return req.CreateResponse(HttpStatusCode.BadRequest);

        var order = await _unitOfWork.Orders.GetByIdAsync(orderId);
        if (order is null)
            return req.CreateResponse(HttpStatusCode.NotFound);

        var response = req.CreateResponse(HttpStatusCode.OK);
        await response.WriteAsJsonAsync(new OrderResponse(
            order.Id, order.TicketTypeId, order.CustomerEmail,
            order.Quantity, order.TotalPrice, order.Status,
            order.CreatedAt, order.ProcessedAt));
        return response;
    }
}
