using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Net.Http.Json;
using Xunit;

namespace CommuteTrackerService.Tests.Infrastructure
{
    /// <summary>Base class: every test gets its own app instance and its own empty database.</summary>
    public abstract class ApiTest : IAsyncLifetime
    {
        protected TestApi Api { get; private set; }
        protected HttpClient Client => Api.Client;

        public virtual async Task InitializeAsync() => Api = await TestApi.StartAsync();

        public virtual async Task DisposeAsync() => await Api.DisposeAsync();

        protected async Task<JsonElement> GetJsonAsync(string url) =>
            await Client.GetFromJsonAsync<JsonElement>(url);
    }
}
