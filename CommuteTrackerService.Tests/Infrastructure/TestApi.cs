using System;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using CommuteTrackerService.Data;
using CommuteTrackerService.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Route = CommuteTrackerService.Models.Route;

namespace CommuteTrackerService.Tests.Infrastructure
{
    /// <summary>
    /// Boots the real service (real Startup, routing, model binding, JSON options) on a random
    /// localhost port, with GeneralContext pointed at a private in-memory SQLite database.
    /// Never touches SQL Server or appsettings connection strings.
    /// </summary>
    public sealed class TestApi : IAsyncDisposable
    {
        private readonly IHost _host;
        private readonly SqliteConnection _connection;

        public HttpClient Client { get; }

        private TestApi(IHost host, SqliteConnection connection, HttpClient client)
        {
            _host = host;
            _connection = connection;
            Client = client;
        }

        /// <param name="environment">ASP.NET Core environment name.</param>
        /// <param name="configureDb">Override the database provider. Default is in-memory SQLite.</param>
        public static async Task<TestApi> StartAsync(
            string environment = "Testing",
            Action<DbContextOptionsBuilder> configureDb = null)
        {
            SqliteConnection connection = null;
            if (configureDb == null)
            {
                // The database lives exactly as long as this connection is open.
                connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
                await connection.OpenAsync();
                configureDb = o => o.UseSqlite(connection);
            }

            var host = Host.CreateDefaultBuilder()
                .UseEnvironment(environment)
                .ConfigureLogging(l => l.ClearProviders())
                .ConfigureWebHostDefaults(web =>
                {
                    web.UseStartup<Startup>();
                    web.UseSetting(WebHostDefaults.ApplicationKey,
                        typeof(Startup).Assembly.GetName().Name);
                    web.UseUrls("http://127.0.0.1:0");
                })
                // Runs after Startup.ConfigureServices, so this replaces the SQL Server registration.
                .ConfigureServices(services =>
                {
                    foreach (var d in services.Where(d =>
                        d.ServiceType == typeof(DbContextOptions<GeneralContext>) ||
                        d.ServiceType == typeof(DbContextOptions)).ToList())
                    {
                        services.Remove(d);
                    }
                    services.AddDbContext<GeneralContext>(configureDb);
                })
                .Build();

            if (connection != null)
            {
                using var scope = host.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<GeneralContext>()
                    .Database.EnsureCreatedAsync();
            }

            await host.StartAsync();

            var address = host.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>().Addresses.First();

            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri(address)
            };

            return new TestApi(host, connection, client);
        }

        /// <summary>Run something against the database in its own scope, like a separate request.</summary>
        public async Task<T> DbAsync<T>(Func<GeneralContext, Task<T>> work)
        {
            using var scope = _host.Services.CreateScope();
            return await work(scope.ServiceProvider.GetRequiredService<GeneralContext>());
        }

        public Task<int> InsertAsync<TEntity>(TEntity entity) where TEntity : class =>
            DbAsync(async db =>
            {
                db.Add(entity);
                await db.SaveChangesAsync();
                return (int)db.Entry(entity).Property("Id").CurrentValue;
            });

        /// <summary>One of each lookup row, enough to satisfy every foreign key.</summary>
        public async Task<SeedIds> SeedLookupsAsync()
        {
            var ids = new SeedIds();
            ids.RouteType = await InsertAsync(new RouteType { Name = "Bus" });
            ids.Route = await InsertAsync(new Route { Name = "Rapid", Number = "150", Miles = 18, Type = ids.RouteType });
            ids.Destination = await InsertAsync(new Destination { Name = "Work" });
            ids.OtherDestination = await InsertAsync(new Destination { Name = "Home" });
            ids.NoDelay = await InsertAsync(new DelayReason { Name = "None" });
            ids.Traffic = await InsertAsync(new DelayReason { Name = "Traffic" });
            ids.FareClass = await InsertAsync(new FareClass { Name = "Adult" });
            return ids;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _host.StopAsync();
            _host.Dispose();
            if (_connection != null) await _connection.DisposeAsync();
        }
    }

    public sealed class SeedIds
    {
        public int RouteType, Route, Destination, OtherDestination, NoDelay, Traffic, FareClass;
    }
}
