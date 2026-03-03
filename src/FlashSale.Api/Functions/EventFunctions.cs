using System.Net;
using System.Text.Json;
using FlashSale.Core.DTOs;
using FlashSale.Core.Entities;
using FlashSale.Core.Enums;
using FlashSale.Core.Interfaces;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Azure.WebJobs.Extensions.OpenApi.Core.Attributes;
using Microsoft.Azure.WebJobs.Extensions.OpenApi.Core.Enums;
using Microsoft.OpenApi.Models;

namespace FlashSale.Api.Functions;

public class EventFunctions
{
    private readonly IUnitOfWork _unitOfWork;
    public EventFunctions(IUnitOfWork unitOfWork) => _unitOfWork = unitOfWork;

    [Function("GetEvents")]
    [OpenApiOperation(operationId: "GetEvents", tags: ["Events"], Summary = "Get all events", Description = "Returns a list of all events with their ticket types.")]
    [OpenApiResponseWithBody(statusCode: HttpStatusCode.OK, contentType: "application/json", bodyType: typeof(List<EventResponse>), Description = "List of events")]
    public async Task<HttpResponseData> GetEvents(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "events")] HttpRequestData req)
    {
        var events = await _unitOfWork.Events.GetAllAsync();
        var response = req.CreateResponse(HttpStatusCode.OK);
        await response.WriteAsJsonAsync(events.Select(MapToResponse).ToList());
        return response;
    }

    [Function("GetEventById")]
    [OpenApiOperation(operationId: "GetEventById", tags: ["Events"], Summary = "Get event by ID", Description = "Returns a single event by its unique identifier.")]
    [OpenApiParameter(name: "id", In = ParameterLocation.Path, Required = true, Type = typeof(Guid), Description = "The event ID")]
    [OpenApiResponseWithBody(statusCode: HttpStatusCode.OK, contentType: "application/json", bodyType: typeof(EventResponse), Description = "The event")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.NotFound, Description = "Event not found")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.BadRequest, Description = "Invalid ID format")]
    public async Task<HttpResponseData> GetEventById(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "events/{id}")] HttpRequestData req,
        string id)
    {
        if (!Guid.TryParse(id, out var eventId))
            return req.CreateResponse(HttpStatusCode.BadRequest);

        var evt = await _unitOfWork.Events.GetByIdAsync(eventId);
        if (evt is null)
            return req.CreateResponse(HttpStatusCode.NotFound);

        var response = req.CreateResponse(HttpStatusCode.OK);
        await response.WriteAsJsonAsync(MapToResponse(evt));
        return response;
    }

    [Function("CreateEvent")]
    [OpenApiOperation(operationId: "CreateEvent", tags: ["Events"], Summary = "Create a new event", Description = "Creates a new event with one or more ticket types.")]
    [OpenApiRequestBody(contentType: "application/json", bodyType: typeof(CreateEventRequest), Required = true, Description = "Event creation payload")]
    [OpenApiResponseWithBody(statusCode: HttpStatusCode.Created, contentType: "application/json", bodyType: typeof(EventResponse), Description = "The created event")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.BadRequest, Description = "Invalid request body")]
    public async Task<HttpResponseData> CreateEvent(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "events")] HttpRequestData req)
    {
        var body = await JsonSerializer.DeserializeAsync<CreateEventRequest>(req.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (body is null)
            return req.CreateResponse(HttpStatusCode.BadRequest);

        var evt = new Event
        {
            Id = Guid.NewGuid(),
            Name = body.Name,
            Description = body.Description,
            Venue = body.Venue,
            EventDate = body.EventDate,
            Status = EventStatus.Draft,
            TicketTypes = body.TicketTypes.Select(t => new TicketType
            {
                Id = Guid.NewGuid(),
                Name = t.Name,
                Price = t.Price,
                TotalQuantity = t.TotalQuantity,
                AvailableQuantity = t.TotalQuantity,
                SaleStartsAt = t.SaleStartsAt,
                SaleEndsAt = t.SaleEndsAt
            }).ToList()
        };

        await _unitOfWork.Events.AddAsync(evt);
        await _unitOfWork.SaveChangesAsync();

        var response = req.CreateResponse(HttpStatusCode.Created);
        await response.WriteAsJsonAsync(MapToResponse(evt));
        return response;
    }

    [Function("UpdateEvent")]
    [OpenApiOperation(operationId: "UpdateEvent", tags: ["Events"], Summary = "Update an event", Description = "Updates an existing event's details.")]
    [OpenApiParameter(name: "id", In = ParameterLocation.Path, Required = true, Type = typeof(Guid), Description = "The event ID")]
    [OpenApiRequestBody(contentType: "application/json", bodyType: typeof(UpdateEventRequest), Required = true, Description = "Event update payload")]
    [OpenApiResponseWithBody(statusCode: HttpStatusCode.OK, contentType: "application/json", bodyType: typeof(EventResponse), Description = "The updated event")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.NotFound, Description = "Event not found")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.BadRequest, Description = "Invalid request")]
    public async Task<HttpResponseData> UpdateEvent(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "events/{id}")] HttpRequestData req,
        string id)
    {
        if (!Guid.TryParse(id, out var eventId))
            return req.CreateResponse(HttpStatusCode.BadRequest);

        var evt = await _unitOfWork.Events.GetByIdAsync(eventId);
        if (evt is null)
            return req.CreateResponse(HttpStatusCode.NotFound);

        var body = await JsonSerializer.DeserializeAsync<UpdateEventRequest>(req.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (body is null)
            return req.CreateResponse(HttpStatusCode.BadRequest);

        evt.Name = body.Name;
        evt.Description = body.Description;
        evt.Venue = body.Venue;
        evt.EventDate = body.EventDate;
        evt.Status = body.Status;
        evt.UpdatedAt = DateTime.UtcNow;

        _unitOfWork.Events.Update(evt);
        await _unitOfWork.SaveChangesAsync();

        var response = req.CreateResponse(HttpStatusCode.OK);
        await response.WriteAsJsonAsync(MapToResponse(evt));
        return response;
    }

    [Function("DeleteEvent")]
    [OpenApiOperation(operationId: "DeleteEvent", tags: ["Events"], Summary = "Delete an event", Description = "Deletes an event by its unique identifier.")]
    [OpenApiParameter(name: "id", In = ParameterLocation.Path, Required = true, Type = typeof(Guid), Description = "The event ID")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.NoContent, Description = "Event deleted successfully")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.NotFound, Description = "Event not found")]
    [OpenApiResponseWithoutBody(statusCode: HttpStatusCode.BadRequest, Description = "Invalid ID format")]
    public async Task<HttpResponseData> DeleteEvent(
        [HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "events/{id}")] HttpRequestData req,
        string id)
    {
        if (!Guid.TryParse(id, out var eventId))
            return req.CreateResponse(HttpStatusCode.BadRequest);

        var evt = await _unitOfWork.Events.GetByIdAsync(eventId);
        if (evt is null)
            return req.CreateResponse(HttpStatusCode.NotFound);

        _unitOfWork.Events.Delete(evt);
        await _unitOfWork.SaveChangesAsync();

        return req.CreateResponse(HttpStatusCode.NoContent);
    }

    private static EventResponse MapToResponse(Event evt) => new(
        evt.Id,
        evt.Name,
        evt.Description,
        evt.Venue,
        evt.EventDate,
        evt.Status,
        evt.CreatedAt,
        evt.TicketTypes.Select(t => new TicketTypeResponse(
            t.Id, t.Name, t.Price, t.TotalQuantity,
            t.AvailableQuantity, t.SaleStartsAt, t.SaleEndsAt
        )).ToList());
}
