using System.Net;
using System.Text.Json;
using FlashSale.Core.DTOs;
using FlashSale.Core.Entities;
using FlashSale.Core.Enums;
using FlashSale.Core.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Azure.WebJobs.Extensions.OpenApi.Core.Attributes;
using Microsoft.OpenApi.Models;
using Microsoft.EntityFrameworkCore;

namespace FlashSale.Api.Functions;

public class TicketFunctions
{
    private const int MaxRetries = 3;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IQueueService _queueService;
    public TicketFunctions(IUnitOfWork unitOfWork, IQueueService queueService)
    {
        _unitOfWork = unitOfWork;
        _queueService = queueService;
    }

    [Function("ReserveTicket")]
    [OpenApiOperation(operationId: "ReserveTicket", tags: ["Tickets"], Summary = "Reserve tickets", Description = "Reserves tickets for a specific ticket type. Uses optimistic concurrency with retries for high-demand scenarios.")]
    [OpenApiRequestBody(contentType: "application/json", bodyType: typeof(ReserveTicketRequest), Required = true, Description = "Ticket reservation payload")]
    [OpenApiResponseWithBody(statusCode: HttpStatusCode.Created, contentType: "application/json", bodyType: typeof(OrderResponse), Description = "Reservation created successfully")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.BadRequest, Description = "Invalid request or sale not active or not enough tickets")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.NotFound, Description = "Ticket type not found")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.Conflict, Description = "High demand — retry the request")]
    public async Task<HttpResponseData> ReserveTicket(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "tickets/reserve")] HttpRequestData req)
    {
        var body = await JsonSerializer.DeserializeAsync<ReserveTicketRequest>(req.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (body is null || body.Quantity <= 0 || string.IsNullOrWhiteSpace(body.CustomerEmail))
            return req.CreateResponse(HttpStatusCode.BadRequest);

        for (int attempt = 0; attempt < MaxRetries; attempt++)
        {
            var ticketType = await _unitOfWork.TicketTypes.GetByIdAsync(body.TicketTypeId);
            if (ticketType is null)
                return req.CreateResponse(HttpStatusCode.NotFound);

            var now = DateTime.UtcNow;
            if (now < ticketType.SaleStartsAt || now > ticketType.SaleEndsAt)
            {
                var badWindow = req.CreateResponse(HttpStatusCode.BadRequest);
                await badWindow.WriteAsJsonAsync(new { error = "Sale is not currently active." });
                return badWindow;
            }

            if (ticketType.AvailableQuantity < body.Quantity)
            {
                var soldOut = req.CreateResponse(HttpStatusCode.BadRequest);
                await soldOut.WriteAsJsonAsync(new { error = "Not enough tickets available." });
                return soldOut;
            }

            ticketType.AvailableQuantity -= body.Quantity;

            var order = new Order
            {
                Id = Guid.NewGuid(),
                TicketTypeId = body.TicketTypeId,
                CustomerEmail = body.CustomerEmail,
                Quantity = body.Quantity,
                TotalPrice = ticketType.Price * body.Quantity,
                Status = OrderStatus.Pending
            };

            await _unitOfWork.Orders.AddAsync(order);

            try
            {
                await _unitOfWork.SaveChangesAsync();

                await _queueService.SendOrderMessageAsync(order.Id);

                var success = req.CreateResponse(HttpStatusCode.Created);
                await success.WriteAsJsonAsync(new OrderResponse(
                    order.Id, order.TicketTypeId, order.CustomerEmail,
                    order.Quantity, order.TotalPrice, order.Status,
                    order.CreatedAt, order.ProcessedAt));
                return success;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Optimistic concurrency conflict — retry with fresh data
            }
        }

        var conflict = req.CreateResponse(HttpStatusCode.Conflict);
        await conflict.WriteAsJsonAsync(
            new { error = "High demand. Please try again." });
        return conflict;
    }
}
