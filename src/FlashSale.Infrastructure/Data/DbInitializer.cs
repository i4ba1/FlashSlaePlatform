using FlashSale.Core.Entities;
using FlashSale.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlashSale.Infrastructure.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FlashSaleDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("DbInitializer");

        await context.Database.MigrateAsync();

        if (await context.Events.AnyAsync())
        {
            logger.LogInformation("Database already contains events. Skipping seed.");
            return;
        }

        var events = CreateSeedEvents();
        await context.Events.AddRangeAsync(events);
        await context.SaveChangesAsync();

        logger.LogInformation("Seeded database with {EventCount} default event(s).", events.Count);
    }

    private static List<Event> CreateSeedEvents()
    {
        // Use a wide sale window so the seeded ticket types are reservable out of the box.
        var saleStartsAt = DateTime.UtcNow.AddDays(-1);
        var saleEndsAt = DateTime.UtcNow.AddYears(1);

        return
        [
            new Event
            {
                Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
                Name = "Summer Music Festival 2026",
                Description = "A 3-day outdoor music festival featuring top artists.",
                Venue = "Central Park Arena",
                EventDate = new DateTime(2026, 7, 15, 18, 0, 0, DateTimeKind.Utc),
                Status = EventStatus.Published,
                CreatedAt = DateTime.UtcNow,
                TicketTypes =
                [
                    new TicketType
                    {
                        Id = Guid.Parse("22222222-2222-2222-2222-222222222222"),
                        Name = "General Admission",
                        Price = 49.99m,
                        TotalQuantity = 500,
                        AvailableQuantity = 500,
                        SaleStartsAt = saleStartsAt,
                        SaleEndsAt = saleEndsAt
                    },
                    new TicketType
                    {
                        Id = Guid.Parse("33333333-3333-3333-3333-333333333333"),
                        Name = "VIP Pass",
                        Price = 149.99m,
                        TotalQuantity = 100,
                        AvailableQuantity = 100,
                        SaleStartsAt = saleStartsAt,
                        SaleEndsAt = saleEndsAt
                    }
                ]
            },
            new Event
            {
                Id = Guid.Parse("44444444-4444-4444-4444-444444444444"),
                Name = "Tech Conference 2026",
                Description = "Annual technology conference with keynote speakers and workshops.",
                Venue = "Convention Center",
                EventDate = new DateTime(2026, 9, 10, 9, 0, 0, DateTimeKind.Utc),
                Status = EventStatus.Published,
                CreatedAt = DateTime.UtcNow,
                TicketTypes =
                [
                    new TicketType
                    {
                        Id = Guid.Parse("55555555-5555-5555-5555-555555555555"),
                        Name = "Standard Pass",
                        Price = 99.99m,
                        TotalQuantity = 250,
                        AvailableQuantity = 250,
                        SaleStartsAt = saleStartsAt,
                        SaleEndsAt = saleEndsAt
                    }
                ]
            }
        ];
    }
}
