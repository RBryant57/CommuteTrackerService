using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using CommuteTrackerService.Models;
using CommuteTrackerService.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommuteTrackerService.Tests
{
    public class CommuteLegsControllerTests : ApiTest
    {
        private static readonly DateTime Morning = new(2026, 3, 2, 7, 0, 0);
        private SeedIds _ids;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _ids = await Api.SeedLookupsAsync();
        }

        private CommuteLeg Leg(int startMin, int endMin, int delaySeconds = 0, string notes = null,
                               int? destinationId = null, int? commuteId = null) => new()
        {
            StartTime = Morning.AddMinutes(startMin),
            EndTime = Morning.AddMinutes(endMin),
            DestinationId = destinationId ?? _ids.Destination,
            DelayReasonId = _ids.NoDelay,
            DelaySeconds = delaySeconds,
            FareClassId = _ids.FareClass,
            RouteId = _ids.Route,
            CommuteId = commuteId,
            Notes = notes
        };

        /// <summary>
        /// Legs can't be created on their own, only together with a commute. POST to /api/CommuteLegs returns 405.
        /// </summary>
        [Fact]
        public async Task Post_IsNotExposed()
        {
            var response = await Client.PostAsJsonAsync("/api/CommuteLegs", Leg(0, 10));
            Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        }

        /// <summary>
        /// GET /api/CommuteLegs returns every leg in the database.
        /// </summary>
        [Fact]
        public async Task GetAll_ReturnsLegs()
        {
            await Api.InsertAsync(Leg(0, 10));
            await Api.InsertAsync(Leg(12, 30));

            Assert.Equal(2, (await GetJsonAsync("/api/CommuteLegs")).GetArrayLength());
        }

        /// <summary>
        /// Requesting a leg id that does not exist returns 404.
        /// </summary>
        [Fact]
        public async Task GetById_Missing_Returns404()
        {
            var response = await Client.GetAsync("/api/CommuteLegs/999");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// Lookup by commute id returns that commute's legs and none belonging to other commutes.
        /// </summary>
        [Fact]
        public async Task GetByCommuteId_ReturnsOnlyThatCommutesLegs()
        {
            var first = await Api.InsertAsync(new Commute
            {
                StartTime = Morning, EndTime = Morning.AddMinutes(30), DestinationId = _ids.Destination
            });
            var second = await Api.InsertAsync(new Commute
            {
                StartTime = Morning.AddMinutes(600), EndTime = Morning.AddMinutes(630), DestinationId = _ids.Destination
            });
            await Api.InsertAsync(Leg(0, 10, commuteId: first));
            await Api.InsertAsync(Leg(12, 30, commuteId: first));
            await Api.InsertAsync(Leg(600, 630, commuteId: second));

            var body = await GetJsonAsync($"/api/CommuteLegs/GetCommuteLegByCommuteId/{first}");

            Assert.Equal(2, body.GetArrayLength());
            Assert.All(body.EnumerateArray(), l => Assert.Equal(first, l.GetProperty("commuteId").GetInt32()));
        }

        /// <summary>
        /// Lookup by a commute id that does not exist returns an empty array rather than a 404.
        /// </summary>
        [Fact]
        public async Task GetByCommuteId_Unknown_ReturnsEmptyArray()
        {
            var body = await GetJsonAsync("/api/CommuteLegs/GetCommuteLegByCommuteId/999");
            Assert.Equal(0, body.GetArrayLength());
        }

        /// <summary>
        /// A valid update returns 204 and the new values are saved.
        /// </summary>
        [Fact]
        public async Task Put_Valid_Returns204_AndPersists()
        {
            var id = await Api.InsertAsync(Leg(0, 10));
            var update = Leg(0, 15, notes: "edited");
            update.Id = id;

            var response = await Client.PutAsJsonAsync($"/api/CommuteLegs/{id}", update);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var saved = await Api.DbAsync(db => db.CommuteLegs.SingleAsync());
            Assert.Equal("edited", saved.Notes);
            Assert.Equal(Morning.AddMinutes(15), saved.EndTime);
        }

        /// <summary>
        /// An update whose body id differs from the id in the URL is rejected with 400.
        /// </summary>
        [Fact]
        public async Task Put_IdMismatch_Returns400()
        {
            var id = await Api.InsertAsync(Leg(0, 10));
            var update = Leg(0, 15);
            update.Id = id + 1;

            var response = await Client.PutAsJsonAsync($"/api/CommuteLegs/{id}", update);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// Updating a leg that does not exist returns 404.
        /// </summary>
        [Fact]
        public async Task Put_Missing_Returns404()
        {
            var update = Leg(0, 15);
            update.Id = 999;

            var response = await Client.PutAsJsonAsync("/api/CommuteLegs/999", update);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// DELETE is intentionally disabled for legs: it returns 404 even for a real id, and the row remains.
        /// </summary>
        [Fact]
        public async Task Delete_IsDisabled_RowSurvives()
        {
            var id = await Api.InsertAsync(Leg(0, 10));

            var response = await Client.DeleteAsync($"/api/CommuteLegs/{id}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(1, await Api.DbAsync(db => db.CommuteLegs.CountAsync()));
        }
    }
}
