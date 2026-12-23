using System;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using CommuteTrackerService.Models;
using CommuteTrackerService.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommuteTrackerService.Tests
{
    public class PassConditionsControllerTests : ApiTest
    {
        private SeedIds _ids;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _ids = await Api.SeedLookupsAsync();
        }

        private object Body(int minutes, int usual, int reasonId, int id = 0) => new
        {
            id, date = new DateTime(2026, 3, 2, 8, 0, 0), minutes, usualMinutes = usual,
            routeId = _ids.Route, delayReasonId = reasonId, notes = "test"
        };

        private Task<int> ExistingAsync() => Api.InsertAsync(new PassCondition
        {
            Date = new DateTime(2026, 3, 1), Minutes = 10, UsualMinutes = 10,
            RouteId = _ids.Route, DelayReasonId = _ids.NoDelay
        });

        /// <summary>
        /// GET /api/PassConditions returns the stored pass conditions.
        /// </summary>
        [Fact]
        public async Task GetAll_ReturnsRows()
        {
            await ExistingAsync();
            Assert.Equal(1, (await GetJsonAsync("/api/PassConditions")).GetArrayLength());
        }

        /// <summary>
        /// A pass condition can be fetched by id.
        /// </summary>
        [Fact]
        public async Task GetById_Existing_ReturnsRow()
        {
            var id = await ExistingAsync();
            Assert.Equal(10, (await GetJsonAsync($"/api/PassConditions/{id}")).GetProperty("minutes").GetInt32());
        }

        /// <summary>
        /// Requesting a pass condition id that does not exist returns 404.
        /// </summary>
        [Fact]
        public async Task GetById_Missing_Returns404()
        {
            var response = await Client.GetAsync("/api/PassConditions/999");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        // ---- Delay reason rule, on create ----

        /// <summary>
        /// A pass at or under its usual time can be created with a delay reason of "None".
        /// </summary>
        [Theory]
        [InlineData(5, 10)]   // faster than usual
        [InlineData(10, 10)]  // exactly usual (boundary)
        [InlineData(0, 0)]
        public async Task Post_NotOverUsual_AllowsNone(int minutes, int usual)
        {
            var response = await Client.PostAsJsonAsync("/api/PassConditions", Body(minutes, usual, _ids.NoDelay));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        /// <summary>
        /// A pass that took even one minute longer than usual can't be created with a reason of "None".
        /// </summary>
        [Theory]
        [InlineData(11, 10)]  // one minute over (boundary)
        [InlineData(45, 10)]
        public async Task Post_OverUsual_WithNone_Returns400_AndStoresNothing(int minutes, int usual)
        {
            var response = await Client.PostAsJsonAsync("/api/PassConditions", Body(minutes, usual, _ids.NoDelay));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("A delay reason other than", await response.Content.ReadAsStringAsync());
            Assert.Equal(0, await Api.DbAsync(db => db.PassConditions.CountAsync()));
        }

        /// <summary>
        /// The "None" check can't be bypassed by different casing or by spaces around the name.
        /// </summary>
        [Theory]
        [InlineData("none")]
        [InlineData("NONE")]
        [InlineData("  None  ")]
        public async Task Post_OverUsual_NoneMatchIgnoresCaseAndWhitespace(string name)
        {
            await Api.DbAsync(async db =>
            {
                var reason = await db.DelayReasons.FindAsync(_ids.NoDelay);
                reason.Name = name;
                return await db.SaveChangesAsync();
            });

            var response = await Client.PostAsJsonAsync("/api/PassConditions", Body(20, 10, _ids.NoDelay));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// A slow pass that references a delay reason which does not exist is rejected with 400.
        /// </summary>
        [Fact]
        public async Task Post_OverUsual_UnknownReason_Returns400()
        {
            var response = await Client.PostAsJsonAsync("/api/PassConditions", Body(20, 10, 999));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// A slow pass is accepted when it has a real delay reason.
        /// </summary>
        [Fact]
        public async Task Post_OverUsual_WithRealReason_Returns201()
        {
            var response = await Client.PostAsJsonAsync("/api/PassConditions", Body(20, 10, _ids.Traffic));

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var fetched = await Client.GetAsync(response.Headers.Location);
            Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        }

        // ---- Delay reason rule, on update ----

        /// <summary>
        /// The delay reason rule also applies to updates, and a rejected update leaves the row unchanged.
        /// </summary>
        [Fact]
        public async Task Put_OverUsual_WithNone_Returns400_AndChangesNothing()
        {
            var id = await ExistingAsync();

            var response = await Client.PutAsJsonAsync($"/api/PassConditions/{id}", Body(30, 10, _ids.NoDelay, id));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(10, (await GetJsonAsync($"/api/PassConditions/{id}")).GetProperty("minutes").GetInt32());
        }

        /// <summary>
        /// Updating a slow pass to use a delay reason that does not exist is rejected with 400.
        /// </summary>
        [Fact]
        public async Task Put_OverUsual_UnknownReason_Returns400()
        {
            var id = await ExistingAsync();
            var response = await Client.PutAsJsonAsync($"/api/PassConditions/{id}", Body(30, 10, 999, id));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// Updating to a slower time is allowed when a real delay reason is supplied, and both values are saved.
        /// </summary>
        [Fact]
        public async Task Put_OverUsual_WithRealReason_Returns204_AndPersists()
        {
            var id = await ExistingAsync();

            var response = await Client.PutAsJsonAsync($"/api/PassConditions/{id}", Body(30, 10, _ids.Traffic, id));

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var body = await GetJsonAsync($"/api/PassConditions/{id}");
            Assert.Equal(30, body.GetProperty("minutes").GetInt32());
            Assert.Equal(_ids.Traffic, body.GetProperty("delayReasonId").GetInt32());
        }

        /// <summary>
        /// An update whose body id differs from the id in the URL is rejected with 400.
        /// </summary>
        [Fact]
        public async Task Put_IdMismatch_Returns400()
        {
            var id = await ExistingAsync();
            var response = await Client.PutAsJsonAsync($"/api/PassConditions/{id}", Body(10, 10, _ids.NoDelay, id + 1));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// Updating a pass condition that does not exist returns 404.
        /// </summary>
        [Fact]
        public async Task Put_Missing_Returns404()
        {
            var response = await Client.PutAsJsonAsync("/api/PassConditions/999", Body(10, 10, _ids.NoDelay, 999));
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// DELETE is intentionally disabled for pass conditions: it returns 404 even for a real id, and the row remains.
        /// </summary>
        [Fact]
        public async Task Delete_IsDisabled_RowSurvives()
        {
            var id = await ExistingAsync();

            var response = await Client.DeleteAsync($"/api/PassConditions/{id}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/PassConditions/{id}")).StatusCode);
        }
    }
}
