using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using CommuteTrackerService.Models;
using CommuteTrackerService.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommuteTrackerService.Tests
{
    /// POST /api/Commutes: a commute is created from all of its legs in one request.
    public class CommutesPostTests : ApiTest
    {
        private static readonly DateTime Morning = new(2026, 3, 2, 7, 0, 0);
        private SeedIds _ids;

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            _ids = await Api.SeedLookupsAsync();
        }

        private CommuteLeg Leg(int startMin, int endMin, int delaySeconds = 0, string notes = null,
                               int? destinationId = null) => new()
        {
            StartTime = Morning.AddMinutes(startMin),
            EndTime = Morning.AddMinutes(endMin),
            DestinationId = destinationId ?? _ids.Destination,
            DelayReasonId = _ids.NoDelay,
            DelaySeconds = delaySeconds,
            FareClassId = _ids.FareClass,
            RouteId = _ids.Route,
            Notes = notes
        };

        private Task<HttpResponseMessage> PostAsync(params CommuteLeg[] legs) =>
            Client.PostAsJsonAsync("/api/Commutes", new { legs });

        private async Task PostOkAsync(params CommuteLeg[] legs)
        {
            var response = await PostAsync(legs);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        private Task<Commute[]> CommutesAsync() =>
            Api.DbAsync(db => db.Commutes.Include(c => c.CommuteLegs).OrderBy(c => c.Id).ToArrayAsync());

        /// <summary>
        /// A one-leg commute takes its start, end, delay and notes from that leg, and the leg is linked to it.
        /// </summary>
        [Fact]
        public async Task SingleLeg_CreatesCommute()
        {
            await PostOkAsync(Leg(0, 25, delaySeconds: 90, notes: "solo"));

            var commute = Assert.Single(await CommutesAsync());
            Assert.Equal(Morning, commute.StartTime);
            Assert.Equal(Morning.AddMinutes(25), commute.EndTime);
            Assert.Equal(90, commute.DelaySeconds);
            Assert.Equal("solo", commute.Notes);
            Assert.Single(commute.CommuteLegs);
        }

        /// <summary>
        /// Every leg in the request is saved and linked to the one new commute.
        /// </summary>
        [Fact]
        public async Task MultipleLegs_AreAllLinkedToTheNewCommute()
        {
            await PostOkAsync(Leg(0, 10), Leg(12, 30), Leg(32, 50));

            var commute = Assert.Single(await CommutesAsync());
            Assert.Equal(3, commute.CommuteLegs.Count);
            Assert.False(await Api.DbAsync(db => db.CommuteLegs.AnyAsync(l => l.CommuteId == null)));
        }

        /// <summary>
        /// Legs sent out of order are sorted by start time before the commute's start and end are taken.
        /// </summary>
        [Fact]
        public async Task StartAndEnd_ComeFromFirstAndLastLegByStartTime_NotRequestOrder()
        {
            await PostOkAsync(Leg(32, 50), Leg(0, 10), Leg(12, 30));

            var commute = Assert.Single(await CommutesAsync());
            Assert.Equal(Morning, commute.StartTime);
            Assert.Equal(Morning.AddMinutes(50), commute.EndTime);
        }

        /// <summary>
        /// The commute's delay is the total of the delays on all of its legs, including legs with none.
        /// </summary>
        [Fact]
        public async Task DelaySeconds_IsSumOfAllLegs()
        {
            await PostOkAsync(Leg(0, 10, delaySeconds: 60), Leg(12, 30, delaySeconds: 0), Leg(32, 50, delaySeconds: 125));

            Assert.Equal(185, Assert.Single(await CommutesAsync()).DelaySeconds);
        }

        /// <summary>
        /// The commute's notes come from the leg with the earliest start time, even if it is listed last.
        /// </summary>
        [Fact]
        public async Task Notes_ComeFromEarliestLeg()
        {
            await PostOkAsync(Leg(12, 30, notes: "second"), Leg(0, 10, notes: "first"));

            Assert.Equal("first", Assert.Single(await CommutesAsync()).Notes);
        }

        /// <summary>
        /// The commute's destination is the destination of its first leg, even when a later leg has a different one.
        /// </summary>
        [Fact]
        public async Task Destination_ComesFromEarliestLeg()
        {
            await PostOkAsync(Leg(0, 10, destinationId: _ids.OtherDestination), Leg(12, 30, destinationId: _ids.Destination));

            Assert.Equal(_ids.OtherDestination, Assert.Single(await CommutesAsync()).DestinationId);
        }

        /// <summary>
        /// Creating a second commute leaves the first commute and its legs untouched.
        /// </summary>
        [Fact]
        public async Task SecondCommute_DoesNotTouchTheFirst()
        {
            await PostOkAsync(Leg(0, 10), Leg(12, 30));
            await PostOkAsync(Leg(600, 630));

            var commutes = await CommutesAsync();
            Assert.Equal(2, commutes.Length);
            Assert.Equal(2, commutes[0].CommuteLegs.Count);
            Assert.Single(commutes[1].CommuteLegs);
            Assert.Equal(Morning.AddMinutes(30), commutes[0].EndTime);
        }

        /// <summary>
        /// A leg that was never attached to a commute (for example left over from the old entry flow) is not pulled
        /// into a new commute. This is bug 2.
        /// </summary>
        [Fact]
        public async Task LeftoverUnassignedLeg_IsNotAbsorbedIntoANewCommute()
        {
            var orphan = await Api.InsertAsync(new CommuteLeg
            {
                StartTime = Morning, EndTime = Morning.AddMinutes(10), DestinationId = _ids.Destination,
                DelayReasonId = _ids.NoDelay, FareClassId = _ids.FareClass, RouteId = _ids.Route
            });

            var twoDays = 2 * 24 * 60;
            await PostOkAsync(Leg(twoDays, twoDays + 30));

            var commute = Assert.Single(await CommutesAsync());
            Assert.Single(commute.CommuteLegs);
            Assert.Equal(Morning.AddDays(2), commute.StartTime);
            var left = await Api.DbAsync(db => db.CommuteLegs.FindAsync(orphan).AsTask());
            Assert.Null(left.CommuteId);
        }

        /// <summary>
        /// The response is 201 with the commute and its legs, and the Location header resolves to the new commute.
        /// </summary>
        [Fact]
        public async Task Post_Returns201_WithLegs_AndWorkingLocationHeader()
        {
            var response = await PostAsync(Leg(0, 10), Leg(12, 30));

            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, body.GetProperty("commuteLegs").GetArrayLength());
            var fetched = await Client.GetAsync(response.Headers.Location);
            Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        }

        /// <summary>
        /// A request with no legs is rejected with 400 and nothing is saved.
        /// </summary>
        [Fact]
        public async Task NoLegs_Returns400()
        {
            var response = await PostAsync();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Empty(await CommutesAsync());
        }

        /// <summary>
        /// A body with no legs property at all is rejected with 400.
        /// </summary>
        [Fact]
        public async Task MissingLegsProperty_Returns400()
        {
            var content = new StringContent("{}", Encoding.UTF8, "application/json");

            var response = await Client.PostAsync("/api/Commutes", content);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        /// <summary>
        /// A leg that already belongs to a commute is rejected with 400, and nothing from the request is saved.
        /// </summary>
        [Fact]
        public async Task LegAlreadyInACommute_Returns400_AndSavesNothing()
        {
            var existing = await Api.InsertAsync(new Commute
            {
                StartTime = Morning, EndTime = Morning.AddMinutes(10), DestinationId = _ids.Destination
            });
            var claimed = Leg(12, 30);
            claimed.CommuteId = existing;

            var response = await PostAsync(Leg(0, 10), claimed);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(1, await Api.DbAsync(db => db.Commutes.CountAsync()));
            Assert.Equal(0, await Api.DbAsync(db => db.CommuteLegs.CountAsync()));
        }

        /// <summary>
        /// A leg that carries an id is rejected with 400, because the database assigns ids.
        /// </summary>
        [Fact]
        public async Task LegWithAnId_Returns400()
        {
            var leg = Leg(0, 10);
            leg.Id = 42;

            var response = await PostAsync(leg);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Empty(await CommutesAsync());
        }

        /// <summary>
        /// If any leg fails (here a route that does not exist), the whole request is rolled back:
        /// no commute and no legs are saved.
        /// </summary>
        [Fact]
        public async Task OneBadLeg_SavesNothing()
        {
            var bad = Leg(12, 30);
            bad.RouteId = 999;

            var response = await PostAsync(Leg(0, 10), bad);

            Assert.False(response.IsSuccessStatusCode);
            Assert.Empty(await CommutesAsync());
            Assert.Equal(0, await Api.DbAsync(db => db.CommuteLegs.CountAsync()));
        }
    }
}
