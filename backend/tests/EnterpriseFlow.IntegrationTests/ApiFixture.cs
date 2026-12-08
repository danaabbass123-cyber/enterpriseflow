using System.Net.Http.Headers;
using System.Net.Http.Json;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace EnterpriseFlow.IntegrationTests;

public sealed record TestCompany(string Token, Guid OrganizationId);

// Starts ONE SQL Server container and ONE in-memory API for all tests in a class,
// and creates two companies: Acme (Dana is Owner) and Beta (Ali is Owner).
public sealed class ApiFixture : IDisposable
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private WebApplicationFactory<Program>? _factory;
    private bool _initialized;

    public HttpClient Client { get; private set; } = null!;
    public IServiceProvider Services => _factory!.Services;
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
}

// All test classes marked [Collection("api")] share ONE ApiFixture: one SQL Server, one API.
[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;