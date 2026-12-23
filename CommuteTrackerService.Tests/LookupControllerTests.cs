using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using CommuteTrackerService.Models;
using CommuteTrackerService.Tests.Infrastructure;
using Route = CommuteTrackerService.Models.Route;
using Xunit;

namespace CommuteTrackerService.Tests
{
    /// DelayReasons, Destinations, FareClasses and RouteTypes share the same shape and contract,
    /// so each test here runs once per controller.
    public class LookupControllerTests : ApiTest
    {
        private async Task<int> CreateAsync(string resource, string name)
        {
            var response = await Client.PostAsJsonAsync($"/api/{resource}", new { name, notes = "seed" });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        }

        /// <summary>
        /// With no rows in the table, the list endpoint returns an empty array.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task GetAll_Empty_ReturnsEmptyArray(string resource)
        {
            var body = await GetJsonAsync($"/api/{resource}");
            Assert.Equal(0, body.GetArrayLength());
        }

        /// <summary>
        /// The list endpoint returns all rows that have been created.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task GetAll_ReturnsEveryRow(string resource)
        {
            await CreateAsync(resource, "One");
            await CreateAsync(resource, "Two");

            var body = await GetJsonAsync($"/api/{resource}");
            Assert.Equal(2, body.GetArrayLength());
        }

        /// <summary>
        /// A row can be fetched by id, with its name and notes intact.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task GetById_Existing_ReturnsRow(string resource)
        {
            var id = await CreateAsync(resource, "One");

            var body = await GetJsonAsync($"/api/{resource}/{id}");
            Assert.Equal("One", body.GetProperty("name").GetString());
            Assert.Equal("seed", body.GetProperty("notes").GetString());
        }

        /// <summary>
        /// Requesting an id that does not exist returns 404.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task GetById_Missing_Returns404(string resource)
        {
            var response = await Client.GetAsync($"/api/{resource}/999");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// An id that can't be parsed as an integer is rejected by model binding with 400.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task GetById_NonNumericId_Returns400(string resource)
        {
            var response = await Client.GetAsync($"/api/{resource}/abc");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// Creating a row returns 201, and the Location header resolves to the new row.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Post_Returns201_WithWorkingLocationHeader(string resource)
        {
            var response = await Client.PostAsJsonAsync($"/api/{resource}", new { name = "One" });

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.NotNull(response.Headers.Location);
            var fetched = await Client.GetAsync(response.Headers.Location);
            Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        }

        /// <summary>
        /// A request body that is not valid JSON is rejected with 400.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Post_MalformedJson_Returns400(string resource)
        {
            var content = new System.Net.Http.StringContent("{ nope", System.Text.Encoding.UTF8, "application/json");
            var response = await Client.PostAsync($"/api/{resource}", content);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// A valid update returns 204 and both name and notes are saved.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Put_Valid_Returns204_AndPersists(string resource)
        {
            var id = await CreateAsync(resource, "One");

            var response = await Client.PutAsJsonAsync($"/api/{resource}/{id}", new { id, name = "Renamed", notes = "changed" });

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var body = await GetJsonAsync($"/api/{resource}/{id}");
            Assert.Equal("Renamed", body.GetProperty("name").GetString());
            Assert.Equal("changed", body.GetProperty("notes").GetString());
        }

        /// <summary>
        /// An update whose body id differs from the URL id is rejected, and the existing row is untouched.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Put_IdMismatch_Returns400_AndChangesNothing(string resource)
        {
            var id = await CreateAsync(resource, "One");

            var response = await Client.PutAsJsonAsync($"/api/{resource}/{id}", new { id = id + 1, name = "Renamed" });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await GetJsonAsync($"/api/{resource}/{id}");
            Assert.Equal("One", body.GetProperty("name").GetString());
        }

        /// <summary>
        /// An update with no id in the body is rejected, because the missing id binds as 0 and won't match the URL.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Put_IdOmittedFromBody_Returns400(string resource)
        {
            // Regression guard for the front end's id-merge bug: a body without id binds as 0.
            var id = await CreateAsync(resource, "One");

            var response = await Client.PutAsJsonAsync($"/api/{resource}/{id}", new { name = "Renamed" });

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// Updating a row that does not exist returns 404.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Put_Missing_Returns404(string resource)
        {
            var response = await Client.PutAsJsonAsync($"/api/{resource}/999", new { id = 999, name = "Ghost" });
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// Deleting a row returns it in the response, and it can no longer be fetched afterwards.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Delete_Existing_ReturnsDeletedRow_AndRemovesIt(string resource)
        {
            var id = await CreateAsync(resource, "One");

            var response = await Client.DeleteAsync($"/api/{resource}/{id}");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(id, body.GetProperty("id").GetInt32());
            Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/{resource}/{id}")).StatusCode);
        }

        /// <summary>
        /// Deleting an id that does not exist returns 404.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Delete_Missing_Returns404(string resource)
        {
            var response = await Client.DeleteAsync($"/api/{resource}/999");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        /// <summary>
        /// The unique index on Name blocks a second row with the same name. Checks only that it fails, not which status code.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Post_DuplicateName_IsRejected_AndNotStored(string resource)
        {
            await CreateAsync(resource, "One");

            var response = await Client.PostAsJsonAsync($"/api/{resource}", new { name = "One" });

            Assert.False(response.IsSuccessStatusCode);
            Assert.Equal(1, (await GetJsonAsync($"/api/{resource}")).GetArrayLength());
        }

        /// <summary>
        /// Creating a row with a name that is already taken returns 409 Conflict.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Post_DuplicateName_Returns409(string resource)
        {
            await CreateAsync(resource, "One");

            var response = await Client.PostAsJsonAsync($"/api/{resource}", new { name = "One" });

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("already exists", await response.Content.ReadAsStringAsync());
        }

        /// <summary>
        /// Renaming a row to a name another row already has returns 409, and the row is untouched.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Put_RenameToExistingName_Returns409_AndChangesNothing(string resource)
        {
            await CreateAsync(resource, "One");
            var id = await CreateAsync(resource, "Two");

            var response = await Client.PutAsJsonAsync($"/api/{resource}/{id}", new { id, name = "One" });

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = await GetJsonAsync($"/api/{resource}/{id}");
            Assert.Equal("Two", body.GetProperty("name").GetString());
        }

        /// <summary>
        /// A row can be updated without changing its name. The duplicate check must not match the row itself.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons")] [InlineData("Destinations")] [InlineData("FareClasses")] [InlineData("RouteTypes")]
        public async Task Put_KeepingItsOwnName_Returns204(string resource)
        {
            var id = await CreateAsync(resource, "One");

            var response = await Client.PutAsJsonAsync($"/api/{resource}/{id}", new { id, name = "One", notes = "changed" });

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        /// <summary>
        /// A row that is referenced from another table can't be deleted: the API returns 409 and the row remains.
        /// Runs once for every foreign key that points at a lookup table.
        /// </summary>
        [Theory]
        [InlineData("DelayReasons", "CommuteLeg")]
        [InlineData("DelayReasons", "CommuteMultiRoute")]
        [InlineData("DelayReasons", "PassCondition")]
        [InlineData("Destinations", "Commute")]
        [InlineData("Destinations", "CommuteLeg")]
        [InlineData("Destinations", "CommuteMultiRoute")]
        [InlineData("FareClasses", "CommuteLeg")]
        [InlineData("RouteTypes", "Route")]
        public async Task Delete_InUse_Returns409_AndRowSurvives(string resource, string referencedBy)
        {
            var ids = await Api.SeedLookupsAsync();
            var id = await CreateAsync(resource, "Target");

            int Pick(string owner, int fallback) => resource == owner ? id : fallback;
            var reason = Pick("DelayReasons", ids.NoDelay);
            var destination = Pick("Destinations", ids.Destination);

            switch (referencedBy)
            {
                case "Commute":
                    await Api.InsertAsync(new Commute { DestinationId = destination });
                    break;
                case "CommuteLeg":
                    await Api.InsertAsync(new CommuteLeg
                    {
                        DestinationId = destination, DelayReasonId = reason,
                        FareClassId = Pick("FareClasses", ids.FareClass), RouteId = ids.Route
                    });
                    break;
                case "CommuteMultiRoute":
                    await Api.InsertAsync(new CommuteMultiRoute { Destination = destination, Delay = reason });
                    break;
                case "PassCondition":
                    await Api.InsertAsync(new PassCondition { DelayReasonId = reason, RouteId = ids.Route });
                    break;
                case "Route":
                    await Api.InsertAsync(new Route { Name = "Uses target", Number = "1", Type = id });
                    break;
            }

            var response = await Client.DeleteAsync($"/api/{resource}/{id}");

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("in use", await response.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/{resource}/{id}")).StatusCode);
        }
    }
}
