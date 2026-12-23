using System;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using CommuteTrackerService.Models;
using CommuteTrackerService.Tests.Infrastructure;
using Xunit;

namespace CommuteTrackerService.Tests
{
    public class CommutesControllerTests : ApiTest
    {
        private SeedIds _ids;
        private int _commuteId;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _ids = await Api.SeedLookupsAsync();
            _commuteId = await Api.InsertAsync(new Commute
            {
                StartTime = new DateTime(2026, 3, 2, 7, 0, 0),
                EndTime = new DateTime(2026, 3, 2, 7, 45, 0),
                DestinationId = _ids.Destination,
                Notes = "seeded"
            });
            await Api.InsertAsync(new CommuteLeg
            {
                CommuteId = _commuteId, DestinationId = _ids.Destination, DelayReasonId = _ids.NoDelay,
                FareClassId = _ids.FareClass, RouteId = _ids.Route
            });
        }

        /// <summary>
        /// The commute list includes each commute's legs.
        /// </summary>
        [Fact]
        public async Task GetAll_IncludesLegs()
        {
            var body = await GetJsonAsync("/api/Commutes");

            Assert.Equal(1, body.GetArrayLength());
            Assert.Equal(1, body[0].GetProperty("commuteLegs").GetArrayLength());
        }

        /// <summary>
        /// A single commute is returned with its legs.
        /// </summary>
        [Fact]
        public async Task GetById_IncludesLegs()
        {
            var body = await GetJsonAsync($"/api/Commutes/{_commuteId}");

            Assert.Equal("seeded", body.GetProperty("notes").GetString());
            Assert.Equal(1, body.GetProperty("commuteLegs").GetArrayLength());
        }

        /// <summary>
        /// Requesting a commute id that does not exist returns 404 instead of throwing.
        /// </summary>
        [Fact]
        public async Task GetById_Missing_Returns404()
        {
            var response = await Client.GetAsync("/api/Commutes/999");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// Commutes can't be edited through the API: PUT returns 405.
        /// </summary>
        [Fact]
        public async Task Put_IsNotExposed()
        {
            var response = await Client.PutAsJsonAsync($"/api/Commutes/{_commuteId}", new { id = _commuteId });
            Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        }

        /// <summary>
        /// DELETE is intentionally disabled for commutes: it returns 404 even for a real id, and the row remains.
        /// </summary>
        [Fact]
        public async Task Delete_IsDisabled_RowSurvives()
        {
            var response = await Client.DeleteAsync($"/api/Commutes/{_commuteId}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/Commutes/{_commuteId}")).StatusCode);
        }
    }
}
