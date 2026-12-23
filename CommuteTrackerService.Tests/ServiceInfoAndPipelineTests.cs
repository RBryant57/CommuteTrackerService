using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CommuteTrackerService.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommuteTrackerService.Tests
{
    public class ServiceInfoControllerTests
    {
        // Real SQL Server provider pointed at a port nothing listens on. This exercises
        // connection string parsing and the "database is down" path without needing a server.
        private static Task<TestApi> StartAsync(string auth) => TestApi.StartAsync(
            configureDb: o => o.UseSqlServer(
                $"Server=127.0.0.1,1;Database=CommuteTest;{auth};Connect Timeout=1"));

        private const string SqlLogin = "User Id=leaky_user;Password=Leaky_Passw0rd";

        /// <summary>
        /// When the database is unreachable the endpoint still responds, reporting connected=false with an error message.
        /// </summary>
        [Fact]
        public async Task DatabaseDown_StillReturns200_WithConnectedFalse()
        {
            await using var api = await StartAsync(SqlLogin);

            var body = await api.Client.GetFromJsonAsync<JsonElement>("/api/ServiceInfo");

            var db = body.GetProperty("database");
            Assert.False(db.GetProperty("connected").GetBoolean());
            Assert.False(string.IsNullOrEmpty(db.GetProperty("error").GetString()));
        }

        /// <summary>
        /// Server, database name and authentication type are read from the connection string.
        /// </summary>
        [Fact]
        public async Task ReportsServerAndDatabaseName()
        {
            await using var api = await StartAsync(SqlLogin);

            var body = await api.Client.GetFromJsonAsync<JsonElement>("/api/ServiceInfo");

            var db = body.GetProperty("database");
            Assert.Equal("127.0.0.1,1", db.GetProperty("server").GetString());
            Assert.Equal("CommuteTest", db.GetProperty("name").GetString());
            Assert.Equal("SQL login", db.GetProperty("authentication").GetString());
        }

        /// <summary>
        /// Neither the SQL user name nor the password from the connection string appears in the response.
        /// </summary>
        [Fact]
        public async Task NeverReturnsCredentials()
        {
            await using var api = await StartAsync(SqlLogin);

            var json = await api.Client.GetStringAsync("/api/ServiceInfo");

            Assert.DoesNotContain("leaky_user", json);
            Assert.DoesNotContain("Leaky_Passw0rd", json);
        }

        /// <summary>
        /// A connection string using Integrated Security is reported as Windows authentication.
        /// </summary>
        [Fact]
        public async Task IntegratedSecurity_IsReportedAsWindows()
        {
            await using var api = await StartAsync("Integrated Security=True");

            var body = await api.Client.GetFromJsonAsync<JsonElement>("/api/ServiceInfo");

            Assert.Equal("Windows (integrated)",
                body.GetProperty("database").GetProperty("authentication").GetString());
        }

        /// <summary>
        /// The response identifies the assembly and hosting environment, and the version has no "+commit" suffix.
        /// </summary>
        [Fact]
        public async Task ReportsServiceNameAndEnvironment()
        {
            await using var api = await StartAsync(SqlLogin);

            var body = await api.Client.GetFromJsonAsync<JsonElement>("/api/ServiceInfo");

            var service = body.GetProperty("service");
            Assert.Equal("CommuteTrackerService", service.GetProperty("name").GetString());
            Assert.Equal("Testing", service.GetProperty("environment").GetString());
            Assert.DoesNotContain("+", service.GetProperty("version").GetString());
        }
    }

    public class PipelineTests : ApiTest
    {
        /// <summary>
        /// The OpenAPI document is generated and includes the API's endpoints (spot-checked with CommuteLegs).
        /// </summary>
        [Fact]
        public async Task SwaggerDocument_IsServed()
        {
            var body = await GetJsonAsync("/swagger/v1/swagger.json");
            Assert.True(body.GetProperty("paths").TryGetProperty("/api/CommuteLegs", out _));
        }

        /// <summary>
        /// A request from another origin gets Access-Control-Allow-Origin: *.
        /// </summary>
        [Fact]
        public async Task Cors_AllowsAnyOrigin()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/Destinations");
            request.Headers.Add("Origin", "http://example.test");

            var response = await Client.SendAsync(request);

            Assert.Equal("*", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        }

        /// <summary>
        /// The browser's OPTIONS preflight for a cross-origin PUT succeeds.
        /// </summary>
        [Fact]
        public async Task Cors_Preflight_AllowsPut()
        {
            var request = new HttpRequestMessage(HttpMethod.Options, "/api/Destinations/1");
            request.Headers.Add("Origin", "http://example.test");
            request.Headers.Add("Access-Control-Request-Method", "PUT");

            var response = await Client.SendAsync(request);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        /// <summary>
        /// In Production, an unhandled exception returns a 500 without the exception type or stack trace in the body.
        /// </summary>
        [Fact]
        public async Task Production_500_DoesNotLeakStackTrace()
        {
            await using var api = await TestApi.StartAsync(environment: "Production");

            // Any unhandled exception will do; a route with a nonexistent route type fails its foreign key.
            var response = await api.Client.PostAsJsonAsync("/api/Routes", new { name = "X", number = "1", type = 999 });

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("DbUpdateException", body);
            Assert.DoesNotContain(" at ", body);
        }
    }
}
