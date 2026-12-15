using System;
using System.Data;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using CommuteTrackerService.Data;

namespace CommuteTrackerService.Controllers
{
    // Read-only diagnostics: which build of the service is running and which database it is
    // talking to. Credentials are never returned (no user ID, no password, no raw connection string).
    [Route("api/[controller]")]
    [ApiController]
    public class ServiceInfoController : ControllerBase
    {
        private readonly GeneralContext _context;
        private readonly IWebHostEnvironment _env;

        public ServiceInfoController(GeneralContext context, IWebHostEnvironment env)
        {
            _context = context;
            _env = env;
        }

        // GET: api/ServiceInfo
        [HttpGet]
        public async Task<ActionResult> GetServiceInfo(CancellationToken cancellationToken)
        {
            return Ok(new
            {
                service = GetServiceDetails(),
                database = await GetDatabaseDetailsAsync(cancellationToken)
            });
        }

        private object GetServiceDetails()
        {
            var assembly = typeof(ServiceInfoController).Assembly;
            var informationalVersion = assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

            // The SDK appends "+<git commit hash>" to the informational version. Show the clean
            // version on its own and the short commit separately.
            string version = informationalVersion;
            string commit = null;
            var plus = informationalVersion == null ? -1 : informationalVersion.IndexOf('+');
            if (plus >= 0)
            {
                version = informationalVersion.Substring(0, plus);
                var hash = informationalVersion.Substring(plus + 1);
                commit = hash.Length > 7 ? hash.Substring(0, 7) : hash;
            }

            // The assembly file's timestamp is the build time of the deployed service.
            DateTime? builtUtc = null;
            if (!string.IsNullOrEmpty(assembly.Location))
            {
                builtUtc = System.IO.File.GetLastWriteTimeUtc(assembly.Location);
            }

            return new
            {
                name = assembly.GetName().Name,
                version = version ?? assembly.GetName().Version?.ToString(),
                commit,
                assemblyVersion = assembly.GetName().Version?.ToString(),
                builtUtc,
                environment = _env.EnvironmentName,
                framework = RuntimeInformation.FrameworkDescription,
                machineName = Environment.MachineName
            };
        }

        private async Task<object> GetDatabaseDetailsAsync(CancellationToken cancellationToken)
        {
            var builder = new SqlConnectionStringBuilder(
                _context.Database.GetConnectionString() ?? string.Empty);

            string authentication;
            if (builder.IntegratedSecurity)
                authentication = "Windows (integrated)";
            else if (builder.Authentication != SqlAuthenticationMethod.NotSpecified)
                authentication = builder.Authentication.ToString();
            else
                authentication = "SQL login";

            // Live check: open the connection and ask the server for its version.
            var connection = _context.Database.GetDbConnection();
            var openedHere = connection.State != ConnectionState.Open;
            var stopwatch = Stopwatch.StartNew();
            var connected = false;
            string serverVersion = null;
            string edition = null;
            string error = null;

            try
            {
                if (openedHere)
                {
                    await connection.OpenAsync(cancellationToken);
                }

                using (var command = connection.CreateCommand())
                {
                    command.CommandText =
                        "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128)), " +
                        "CAST(SERVERPROPERTY('Edition') AS nvarchar(128))";
                    using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                    {
                        if (await reader.ReadAsync(cancellationToken))
                        {
                            serverVersion = reader.IsDBNull(0) ? null : reader.GetString(0);
                            edition = reader.IsDBNull(1) ? null : reader.GetString(1);
                        }
                    }
                }

                connected = true;
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                error = ex.Message;
            }
            finally
            {
                stopwatch.Stop();
                if (openedHere && connection.State == ConnectionState.Open)
                {
                    await connection.CloseAsync();
                }
            }

            return new
            {
                server = builder.DataSource,
                name = builder.InitialCatalog,
                provider = _context.Database.ProviderName,
                authentication,
                encrypt = builder.Encrypt,
                connected,
                responseMs = stopwatch.ElapsedMilliseconds,
                serverVersion,
                edition,
                error
            };
        }
    }
}
