using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace EnterpriseFlow.IntegrationTests;

public sealed record TestCompany(string Token, Guid OrganizationId);
public sealed record TestMember(TestCompany Company, Guid UserId, string Email);

// Starts ONE SQL Server container and ONE in-memory API for all tests,
// and creates two companies: Acme (Dana is Owner) and Beta (Ali is Owner).
public sealed class ApiFixture : IDisposable
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly SemaphoreSlim _memberLock = new(1, 1);
    private WebApplicationFactory<Program>? _factory;
    private bool _initialized;
    private TestMember? _acmeMember;

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => _factory!.Services;
    public TestServer Server => _factory!.Server;                                    // Day 11: for the SignalR client
    public FakeEmailSender Emails => Services.GetRequiredService<FakeEmailSender>(); // Day 11: the emails "sent"
    public TestCompany Acme { get; private set; } = null!;
    public TestCompany Beta { get; private set; } = null!;

    public async Task EnsureInitializedAsync()
    {
        await _lock.WaitAsync();
        try
        {
            if (_initialized) return;

            await _sql.StartAsync();
            var connectionString = new SqlConnectionStringBuilder(_sql.GetConnectionString())
            {
                InitialCatalog = "EnterpriseFlowTests"
            }.ConnectionString;

            _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:Default", connectionString);
                builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-long-enough-0123456789-abcdef");

                // Day 11: no background timer in tests; each test runs the outbox worker itself.
                builder.UseSetting("Outbox:Enabled", "false");

                // Day 11: a fake email sender instead of SMTP (no Mailpit needed, works on GitHub).
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton<FakeEmailSender>();
                    services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<FakeEmailSender>());
                });
            });

            using (var scope = _factory.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

            Client = _factory.CreateClient();
            Acme = await CreateCompanyAsync("dana@acme.test", "Dana", "Acme Corp");
            Beta = await CreateCompanyAsync("ali@beta.test", "Ali", "Beta Ltd");
            _initialized = true;
        }
        finally
        {
            _lock.Release();
        }
    }

    // A Member (not Owner) of Acme, created ONCE through the real invite flow and shared by every test class.
    // (/api/auth allows 10 requests per minute, so we never create a new user per test.)
    public async Task<TestMember> GetAcmeMemberAsync()
    {
        await EnsureInitializedAsync();
        await _memberLock.WaitAsync();
        try
        {
            if (_acmeMember is not null) return _acmeMember;

            var email = $"member-{Guid.NewGuid():N}@acme.test";
            const string password = "Secret12345";

            var invite = await (await SendAsync(HttpMethod.Post, $"/api/organizations/{Acme.OrganizationId}/invites",
                    Acme.Token, Acme.OrganizationId, new { email, roleId = BuiltInRoles.MemberId }))
                .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
            var inviteToken = invite!.First(p => p.Key.EndsWith("token", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;

            (await Client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "Mona Member" }))
                .EnsureSuccessStatusCode();
            var login = await (await Client.PostAsJsonAsync("/api/auth/login", new { email, password }))
                .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TokenResponse>();

            (await SendAsync(HttpMethod.Post, $"/api/invites/{Uri.EscapeDataString(inviteToken)}/accept", login!.AccessToken, null))
                .EnsureSuccessStatusCode();

            var me = await (await SendAsync(HttpMethod.Get, "/api/me", login.AccessToken, null))
                .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdResponse>();

            _acmeMember = new TestMember(new TestCompany(login.AccessToken, Acme.OrganizationId), me!.Id, email);
            return _acmeMember;
        }
        finally
        {
            _memberLock.Release();
        }
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token, Guid? organizationId, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (organizationId is not null) request.Headers.Add("X-Organization-Id", organizationId.ToString());
        if (body is not null) request.Content = JsonContent.Create(body);
        return Client.SendAsync(request);
    }

    private async Task<TestCompany> CreateCompanyAsync(string email, string name, string organizationName)
    {
        const string password = "Secret12345";

        (await Client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = name }))
            .EnsureSuccessStatusCode();

        var login = await (await Client.PostAsJsonAsync("/api/auth/login", new { email, password }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TokenResponse>();

        var organization = await (await SendAsync(HttpMethod.Post, "/api/organizations", login!.AccessToken, null, new { name = organizationName }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<OrganizationResponse>();

        return new TestCompany(login.AccessToken, organization!.Id);
    }

    public void Dispose()
    {
        Client?.Dispose();
        _factory?.Dispose();
        _sql.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private sealed record TokenResponse(string AccessToken, DateTime ExpiresAt);
    private sealed record OrganizationResponse(Guid Id, string Name);
    private sealed record IdResponse(Guid Id);
}

// All test classes marked [Collection("api")] share ONE ApiFixture: one SQL Server, one API.
[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;