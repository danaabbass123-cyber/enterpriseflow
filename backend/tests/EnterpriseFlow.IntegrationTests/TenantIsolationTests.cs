using System.Net;
using System.Net.Http.Json;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseFlow.IntegrationTests;

public class TenantIsolationTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    private static readonly Guid MemberRole = BuiltInRoles.MemberId;

    // ---------- HTTP level: what a real attacker could try ----------

    [Fact]
    public async Task Request_without_token_is_rejected_with_401()
    {
        await fixture.EnsureInitializedAsync();
        var response = await fixture.SendAsync(HttpMethod.Get, "/api/members", token: null, fixture.Acme.OrganizationId);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Tenant_endpoint_without_organization_header_returns_400()
    {
        await fixture.EnsureInitializedAsync();
        var response = await fixture.SendAsync(HttpMethod.Get, "/api/members", fixture.Acme.Token, organizationId: null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Member_of_Acme_cannot_use_Beta_organization_header()
    {
        await fixture.EnsureInitializedAsync();
        var response = await fixture.SendAsync(HttpMethod.Get, "/api/members", fixture.Acme.Token, fixture.Beta.OrganizationId);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Member_list_contains_only_the_own_organization()
    {
        await fixture.EnsureInitializedAsync();
        var members = await (await fixture.SendAsync(HttpMethod.Get, "/api/members", fixture.Acme.Token, fixture.Acme.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<MemberRow>>();

        Assert.Contains(members!, m => m.Email == "dana@acme.test");
        Assert.DoesNotContain(members!, m => m.Email == "ali@beta.test");
    }

    [Fact]
    public async Task Acme_cannot_change_or_remove_a_Beta_member_even_with_the_correct_id()
    {
        await fixture.EnsureInitializedAsync();
        var aliInBeta = await GetBetaOwnerMemberIdAsync();

        var change = await fixture.SendAsync(HttpMethod.Patch, $"/api/members/{aliInBeta}",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { roleId = MemberRole });
        var remove = await fixture.SendAsync(HttpMethod.Delete, $"/api/members/{aliInBeta}",
            fixture.Acme.Token, fixture.Acme.OrganizationId);

        Assert.Equal(HttpStatusCode.NotFound, change.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, remove.StatusCode);

        // And nothing changed in Beta: Ali is still its Owner.
        var betaMembers = await (await fixture.SendAsync(HttpMethod.Get, "/api/members", fixture.Beta.Token, fixture.Beta.OrganizationId))
            .Content.ReadFromJsonAsync<List<MemberRow>>();
        Assert.Contains(betaMembers!, m => m.Email == "ali@beta.test" && m.Role == "Owner");
    }

    [Fact]
    public async Task Acme_cannot_invite_into_Beta_by_putting_Beta_in_the_url()
    {
        await fixture.EnsureInitializedAsync();
        var response = await fixture.SendAsync(HttpMethod.Post, $"/api/organizations/{fixture.Beta.OrganizationId}/invites",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { email = "intruder@acme.test", roleId = MemberRole });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Database level: the automatic EF Core filter itself ----------

    [Fact]
    public async Task Tenant_filter_returns_only_rows_of_the_current_organization()
    {
        await fixture.EnsureInitializedAsync();
        using var scope = fixture.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>()
            .Set(new MembershipInfo(fixture.Acme.OrganizationId, BuiltInRoles.OwnerId, []));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var rows = await db.OrganizationMembers.ToListAsync();

        Assert.NotEmpty(rows);
        Assert.All(rows, m => Assert.Equal(fixture.Acme.OrganizationId, m.OrganizationId));
    }

    [Fact]
    public async Task Tenant_filter_returns_nothing_when_no_organization_is_verified()
    {
        await fixture.EnsureInitializedAsync();
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Empty(await db.OrganizationMembers.ToListAsync());                              // safe by default
        Assert.True(await db.OrganizationMembers.IgnoreQueryFilters().CountAsync() >= 2);     // the rows DO exist
    }

    private async Task<Guid> GetBetaOwnerMemberIdAsync()
    {
        var betaMembers = await (await fixture.SendAsync(HttpMethod.Get, "/api/members", fixture.Beta.Token, fixture.Beta.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<MemberRow>>();
        return betaMembers!.Single(m => m.Email == "ali@beta.test").MemberId;
    }

    private sealed record MemberRow(Guid MemberId, string Email, string Role);
}