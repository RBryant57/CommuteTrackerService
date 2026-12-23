using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CommuteTrackerService.Models;
using CommuteTrackerService.Tests.Infrastructure;
using Xunit;

namespace CommuteTrackerService.Tests
{
    public class RoutesControllerTests : ApiTest
    {
        private SeedIds _ids;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _ids = await Api.SeedLookupsAsync();
        }

        private object Body(int id = 0, string name = "Express") =>
            new { id, name, number = "160", miles = 12, type = _ids.RouteType };

        /// <summary>
        /// The route list includes each route's related RouteType.
        /// </summary>
        [Fact]
        public async Task GetAll_IncludesRouteType()
        {
            var body = await GetJsonAsync("/api/Routes");
            Assert.Equal(1, body.GetArrayLength());
            Assert.Equal("Bus", body[0].GetProperty("routeType").GetProperty("name").GetString());
        }

        /// <summary>
        /// A single route is returned with its related RouteType.
        /// </summary>
        [Fact]
        public async Task GetById_IncludesRouteType()
        {
            var body = await GetJsonAsync($"/api/Routes/{_ids.Route}");
            Assert.Equal("Rapid", body.GetProperty("name").GetString());
            Assert.Equal("Bus", body.GetProperty("routeType").GetProperty("name").GetString());
        }

        /// <summary>
        /// Requesting a route id that does not exist returns 404 instead of throwing.
        /// </summary>
        [Fact]
        public async Task GetById_Missing_Returns404()
        {
            var response = await Client.GetAsync("/api/Routes/999");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// The [JsonIgnore] back-reference collections stay out of the response, on both Route and its RouteType.
        /// </summary>
        [Fact]
        public async Task Json_OmitsReverseCollections()
        {
            var body = await GetJsonAsync($"/api/Routes/{_ids.Route}");
            Assert.False(body.TryGetProperty("commuteLegs", out _));
            Assert.False(body.TryGetProperty("commutesRoutes", out _));
            Assert.False(body.TryGetProperty("passConditions", out _));
            Assert.False(body.GetProperty("routeType").TryGetProperty("routes", out _));
        }

        /// <summary>
        /// Creating a route returns 201, and its name, number and miles are saved.
        /// </summary>
        [Fact]
        public async Task Post_Returns201_AndPersists()
        {
            var response = await Client.PostAsJsonAsync("/api/Routes", Body());

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var fetched = await Client.GetFromJsonAsync<JsonElement>(response.Headers.Location);
            Assert.Equal("Express", fetched.GetProperty("name").GetString());
            Assert.Equal("160", fetched.GetProperty("number").GetString());
            Assert.Equal(12, fetched.GetProperty("miles").GetInt32());
        }

        /// <summary>
        /// A route referencing a route type that does not exist fails the foreign key.
        /// </summary>
        [Fact]
        public async Task Post_UnknownRouteType_IsRejected()
        {
            var response = await Client.PostAsJsonAsync("/api/Routes", new { name = "X", number = "1", type = 999 });
            Assert.False(response.IsSuccessStatusCode);
        }

        /// <summary>
        /// Creating a route with a name that is already taken returns 409 Conflict.
        /// </summary>
        [Fact]
        public async Task Post_DuplicateName_Returns409()
        {
            var response = await Client.PostAsJsonAsync("/api/Routes", Body(name: "Rapid"));
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }

        /// <summary>
        /// Renaming a route to a name another route already has returns 409, and the route is untouched.
        /// </summary>
        [Fact]
        public async Task Put_RenameToExistingName_Returns409_AndChangesNothing()
        {
            var id = await Api.InsertAsync(new Route { Name = "Local", Number = "9", Type = _ids.RouteType });

            var response = await Client.PutAsJsonAsync($"/api/Routes/{id}", Body(id, "Rapid"));

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = await GetJsonAsync($"/api/Routes/{id}");
            Assert.Equal("Local", body.GetProperty("name").GetString());
        }

        /// <summary>
        /// A valid update returns 204 and the new name is saved.
        /// </summary>
        [Fact]
        public async Task Put_Valid_Returns204_AndPersists()
        {
            var response = await Client.PutAsJsonAsync($"/api/Routes/{_ids.Route}", Body(_ids.Route, "Renamed"));

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var body = await GetJsonAsync($"/api/Routes/{_ids.Route}");
            Assert.Equal("Renamed", body.GetProperty("name").GetString());
        }

        /// <summary>
        /// An update whose body id differs from the id in the URL is rejected with 400.
        /// </summary>
        [Fact]
        public async Task Put_IdMismatch_Returns400()
        {
            var response = await Client.PutAsJsonAsync($"/api/Routes/{_ids.Route}", Body(_ids.Route + 1));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// Updating a route that does not exist returns 404.
        /// </summary>
        [Fact]
        public async Task Put_Missing_Returns404()
        {
            var response = await Client.PutAsJsonAsync("/api/Routes/999", Body(999));
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// A route that nothing references can be deleted.
        /// </summary>
        [Fact]
        public async Task Delete_Unreferenced_RemovesRow()
        {
            var id = await Api.InsertAsync(new Route { Name = "Unused", Number = "9", Type = _ids.RouteType });

            var response = await Client.DeleteAsync($"/api/Routes/{id}");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(1, (await GetJsonAsync("/api/Routes")).GetArrayLength());
        }

        /// <summary>
        /// Deleting a route id that does not exist returns 404.
        /// </summary>
        [Fact]
        public async Task Delete_Missing_Returns404()
        {
            var response = await Client.DeleteAsync("/api/Routes/999");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// A route referenced by other data can't be deleted. Checks only that it fails, not which status code.
        /// </summary>
        [Fact]
        public async Task Delete_RouteInUse_IsRejected_AndRowSurvives()
        {
            await AddReferenceAsync();

            var response = await Client.DeleteAsync($"/api/Routes/{_ids.Route}");

            Assert.False(response.IsSuccessStatusCode);
            Assert.Equal(1, (await GetJsonAsync("/api/Routes")).GetArrayLength());
        }

        /// <summary>
        /// Deleting a route returns 409 if any table still references it, and the route remains.
        /// </summary>
        [Theory]
        [InlineData("CommuteLeg")]
        [InlineData("PassCondition")]
        [InlineData("CommutesRoute")]
        public async Task Delete_RouteInUse_Returns409(string referencedBy)
        {
            switch (referencedBy)
            {
                case "CommuteLeg":
                    await Api.InsertAsync(new CommuteLeg
                    {
                        RouteId = _ids.Route, DestinationId = _ids.Destination,
                        DelayReasonId = _ids.NoDelay, FareClassId = _ids.FareClass
                    });
                    break;
                case "PassCondition":
                    await AddReferenceAsync();
                    break;
                case "CommutesRoute":
                    var multiId = await Api.InsertAsync(new CommuteMultiRoute { Destination = _ids.Destination, Delay = _ids.NoDelay });
                    await Api.InsertAsync(new CommutesRoute { CommuteId = multiId, RouteId = _ids.Route });
                    break;
            }

            var response = await Client.DeleteAsync($"/api/Routes/{_ids.Route}");

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(1, (await GetJsonAsync("/api/Routes")).GetArrayLength());
        }

        private Task<int> AddReferenceAsync() => Api.InsertAsync(new PassCondition
        {
            RouteId = _ids.Route, DelayReasonId = _ids.NoDelay, Minutes = 5, UsualMinutes = 5
        });
    }
}
