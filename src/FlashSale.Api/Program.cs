using Azure.Storage.Queues;
using FlashSale.Core.Interfaces;
using FlashSale.Infrastructure.Data;
using FlashSale.Infrastructure.Repositories;
using FlashSale.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices((context, services) =>
    {
        var configuration = context.Configuration;

        services.AddDbContext<FlashSaleDbContext>(options =>
            options.UseSqlServer(configuration["SqlConnectionString"]));

        services.AddSingleton(_ =>
            new QueueServiceClient(configuration["AzureWebJobsStorage"]));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IQueueService, AzureQueueService>();
    })
    .Build();

await DbInitializer.SeedAsync(host.Services);

host.Run();
